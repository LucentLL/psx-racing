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
    }
}
