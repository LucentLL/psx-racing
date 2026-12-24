using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// DOT-3 item 3 (2026-12-21) MEDIAN NOSES END BEFORE THE CROSSWALK AND STOP BAR - PSX_CITY_DOTNOSE=1 (baked; off: today).
    /// At n7842 the NE arm's median (the sheet between a divided road's two carriageways where they meet a junction's
    /// fan, CityMeshes.Junctions NoseSheet) ran as a grass wedge from behind the stop bar right through both crosswalks
    /// into the junction (DOT-2 turned only the crosswalk's own band to flush concrete). A real median ends behind the
    /// stop bar: the junction's pavement runs on between the carriageways up to it. With the switch on, at a signal or
    /// STOP junction the nose sheet from the mouth to the arriving carriageway's stop bar (behind its crosswalk where
    /// it has one) plus 0.3 m - and at least over the leaving carriageway's crosswalk - is the junction's own asphalt
    /// (its slab's slot and surface, the fan's 12 m planar UV), tucked as the sheet always is 1.5-2 cm under the
    /// carriageways' edges; the grass (and the island behind it) begins there. Geometry, not paint: the surface the
    /// car drives over is asphalt to the bar. The island's own raised kerb (CurbMedian) is not moved by this switch.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool DotNoseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DOTNOSE") != "0";
        public static int DotNoseSheets, DotNoseTris;
        public const float DotNoseMaxM = 14f;
        /// <summary>The paving reaches this far past the bar under the island's rounded nose.</summary>
        public const float DotNoseRoundM = 3f;
        static Surface dotNoseSurf = Surface.AsphaltOld;

        /// <summary>How far from the mouth the nose between arriving carriageway A and leaving B at junction node n is
        /// paved (0: today's sheet).</summary>
        static float DotNosePaveTo(CityMap map, Trims trims, CityMap.Edge A, CityMap.Edge B, int n)
        {
            if (!DotNoseOn) return 0f;
            int ctl = CitySignals.ControlAt(map, trims, n, A.index, B.index, out bool throughStops);
            bool controlled = ctl == 4 || ctl == 3 || (ctl == 2 && throughStops);
            float cwA = CitySignals.DotCrosswalkReach(A, n), cwB = CitySignals.DotCrosswalkReach(B, n);
            float to = 0f;
            if (cwA > 0f) to = cwA - 0.6f + CitySignals.StopBackM + 0.6f + 0.3f;          // the bar behind A's crosswalk
            else if (controlled) to = CitySignals.StopBackM + 0.6f + 0.3f;              // A's bar at the mouth
            if (cwB > 0f) to = Mathf.Max(to, cwB);
            if (to <= 0f) return 0f;
            dotNoseSurf = FanSurface(map, trims, n);
            DotNoseSheets++;
            return Mathf.Min(to, DotNoseMaxM);
        }

        public static int DotIslandEndsHeld, DotPaveQuads;
        static readonly List<(int k, Vector3 a, Vector3 b)> dotPaveRow = new List<(int, Vector3, Vector3)>(8);

        /// <summary>DOT-3 item 3: section k of carriageway e (its median edge ed, tile-local; pw world plan; outw the median
        /// side's outward direction) lies before the stop bar of a controlled junction: the gap from its edge to the twin
        /// carriageway (the land showed there as a grass wedge through the crosswalks, n7842's NE arm) is paved with the
        /// junction's asphalt, flush with both edges, joined to the previous such section.</summary>
        static void DotPaveSection(CityMap map, Trims trims, CityMap.Edge e, int k, Vector3 ed, Vector2 pw, Vector2 outw, bool twinOk)
        {
            if (MsOwns(e, sections[k].s) || MsLeaves(e, sections[k].s)) { dotPaveRow.Clear(); return; }   // (MEDIANS-1222) CityMeshes.MedianSolid.cs lays the whole strip
            float reach = CurbMedianWideMaxM;
            GatherNear(map, pw, pw, reach + 1f);
            ClearRun(map, trims, pw, outw, ed.y, reach, out float oy, out float run, out bool intoFan);
            int blk = clearRunBlockEdge;
            // the gap ends at the twin carriageway or at the junction's own fan (the wedge between the crosswalks at n7842's NE arm)
            bool ok = !float.IsNaN(run) && run > 0.02f && run <= reach && Mathf.Abs(oy - ed.y) < 0.3f && (intoFan || blk >= 0);
            if (ok && !intoFan && !twinOk) ok = false;
            if (ok && !intoFan) { var tw = map.edges[blk]; ok = tw.index != e.index && tw.oneway && tw.name == e.name; }
            if (!ok) { dotPaveRow.Clear(); return; }
            var b = new Vector3(ed.x + outw.x * run, oy, ed.z + outw.y * run);
            if (dotPaveRow.Count > 0 && dotPaveRow[dotPaveRow.Count - 1].k == k - 1)
            {
                var p = dotPaveRow[dotPaveRow.Count - 1];
                var o = dotNoseOrigin;
                // (LINEFIX-4) by the tile its middle is in: every tile within 30 m of the piece laid it too, one sheet on the other
                var mid = (p.a + ed + b + p.b) * 0.25f;
                bool mine = !LineFix4On || (mid.x >= 0f && mid.x < TileSize && mid.z >= 0f && mid.z < TileSize);
                if (mine) { DotNoseQuadTri(p.a, ed, b, o); DotNoseQuadTri(p.a, b, p.b, o); DotPaveQuads++; } else LineFixDotTwice++;
            }
            dotPaveRow.Clear(); dotPaveRow.Add((k, ed, b));
        }
        static Vector3 dotNoseOrigin;

        static void DotNoseQuadTri(Vector3 a, Vector3 b, Vector3 c, Vector3 o)
        {
            if (Vector3.Cross(b - a, c - a).y > 0f) { var t = b; b = c; c = t; }
            DotNoseTri(a, b, c, o);
        }

        /// <summary>How far from its mouth at junction node n edge e's raised median island must stay back: behind the
        /// bar (and its crosswalk) where e's traffic arrives at a signal or STOP, behind the crosswalk where it leaves
        /// (0: no control and no crosswalk there).</summary>
        static float DotIslandBack(CityMap map, Trims trims, CityMap.Edge e, int n)
        {
            // one median, not two verges: both carriageways of the road hold their island back as far as the further of the
            // two (the twin meets the same junction at its own node, often metres away: n7842, n16227)
            float own = DotIslandBackOwn(map, trims, e, n);
            if (own <= 0f || string.IsNullOrEmpty(e.name)) return own;
            float best = own;
            var c = map.nodes[n];
            dotNear.Clear();
            map.EdgeSegsInRect(c - new Vector2(30f, 30f), c + new Vector2(30f, 30f), dotNear);
            foreach (int pk in dotNear)
            {
                int fi = pk >> 12;
                if (fi == e.index) continue;
                var f = map.edges[fi];
                if (!f.oneway || f.name != e.name || f.a == f.b) continue;
                foreach (int m in new[] { f.a, f.b })
                    if (Vector2.Distance(map.nodes[m], c) <= 30f && map.nodeEdges[m].Count >= 3)
                        best = Mathf.Max(best, DotIslandBackOwn(map, trims, f, m));
            }
            return best;
        }
        static readonly HashSet<int> dotNear = new HashSet<int>();

        static float DotIslandBackOwn(CityMap map, Trims trims, CityMap.Edge e, int n)
        {
            if (!DotNoseOn || e.a == e.b || map.nodeEdges[n].Count < 3) return 0f;
            bool arrives = e.oneway ? e.b == n : true;
            float cw = CitySignals.DotCrosswalkReach(e, n);
            int ctl = CitySignals.ControlAt(map, trims, n, e.index, e.index, out bool stops);
            bool controlled = ctl == 4 || ctl == 3 || (ctl == 2 && stops);
            float to = cw;
            if (arrives && cw > 0f) to = cw - 0.6f + CitySignals.StopBackM + 0.6f + 0.3f;
            else if (arrives && controlled) to = CitySignals.StopBackM + 0.6f + 0.3f;
            return Mathf.Min(to, DotNoseMaxM);
        }

        public static float DotIslandBackForTools(CityMap map, Trims trims, CityMap.Edge e, int n) => DotIslandBack(map, trims, e, n);

        static void DotNoseTri(Vector3 a, Vector3 b, Vector3 c, Vector3 o)
        {
            if (LineFix4On && LfDotLaid(a, b, c)) return;   // (LINEFIX-4) the twin carriageway laid this piece already
            var bk = buckets[(int)SlotOf(JunctionProfile, dotNoseSurf)];
            bk.Tri(a, b, c, new Vector2((a.x + o.x) / 12f, (a.z + o.z) / 12f), new Vector2((b.x + o.x) / 12f, (b.z + o.z) / 12f), new Vector2((c.x + o.x) / 12f, (c.z + o.z) / 12f));
        }
    }
}
