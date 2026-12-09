namespace PSXRacing.City
{
    /// <summary>
    /// ROUND A (12-08 / 12-09, the owner on PC108 and PC109, I-277 where US 74 joins it: "wavy lines on merging highways",
    /// "the unrealistic bend in the highway road"). The switch of the merge / split work (CityMeshes.MergeAlign.cs): where
    /// the lane data names another through road than the map's angles do, the builder takes the lane data's, that road
    /// is laid tangent through the node once at load, the joining road turns in beside it on one curve, and the heights
    /// stay seated as before. With the code's setting (PSX_CITY_MERGEFIX_ALIGN "lanes") that is ONE node, n2302; n266 and
    /// n2958 are held back (CityMeshes.MergeHeldNodes); "thru" and "all" reach further and are opt-in (measured mixed).
    /// Judged by CitySanity's part Merges (Y1-Y3), the line gate, rounds B and C's checks and pictures, as built.
    /// PSX_CITY_MERGEFIX: =1 on, =0 off, unset: <see cref="Default"/>. The city's tiles are BAKED: the switch needs a
    /// city re-bake (the LAB row "mergefix" is a BUILT IN row, its text follows <see cref="Default"/>).
    /// </summary>
    public static class MergeFix
    {
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k);
        /// <summary>The shipping default. 12-09: OFF by the round's rule - at n2302 the bend is gone to the eye and in the
        /// check (outer edges 2.08 -> 0 m, 6.1 -> 0 deg), heights and rounds B and C's checks read as before, but the line
        /// gate rose by three rows there (the joining ribbon's 3 m end piece at the gore's point: KINK +1, SURFACE +1; the
        /// wall's end against US 74's edge line: BARRIER +1) against three SHIFT rows gone. ON is this one constant.</summary>
        public const bool Default = false;
        /// <summary>A field: a tool may flip it, then re-solve the trims.</summary>
        public static bool On = Env("PSX_CITY_MERGEFIX") == "1" || (Env("PSX_CITY_MERGEFIX") != "0" && Default);
    }
}
