using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// STEPS-1215 (owner 12-15, PC125, University City Circuit: "Some intersections look like they were involved in
    /// an earthquake" - a wedge of pavement lying lower than the pavement round it where a road joins).
    /// One switch, PSX_CITY_STEPFIX (<see cref="StepFixOn"/>): unset or 1 = the fix, 0 = exactly as PC125 drew it.
    /// A PSX_CITY_ switch: in the bake signature (CityTileCache.Settings) like every other. A city bake.
    /// The census and the pictures: Editor/CityRefSpots.Steps.cs (tools/city-steps.ps1).
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_STEPFIX: =0 the junction pavement as PC125 (the OLD of every A/B), else the fix.</summary>
        public static bool StepFixOn = System.Environment.GetEnvironmentVariable("PSX_CITY_STEPFIX") != "0";
    }
}
