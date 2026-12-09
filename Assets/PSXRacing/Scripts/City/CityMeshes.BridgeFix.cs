using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND C, BRIDGES (12-08; the owner on PC108's Uptown Loop: "seeing through gaps in bridges while
    /// driving under them"). Every fix here is judged by the city sanity check's S1
    /// (Editor/CitySanity.Bridges.cs: sight lines from the roads' lanes into the drawn bridge) over the
    /// whole city. PSX_CITY_BRIDGEFIX=0: every structure exactly as mountain-nm b755fe4c drew it.
    /// The tiles are BAKED: the fix needs the city re-baked.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>The round's switch (a field: a picture tool flips it and drops the tiles).</summary>
        public static bool BridgeFixOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRIDGEFIX") != "0";
    }
}
