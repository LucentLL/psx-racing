using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  SURVEY WALKS (TRUTH-1220 round 2, 2026-12-20; the owner on the n1403 sheet: "not how the actual road
    //  looks (or the grass/sidewalks around it)"). PSX_CITY_SURVEYWALKS=1 (baked into tiles: an env switch only).
    //
    //  A road side gets a walk only where Mecklenburg County's survey has one. Data: Resources/county_walks.bytes
    //  (tools/city/county_pavement.py --walks; staged by tools/county-pavement.ps1; gitignored - the county's data is
    //  never committed), per map edge every 10 m along it, per side (+1 left of a->b travel, -1 right): the distance to
    //  the surveyed pavement edge, the planting strip, the walk's width (0 = none).
    //
    //  Per edge SIDE (a side is known when 3 or more samples, and half or more of them, lie on county pavement):
    //    walk on 40 % or more of its samples  -> a walk, at the survey's median width (1.2 - 4 m);
    //    else                                  -> no walk.
    //  Kerb or grass shoulder (the rule read off the 24 sample aerials, 2026-12-20):
    //    a walk on either side of the street             -> curb and gutter on BOTH sides; the side without a walk
    //                                                       keeps the curb alone (CurbOnlyW), no slab;
    //    no walk on either side, a local street (class 0) -> today's class, but never a walk (the roll curb alone);
    //    no walk on either side, a collector or bigger    -> no curb: grass to the asphalt edge (the rural section).
    //  An edge the survey does not cover keeps today's rule. A street the survey walks but today's rule leaves
    //  without a curb (no buildings beside it) takes the vertical curb (a local one the rolled curb with its walk).
    //  Not carried: the planting strip (the walk still starts at the curb), and a walk that stops part way along an
    //  edge (the decision is per edge side; a walk ends at the edge's node, where the corner code already ends it).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool SurveyWalksOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYWALKS") == "1";

        /// <summary>Per edge: 0 not loaded, then per side (index 0 = side +1, 1 = side -1): -1 unknown, 0 no walk, 1 walk.</summary>
        static sbyte[,] swSide;
        static float[,] swWidth;
        static int swEdges = -1;
        public static int SurveyWalkEdges => swEdges;
        static bool swTried;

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
                    for (int e = 0; e < ne; e++)
                    {
                        int n = r.ReadUInt16(); r.ReadSingle(); r.ReadSingle();
                        int data = 0; int w0 = 0, w1 = 0; float ws0 = 0f, ws1 = 0f; var wl0 = new System.Collections.Generic.List<float>(); var wl1 = new System.Collections.Generic.List<float>();
                        for (int k = 0; k < n; k++)
                        {
                            bool d = r.ReadByte() != 0;
                            r.ReadUInt16(); r.ReadUInt16(); int a = r.ReadUInt16();
                            r.ReadUInt16(); r.ReadUInt16(); int b = r.ReadUInt16();
                            if (!d) continue;
                            data++;
                            if (a > 0) { w0++; wl0.Add(a * 0.01f); }
                            if (b > 0) { w1++; wl1.Add(b * 0.01f); }
                        }
                        bool known = data >= 3 && data * 2 >= n;
                        swSide[e, 0] = (sbyte)(!known ? -1 : w0 >= 0.4f * data ? 1 : 0);
                        swSide[e, 1] = (sbyte)(!known ? -1 : w1 >= 0.4f * data ? 1 : 0);
                        if (wl0.Count > 0) { wl0.Sort(); ws0 = wl0[wl0.Count / 2]; }
                        if (wl1.Count > 0) { wl1.Sort(); ws1 = wl1[wl1.Count / 2]; }
                        swWidth[e, 0] = ws0; swWidth[e, 1] = ws1;
                    }
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[SurveyWalks] county_walks.bytes unreadable: " + ex.Message); swSide = null; swEdges = -1; return false; }
            if (swEdges != map.edges.Length) Debug.LogWarning($"[SurveyWalks] county_walks.bytes has {swEdges} edges, the map {map.edges.Length}: the survey is not used");
            return swEdges == map.edges.Length;
        }

        /// <summary>The survey's verdict for an edge side: -1 unknown (or the switch off), 0 no walk, 1 walk.</summary>
        public static int SurveySide(CityMap map, CityMap.Edge e, int side)
        {
            if (!SurveyWalksOn || !SurveyLoaded(map)) return -1;
            return swSide[e.index, side > 0 ? 0 : 1];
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
                if (cls == CurbNone || cls == CurbRollOnly) return e.cls == 0 ? CurbRollWalk | resid : CurbVertical | resid;
                return bits;
            }
            if (e.cls >= 1) return CurbNone;
            return cls == CurbNone ? bits : CurbRollOnly | resid;
        }

        /// <summary>The walk's width on this side (PrepareWalks): the survey's, the curb alone on a surveyed side without
        /// a walk of a street that has one on its other side, else <paramref name="dflt"/>.</summary>
        static float SurveyWalkW(CityMap map, CityMap.Edge e, int side, float dflt)
        {
            int s = SurveySide(map, e, side);
            if (s < 0 || CurbOnly(map, e)) return dflt;
            if (s == 0) return CurbOnlyW;
            float w = swWidth[e.index, side > 0 ? 0 : 1];
            return w > 0f ? Mathf.Clamp(w, WalkMinM, 4f) : dflt;
        }

        static float SurveyWalkMin(CityMap map, CityMap.Edge e, int side, float dflt) =>
            SurveySide(map, e, side) == 0 && !CurbOnly(map, e) ? CurbOnlyMinM : dflt;

        /// <summary>Tools: the survey's walk width for an edge side (0 none or unknown; -1 unknown).</summary>
        public static float SurveyWidthForTools(CityMap map, CityMap.Edge e, int side)
        {
            bool was = SurveyWalksOn; SurveyWalksOn = true;
            try { int s = SurveySide(map, e, side); return s < 0 ? -1f : s == 0 ? 0f : swWidth[e.index, side > 0 ? 0 : 1]; }
            finally { SurveyWalksOn = was; }
        }

        /// <summary>Tools: the walk width this side gets from PrepareWalks's rule before the clear-run checks (0 = no walk,
        /// CurbOnlyW = the curb alone).</summary>
        public static float PlannedWalkW(CityMap map, CityMap.Edge e, int side)
        {
            if (!WalkSide(map, e, side)) return 0f;
            return SurveyWalkW(map, e, side, Cs3WalkW(map, e));
        }
    }
}
