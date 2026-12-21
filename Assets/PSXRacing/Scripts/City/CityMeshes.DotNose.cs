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
        public static bool DotNoseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DOTNOSE") == "1";
        public static int DotNoseSheets, DotNoseTris;
        public const float DotNoseMaxM = 14f;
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

        public static int DotIslandEndsHeld;

        /// <summary>How far from its mouth at junction node n edge e's raised median island must stay back: behind the
        /// bar (and its crosswalk) where e's traffic arrives at a signal or STOP, behind the crosswalk where it leaves
        /// (0: no control and no crosswalk there).</summary>
        static float DotIslandBack(CityMap map, Trims trims, CityMap.Edge e, int n)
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

        static void DotNoseTri(Vector3 a, Vector3 b, Vector3 c, Vector3 o)
        {
            var bk = buckets[(int)SlotOf(JunctionProfile, dotNoseSurf)];
            bk.Tri(a, b, c, new Vector2((a.x + o.x) / 12f, (a.z + o.z) / 12f), new Vector2((b.x + o.x) / 12f, (b.z + o.z) / 12f), new Vector2((c.x + o.x) / 12f, (c.z + o.z) / 12f));
        }
    }
}
