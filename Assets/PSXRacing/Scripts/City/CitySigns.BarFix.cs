using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND B OF THE CITY ROADS 12-08 (CityMeshes.BarFix.cs): the signs' share - what stands on or through a
    /// structure. The check (Editor/CitySanity.Barriers.cs, M5) reads every gantry and billboard decided
    /// (<see cref="BarPures"/>).
    /// </summary>
    public static partial class CitySigns
    {
        /// <summary>Every gantry and billboard decided so far in this session (placed or not), for the check.</summary>
        public static void BarPures(List<Pure> into)
        {
            into.Clear();
            foreach (var p in pureCache.Values) into.Add(p);
        }

        /// <summary>How far past an overpass (down the road from it) no ground-legged sign bridge or cantilever stands,
        /// and how near before one.</summary>
        public const float BarPastOverpassM = 60f, BarBeforeOverpassM = 8f;

        /// <summary>
        /// (PSX_CITY_BARFIX) AN OVERHEAD SIGN DOES NOT STAND JUST PAST AN OVERPASS. The sweep of the Uptown Loop
        /// (u08450) showed a sign cantilever's leg 14 m past the Hamilton Street bridge over I-277: from the ramp
        /// under the bridge the leg runs up behind the deck's edge and reads as a leg through the bridge, and
        /// from further back the truss shows over the deck as if it stood on it. A driver on I-277 cannot read a
        /// panel there either: the deck hides it until he is under the bridge. A highway agency hangs that sign
        /// on the overpass or stands it before the bridge (MUTCD 2A.16: placed for visibility). So an overhead
        /// structure on the ground is refused where a road crosses OVER its carriageway within
        /// <see cref="BarPastOverpassM"/> up the road from it (the sign would stand behind the bridge) or within
        /// <see cref="BarBeforeOverpassM"/> down the road (its truss would stand in the bridge); the callers then
        /// try their other stations and the overpass's own fascia, as they do when no ground is free.
        /// </summary>
        public static bool BarOverpassNear(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, float s)
        {
            // (a two-way road is read both ways)
            float back = BarPastOverpassM, ahead = e.oneway ? BarBeforeOverpassM : BarPastOverpassM;
            for (float d = -back; d <= ahead; d += 4f)
            {
                float ss = s + d;
                if (ss < 0f || ss > e.length) continue;
                if (RoadTopAt(map, trims, e.PointAt(ss), 0.5f) > e.YAt(ss) + 3.5f) return true;
            }
            return false;
        }
    }
}
