namespace PSXRacing.City
{
    /// <summary>(PC139: EMPTY. The whole city is baked with PSX_CITY_RXRCLEAR on, every gate and stop line stands where it belongs; nothing is moved at run time.)
    /// (MEDIANS-1222) Made by CityRefSpots.RunGateCensus: do not edit. One row a gate the tiles baked before PSX_CITY_RXRCLEAR
    /// hold at a wrong place: old x, z; new x, z (NaN: a second set between two tracks of one crossing, taken out); height change; turn (rad).</summary>
    public static class CityRailGateMoves
    {
        public static readonly float[] D = { };
        /// <summary>One row a stop line or RXR marking: its middle x, z, heading (rad), half size across and along; the new middle (NaN: taken out),
        /// heading, scale across, height change, 0.</summary>
        public static readonly float[] M = { };
    }
}
