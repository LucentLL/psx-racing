using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  SURVEY WALKS (TRUTH-1220, 2026-12-20/21; the owner on the n1403 sheet: "not how the actual road
    //  looks (or the grass/sidewalks around it)"). PSX_CITY_SURVEYWALKS=1 (baked into tiles: an env switch only).
    //
    //  A road side gets a walk only where Mecklenburg County's survey has one. Data: Resources/county_walks.bytes
    //  (tools/city/county_pavement.py --walks; staged by tools/county-pavement.ps1; gitignored - the county's data is
    //  never committed), per map edge every 10 m along it, per side (+1 left of a->b travel, -1 right): the distance to
    //  the surveyed pavement edge, the planting strip, the walk's width (0 = none).
    //
    //  An edge SIDE is known when 3 or more of its samples, and half or more of them, lie on county pavement. Along a
    //  known side the walk follows the survey's RUNS (round 3): a one-sample gap between walk samples is walk, a lone
    //  walk sample is not; a sample without data takes the nearest one with data; a section takes the nearest sample.
    //    walk                 -> a walk at that sample's surveyed width (1.2 - 4 m);
    //    no walk              -> the curb alone (CurbOnlyW): the curb runs on, the lawn from its back.
    //  Where a walk meets the curb alone the walk ends SQUARE at its last walk section (EmitWalkSpanCore), never in a
    //  tapered pad; a corner whose two arm ends have no surveyed walk is a curb return (the ring strip, CurbOnlyW).
    //  Kerb or grass shoulder (the rule read off the 24 sample aerials, 2026-12-20):
    //    a walk run (2 samples, 20 m, or more) on either side -> curb and gutter on both sides;
    //    no walk run on either side, a local street (class 0) -> today's class, but never a walk (the roll curb alone);
    //    no walk run on either side, a collector or bigger    -> no curb: grass to the asphalt edge (the rural section).
    //  An edge the survey does not cover keeps today's rule. A street the survey walks but today's rule leaves
    //  without a curb (no buildings beside it) takes the vertical curb (a local one the rolled curb with its walk).
    //  Not carried: the planting strip (the walk builder lays the walk from the curb's back; a strip would need the
    //  walk's inner edge offset, its own lawn between and the curb's backing split - not this round).
    // ======================================================================
    //  ROUND 4 (2026-12-21) - the rule above as it now stands: the survey changes NO street's curb class and adds NO walk;
    //  it is read only by the walk builder (PrepareWalks: per section the walk's width, the curb alone where the survey has
    //  no walk, nothing at all on a class 1+ street with no walk run on either side - then EmitSide's verge takes no paved
    //  shoulder, so the pavement edge stays at the old curb face). Lanes and paint: unchanged on 20 test tiles. Still
    //  moving: the junction slab (slot "junction") in 7 of 20 tiles, outline up to 3 m and heights up to 0.45 m - not found
    //  why (likely the verge's grading of the land the fan drapes onto). So the switch stays OFF.
    public static partial class CityMeshes
    {
        public static bool SurveyWalksOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYWALKS") == "1";

        /// <summary>Per edge side (index 0 = side +1, 1 = side -1): -1 unknown, 0 no walk run, 1 a walk run.</summary>
        static sbyte[,] swSide;
        static float[,] swWidth;
        /// <summary>Per edge: first sample's arc, sample count, offset into the per-sample arrays.</summary>
        static float[] swS0; static ushort[] swN; static int[] swOff;
        /// <summary>Per sample and side: 0 no walk, else the walk width in cm (smoothed runs).</summary>
        static ushort[] swW0, swW1;
        const float SwStep = 10f;
        static int swEdges = -1;
        public static int SurveyWalkEdges => swEdges;
        static bool swTried;

        public static class SurveyWalkStats
        {
            /// <summary>Walk spans squared off against the curb alone (they would have tapered: the pads).</summary>
            public static int squareEnds;
            /// <summary>Corners laid as a curb return because neither arm end has a surveyed walk.</summary>
            public static int curbCorners;
            public static void Reset() { squareEnds = curbCorners = 0; }
        }

        /// <summary>Loads Resources/county_walks.bytes once (false when it is missing or written for another map).</summary>
        static bool SurveyLoaded(CityMap map)
        {
            if (swSide != null) return swEdges == map.edges.Length;
            if (swTried) return false;
            swTried = true;
            var ta = Resources.Load<TextAsset>("county_walks");
            if (ta == null) { Debug.LogWarning("[SurveyWalks] Resources/county_walks.bytes missing (tools/county-pavement.ps1): the survey is not used"); return false; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "PCWK" || r.ReadInt32() != 1) throw new System.Exception("not PCWK v1");
                    int ne = r.ReadInt32();
                    swEdges = ne; swSide = new sbyte[ne, 2]; swWidth = new float[ne, 2];
                    swS0 = new float[ne]; swN = new ushort[ne]; swOff = new int[ne];
                    var W0 = new System.Collections.Generic.List<ushort>(1 << 19); var W1 = new System.Collections.Generic.List<ushort>(1 << 19);
                    var d = new System.Collections.Generic.List<bool>(256); var a0 = new System.Collections.Generic.List<int>(256); var a1 = new System.Collections.Generic.List<int>(256);
                    var widths = new System.Collections.Generic.List<int>(256);
                    for (int e = 0; e < ne; e++)
                    {
                        int n = r.ReadUInt16(); swS0[e] = r.ReadSingle(); r.ReadSingle();
                        swN[e] = (ushort)n; swOff[e] = W0.Count;
                        d.Clear(); a0.Clear(); a1.Clear();
                        for (int k = 0; k < n; k++)
                        {
                            d.Add(r.ReadByte() != 0);
                            r.ReadUInt16(); r.ReadUInt16(); a0.Add(r.ReadUInt16());
                            r.ReadUInt16(); r.ReadUInt16(); a1.Add(r.ReadUInt16());
                        }
                        int data = 0; foreach (bool b in d) if (b) data++;
                        bool known = data >= 1 && data * 2 >= n;   // (round 3) a short edge too: a 20 m edge between two nodes (n7502) fell back to today's no-walk rule mid-run
                        for (int side = 0; side < 2; side++)
                        {
                            var a = side == 0 ? a0 : a1;
                            var w = new int[n];
                            for (int k = 0; k < n; k++) w[k] = d[k] ? a[k] : -1;
                            for (int k = 0; k < n; k++)
                                if (w[k] < 0)
                                    for (int j = 1; j < n; j++)
                                    {
                                        if (k - j >= 0 && d[k - j]) { w[k] = a[k - j]; break; }
                                        if (k + j < n && d[k + j]) { w[k] = a[k + j]; break; }
                                    }
                            for (int k = 0; k < n; k++) if (w[k] < 0) w[k] = 0;
                            var s = (int[])w.Clone();
                            for (int k = 1; k + 1 < n; k++)
                            {
                                if (w[k] == 0 && w[k - 1] > 0 && w[k + 1] > 0) s[k] = (w[k - 1] + w[k + 1]) / 2;
                                if (w[k] > 0 && w[k - 1] == 0 && w[k + 1] == 0) s[k] = 0;
                            }
                            if (n >= 3 && w[0] > 0 && w[1] == 0) s[0] = 0;
                            if (n >= 3 && w[n - 1] > 0 && w[n - 2] == 0) s[n - 1] = 0;
                            int run = 0, best = 0; widths.Clear();
                            for (int k = 0; k < n; k++) { if (s[k] > 0) { run++; widths.Add(s[k]); best = Mathf.Max(best, run); } else run = 0; }
                            swSide[e, side] = (sbyte)(!known ? -1 : best >= 2 || (n <= 2 && best >= 1) ? 1 : 0);
                            if (widths.Count > 0) { widths.Sort(); swWidth[e, side] = widths[widths.Count / 2] * 0.01f; }
                            for (int k = 0; k < n; k++) (side == 0 ? W0 : W1).Add((ushort)s[k]);
                        }
                    }
                    swW0 = W0.ToArray(); swW1 = W1.ToArray();
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[SurveyWalks] county_walks.bytes unreadable: " + ex.Message); swSide = null; swEdges = -1; return false; }
            if (swEdges != map.edges.Length) Debug.LogWarning($"[SurveyWalks] county_walks.bytes has {swEdges} edges, the map {map.edges.Length}: the survey is not used");
            return swEdges == map.edges.Length;
        }

        /// <summary>The survey's verdict for an edge side: -1 unknown (or the switch off), 0 no walk run, 1 a walk run.</summary>
        /// <summary>(round 4) Set while the ROAD asks about a street's walk (its edge lines beside a curb, a fork's shape, a lot
        /// entrance's apron): the road sees the walks as they are with the switch off, so the switch never moves a lane, a
        /// line or the pavement edge - it changes walks, kerbs and verges only.</summary>
        [System.ThreadStatic] static bool swOffView;
        public static bool SurveyOffView => swOffView;

        /// <summary>Runs <paramref name="f"/> with the road's view of the walks (the switch-off answers).</summary>
        public static T RoadView<T>(System.Func<T> f)
        {
            if (!SurveyWalksOn || swOffView) return f();
            swOffView = true;
            try { return f(); } finally { swOffView = false; }
        }

        /// <summary>(round 4) The survey is read ONLY by the walk and kerb builder (PrepareWalks, EmitWalkSpan, the corner
        /// walks): set while they run. Every other reader - the road ribbon, its paint, the fans, the forks - sees the
        /// switch-off answers, so the switch cannot move a lane, a line or the pavement edge.</summary>
        [System.ThreadStatic] static bool swWalkView;
        public static bool SurveyWalkView => swWalkView;

        static IEnumerable<int> SurveyWalkIter(IEnumerable<int> inner)
        {
            if (!SurveyWalksOn) { foreach (var x in inner) yield return x; yield break; }
            var it = inner.GetEnumerator();
            while (true)
            {
                bool more; bool was = swWalkView; swWalkView = true;
                try { more = it.MoveNext(); } finally { swWalkView = was; }
                if (!more) yield break;
                yield return it.Current;
            }
        }

        /// <summary>(round 4) EmitSide's verge: where the switch takes away a walk today's code lays (the road's view still
        /// walks this side), the verge starts at the road's edge with no paved shoulder - the pavement edge stays where the
        /// curb's face was, and the grass runs to it (the rural section).</summary>
        /// <summary>Tools (the bisection): bits that switch parts of the rule off: 1 the verge shoulder, 2 the rural sides, 4 the curb alone, 8 the surveyed width, 16 the square ends.</summary>
        public static int SurveyDbg;
        /// <summary>Today's walk is kept within this of a junction (a node of 3 or more arms): the fans and crosswalks meet it there.</summary>
        public static float SurveyJunctionKeepM = 15f;
        static bool SurveyNearJunction(CityMap map, CityMap.Edge e, float s)
        {
            // (round 5) at a signalised junction (the map's nodeControl 4) - its crosswalks land on these walks, and the
            // county's walk layer has gaps at corners; bit 32 (tools): at every junction
            bool all = (SurveyDbg & 32) != 0;
            bool Keep(int n) => map.nodeEdges[n].Count >= 3 && (all || (map.nodeControl != null && n < map.nodeControl.Length && map.nodeControl[n] == 4));
            return (s < SurveyJunctionKeepM && Keep(e.a)) || (s > e.length - SurveyJunctionKeepM && Keep(e.b));
        }
        static bool SurveyNoShoulder(CityMap map, CityMap.Edge e, int side) => SurveyWalksOn && (SurveyDbg & 1) == 0 && !swWalkView && WalkSide(map, e, side) && SurveyRural(map, e);

        /// <summary>(round 4) A collector or bigger (class 1+) with no surveyed walk run on either known side: its walks and
        /// curbs go (the rural section, n1403); read straight from the data (not through the walk view).</summary>
        static bool SurveyRural(CityMap map, CityMap.Edge e)
        {
            if (!SurveyWalksOn || !SurveyLoaded(map) || e.cls < 1 || SurveyUptown(map, e)) return false;
            int l = swSide[e.index, 0], r = swSide[e.index, 1];
            return l == 0 && r == 0;
        }

        static bool SurveyWalkEnter() { bool was = swWalkView; if (SurveyWalksOn) swWalkView = true; return was; }
        static void SurveyWalkExit(bool was) { swWalkView = was; }

        static T SurveyWalkScope<T>(System.Func<T> f)
        {
            if (!SurveyWalksOn || swWalkView) return f();
            swWalkView = true;
            try { return f(); } finally { swWalkView = false; }
        }

        public static int SurveySide(CityMap map, CityMap.Edge e, int side)
        {
            if (!SurveyWalksOn || swOffView || !swWalkView || !SurveyLoaded(map)) return -1;
            if (SurveyUptown(map, e)) return -1;
            return swSide[e.index, side > 0 ? 0 : 1];
        }

        /// <summary>(round 3) Uptown keeps today's walks: the county's Sidewalk layer is broken up there (Tryon and Trade
        /// read a walk on one side only for most of their length, where the photos show walks and plazas both sides -
        /// the paving from kerb to building is filed as commercial paving), and the dressed streets' trees and furniture
        /// stand on those walks.</summary>
        static bool SurveyUptown(CityMap map, CityMap.Edge e)
        {
            if (swUptown == null || swUptown.Length != map.edges.Length) swUptown = new sbyte[map.edges.Length];
            ref sbyte c = ref swUptown[e.index];
            if (c == 0) c = (sbyte)(CityPoles.Uptown(map, e.PointAt(e.length * 0.5f)) ? 1 : -1);
            return c > 0;
        }
        static sbyte[] swUptown;

        /// <summary>The surveyed walk width at arc s of a known edge side (0: no walk there); -1 when the side is unknown.</summary>
        public static float SurveyWalkAt(CityMap map, CityMap.Edge e, int side, float s)
        {
            if (SurveySide(map, e, side) < 0) return -1f;
            int n = swN[e.index]; if (n == 0) return -1f;
            int k = Mathf.Clamp(Mathf.RoundToInt((s - swS0[e.index]) / SwStep), 0, n - 1);
            return (side > 0 ? swW0 : swW1)[swOff[e.index] + k] * 0.01f;
        }

        /// <summary>The curb class with the survey applied (Cs3ClassBits, before it is cached).</summary>
        static int SurveyClass(CityMap map, CityMap.Edge e, int bits)
        {
            if (!SurveyWalksOn || !Curbs3On) return bits;
            if (e.link || e.cls > 3 || e.tunnel || e.bridge || e.a == e.b || e.width < (e.oneway ? 4f : 6f)) return bits;
            int l = SurveySide(map, e, 1), r = SurveySide(map, e, -1);
            if (l < 0 && r < 0) return bits;
            int cls = bits & 7, resid = bits & CurbResidBit;
            if (l == 1 || r == 1)
            {
                // (round 4) never where today has no curb: a walk there replaces the paved shoulder, which moves the
                // pavement edge (W.T. Harris, 1.7 m); a roll-curb street takes its walk behind the curb it has
                if (cls == CurbNone) return bits;
                if (cls == CurbRollOnly) return CurbRollWalk | resid;
                return bits;
            }
            if (e.cls >= 1) return CurbNone;
            return cls == CurbNone ? bits : CurbRollOnly | resid;
        }

        /// <summary>The walk's width on this side at arc s (PrepareWalks): the survey's, the curb alone where a known
        /// side has no walk there, else <paramref name="dflt"/>.</summary>
        static float SurveyWalkW(CityMap map, CityMap.Edge e, int side, float s, float dflt)
        {
            if (CurbOnly(map, e)) return dflt;
            if (SurveyNearJunction(map, e, s)) return dflt;
            float w = SurveyWalkAt(map, e, side, s);
            if (w < 0f) return dflt;
            if (w == 0f) { if (SurveyRural(map, e) && (SurveyDbg & 2) == 0) return 0f; return (SurveyDbg & 4) != 0 ? dflt : CurbOnlyW; }   // (round 4) rural: no curb either; else the curb runs on
            return (SurveyDbg & 8) != 0 ? dflt : Mathf.Clamp(w, WalkMinM, 4f);
        }

        static float SurveyWalkMin(CityMap map, CityMap.Edge e, int side, float s, float dflt) =>
            !CurbOnly(map, e) && !SurveyNearJunction(map, e, s) && SurveyWalkAt(map, e, side, s) == 0f ? (SurveyRural(map, e) && (SurveyDbg & 2) == 0 ? 1e9f : (SurveyDbg & 4) != 0 ? dflt : CurbOnlyMinM) : dflt;

        /// <summary>A corner arm end with no surveyed walk at the node (the corner is a curb return there).</summary>
        static bool SurveyCurbOnlyEnd(CityMap map, CityMap.Edge e, int node, int side) =>
            !CurbOnly(map, e) && SurveyWalkAt(map, e, side, e.a == node ? 0f : e.length) == 0f;

        /// <summary>EmitWalkSpanCore: a span from a walk to the curb alone (or back) keeps the narrower width over its
        /// whole length, so the walk ends square at its last walk section instead of tapering into a pad.</summary>
        static void SurveySquareEnds(ref float wA, ref float wB)
        {
            if (!SurveyWalksOn || (SurveyDbg & 16) != 0 || wA <= 0f || wB <= 0f) return;
            if ((wA >= WalkMinM) == (wB >= WalkMinM)) return;
            float m = Mathf.Min(wA, wB); wA = wB = m;
            System.Threading.Interlocked.Increment(ref SurveyWalkStats.squareEnds);
        }

        /// <summary>Tools: the survey's walk width for an edge side (0 none; -1 unknown).</summary>
        public static float SurveyWidthForTools(CityMap map, CityMap.Edge e, int side)
        {
            bool was = SurveyWalksOn; SurveyWalksOn = true; bool wv = swWalkView; swWalkView = true;
            try { int s = SurveySide(map, e, side); return s < 0 ? -1f : s == 0 ? 0f : swWidth[e.index, side > 0 ? 0 : 1]; }
            finally { SurveyWalksOn = was; swWalkView = wv; }
        }

        /// <summary>Tools: the surveyed walk width at arc s (0 none, -1 unknown), whatever the switch.</summary>
        public static float SurveyAtForTools(CityMap map, CityMap.Edge e, int side, float s)
        {
            bool was = SurveyWalksOn; SurveyWalksOn = true; bool wv = swWalkView; swWalkView = true;
            try { return SurveyWalkAt(map, e, side, s); }
            finally { SurveyWalksOn = was; swWalkView = wv; }
        }

        /// <summary>Tools: the walk width this side gets at arc s from PrepareWalks's rule before the clear-run checks
        /// (0 = no walk, CurbOnlyW = the curb alone).</summary>
        public static float PlannedWalkW(CityMap map, CityMap.Edge e, int side, float s)
        {
            return SurveyWalkScope(() => !WalkSide(map, e, side) ? 0f : SurveyWalkW(map, e, side, s, Cs3WalkW(map, e)));
        }
    }
}
