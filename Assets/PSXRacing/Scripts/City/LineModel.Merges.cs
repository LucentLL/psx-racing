using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND A (12-08): MERGES AND SPLITS RUN AS ONE ROAD (the owner on PC108's Uptown Loop, I-277 where US 74 joins
    /// it: "wavy lines on merging highways with a random 1ft chunk of median missing"). Switch PSX_CITY_MERGEFIX
    /// (<see cref="MergeFix"/>).
    /// </summary>
    public static partial class LineModel
    {
        /// <summary>What the last trims solve's merge pass did (one line, for the reports).</summary>
        public static string MergeReport() => MergeFix.On ? mergeReport : "PSX_CITY_MERGEFIX off";
        static string mergeReport = "not run";

        /// <summary>(round A, 12-13/14) the flattest ease over which an aux lane's edge line follows the pavement out to a wider
        /// ramp's outer lane edge at a node of CityMeshes.MergeOpenNodes (n2861: 3.66 m over 43.7 m, 11.9 : 1).</summary>
        public const float AuxOpenRatio = 10f;
        /// <summary>(round A, 12-13 night) THE MIRROR TAPER. Where the trunk hands lanes of its own over to a ramp (a
        /// two-lane exit, an EXIT ONLY lane), its own pavement on that side narrows toward the node on one ease while
        /// the merge zone's aux lane grows on another: two smoothsteps of different lengths and starts, whose sum - the
        /// outer pavement edge and its edge line - wobbles (n932: 0.9 m in and out over 100 m). Here the trunk's own
        /// ease on that side takes the aux taper's start and length (every piece that carries the join's tag), so the
        /// two mirror each other and the sum is one straight edge. Returns the pieces changed (0: no such ease found),
        /// and what the ease's length and width were.</summary>
        internal static int MirrorOwnEase(CityMap.Edge first, bool firstFromA, int side, float target, List<CityMap.Edge> pieces, float xf, float lt, out float oldLen, out float dw)
        {
            oldLen = 0f; dw = 0f;
            var ez = first.lmEase;
            if (ez == null || lt < 1f) return 0;
            int at = -1;
            for (int i = 0; i < ez.Length; i++)
            {
                if (ez[i].aux || ez[i].widen || ez[i].shift || ez[i].measure || ez[i].relay || ez[i].centreOnly || ez[i].prof != null || ez[i].win != null) continue;
                if ((ez[i].side > 0) != (side > 0) || ez[i].fromA != firstFromA || Mathf.Abs(ez[i].d0) > 0.5f || ez[i].len < 1f) continue;
                if (ez[i].dw < 0.5f * target || ez[i].dw > target + 1.5f) continue;
                if (Mathf.Abs(ez[i].len - lt) < 0.01f) continue;   // mirrored already (the trims are solved more than once a map)
                at = i; break;
            }
            if (at < 0) return 0;
            long tag = ez[at].tag; oldLen = ez[at].len; dw = ez[at].dw;
            if (tag == 0) { ez[at].d0 += xf; ez[at].len = lt; return 1; }
            int n = 0;
            foreach (var e in pieces)
            {
                var a = e.lmEase;
                if (a == null) continue;
                for (int i = 0; i < a.Length; i++)
                {
                    if (a[i].tag != tag || a[i].aux || a[i].widen || a[i].prof != null || a[i].win != null) continue;
                    a[i].d0 += xf; a[i].len = lt; n++;
                }
            }
            return n;
        }
        internal static void SetMergeReport(string s) => mergeReport = s;

        /// <summary>The lane-count record (TAPR, not a shift) at an edge's end (0 a, 1 b) on a side (0 the left of
        /// a -> b moves, 1 the right).</summary>
        internal static bool TaprAtEnd(int edge, int end, int side, out Tapr t)
        {
            t = default;
            if (taprAt == null || taprMap == null || taprMap.tapr == null || !taprAt.TryGetValue(TaprKey(edge, end, side), out int i)) return false;
            t = taprMap.tapr[i];
            return true;
        }
    }
}
