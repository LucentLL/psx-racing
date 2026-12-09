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
