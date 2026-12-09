namespace PSXRacing.City
{
    /// <summary>
    /// ROUND A (12-08, the owner on PC108's Uptown Loop, I-277 where US 74 joins it: "wavy lines on merging highways").
    /// The switch of the merge / split alignment pass (LineModel.Merges.cs): where one-way carriageways join or part,
    /// each leg's cross-section is laid beside the other's on the trunk's own line, so the outer edges, their edge
    /// lines and every lane run through the node as one road. Judged by CitySanity's part Merges (Y1-Y3), as built.
    /// PSX_CITY_MERGEFIX: =1 on, =0 off, unset: <see cref="Default"/>. The city's tiles are BAKED: the switch needs a
    /// city re-bake (the LAB row "mergefix" is a BUILT IN row).
    /// </summary>
    public static class MergeFix
    {
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k);
        /// <summary>The shipping default (OFF until Y1, the line gate, the other SANITY classes and the pictures pass).</summary>
        public const bool Default = false;
        /// <summary>A field: a tool may flip it, then re-solve the trims.</summary>
        public static bool On = Env("PSX_CITY_MERGEFIX") == "1" || (Env("PSX_CITY_MERGEFIX") != "0" && Default);
    }
}
