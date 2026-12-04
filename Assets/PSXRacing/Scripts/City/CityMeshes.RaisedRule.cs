using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ROAD KERBS AND MEDIANS 12-04: the final rule every raised piece passes (PSX_CITY_RAISED=0: the tiles as before).
    public static partial class CityMeshes
    {
        /// <summary>OPT-IN (PSX_CITY_RAISED=1): the proof did not hold this round (road kerbs 12-04, NOT MET), so the
        /// default is the tiles as before.</summary>
        public static bool RaisedOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAISED") == "1";
        /// <summary>E: a median's gap with nothing in it shorter than this is filled (was 8 m).</summary>
        public const float RaisedGapFillM = 12f;
        /// <summary>D: a curbed median run shorter than this is no median (was 3 m).</summary>
        public const float RaisedMinRunM = 6f;
        /// <summary>Totals since load: median runs dropped for being short, sections whose curb kind the run's set.</summary>
        public static int RaisedDroppedRuns, RaisedRunKinds;
        /// <summary>Where a median run the old 3 m rule kept was dropped (x, length, z): the inventory's pictures.</summary>
        public static readonly List<Vector3> RaisedDroppedAt = new List<Vector3>();

        static void RaisedRule(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
        }
    }
}
