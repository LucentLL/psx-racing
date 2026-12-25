namespace PSXRacing.City
{
    /// <summary>
    /// THE GORE LIES LEVEL WITH ITS ROADS (CROSSING 144, 2026-12-25). The strip of pavement between a ramp and its freeway was one straight quad from 0.3 m under the one road to 0.3 m under the other, an inch down and
    /// lower still by the strip's own fall over those 0.3 m. So it met both roads at a lip of 4 to 6 cm, along the wheel's path of everybody who cuts a gore (I-485's ramps, Independence, I-277).
    /// Now it has a point on each road's drawn edge, GoreLipM under it; only the 0.3 m under each pavement go down as before (they floor the slot where an edge bends between two samples).
    /// PSX_CITY_GORELIP=0: as before.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool GoreLipOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GORELIP") != "0";
        /// <summary>Under the road's edge: enough that the two sheets do not flicker, too little to feel.</summary>
        const float GoreLipM = 0.012f;
        public static int GoreLipStrips;
    }
}
