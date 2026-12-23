using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE TOWN, ROUND 2 (lure-town, 2026-12-06; owner: "I test drove Lake Lure today and I was very
    /// disappointed to see how low quality the buildings and lamp posts were"). PSX_STAGETOWN2 (1 = NEW,
    /// 0 = OLD; unset = <see cref="Town2Default"/>), LAB row stagetown2 (a scene build). What NEW changes:
    ///
    ///   * THE STREET LAMP: the village's black cast lantern post (the owner's 2022 video, 11:25: a black post
    ///     with a crook arm and a hanging lantern) modelled to scale - a stepped octagonal cast base, a fluted
    ///     tapered shaft, a collar, a scroll arm, a four-pane lantern with its corner frame, glass, a bottom pan,
    ///     a pyramid cap and a finial. The glass lights at night in its own warm colour (incandescent, 1999: no
    ///     LED), and a "Glow" marker at every lantern hands the head to NightGlow / StreetLights, so the street
    ///     is lit (the town had 0 markers). Same places and spacing as the boxes it replaces.
    ///   * FACADES by building type (shop, motel, house, office) and a stable hash per building: the wall in
    ///     storey bands with real openings - every window and door recessed into the wall with its jambs,
    ///     head and sill, a casing proud of the wall, a sill; shutters on some houses; recessed shopfronts with
    ///     a fascia; corner boards, a frieze at the eave, a water table at the floor. Walls, roofs, trim and the
    ///     openings atlas are new art (tools/roads/lure_town2_art.py): 64 px a metre (2.5x the old 25), mipped,
    ///     4 window, 4 door and 6 shopfront designs, a night mask for lit windows and shops.
    ///   * BAKED SHADE: the buildings' meshes are baked as structures (sky light in vertex colour: dark under
    ///     eaves and porches, at wall feet) and stand as occluders for the ground, road and walks round them.
    ///     Every material a building wears is its own ("b2:" twins), so a key never reaches an unbaked mesh.
    ///   * POLES round and tapered with pins on the crossarm; WIRES drawn by PSX/Lit's furniture variant, never
    ///     thinner than a pixel and faded out past 100 m (they broke into dashes); the sign atlas at 1024 x 1024.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        /// <summary>The switch's default when PSX_STAGETOWN2 is unset (decided by the round's gates).</summary>
        /// <summary>ON since PC104 (12-07, coordinator): built-game check at Lake Lure's town, PC103 | PC104 alternated
        /// twice on one screen: avg 314 / 284 fps | 372 / 366 fps (no cost), and the town lit at night by its 91
        /// lanterns where PC103 was black. PSX_STAGETOWN2=0 = the old town (a stage scene build).</summary>
        internal const bool Town2Default = true;
        internal static bool Town2On
        {
            get
            {
                if (town2Force >= 0) return town2Force == 1;
                string e = Environment.GetEnvironmentVariable("PSX_STAGETOWN2");
                if (e == "1") return true;
                if (e == "0") return false;
                return Town2Default;
            }
        }
        /// <summary>(proof only) PSX_STAGETOWN2=both: both towns in one scene, TownOLD and TownNEW, so the proof
        /// shows and times them back to back in the same build (LakeLureTown2Proof); never a game build.</summary>
        internal static bool Town2Both => Environment.GetEnvironmentVariable("PSX_STAGETOWN2") == "both";
        static int town2Force = -1;
        static string town2Suffix = "";

        /// <summary>(lure-town proof) The builder's own import rules (PSXTextureCaps, as ConfigureTextureImporters
        /// sets them in a full build) on the Lake Lure art only: a stage-lab sandbox that never ran a full build
        /// shows the town bilinear and compressed, the shipped game point-filtered and whole. Returns how many changed.</summary>
        internal static int Town2ConfigureLureImporters()
        {
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Art/LakeLure" }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp == null) continue;
                int wantMax = PSXTextureCaps.MaxFor(p);
                bool wantMips = PSXTextureCaps.MipsFor(p);
                var wantFilter = PSXTextureCaps.FilterFor(p);
                bool smooth = wantFilter != FilterMode.Point;
                bool dirty = imp.filterMode != wantFilter || imp.mipmapEnabled != wantMips ||
                             imp.textureCompression != TextureImporterCompression.Uncompressed || imp.maxTextureSize != wantMax ||
                             (smooth && (imp.anisoLevel != 4 || Mathf.Abs(imp.mipMapBias + 0.4f) > 0.001f));
                if (!dirty) continue;
                imp.filterMode = wantFilter;
                imp.mipmapEnabled = wantMips;
                if (smooth) { imp.anisoLevel = 4; imp.mipMapBias = -0.4f; }
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.maxTextureSize = wantMax;
                imp.wrapMode = TextureWrapMode.Repeat;
                if (p.EndsWith(".png")) imp.alphaIsTransparency = true;
                imp.SaveAndReimport();
                n++;
            }
            return n;
        }

        const string LureTex2 = Root + "/Art/LakeLure/Tex2/";

        /// <summary>A building's look in NEW: its type and its picks, all from its stable hash.</summary>
        class Town2Style
        {
            public int type;          // 0 house, 1 shop, 2 motel, 3 office
            public int win, door, shopV;
            public string trim, shutter, wall, awning;
            public float bay;
            public bool pitched;
            // (bldgmtn, TOWN 3) a side or back wall: windows of mixed sizes laid out by the wall's own number (seed), what its features cut into
            // it (extra: storey, opening) and stand before (avoid: a stretch, its storeys as bits), a floor band, boards at eave and foot;
            // v0: the height its wall art counts from (the kit's fronts count theirs from their floor)
            public bool mixed, band, frieze;
            public int seed;
            public float v0;
            /// <summary>No windows within so many metres of the wall's two ends (the kit's fronts stand behind it there).</summary>
            public float inA, inC;
            public List<(int, Town2Hole)> extra;
            public List<(Vector2, int)> avoid;
        }

        static Town2Style Town2StyleFor(int h, string kind, string zone, string role, bool shop, int floors, float area, string wall)
        {
            var s = new Town2Style();
            bool motel = kind == "hotel" || kind == "motel" || kind == "apartments" || role == "inn";
            bool office = kind == "commercial" || kind == "retail" || kind == "office" || kind == "civic" || kind == "public"
                          || role == "postoffice" || role == "firehall" || role == "welcome" || role == "arcade";
            s.type = motel ? 2 : office ? 3 : shop ? 1 : 0;
            // OSM tags most of the town "yes": by a stable hash, a third of the bigger untagged buildings by the
            // lake, the inlet and in Bat Cave off the shop fronts are motor courts (a door and a window a room), and
            // a quarter of the downtown and village shops are offices (the shop's front on the street, office
            // windows elsewhere)
            if (s.type == 0 && kind == "yes" && (zone == "lake" || zone == "inlet" || zone == "batcave") && area > 140f && (h / 7) % 3 == 0) s.type = 2;
            if (s.type == 1 && (zone == "downtown" || zone == "village") && (h / 11) % 4 == 0) s.type = 3;
            int k = (h / 13) % 997;
            // windows: 0 six-over-six (house), 1 two-over-two (village), 2 one-over-one (motel, office), 3 four-lite casement pair
            s.win = s.type == 0 ? (k % 3 == 0 ? 1 : 0) : s.type == 1 ? (k % 2 == 0 ? 1 : 3) : s.type == 2 ? 2 : (k % 2 == 0 ? 2 : 3);
            s.door = s.type == 0 ? (k % 2 == 0 ? 0 : 2) : s.type == 2 ? 3 : 1;
            s.shopV = (h / 29) % 6;
            string[] trims = { "trim_white", "trim_white", "trim_green", "trim_brown", "trim_cream" };
            s.trim = trims[(h / 31) % trims.Length];
            if (wall == "darkwood" || wall == "cedar") s.trim = (h / 31) % 2 == 0 ? "trim_cream" : "trim_green";
            s.shutter = s.type == 0 && (h / 37) % 3 != 0 ? ((h / 41) % 2 == 0 ? "shutter_green" : "shutter_black") : null;
            s.bay = s.type == 2 ? 3.6f : s.type == 3 ? 2.4f : 2.9f;
            // a striped canvas awning over two shops in three (only on a street wall no porch stands on)
            s.awning = s.type == 1 && (h / 53) % 3 != 0 ? new[] { "awn_green", "awn_red", "awn_blue" }[(h / 59) % 3] : null;
            // the wall: the old pick mapped onto the new art, with a colour per building
            switch (wall)
            {
                case "siding": { string[] t = { "w_siding_white", "w_siding_white", "w_siding_cream", "w_siding_sage", "w_siding_yellow", "w_siding_grey" }; s.wall = t[(h / 43) % t.Length]; break; }
                case "planks": s.wall = zone == "village" && (h / 47) % 3 == 0 ? "w_logs" : (h / 47) % 2 == 0 ? "w_board_brown" : "w_board_grey"; break;
                case "cedar": s.wall = (h / 47) % 2 == 0 ? "w_shake" : "w_board_brown"; break;
                case "darkwood": s.wall = (h / 47) % 2 == 0 ? "w_board_red" : "w_logs"; break;
                case "stucco": s.wall = (h / 43) % 3 == 0 ? "w_stucco_tan" : "w_stucco_white"; break;
                case "brick": s.wall = "w_brick"; break;
                case "stone": s.wall = "w_stone"; break;
                default: s.wall = "w_siding_white"; break;
            }
            return s;
        }

        /// <summary>NEW's materials: "b2:" + an old key = the building's own twin of it (its own asset, so the sky
        /// bake can key it; new art where there is new art); a NEW key (w_*, trim_*, shutter_*, open, lamp*).</summary>
        static Material TownMat2(string key)
        {
            string P = MeshPrefix + "Town2_";
            Color white = Color.white;
            switch (key)
            {
                // ---- walls (new art, tinted per building colour)
                case "w_siding_white": return MakeMat(P + "SidingWhite", LureTex2 + "t2_siding.png", tint: new Color(0.97f, 0.97f, 0.95f));
                case "w_siding_cream": return MakeMat(P + "SidingCream", LureTex2 + "t2_siding.png", tint: new Color(0.97f, 0.92f, 0.80f));
                case "w_siding_sage": return MakeMat(P + "SidingSage", LureTex2 + "t2_siding.png", tint: new Color(0.74f, 0.80f, 0.70f));
                case "w_siding_yellow": return MakeMat(P + "SidingYellow", LureTex2 + "t2_siding.png", tint: new Color(0.98f, 0.90f, 0.62f));
                case "w_siding_grey": return MakeMat(P + "SidingGrey", LureTex2 + "t2_siding.png", tint: new Color(0.78f, 0.80f, 0.82f));
                case "w_board_brown": return MakeMat(P + "BoardBrown", LureTex2 + "t2_board.png", tint: new Color(0.80f, 0.62f, 0.44f));
                case "w_board_grey": return MakeMat(P + "BoardGrey", LureTex2 + "t2_board.png", tint: new Color(0.72f, 0.68f, 0.62f));
                case "w_board_red": return MakeMat(P + "BoardRed", LureTex2 + "t2_board.png", tint: new Color(0.66f, 0.30f, 0.24f));
                case "w_logs": return MakeMat(P + "Logs", LureTex2 + "t2_logs.png");
                case "w_shake": return MakeMat(P + "Shake", LureTex2 + "t2_shake.png");
                case "w_brick": return MakeMat(P + "Brick", LureTex2 + "t2_brick.png");
                case "w_stone": return MakeMat(P + "StoneWall", LureTex2 + "t2_stone.png");
                case "w_stucco_white": return MakeMat(P + "StuccoWhite", LureTex2 + "t2_stucco.png", tint: new Color(0.97f, 0.96f, 0.93f));
                case "w_stucco_tan": return MakeMat(P + "StuccoTan", LureTex2 + "t2_stucco.png", tint: new Color(0.93f, 0.85f, 0.72f));
                // ---- trim, shutters, the openings atlas
                case "trim_white": return MakeMat(P + "TrimWhite", LureTex2 + "t2_trim.png", tint: new Color(0.98f, 0.98f, 0.96f));
                case "trim_cream": return MakeMat(P + "TrimCream", LureTex2 + "t2_trim.png", tint: new Color(0.95f, 0.90f, 0.76f));
                case "trim_green": return MakeMat(P + "TrimGreen", LureTex2 + "t2_trim.png", tint: new Color(0.30f, 0.48f, 0.36f));
                case "trim_brown": return MakeMat(P + "TrimBrown", LureTex2 + "t2_trim.png", tint: new Color(0.50f, 0.36f, 0.25f));
                case "shutter_green": return MakeMat(P + "ShutterGreen", LureTex2 + "t2_shutter.png", tint: new Color(0.42f, 0.56f, 0.44f));
                case "shutter_black": return MakeMat(P + "ShutterBlack", LureTex2 + "t2_shutter.png", tint: new Color(0.36f, 0.36f, 0.38f));
                case "awn_green": return MakeMat(P + "AwningGreen", LureTex2 + "t2_awning_green.png", twoSided: true);
                case "awn_red": return MakeMat(P + "AwningRed", LureTex2 + "t2_awning_red.png", twoSided: true);
                case "awn_blue": return MakeMat(P + "AwningBlue", LureTex2 + "t2_awning_blue.png", twoSided: true);
                case "downspout": return MakeMat(P + "Downspout", LureTex2 + "t2_trim.png", tint: new Color(0.62f, 0.60f, 0.56f));
                case "awnarm": return MakeMat(P + "AwningArm", LureTex2 + "t2_trim.png", tint: new Color(0.14f, 0.14f, 0.14f));
                case "open":
                {
                    var m = MakeMat(P + "Openings", LureTex2 + "t2_openings.png");
                    var night = AssetDatabase.LoadAssetAtPath<Texture2D>(LureTex2 + "t2_openings_night.png");
                    if (m.HasProperty("_NightMask") && night != null) { m.SetTexture("_NightMask", night); m.SetFloat("_NightWin", 1f); }
                    EditorUtility.SetDirty(m);
                    return m;
                }
                // ---- the old keys a building wears, as its own twins (new art for stone, brick, roofs, trim)
                case "stone": return MakeMat(P + "Footing", LureTex2 + "t2_stone.png");
                case "brick": return MakeMat(P + "Chimney", LureTex2 + "t2_brick.png");
                case "trim": return MakeMat(P + "Soffit", LureTex2 + "t2_trim.png", tint: new Color(0.96f, 0.96f, 0.93f));
                case "shingle": return MakeMat(P + "Shingle", LureTex2 + "t2_shingle.png");
                case "metalgreen": return MakeMat(P + "MetalGreen", LureTex2 + "t2_metal.png", tint: new Color(0.45f, 0.64f, 0.48f));
                case "metalred": return MakeMat(P + "MetalRed", LureTex2 + "t2_metal.png", tint: new Color(0.74f, 0.33f, 0.27f));
                case "metalgrey": return MakeMat(P + "MetalGrey", LureTex2 + "t2_metal.png", tint: new Color(0.88f, 0.89f, 0.90f));
                case "tilered": return MakeMat(P + "TileRed", LureTex + "tile_roof_red.png");
                case "planks": return MakeMat(P + "Planks", LureTex + "wood_planks.png");
                case "darkwood": return MakeMat(P + "DarkWood", LureTex + "wood_dark.png");
                case "cedar": return MakeMat(P + "Cedar", LureTex2 + "t2_shake.png");
                case "siding": return MakeMat(P + "SidingWhite", LureTex2 + "t2_siding.png", tint: new Color(0.97f, 0.97f, 0.95f));
                case "stucco": return MakeMat(P + "StuccoWhite", LureTex2 + "t2_stucco.png", tint: new Color(0.97f, 0.96f, 0.93f));
                case "concrete": return MakeMat(P + "RoofCap", Root + "/Art/City/Pack/concrete_pt_4_walk.png", tint: new Color(0.80f, 0.80f, 0.80f));
                case "galv": return MakeMat(P + "Galv", LureTex + "metal_roof.png", tint: new Color(0.62f, 0.64f, 0.66f));
                case "black": return MakeMat(P + "Black", LureTex + "metal_roof.png", tint: new Color(0.10f, 0.10f, 0.11f));
                case "signs": return MakeMat(P + "Signs", Root + "/Art/LakeLure/lure_signs2.png", cutoff: 0.5f, twoSided: false);
                case "window": return TownMat2("open");
                case "store": return TownMat2("open");
                // ---- (bldgmtn, TOWN 3) the owner's PBR Bricks pack where the sandbox made it (PSXRacingBuilder.HouseMix:
                // 3 whole bricks x 8 courses a tile = 0.64 x 0.533 m), else TOWN 2's drawn brick; a tar-and-gravel flat roof
                // (the caps wore the city's sidewalk)
                case "t3brick":
                case "t3chimney":
                {
                    string pack = HmGenDir + "/house_brick_red.png";
                    bool have = AssetDatabase.LoadAssetAtPath<Texture2D>(pack) != null;
                    var m = have ? MakeMat(P + (key == "t3brick" ? "PackBrick" : "PackChimney"), pack) : MakeMat(P + "Brick", LureTex2 + "t2_brick.png");
                    // wall UVs run in 4 m tiles, a box's in metres
                    float per = key == "t3brick" ? 4f : 1f;
                    if (have) { m.mainTextureScale = new Vector2(per / 0.64f, per / 0.533f); EditorUtility.SetDirty(m); }
                    return m;
                }
                case "t3roofgravel": return MakeMat(P + "RoofGravel", Root + "/Art/City/Pack/dirt_pt_7_city.png", tint: new Color(0.46f, 0.46f, 0.47f));
                // ---- the lamp (furniture: never baked)
                case "lampblack": return MakeMat(P + "LampIron", LureTex2 + "t2_trim.png", tint: new Color(0.13f, 0.14f, 0.13f));
                case "lampglass":
                {
                    var m = MakeMat(P + "LampGlass", LureTex2 + "t2_lampglass.png");
                    var night = AssetDatabase.LoadAssetAtPath<Texture2D>(LureTex2 + "t2_lampglass_night.png");
                    if (m.HasProperty("_NightMask") && night != null)
                    {
                        // a lit face in its own colours after dark (PSX/Lit's _NightFace): the warm glass
                        m.SetTexture("_NightMask", night); m.SetFloat("_NightWin", 1f); m.SetFloat("_NightFace", 1f);
                    }
                    EditorUtility.SetDirty(m);
                    return m;
                }
                case "polewood": return MakeMat(P + "PoleWood", LureTex2 + "t2_polewood.png");
                case "insulator": return MakeMat(P + "Insulator", LureTex2 + "t2_trim.png", tint: new Color(0.55f, 0.62f, 0.58f));
            }
            var t3m = Town3Mat(key); if (t3m != null) return t3m;   // (bldgmtn) TOWN 3's pack materials
            Log("WARN: town2 has no material " + key + " - the old one");
            return TownMat(key);
        }

        // ------------------------------------------------------------ openings atlas (t2_openings.png, 1024 x 512)
        /// <summary>A cell's UV rect (u0, v0, u1, v1; v from the bottom), laid out on a 2048 x 1024 grid whatever
        /// the sheet's tier size: windows 0-3 and doors 0-3 on the left half (256 x 384 of the grid each),
        /// shopfronts 0-5 on the right (512 x 340).</summary>
        static Vector4 Town2Cell(char kind, int i)
        {
            const float W = 2048f, H = 1024f;
            if (kind == 'w') return new Vector4(i * 256 / W, 1f - 384f / H, (i + 1) * 256 / W, 1f);
            if (kind == 'd') return new Vector4(i * 256 / W, 1f - 768f / H, (i + 1) * 256 / W, 1f - 384f / H);
            int col = i % 2, row = i / 2;
            float u0 = (1024f + col * 512f) / W, v1 = 1f - row * 340f / H;
            return new Vector4(u0, v1 - 340f / H, u0 + 512f / W, v1);
        }

        // ------------------------------------------------------------ one wall, in storey bands with real openings
        struct Town2Hole { public float s0, s1, y0, y1, depth; public char kind; public int cell; public bool casing, sill, shutters; }

        /// <summary>
        /// One wall of a NEW building from a to c (outward normal <paramref name="outN"/>), floorY to top: its
        /// storeys cut round recessed windows / doors / a shopfront, each opening with its reveal (jambs, head,
        /// sill), its glass or door in the openings atlas at the back, a casing proud of the wall and a sill
        /// board. UVs in metres over 4 m tiles, so the bands meet without a seam.
        /// </summary>
        static int Town2Wall(TownBuf buf, Vector3 a, Vector3 c, Vector3 dir, Vector3 outN, float len, float floorY, float top,
                             int floors, float storey, Town2Style st, bool street, bool porchFront, bool faceRoad)
        {
            int openings = 0; mkOnPorch = porchFront;
            string W = st.wall, T = st.trim;
            const float tile = 4f;
            Vector3 P(float s, float y, float o = 0f) => new Vector3(a.x + dir.x * s + outN.x * o, y, a.z + dir.z * s + outN.z * o);
            void WallRect(float s0, float s1, float y0, float y1)
            {
                if (s1 - s0 < 0.005f || y1 - y0 < 0.005f) return;
                buf.Quad(W, P(s0, y0), P(s0, y1), P(s1, y1), P(s1, y0),
                         new Vector2(s0 / tile, (y0 - st.v0) / tile), new Vector2(s0 / tile, (y1 - st.v0) / tile), new Vector2(s1 / tile, (y1 - st.v0) / tile), new Vector2(s1 / tile, (y0 - st.v0) / tile));
            }
            for (int f = 0; f < floors; f++)
            {
                float y0 = floorY + f * storey, y1 = f == floors - 1 ? top : y0 + storey;
                if (y1 - y0 < 0.4f) { WallRect(0f, len, y0, y1); continue; }
                var holes = new List<Town2Hole>();
                float eA = Mathf.Max(0.5f, st.inA), eC = Mathf.Max(0.5f, st.inC);
                if (f == 0 && street && len >= 4f && (st.inA + st.inC < 0.1f || len - eA - eC >= 2f))
                {
                    // the shopfront: recessed 0.22 m between end piers, glass and door from the atlas, a fascia over it
                    float sw = Mathf.Min(len - eA - eC, 9f), s0 = eA + (len - eA - eC - sw) * 0.5f;
                    float hy = Mathf.Min(y0 + 2.85f, y1 - 0.35f);
                    holes.Add(new Town2Hole { s0 = s0, s1 = s0 + sw, y0 = y0 + 0.02f, y1 = hy, depth = 0.22f, kind = 's', cell = st.shopV, casing = false });
                    // a second shopfront on a long front
                    if (len >= 13f)
                    {
                        holes.Clear();
                        float half = (len - eA - eC - 0.4f) * 0.5f;
                        holes.Add(new Town2Hole { s0 = eA, s1 = eA + half, y0 = y0 + 0.02f, y1 = hy, depth = 0.22f, kind = 's', cell = st.shopV, casing = false });
                        holes.Add(new Town2Hole { s0 = eA + 0.4f + half, s1 = len - eC, y0 = y0 + 0.02f, y1 = hy, depth = 0.22f, kind = 's', cell = (st.shopV + 3) % 6, casing = false });
                    }
                }
                else if (st.mixed) Town3MixHoles(holes, st, len, f, y0, y1);
                else
                {
                    float ww = st.type == 3 ? (mkWalls ? 1.0f : 1.15f) : st.type == 2 ? (mkWalls ? 1.5f : 1.2f) : 0.95f;   // (the kit's sashes are 0.67 wide to high)
                    float wh = st.type == 3 ? 1.55f : st.type == 2 ? 1.15f : 1.45f;
                    float sill = st.type == 2 ? 1.0f : 0.85f;
                    wh = Mathf.Min(wh, y1 - y0 - sill - 0.35f);
                    if (wh < 0.6f) { if (t3Grid) Town3WallGrid(holes, len, y0, y1, f == floors - 1, WallRect); else WallRect(0f, len, y0, y1); continue; }
                    int nb = Mathf.FloorToInt((len - 0.7f) / st.bay);
                    float start = (len - nb * st.bay) * 0.5f;
                    int doorBay = (f == 0 && porchFront && st.type == 0 && nb >= 1) ? nb / 2 : -1;
                    // (12-23, TOWN 3) no room before it for a porch (the road): a door there only with steps of its own, else a window
                    if (mkWalls && doorBay >= 0)
                    {
                        Vector3 dq = P(start + st.bay * (doorBay + 0.5f), y0), dw = dq + outN * 2.3f;
                        if (StageCorridor(dw.x, dw.z, RoadWidth * 0.5f + 1.6f, out _)) { int room = MkDoorRoom(dq, outN, y0); if (room < 0) { doorBay = -1; mkNoDoor++; } else if (room > 0) mkGenDoors.Add((dq, dir, outN)); }
                    }
                    for (int k = 0; k < nb; k++)
                    {
                        float cx = start + st.bay * (k + 0.5f);
                        if (st.type == 2 && f == 0)
                        {
                            // a motel room: its door, then its window
                            float dx = cx - 0.75f, wx = cx + 0.7f;
                            // (12-23, TOWN 3) a room's door only where one can leave by it: the lodge's lake side had a row of them 2.7 m up
                            int room = mkWalls && !porchFront ? MkDoorRoom(P(dx, y0), outN, y0) : 0;
                            if (room < 0) mkNoDoor++;
                            else
                            {
                                holes.Add(new Town2Hole { s0 = dx - 0.46f, s1 = dx + 0.46f, y0 = y0 + 0.02f, y1 = y0 + 2.1f, depth = 0.10f, kind = 'd', cell = st.door, casing = true });
                                if (room > 0) mkGenDoors.Add((P(dx, y0), dir, outN));
                            }
                            holes.Add(new Town2Hole { s0 = wx - ww * 0.5f, s1 = wx + ww * 0.5f, y0 = y0 + sill, y1 = y0 + sill + wh, depth = 0.12f, kind = 'w', cell = st.win, casing = true, sill = true });
                        }
                        else if (k == doorBay)
                            holes.Add(new Town2Hole { s0 = cx - 0.46f, s1 = cx + 0.46f, y0 = y0 + 0.02f, y1 = y0 + 2.1f, depth = 0.10f, kind = 'd', cell = st.door, casing = true });
                        else
                            holes.Add(new Town2Hole { s0 = cx - ww * 0.5f, s1 = cx + ww * 0.5f, y0 = y0 + sill, y1 = y0 + sill + wh, depth = 0.12f, kind = 'w', cell = st.win, casing = true, sill = true, shutters = st.shutter != null && faceRoad });
                    }
                }
                // the wall round the holes: piers between them full height, and above and below each
                if (t3Grid) Town3WallGrid(holes, len, y0, y1, f == floors - 1, WallRect);
                else
                {
                    float sPrev = 0f;
                    foreach (var hh in holes)
                    {
                        WallRect(sPrev, hh.s0, y0, y1);
                        WallRect(hh.s0, hh.s1, y0, hh.y0);
                        WallRect(hh.s0, hh.s1, hh.y1, y1);
                        sPrev = hh.s1;
                    }
                    WallRect(sPrev, len, y0, y1);
                }
                foreach (var hh in holes) { Town2Opening(buf, a, dir, outN, hh, T, st); openings++; }
                // the shop's fascia board over its front, proud of the wall
                if (f == 0 && street && holes.Count > 0 && holes[0].kind == 's')
                {
                    float fy0 = holes[0].y1 + 0.04f, fy1 = Mathf.Min(fy0 + 0.42f, y1 - 0.02f);
                    if (fy1 - fy0 > 0.15f) TrimBox(buf, T, P(holes[0].s0 - 0.25f, fy0), P(holes[holes.Count - 1].s1 + 0.25f, fy0), outN, fy1 - fy0, 0.07f);
                    // a striped canvas awning over the front where no porch stands: 1.2 m out, 0.6 m down, its valance
                    // and two iron arms under it (two-sided canvas)
                    if (st.awning != null && !porchFront)
                    {
                        float ay = holes[0].y1 + 0.03f, drop = 0.6f, outM = 1.2f, val = 0.24f;
                        float s0 = holes[0].s0 - 0.1f, s1 = holes[holes.Count - 1].s1 + 0.1f, L = s1 - s0;
                        float slope = Mathf.Sqrt(drop * drop + outM * outM);
                        Vector3 a0 = P(s0, ay), a1 = P(s1, ay), o0 = P(s0, ay - drop, outM), o1 = P(s1, ay - drop, outM);
                        buf.Quad(st.awning, a0, o0, o1, a1, new Vector2(0, slope / 2f), new Vector2(0, 0), new Vector2(L / 2f, 0), new Vector2(L / 2f, slope / 2f));
                        Vector3 dn = Vector3.up * val;
                        buf.Quad(st.awning, o0 - dn, o0, o1, o1 - dn, new Vector2(0, 0), new Vector2(0, val / 2f), new Vector2(L / 2f, val / 2f), new Vector2(L / 2f, 0));
                        BeamBetween(buf, "awnarm", P(s0 + 0.06f, ay - 0.95f), P(s0 + 0.06f, ay - drop - 0.03f, outM - 0.05f), 0.014f);
                        BeamBetween(buf, "awnarm", P(s1 - 0.06f, ay - 0.95f), P(s1 - 0.06f, ay - drop - 0.03f, outM - 0.05f), 0.014f);
                    }
                }
                // a band between storeys (the floor line), on a two-storey wall
                if (f > 0 && (!st.mixed || st.band)) TrimBox(buf, T, P(0f, y0 - 0.09f), P(len, y0 - 0.09f), outN, 0.18f, 0.03f);
            }
            // the frieze under the eave and the water table at the floor
            if (top - floorY > 1.2f && (!st.mixed || st.frieze))
            {
                float ft = top - (st.pitched && Town3On ? 0.31f : 0.26f);   // under a pitched roof its outer edge came up through the shingles as a white line
                TrimBox(buf, T, P(0f, ft), P(len, ft), outN, 0.26f, 0.035f);
                TrimBox(buf, T, P(0f, floorY), P(len, floorY), outN, 0.16f, 0.03f);
            }
            // a downspout at the wall's far corner where a pitched roof drains (the road's side): 7 cm, off the wall
            if (st.pitched && faceRoad && len >= 3f && top - floorY > 1.5f)
            {
                Vector3 c0 = P(len - 0.22f, floorY - 0.25f, 0.075f), c1 = P(len - 0.22f, top - 0.05f, 0.075f);
                BeamBetween(buf, "downspout", c0, c1, 0.035f);
                BeamBetween(buf, "downspout", c0, c0 + P(len - 0.22f, floorY - 0.25f, 0.30f) - P(len - 0.22f, floorY - 0.25f, 0.075f) + Vector3.up * 0.05f, 0.035f);
            }
            return openings;
        }

        /// <summary>A flat board proud of a wall: from p0 to p1 along its foot (same height), <paramref name="h"/>
        /// tall, <paramref name="proud"/> out: its face, top and ends (the back is the wall).</summary>
        static void TrimBox(TownBuf buf, string k, Vector3 p0, Vector3 p1, Vector3 outN, float h, float proud)
        {
            Vector3 o = outN * proud, up = Vector3.up * h;
            float L = Vector3.Distance(p0, p1);
            // face (outward)
            buf.Quad(k, p0 + o, p0 + o + up, p1 + o + up, p1 + o, Vector2.zero, new Vector2(0, h), new Vector2(L, h), new Vector2(L, 0));
            // top
            buf.Quad(k, p0 + up, p1 + up, p1 + o + up, p0 + o + up, Vector2.zero, new Vector2(L, 0), new Vector2(L, proud), new Vector2(0, proud));
            // underside (seen from below)
            buf.Quad(k, p0, p0 + o, p1 + o, p1, Vector2.zero, new Vector2(0, proud), new Vector2(L, proud), new Vector2(L, 0));
            // the two ends
            buf.Quad(k, p0, p0 + up, p0 + o + up, p0 + o, Vector2.zero, new Vector2(0, h), new Vector2(proud, h), new Vector2(proud, 0));
            buf.Quad(k, p1 + o, p1 + o + up, p1 + up, p1, Vector2.zero, new Vector2(0, h), new Vector2(proud, h), new Vector2(proud, 0));
        }

        /// <summary>One opening: its reveal (jambs, head, sill) back to the glass / door at its depth, the atlas
        /// cell there, a casing ring proud of the wall and a sill board; shutters either side where asked.</summary>
        static void Town2Opening(TownBuf buf, Vector3 a, Vector3 dir, Vector3 outN, Town2Hole h, string T, Town2Style st)
        {
            Vector3 P(float s, float y, float o) => new Vector3(a.x + dir.x * s + outN.x * o, y, a.z + dir.z * s + outN.z * o);
            float d = -h.depth;
            // the reveal, facing into the opening (jambs face each other; the head faces down, the sill up)
            buf.QuadR(T, P(h.s0, h.y0, 0f), P(h.s0, h.y0, d), P(h.s0, h.y1, d), P(h.s0, h.y1, 0f), Vector2.zero, new Vector2(h.depth, 0), new Vector2(h.depth, h.y1 - h.y0), new Vector2(0, h.y1 - h.y0));
            buf.QuadR(T, P(h.s1, h.y0, 0f), P(h.s1, h.y1, 0f), P(h.s1, h.y1, d), P(h.s1, h.y0, d), Vector2.zero, new Vector2(0, h.y1 - h.y0), new Vector2(h.depth, h.y1 - h.y0), new Vector2(h.depth, 0));
            buf.QuadR(T, P(h.s0, h.y1, 0f), P(h.s0, h.y1, d), P(h.s1, h.y1, d), P(h.s1, h.y1, 0f), Vector2.zero, new Vector2(0, h.depth), new Vector2(h.s1 - h.s0, h.depth), new Vector2(h.s1 - h.s0, 0));
            buf.QuadR(T, P(h.s0, h.y0, 0f), P(h.s1, h.y0, 0f), P(h.s1, h.y0, d), P(h.s0, h.y0, d), Vector2.zero, new Vector2(h.s1 - h.s0, 0), new Vector2(h.s1 - h.s0, h.depth), new Vector2(0, h.depth));
            // the glass / door / shopfront at the back of the reveal (a long shopfront in panels of about 4.5 m,
            // each the whole design, so its texels stay square)
            var r = Town2Cell(h.kind, h.cell);
            int np = h.kind == 's' ? Mathf.Max(1, Mathf.RoundToInt((h.s1 - h.s0) / 4.5f)) : 1;
            // (the kit) real sashes and doors; a shopfront built of the kit's displays, not one painted panel
            if (mkWalls && h.kind == 's') { MkShopfront(buf, a, dir, outN, h.s0, h.s1, h.y0, h.y1, T, Hash(a.x * 1.7f, a.z * 2.3f + h.s0)); np = 0; }
            else if (mkWalls && MkOpening(buf, h.kind, P(h.s0, h.y0, d), P(h.s0, h.y1, d), P(h.s1, h.y1, d), P(h.s1, h.y0, d), h.s1 - h.s0, h.y1 - h.y0, h.cell)) np = 0;
            for (int k = 0; k < np; k++)
            {
                float sa = Mathf.Lerp(h.s0, h.s1, k / (float)np), sb = Mathf.Lerp(h.s0, h.s1, (k + 1) / (float)np);
                buf.Quad("open", P(sa, h.y0, d), P(sa, h.y1, d), P(sb, h.y1, d), P(sb, h.y0, d),
                         new Vector2(r.x, r.y), new Vector2(r.x, r.w), new Vector2(r.z, r.w), new Vector2(r.z, r.y));
            }
            if (h.casing)
            {
                // the casing: four boards proud of the wall round the opening (the head a little wider)
                const float cw = 0.09f, cp = 0.028f;
                CasingBoard(buf, T, P(h.s0 - cw, h.y0 - (h.kind == 'w' ? 0f : 0f), 0f), P(h.s0, h.y0, 0f), h.y1 - h.y0 + cw, outN, cp);
                CasingBoard(buf, T, P(h.s1, h.y0, 0f), P(h.s1 + cw, h.y0, 0f), h.y1 - h.y0 + cw, outN, cp);
                TrimBox(buf, T, P(h.s0 - cw - 0.03f, h.y1 + cw * 0.0f, 0f) , P(h.s1 + cw + 0.03f, h.y1, 0f), outN, cw + 0.03f, cp + 0.012f);
            }
            if (h.sill)
                TrimBox(buf, T, P(h.s0 - 0.13f, h.y0 - 0.06f, 0f), P(h.s1 + 0.13f, h.y0 - 0.06f, 0f), outN, 0.06f, 0.075f);
            if (h.shutters && st.shutter != null)
            {
                float sw = (h.s1 - h.s0) * 0.5f;
                foreach (float side in new[] { -1f, 1f })
                {
                    float sa = side < 0 ? h.s0 - 0.11f - sw : h.s1 + 0.11f, sb = sa + sw;
                    Vector3 o = outN * 0.035f;
                    buf.Quad(st.shutter, P(sa, h.y0, 0f) + o, P(sa, h.y1, 0f) + o, P(sb, h.y1, 0f) + o, P(sb, h.y0, 0f) + o,
                             Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                }
            }
        }

        /// <summary>An upright casing board from foot p0 (its left edge) to p1 (its right edge), h tall.</summary>
        static void CasingBoard(TownBuf buf, string k, Vector3 p0, Vector3 p1, float h, Vector3 outN, float proud)
        {
            Vector3 o = outN * proud, up = Vector3.up * h;
            float L = Vector3.Distance(p0, p1);
            buf.Quad(k, p0 + o, p0 + o + up, p1 + o + up, p1 + o, Vector2.zero, new Vector2(0, h), new Vector2(L, h), new Vector2(L, 0));
            buf.Quad(k, p0, p0 + up, p0 + o + up, p0 + o, Vector2.zero, new Vector2(0, h), new Vector2(proud, h), new Vector2(proud, 0));
            buf.Quad(k, p1 + o, p1 + o + up, p1 + up, p1, Vector2.zero, new Vector2(0, h), new Vector2(proud, h), new Vector2(proud, 0));
        }

        // ------------------------------------------------------------ the lantern post (the village's, 2022 video)
        /// <summary>
        /// One lantern post at p (its foot), the arm and lantern toward <paramref name="toRoad"/>: a stepped
        /// octagonal cast base 0.40 m across, a fluted shaft tapering 0.15 to 0.10 m to 3.9 m, a collar, a crook
        /// arm 0.75 m out, a four-pane lantern hung under it (frame, glass, pan, pyramid cap, finial). Returns the
        /// lantern's centre (the Glow marker's place). About 340 triangles.
        /// </summary>
        static Vector3 Town2Lantern(TownBuf buf, Vector3 p, Vector3 toRoad)
        {
            const string K = "t2lampblack", G = "t2lampglass";
            Vector3 f = new Vector3(toRoad.x, 0, toRoad.z).normalized, r = Vector3.Cross(Vector3.up, f);
            // the base: three stepped octagonal drums
            Prism(buf, K, p + Vector3.up * -0.1f, 0.20f, 0.20f, 0.42f, 8, false);
            Prism(buf, K, p + Vector3.up * 0.32f, 0.17f, 0.15f, 0.30f, 8, false);
            Prism(buf, K, p + Vector3.up * 0.62f, 0.13f, 0.11f, 0.20f, 8, false);
            // the fluted shaft: 16 sides, every other one set in (the flutes)
            Prism(buf, K, p + Vector3.up * 0.82f, 0.075f, 0.052f, 3.08f, 16, true);
            // collar and the top knob
            Prism(buf, K, p + Vector3.up * 3.90f, 0.085f, 0.085f, 0.08f, 8, false);
            Prism(buf, K, p + Vector3.up * 3.98f, 0.06f, 0.03f, 0.18f, 8, false);
            // the crook arm: a quarter turn out and over, square section 5 cm
            Vector3 prev = p + Vector3.up * 3.70f;
            const int segs = 6;
            for (int k = 1; k <= segs; k++)
            {
                float t = k / (float)segs, ang = t * Mathf.PI * 0.62f;
                Vector3 q = p + f * (0.62f * Mathf.Sin(ang) + 0.08f * t) + Vector3.up * (3.70f + 0.42f * Mathf.Sin(ang * 1.2f) - 0.10f * t * t);
                BeamBetween(buf, K, prev, q, 0.025f);
                prev = q;
            }
            // the scroll under the arm (a brace)
            BeamBetween(buf, K, p + Vector3.up * 3.35f, p + f * 0.42f + Vector3.up * 3.98f, 0.016f);
            // the lantern, hung from the arm's end
            Vector3 hang = prev;
            Vector3 top = hang - Vector3.up * 0.10f;
            BeamBetween(buf, K, hang, top, 0.012f);
            float hw = 0.19f, gh = 0.46f;
            Vector3 lc = top - Vector3.up * (0.20f + gh * 0.5f);   // the glass's centre
            // pyramid cap and finial
            Vector3 capBase = lc + Vector3.up * (gh * 0.5f + 0.03f);
            Vector3[] cb = { capBase + (r + f) * (hw + 0.05f), capBase + (-r + f) * (hw + 0.05f), capBase + (-r - f) * (hw + 0.05f), capBase + (r - f) * (hw + 0.05f) };
            Vector3 apex = capBase + Vector3.up * 0.16f;
            for (int i = 0; i < 4; i++) buf.Tri(K, cb[(i + 1) % 4], apex, cb[i], Vector2.zero, new Vector2(0.5f, 1f), new Vector2(1f, 0f));
            buf.Quad(K, cb[3], cb[2], cb[1], cb[0], Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            Prism(buf, K, apex - Vector3.up * 0.01f, 0.022f, 0.012f, 0.10f, 6, false);
            // the band under the cap
            Prism4(buf, K, capBase - Vector3.up * 0.03f, r, f, hw + 0.02f, 0.035f);
            // four glass panes (one-sided, outward) and the corner posts
            Vector3[] gc = { lc + (r + f) * hw, lc + (-r + f) * hw, lc + (-r - f) * hw, lc + (r - f) * hw };
            for (int i = 0; i < 4; i++)
            {
                Vector3 g0 = gc[(i + 1) % 4], g1 = gc[i];   // seen from outside, left to right
                Vector3 dn = Vector3.up * (gh * 0.5f);
                buf.Quad(G, g0 - dn, g0 + dn, g1 + dn, g1 - dn, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                BeamBetween(buf, K, gc[i] - Vector3.up * (gh * 0.5f + 0.02f), gc[i] + Vector3.up * (gh * 0.5f + 0.02f), 0.014f);
            }
            // the bottom pan (a shallow inverted pyramid) and its band
            Vector3 panTop = lc - Vector3.up * (gh * 0.5f);
            Prism4(buf, K, panTop - Vector3.up * 0.03f, r, f, hw + 0.015f, 0.03f);
            Vector3 panTip = panTop - Vector3.up * 0.12f;
            Vector3[] pb = { panTop + (r + f) * hw - Vector3.up * 0.03f, panTop + (-r + f) * hw - Vector3.up * 0.03f, panTop + (-r - f) * hw - Vector3.up * 0.03f, panTop + (r - f) * hw - Vector3.up * 0.03f };
            for (int i = 0; i < 4; i++) buf.Tri(K, pb[i], panTip, pb[(i + 1) % 4], Vector2.zero, new Vector2(0.5f, 1f), new Vector2(1f, 0f));
            return lc;
        }

        /// <summary>An upright n-sided prism from <paramref name="foot"/> up <paramref name="h"/>, radius r0 at the
        /// foot to r1 at the top, with a top cap; <paramref name="flutes"/> sets every other vertex in by 22 %.</summary>
        static void Prism(TownBuf buf, string k, Vector3 foot, float r0, float r1, float h, int n, bool flutes)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                float k0 = flutes && (i % 2 == 1) ? 0.78f : 1f, k1 = flutes && ((i + 1) % 2 == 1) ? 0.78f : 1f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 b0 = foot + d0 * r0 * k0, b1 = foot + d1 * r0 * k1, t0 = foot + d0 * r1 * k0 + Vector3.up * h, t1 = foot + d1 * r1 * k1 + Vector3.up * h;
                float u0 = i / (float)n, u1 = (i + 1) / (float)n;
                buf.QuadR(k, b0, t0, t1, b1, new Vector2(u0, 0), new Vector2(u0, h), new Vector2(u1, h), new Vector2(u1, 0));
                buf.Tri(k, foot + Vector3.up * h, t0, t1, new Vector2(0.5f, 0.5f), new Vector2(u0, 1), new Vector2(u1, 1));
            }
        }

        /// <summary>A flat square band (4 faces and a top) centred on c, half size hw, height h.</summary>
        static void Prism4(TownBuf buf, string k, Vector3 c, Vector3 r, Vector3 f, float hw, float h)
        {
            Vector3[] q = { c + (r + f) * hw, c + (-r + f) * hw, c + (-r - f) * hw, c + (r - f) * hw };
            Vector3 up = Vector3.up * h;
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = q[(i + 1) % 4], b = q[i];
                buf.Quad(k, a, a + up, b + up, b, Vector2.zero, new Vector2(0, h), new Vector2(1, h), new Vector2(1, 0));
            }
            buf.Quad(k, q[0] + up, q[1] + up, q[2] + up, q[3] + up, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            buf.Quad(k, q[3], q[2], q[1], q[0], Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
        }

        /// <summary>A square beam of half size <paramref name="hs"/> from a to b (its four sides).</summary>
        static void BeamBetween(TownBuf buf, string k, Vector3 a, Vector3 b, float hs)
        {
            Vector3 d = b - a; float L = d.magnitude; if (L < 1e-4f) return; d /= L;
            Vector3 s1 = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized * hs, s2 = Vector3.Cross(d, s1).normalized * hs;
            Vector3[] o = { s1 + s2, -s1 + s2, -s1 - s2, s1 - s2 };
            for (int i = 0; i < 4; i++)
            {
                Vector3 p0 = a + o[i], p1 = a + o[(i + 1) % 4], q0 = b + o[i], q1 = b + o[(i + 1) % 4];
                buf.Quad(k, p0, q0, q1, p1, Vector2.zero, new Vector2(0, L), new Vector2(1, L), new Vector2(1, 0));
                buf.Quad(k, p0, p1, q1, q0, Vector2.zero, new Vector2(1, 0), new Vector2(1, L), new Vector2(0, L));
            }
        }

        // ------------------------------------------------------------ a round utility pole with its crossarm
        static void Town2Pole(TownBuf buf, Vector3 p, Vector3 rt)
        {
            // 8 sides, 0.30 m at the ground to 0.21 m at the top, 12 m (the old box's top)
            const int n = 8; const float h = 12.2f;
            Vector3 foot = p - Vector3.up * 0.8f;
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 b0 = foot + d0 * 0.15f, b1 = foot + d1 * 0.15f, t0 = foot + d0 * 0.105f + Vector3.up * h, t1 = foot + d1 * 0.105f + Vector3.up * h;
                // the grain runs up the pole: u along the height, v round it
                buf.QuadR("t2polewood", b0, t0, t1, b1, new Vector2(0, i * 0.12f), new Vector2(h / 2f, i * 0.12f), new Vector2(h / 2f, (i + 1) * 0.12f), new Vector2(0, (i + 1) * 0.12f));
                buf.Tri("t2polewood", foot + Vector3.up * h, t0, t1, Vector2.zero, new Vector2(0.1f, 0), new Vector2(0, 0.1f));
            }
            Vector3 fw = Vector3.Cross(rt, Vector3.up);
            buf.Box("t2polewood", p + Vector3.up * 10.4f, rt, Vector3.up, fw, 1.25f, 0.06f, 0.05f);
            // the braces and three pin insulators
            BeamBetween(buf, "t2polewood", p + Vector3.up * 9.7f + fw * 0.12f, p + rt * 0.7f + Vector3.up * 10.34f + fw * 0.12f, 0.02f);
            BeamBetween(buf, "t2polewood", p + Vector3.up * 9.7f + fw * 0.12f, p - rt * 0.7f + Vector3.up * 10.34f + fw * 0.12f, 0.02f);
            foreach (float off in new[] { -1.0f, 0f, 1.0f })
                Prism(buf, "t2insulator", p + rt * off + Vector3.up * 10.46f, 0.045f, 0.03f, 0.11f, 6, false);
        }

        // ------------------------------------------------------------ wires as PSX/Lit furniture ribbons
        static readonly List<Vector3> t2wv = new List<Vector3>(), t2wn = new List<Vector3>();
        static readonly List<Vector2> t2wuv = new List<Vector2>(), t2ww = new List<Vector2>();
        static readonly List<Color32> t2wc = new List<Color32>();
        static readonly List<int> t2wt = new List<int>();

        static void Town2WireBegin() { t2wv.Clear(); t2wn.Clear(); t2wuv.Clear(); t2ww.Clear(); t2wc.Clear(); t2wt.Clear(); }

        /// <summary>A sagging wire as CityPoles draws one: vertices on the line, two a point (side -1, +1), the
        /// normal its direction; the shader stands it up square to the eye, at least a pixel wide.</summary>
        static void Town2Wire(Vector3 a, Vector3 b, float sag, float halfW)
        {
            const int segs = 8;
            if ((b - a).sqrMagnitude < 1e-4f) return;
            int start = t2wv.Count;
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                Vector3 q = Vector3.Lerp(a, b, t) - Vector3.up * (sag * 4f * t * (1f - t));
                Vector3 tan = (b - a) + Vector3.down * (4f * sag * (1f - 2f * t)); tan.Normalize();
                for (int s = -1; s <= 1; s += 2)
                {
                    t2wv.Add(q); t2wn.Add(tan); t2wc.Add(PSXRacing.City.CityPoles.CellWire); t2wuv.Add(new Vector2(t, s > 0 ? 1f : 0f)); t2ww.Add(new Vector2(s, halfW));
                }
            }
            for (int i = 0; i < segs; i++)
            {
                int A = start + i * 2, B = A + 1, C = A + 3, D = A + 2;
                t2wt.Add(A); t2wt.Add(B); t2wt.Add(C); t2wt.Add(A); t2wt.Add(C); t2wt.Add(D);
            }
        }

        /// <summary>The wires as one mesh on the city furniture material (PSX_FURNITURE); false when that
        /// material is missing (the caller draws the old crossed quads).</summary>
        static bool Town2WireEmit(Transform parent)
        {
            if (t2wv.Count == 0) return true;
            var mat = CityFurnitureMat();
            if (mat == null) return false;
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(t2wv); m.SetNormals(t2wn); m.SetUVs(0, t2wuv); m.SetUVs(1, t2ww); m.SetColors(t2wc);
            m.SetTriangles(t2wt, 0, false);
            SaveMesh(m, "LureTown2Wires" + town2Suffix);
            // a ribbon is stood up in the shader, a pixel wide far off: bounds grown for it
            var bb = m.bounds; bb.Expand(4f); m.bounds = bb;
            EditorUtility.SetDirty(m);
            var go = new GameObject("Town2Wires");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = true;
            return true;
        }

        /// <summary>The lanterns' heads, for NightGlow: one empty "Glow" transform a head under one parent.</summary>
        static void Town2LampGlows(List<Vector3> heads, Transform parent)
        {
            if (heads.Count == 0) return;
            var root = new GameObject("TownLampLights");
            root.transform.SetParent(parent, false);
            foreach (var h in heads)
            {
                var g = new GameObject("Glow");
                g.transform.SetParent(root.transform, false);
                g.transform.position = h;
            }
            root.AddComponent<NightGlow>();
        }
    }
}
