using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROADS-1220, stage 1 of the junction overhaul: ONE PAVEMENT (PSX_CITY_ONEPAVE=1; baked into the tiles; default OFF
    /// until the fault census, Editor/CityRefSpots.FaultCensus.cs, says otherwise).
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool OnePaveOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ONEPAVE") == "1";
        /// <summary>After flipping <see cref="OnePaveOn"/> in an editor tool: forget what was solved with the other value.</summary>
        public static void OnePaveReset()
        {
            JunctionSurfaces.Reset(); surfFrom = null; surfTrims = null; rsFresh = null;
        }
    }
}
