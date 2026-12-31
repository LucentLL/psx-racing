namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The texture-size ceiling, in one place. 256 is the PS1's own texture
    /// page and a 4x cut in download size for a phone, so it is the rule;
    /// these are the exemptions, each one a decision.
    /// </summary>
    public static class PSXTextureCaps
    {
        /// <summary>(PC139, 12-24) Art that keeps the import its own tool or its committed .meta gave it. The scene build's sweep
        /// (PSXRacingBuilder.ConfigureTextureImporters) put every sheet it did not know at 256, point, unmipped, repeat: the street
        /// props since 12-21 (benches, lamps, awnings delivered at 1024 to 2048), the building pieces and the houses' siding and
        /// shingles on 12-23. ArtImportRepair puts them back and fails a player build that would ship one of them small.</summary>
        public static bool KeepsItsImport(string p) =>
            p.Contains("/Art/CityProps/") || p.Contains("/Art/CityDeck/")   // (12-25: the parking decks' two sheets went to 256, point, unmipped)
            || p.Contains("/Art/Tunnel/tunnel_sign") || p.EndsWith("/Art/LakeLure/lure_signs.png")
            || p.EndsWith("/Art/StageSigns/side_signs.png")   // (12-25: the side roads' name signs, 1024 x 2048, stood at 256)
            || p.EndsWith("/Art/City/city_house_detail.png") || p.EndsWith("/Art/City/city_house_shingle.png")
            || p.EndsWith("/Art/City/Night/city_house_detail_night.png");

        /// <summary>(glass 12-31) The facades' night mask: R = a window's opening, A = its panes (tools/city/facade_glass.py). Never
        /// "alpha is transparency": that bleeds R out over the wall wherever there is no glass, and the opening would be lost.</summary>
        public static bool IsGlassMask(string p) => p.EndsWith("/Art/City/Facade/city_facade_atlas_night.png");

        public static int MaxFor(string assetPath)
        {
            // The forest atlas is 4x4 species on one 512 sheet: clamping it to
            // 256 would halve every tree to 64 px - chunkier than the circuit
            // trees it replaces.
            if (assetPath.Contains("/BRP/Gen/TreeAtlas")) return 512;
            // (12-25) the engine on the crane in the garage: six views on one 1536 x 1024 sheet, 85 pixels each at 256
            if (assetPath.EndsWith("/Art/Engines/LS1_V8.png")) return 2048;
            // (tunnel2, PSX_ROADUV2) a track road's texture: 256 across and as many rows as keep its texel square
            // along 12.192 m (512 on a two-lane mountain road): capped at 256 it would halve across too
            if (assetPath.Contains("/Art/City/city_road_track_")) return 1024;
            // The stage horizon's land (PSXRacingBuilder.Horizon): written at 512
            if (IsFarLand(assetPath)) return 512;
            if (assetPath.Contains("/Art/City/Understory/Understory_")) return 512;
            // Charlotte's sign faces (WP-23): six 48 ft bulletins, four
            // posters, sixteen business cabinets, the gantry panels and the
            // structure metal on one sheet, so every sign of a tile is one
            // draw. At 256 a bulletin's lettering would be 3 px tall.
            // (2026-12-23) drawn at 2048 x 2048 now, mipped, trilinear and block-compressed (BC7: 5.3 MB with its mips): that is the PC's;
            // everywhere else 512 as before
            if (assetPath.EndsWith("/Art/City/Signs/CitySigns.png")) return SignsHD ? 2048 : 512;
            // The freeway guide signs' atlas (the highway signs pass, 2026-10-29):
            // every letter of the guide signs' face at a 40 px capital, so a 16 in.
            // legend reads crisp from under the sign bridge; written at its size.
            if (assetPath.EndsWith("/Art/City/Signs/CityGuide.png")) return 1024;
            // BUILDING PASS (2026-10-28): the facade atlas is sixteen columns, 2048 x 256
            // (glass 12-31) its night mask is written at twice that, a texel of glass per texel of the Enhanced picture; a phone keeps 2048
            if (IsGlassMask(assetPath)) return SignsHD ? 4096 : 2048;
            if (assetPath.Contains("/Art/City/Facade/city_facade_atlas")) return 2048;
            // THE BRIDGES PASS (2026-10-29): the structure atlas is seven bands
            // of the owner's 512 pack concrete and steel on one sheet; at 256 a
            // girder's band would be 32 px for 1.2 m of web
            if (assetPath.EndsWith("/Art/City/Pack/city_structure.png")) return 512;
            // LAKE LURE TOWN 2 (lure-town, 2026-12-06): the openings atlas (4 windows, 4 doors, 6 shopfronts) is
            // written at 1024 x 512; the walls, roofs and trim at 256 for 4 m (64 px a metre, 2.5x the old town's):
            // MipsFor below keeps them whole
            if (MipsFor(assetPath)) return 1024;
            // The converted traffic cars (owner, 2026-09-25: "can we increase
            // the texture size cap?"). A GT2 car was four 256 PS1 pages; its
            // baked 512 atlas holds the same texels. Opted in by NAME, by
            // tools/carmodels/convert_rip.py, so no other car grows by accident.
            if (assetPath.Contains("/Art/Car/Models/") && assetPath.EndsWith("_atlas_512.png")) return 512;
            // The owner's UNDERBODY sheets (2026-10-02: NSX, EG Civic, Integra,
            // Prelude): 512x256, the old 256 exterior pixel-for-pixel in the
            // left half and the underside in the right. Capped at 256 the
            // exterior would lose half its columns. Opted in by NAME.
            if (assetPath.Contains("/Art/Car/Models/") && assetPath.EndsWith("_512x256.png")) return 512;
            return 256;
        }

        /// <summary>Uptown B1 (2026-10-04): the facade atlas and its night
        /// mask keep MIP MAPS (still point-filtered). A tower's windows are a
        /// few texels a floor; without mips a skyline at 600 m aliases them
        /// into curved moire bands. Written at their final size, so the 1024
        /// cap never resamples them.</summary>
        /// <summary>The highway signs pass (2026-10-29): the guide signs'
        /// letters are TRILINEAR (with a little anisotropy and a sharpening mip
        /// bias). Point-sampled, a 16 in. legend read at 2-4x minification lost
        /// whole strokes - EXIT 36's "6" read as an "S" from 55 m; everything
        /// else keeps the PSX point filter.</summary>
        static bool SignsHD => UnityEditor.EditorUserBuildSettings.activeBuildTarget == UnityEditor.BuildTarget.StandaloneWindows64;
        /// <summary>Block-compressed rather than raw: the PC's sign sheet alone (raw it would be 21 MB).</summary>
        public static bool CompressFor(string assetPath) => SignsHD && assetPath.EndsWith("/Art/City/Signs/CitySigns.png");

        public static UnityEngine.FilterMode FilterFor(string assetPath) =>
            CompressFor(assetPath) ||
            assetPath.EndsWith("/Art/City/Signs/CityGuide.png") || IsFarLand(assetPath) || assetPath.EndsWith("/Art/LakeLure/lure_signs2.png")
            || IsStageRoad(assetPath)
                ? UnityEngine.FilterMode.Trilinear : UnityEngine.FilterMode.Point;

        /// <summary>THE STAGE HORIZON (2026-11-09): the land a PC stage draws
        /// from 150 m to tens of kilometres. Point-sampled and unmipped, the old
        /// mottle at 5 km was a moire of its own tile; this one is trilinear
        /// with mips, like the sky it stands against.</summary>
        public static bool IsFarLand(string assetPath) => assetPath.Contains("/Gen/FarLand_");

        /// <summary>
        /// (STAGE-1217, owner slide 2: "Roads with stretch marks") A STAGE ROAD's texture (city_road_track_*, the
        /// Lake Lure pale one too): 40 texels a metre of aggregate grain, point-sampled and unmipped, aliased into
        /// long curved streaks down every bend a few car lengths ahead (the city's streets wear the HD road base on
        /// PC; the stage ribbon reads this sheet). Trilinear with mips, aniso 4: even asphalt to the distance.
        /// PSX_STAGEROADMIPS=0: point and unmipped as before (an import setting: the stage scenes need no rebuild,
        /// the textures re-import).
        /// </summary>
        public static bool IsStageRoad(string assetPath) =>
            System.Environment.GetEnvironmentVariable("PSX_STAGEROADMIPS") != "0" && assetPath.Contains("/Art/City/city_road_track_");

        public static bool MipsFor(string assetPath) =>
            IsFarLand(assetPath) || IsStageRoad(assetPath) || CompressFor(assetPath) ||
            assetPath.Contains("/Art/City/Facade/city_facade_atlas") ||
            // the guide signs' letters: without mips a legend 200 m off sparkles
            assetPath.EndsWith("/Art/City/Signs/CityGuide.png") ||
            // the bridges pass: a 300 m girder seen from 400 m is its band's
            // form lines a texel apart - mips keep it from crawling
            assetPath.EndsWith("/Art/City/Pack/city_structure.png") ||
            // lure-town: the town's new walls, roofs, trim and openings (no shimmer past 76 m), and its sign
            // sheet at 1024 x 1024 (the old 1024 x 1280 came in at 256: a shop board 13 texels tall)
            assetPath.Contains("/Art/LakeLure/Tex2/") || assetPath.EndsWith("/Art/LakeLure/lure_signs2.png");
    }
}
