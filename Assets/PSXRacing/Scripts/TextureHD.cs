using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE HD TIER (owner, 2026-11-02: "the new goal for the game is to achieve
    /// a PS3-PS4 era visual fidelity", the PC build; textures from the owner's
    /// packs upscaled 4x in Codex with a PBR set each - AGENTS.md's HD rule).
    ///
    /// A third tier over CLASSIC and ENHANCED (TextureTier), for the PC
    /// profile only: a material whose main texture has an HD set gets the set's
    /// colour in _MainTex, its normal, roughness and AO maps, and PSX/Lit's
    /// PSX_HD keyword - the sun per pixel off the normal map, the AO on the
    /// sky's light, a roughness highlight. Runs inside PSXTexDecode.Stamp after
    /// the Classic/Enhanced swap, on every material the game shows.
    ///
    /// The sets ship as ONE AssetBundle beside the Windows player
    /// (StreamingAssets/<see cref="BundleFile"/>, copied in by PSXBuildWin64,
    /// never into the project - a web build must not carry gigabytes). The
    /// editor reads them from Assets/PSXRacing/HDSrc (gitignored) when
    /// PSX_HD=1. Atlas-cell and facade materials are left alone (their cells
    /// would need HD cells; a later pass). -psx-no-hd turns it off in the
    /// player for an A/B.
    /// </summary>
    public static class TextureHD
    {
        public const string BundleFile = "texhd.bundle";
#if UNITY_EDITOR
        public const string EditorSrcRoot = "Assets/PSXRacing/HDSrc/TexHD/";
#endif
        public const string Keyword = "PSX_HD";
        public const string NormalSuffix = "_normal", RoughSuffix = "_rough", AOSuffix = "_ao";
        /// <summary>TEX4 (2026-11-11): an optional night-window mask in the set
        /// (the shopfronts: their Classic mask is capped at 256 x 64 on PC, the
        /// lit windows' edges in 9 cm steps on the HD colour). Same UV as the
        /// colour; PSX/Lit's _NightMask while the set is on.</summary>
        public const string NightSuffix = "_night";

        struct HDSet { public Texture2D col, nrm, rough, ao, night; }
        static readonly int NightMaskId = Shader.PropertyToID("_NightMask");
        static readonly Dictionary<Material, Texture> nightWas = new Dictionary<Material, Texture>();

        static TextureHDMap map;
        static bool mapTried, bundleTried;
        static AssetBundle bundle;
        static readonly Dictionary<Texture, int> byOriginal = new Dictionary<Texture, int>();
        static readonly Dictionary<Texture, int> byHD = new Dictionary<Texture, int>();
        static HDSet[] sets;
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int NormalId = Shader.PropertyToID("_HDNormal"), RoughId = Shader.PropertyToID("_HDRough"), AOId = Shader.PropertyToID("_HDAO");

        /// <summary>The HD tier is wanted: the PC profile, not refused.</summary>
        public static bool Want
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("PSX_HD") == "1";
#else
                return PlatformProfile.PC && !NoHDArg;
#endif
            }
        }
        static int noHD = -1;
        static bool NoHDArg
        {
            get
            {
                if (noHD < 0)
                {
                    noHD = 0;
                    foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "-psx-no-hd") noHD = 1;
                }
                return noHD == 1;
            }
        }

        // ---- STREET5 (2026-12-25; the switch is hdbldg-1221's): THE CHARLOTTE BUILDINGS' NEW WALLS AND ROOFS, LIVE (LAB "bldgmat") ----
        /// <summary>The default: OFF until the owner has seen them (PSX_BLDGMAT=1 = on).</summary>
        public static readonly bool BuildingsHDDefault = System.Environment.GetEnvironmentVariable("PSX_BLDGMAT") == "1";
        static bool buildingsHD = BuildingsHDDefault;
        /// <summary>LAB "bldgmat": Codex's Charlotte_Street_R5 (tools/street5-kit.ps1) on every material that wears one of
        /// <see cref="TextureHDMap.BuildingKeys"/> or the facade atlas (its columns from <see cref="TextureHDMap.BuildingColsFrom"/>
        /// up and its column 7), or the walls and roofs of before. Live, on the HD tier and on the Enhanced one
        /// (<see cref="TextureTier"/>); only textures change, so no tile is baked again.</summary>
        public static bool BuildingsHD
        {
            get => buildingsHD;
            set
            {
                if (buildingsHD == value) return;
                buildingsHD = value;
                bool hd = Want && map != null;
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (m == null || !m.HasProperty(MainTexId)) continue;
                    var orig = TextureTier.OriginalOf(m.GetTexture(MainTexId));
                    if (orig == null || !(orig.name == FacadeAtlasName || TextureHDMap.IsBuildingKey(orig.name))) continue;
                    if (hd && m.HasProperty(NormalId) && m.IsKeywordEnabled(Keyword)) Off(m);
                    TextureTier.Swap(m);
                    if (hd) Apply(m);
                }
            }
        }
        public const string FacadeAtlasName = "city_facade_atlas";
        /// <summary>What this build holds, for the LAB row: the building sets and columns in the table (null = some).</summary>
        public static string BuildingsBuilt
        {
            get
            {
                if (!Want) return "HD TIER OFF";
                return EnsureMap() && BuildingSetCount() > 0 ? null : "NOT IN THIS BUILD";
            }
        }
        /// <summary>Building sets in the table: plain sets, the column 7 parts, the masonry columns.</summary>
        public static int BuildingSetCount()
        {
            if (map == null) return 0;
            int n = 0;
            foreach (var p in map.pairs) if (p.original != null && TextureHDMap.IsBuildingKey(p.key)) n++;
            if (!string.IsNullOrEmpty(map.facadeParts)) n++;
            if (map.facadeCols != null) for (int c = TextureHDMap.BuildingColsFrom; c < map.facadeCols.Length; c++) if (map.facadeCols[c]) n++;
            return n;
        }

        /// <summary>Sets in the table, and sets live on materials now (the FPS
        /// overlay's / the log's count).</summary>
        public static int SetCount => map != null && map.pairs != null ? map.pairs.Length : 0;
        public static int Applied { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!Want) return;
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "-psx-junction-hd") JunctionOnBase = false;
            if (EnsureMap() && EnsureBundle())
            {
                Debug.Log($"[TextureHD] HD tier on: {SetCount} PBR sets + {RoadCount} road textures on the road base from {BundleFile}" +
                          (JunctionOnBase ? "" : " (junction slabs on their own set)") +
                          $"; {TrackRoadCount} stage, coast and circuit roads {(TracksOnBase ? "ON the base too" : "on their old texture")}");
                Debug.Log($"[TextureHD] buildings: {BuildingSetCount()} new wall and roof sets in this build, shown {(buildingsHD ? "NEW" : "OLD")} (LAB bldgmat)");
            }
            AsphaltLook.Push();   // (asphalt-1221) the road surface's switch, once the bundle is in
        }

        /// <summary>Forget the table (the editor, after TextureHDTool.Import
        /// rewrote it): the next Apply reads it again.</summary>
        public static void ResetMap()
        {
            map = null; mapTried = false; sets = null;
            byOriginal.Clear(); byHD.Clear(); roadByOriginal.Clear(); baseSets.Clear(); masks.Clear();
            facArrCol = facArrNrm = facArrMask = null;
        }

        static bool EnsureMap()
        {
            if (map != null) return true;
            if (mapTried) return false;
            mapTried = true;
            map = Resources.Load<TextureHDMap>(TextureHDMap.ResourcePath);
            if (map == null) return false;
            if (map.pairs == null) map.pairs = new TextureHDMap.Pair[0];
            if (map.roads == null) map.roads = new TextureHDMap.Road[0];
            bool anyFacade = !string.IsNullOrEmpty(map.facadeParts) || (map.facadeCols != null && System.Array.IndexOf(map.facadeCols, true) >= 0);
            if (map.pairs.Length == 0 && map.roads.Length == 0 && !anyFacade && string.IsNullOrEmpty(map.gutter)) { map = null; return false; }
            sets = new HDSet[map.pairs.Length];
            for (int i = 0; i < map.pairs.Length; i++)
                if (map.pairs[i].original != null && !Skip(map.pairs[i].key)) byOriginal[map.pairs[i].original] = i;
            for (int i = 0; i < map.roads.Length; i++)
                if (map.roads[i].original != null) roadByOriginal[map.roads[i].original] = i;
            return true;
        }

        /// <summary>TEX4 (2026-11-11): one HD set left out for an A/B, by its
        /// key: PSX_HD_SKIP=city_shops,city_facade_hd (the facade arrays) puts
        /// the picture back to the tier below for those sets only.</summary>
        public static bool Skip(string key)
        {
            if (skip == null)
            {
                skip = new HashSet<string>();
                string e = System.Environment.GetEnvironmentVariable("PSX_HD_SKIP");
                if (!string.IsNullOrEmpty(e)) foreach (var k in e.Split(',')) if (k.Trim().Length > 0) skip.Add(k.Trim());
            }
            return key != null && skip.Contains(key);
        }
        static HashSet<string> skip;

        static bool EnsureBundle()
        {
#if UNITY_EDITOR
            return true;   // the editor reads HDSrc
#else
            if (bundle != null) return true;
            if (bundleTried) return false;
            bundleTried = true;
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, BundleFile);
            if (!System.IO.File.Exists(path)) { Debug.Log("[TextureHD] no " + BundleFile + " beside the player - HD tier off"); return false; }
            // local disk: the header only now, each texture when first asked for
            bundle = AssetBundle.LoadFromFile(path);
            if (bundle == null) Debug.LogWarning("[TextureHD] " + BundleFile + " did not load - HD tier off");
            return bundle != null;
#endif
        }

        static Texture2D Load(string name)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(EditorSrcRoot + name + ".png");
#else
            return bundle != null ? bundle.LoadAsset<Texture2D>(name) : null;
#endif
        }

        static Texture2DArray LoadArray(string name)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2DArray>(EditorSrcRoot + name + ".asset");
#else
            return bundle != null ? bundle.LoadAsset<Texture2DArray>(name) : null;
#endif
        }

        static bool Get(int i, out HDSet s)
        {
            s = sets[i];
            if (s.col != null) return true;
            string key = map.pairs[i].key;
            s.col = Load(key);
            if (s.col == null) return false;
            s.nrm = Load(key + NormalSuffix);
            s.rough = Load(key + RoughSuffix);
            s.ao = Load(key + AOSuffix);
            s.night = Load(key + NightSuffix);
            sets[i] = s;
            byHD[s.col] = i;
            return true;
        }

        /// <summary>The original texture an HD colour map stands for (the
        /// terrain detail and TextureTier ask by the original's name).</summary>
        public static bool OriginalOf(Texture t, out Texture original)
        {
            original = null;
            if (t == null || map == null || !byHD.TryGetValue(t, out int i)) return false;
            original = map.pairs[i].original;
            return original != null;
        }

        /// <summary>Put the HD set on one material, or take it off. True when
        /// anything changed. Called by PSXTexDecode.Stamp after the
        /// Classic/Enhanced swap.</summary>
        public static bool Apply(Material m)
        {
            if (m == null || !m.HasProperty(NormalId)) return false;   // not PSX/Lit
            bool on = m.IsKeywordEnabled(Keyword);
            if (!Want || !EnsureMap() || !EnsureBundle())
            {
                if (!on) return false;
                Off(m);
                return true;
            }
            // atlas cells keep their tier (their cells are not HD yet); the facade
            // atlas only for its column 7 parts, when that set is delivered
            if (m.IsKeywordEnabled("PSX_ATLAS_RECT") || m.IsKeywordEnabled("PSX_FURNITURE")) return false;
            if (m.IsKeywordEnabled("PSX_FACADE")) return ApplyFacadeParts(m, on);
            var main = m.GetTexture(MainTexId);
            if (main == null) return false;
            if (on && byHD.ContainsKey(main)) return false;   // already HD
            if (on && m.HasProperty(RoadOnId) && m.GetFloat(RoadOnId) > 0.5f) return false;   // already on the road base
            var orig = TextureTier.OriginalOf(main);
            if (orig != null && roadByOriginal.TryGetValue(orig, out int ri) && (map.roads[ri].paint != null || JunctionOnBase)
                && (!map.roads[ri].track || TracksOnBase) && ApplyRoad(m, ri))
                return true;
            if (orig != null && byOriginal.TryGetValue(orig, out int b) && !buildingsHD && TextureHDMap.IsBuildingKey(map.pairs[b].key)) return false;   // LAB "bldgmat" off
            if (orig == null || !byOriginal.TryGetValue(orig, out int i) || !Get(i, out var s))
                return AsphaltLook.On && HomeStreet(m) && OldSlab(out int slab) && ApplyRoad(m, slab);
            Set(m, MainTexId, s.col);
            if (s.nrm != null) Set(m, NormalId, s.nrm);
            if (s.rough != null) Set(m, RoughId, s.rough);
            if (s.ao != null) Set(m, AOId, s.ao);
            if (s.night != null && m.HasProperty(NightMaskId) && m.GetTexture(NightMaskId) != null)
            {
                if (!nightWas.ContainsKey(m)) nightWas[m] = m.GetTexture(NightMaskId);
                Set(m, NightMaskId, s.night);
            }
            Kw(m, true);
            Applied++;
            return true;
        }

        static void Off(Material m)
        {
            if (nightWas.TryGetValue(m, out var nw)) { Set(m, NightMaskId, nw); nightWas.Remove(m); }
            var main = m.GetTexture(MainTexId);
            int i = -1;
            if (main != null && map != null && !byHD.TryGetValue(main, out i))
            {
                // an HD colour this session has not loaded (a material that kept
                // one from an earlier editor run): known by its key
                i = -1;
                for (int k = 0; k < map.pairs.Length; k++) if (map.pairs[k].key == main.name) { i = k; break; }
            }
            if (i >= 0 && map.pairs[i].original != null)
                Set(m, MainTexId, TextureTier.ForTier(map.pairs[i].original));
            if (m.HasProperty(RoadOnId) && m.GetFloat(RoadOnId) != 0f) SetF(m, RoadOnId, 0f);
            if (tintWas.TryGetValue(m, out var tw)) { SetC(m, ColorId, tw); tintWas.Remove(m); }
            if (m.HasProperty(PartsOnId) && m.GetFloat(PartsOnId) != 0f) SetF(m, PartsOnId, 0f);
            if (m.HasProperty(FacArrOnId) && m.GetFloat(FacArrOnId) != 0f) SetF(m, FacArrOnId, 0f);
            Kw(m, false);
            Applied = Mathf.Max(0, Applied - 1);
        }

        /// <summary>The keyword, kept off a material ASSET's saved state in the
        /// editor like every other swap here (an editor run that saved assets
        /// while the tier was on once left road materials saved with PSX_HD).</summary>
        static void Kw(Material m, bool on)
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(m))
            {
                bool wasDirty = UnityEditor.EditorUtility.IsDirty(m);
                if (on) m.EnableKeyword(Keyword); else m.DisableKeyword(Keyword);
                if (!wasDirty) UnityEditor.EditorUtility.ClearDirty(m);
                return;
            }
#endif
            if (on) m.EnableKeyword(Keyword); else m.DisableKeyword(Keyword);
        }

        /// <summary>Take the HD tier off every material in memory (an A/B in
        /// the editor: then PSXTexDecode.StampAll puts back what Want says).</summary>
        public static int OffAll()
        {
            int n = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m != null && m.HasProperty(NormalId) && m.IsKeywordEnabled(Keyword)) { Off(m); n++; }
            return n;
        }

        // ---- THE ROADS OUTSIDE THE CITY (eyes 12-21) ----
        /// <summary>
        /// (LAB "trackroadhd", PSX_TRACKROADHD) THE MOUNTAIN STAGES', THE COAST'S AND THE CIRCUITS' ROADS ON THE HD SURFACE. The city's
        /// carriageways have been drawn on the 2048 px asphalt since 11-11; every other road in the game kept the painter's texture
        /// (city_road_track_*: hash noise, 2.5 cm a texel, two tones), because the import named the city's profiles only. The owner's Bat
        /// Cave picture of 12-17 (slide 13) shows it at 1:1: a camouflage of square blocks, on 40 % of the frame, on the roads he drives
        /// most. Same UV as the city's ribbons (u 0..1 across, 12.192 m along), same paint colours, same shader path, same four sets
        /// already in memory: a mask per width is all that is added. OLD until seen in the game.
        /// </summary>
        public static bool TrackRoads
        {
            get => trackRoads;
            set
            {
                if (trackRoads == value) return;
                trackRoads = value;
                RefreshTracks();
            }
        }
        /// <summary>(asphalt-1221) Their roads are on the base while either row asks for it: this one, or the road surface
        /// (AsphaltLook), which is drawn on the base only.</summary>
        static bool TracksOnBase => trackRoads || AsphaltLook.On;
        /// <summary>Put them on the base or give them their own texture back, as the two rows now say.</summary>
        internal static void RefreshTracks()
        {
            if (map == null || map.roads == null) return;   // (nothing stamped yet: the next Stamp reads the switch)
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || !m.HasProperty(RoadOnId)) continue;
                bool home = HomeStreet(m);
                if (!home)
                {
                    var orig = TextureTier.OriginalOf(m.GetTexture(MainTexId));
                    if (orig == null || !roadByOriginal.TryGetValue(orig, out int ri) || !map.roads[ri].track) continue;
                }
                if (home ? AsphaltLook.On : TracksOnBase) Apply(m); else if (m.IsKeywordEnabled(Keyword)) Off(m);
            }
        }

        // ---- THE OLD CONCRETE OF CHARLOTTE'S BRIDGE DECKS (ground 12-25, LAB "deckgray") ----
        /// <summary>
        /// "concrete_old" is a brown from the HTML game (0x988772, PSXRacingBuilder.SurfaceBase), and Codex's 4 m set was matched to it: by
        /// day the deck of I-485 lay like sand between gray asphalt and gray parapets, and only the lamps' light took the brown away
        /// (PSX/Lit CITY_ROAD_KEEP). The bare surface is toned by the material's colour (<see cref="TextureHDMap.Road.tint"/>'s way: the
        /// paint keeps its own), so everything the night works out - the lamps' gray, NIGHT 4's cap, the unlit light's level - reads the
        /// toned concrete and takes nothing away twice. Linear, per channel, measured on overhead photographs of the real decks against
        /// the white lines in the same photograph. The city's rows only: a stage's bridge (city_road_track_*) keeps its own, and
        /// barriers, parapets, curbs and walls are other materials (none of them reads this set).
        /// </summary>
        public static bool DeckGray
        {
            get => deckGray;
            set
            {
                if (deckGray == value) return;
                deckGray = value;
                if (map == null || map.roads == null) return;   // (nothing stamped yet: the next Stamp reads the switch)
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (m == null || !m.HasProperty(RoadOnId) || !m.IsKeywordEnabled(Keyword) || m.GetFloat(RoadOnId) < 0.5f) continue;
                    var orig = TextureTier.OriginalOf(m.GetTexture(MainTexId));
                    if (orig == null || !roadByOriginal.TryGetValue(orig, out int ri) || !IsDeckRow(map.roads[ri])) continue;
                    Off(m); Apply(m);
                }
            }
        }
        public static readonly bool DeckGrayDefault = System.Environment.GetEnvironmentVariable("PSX_DECKGRAY") != "0";
        static bool deckGray = DeckGrayDefault;
        /// <summary>The factor (linear); PSX_DECKTONE="r,g,b" for a measuring run.</summary>
        static readonly Vector3 DeckTone = ToneOf(System.Environment.GetEnvironmentVariable("PSX_DECKTONE"), new Vector3(1f, 1f, 1f));
        static bool IsDeckRow(TextureHDMap.Road r) => !r.track && r.baseKey != null && r.baseKey.EndsWith("concrete_old", System.StringComparison.Ordinal);
        static Vector3 ToneOf(string s, Vector3 d)
        {
            var p = string.IsNullOrEmpty(s) ? null : s.Split(',');
            if (p == null || p.Length != 3) return d;
            var o = d;
            for (int k = 0; k < 3; k++)
            {
                if (!float.TryParse(p[k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) || v <= 0f) return d;
                o[k] = v;
            }
            return o;
        }

        // ---- THE STREETS OF THE HOME TOWN (homeasphalt 12-23) ----
        /// <summary>
        /// The road material of the life sim's town (PSXRacingBuilder.TownMaterials): the player's own street and its turning head,
        /// the main street, the road in, the meet lot. It wears a photograph of 256 pixels over 12 m, 4.7 cm a pixel, which stood in
        /// plain blocks beside the HD car and the grass at the front door. It has no city_road_* texture of its own, so it is known
        /// by its name; its UV is world XZ / 12 m, a junction slab's, and it is drawn as one of the city's OLD ones: the paler,
        /// blotched age, which a side street mostly is (AsphaltLook), the grain in world metres. While the LAB row "asphalt" is off,
        /// and on a phone, it keeps the photograph.
        /// </summary>
        public const string HomeStreetMaterial = "TownRoad";
        const string OldSlabTexture = "city_road_junction_asphalt_old";
        static bool HomeStreet(Material m) => m.name.StartsWith(HomeStreetMaterial, System.StringComparison.Ordinal);   // (or "... (Instance)")
        static bool OldSlab(out int i)
        {
            for (i = 0; i < map.roads.Length; i++)
                if (map.roads[i].original != null && map.roads[i].original.name == OldSlabTexture) return true;
            return false;
        }
        static bool trackRoads = System.Environment.GetEnvironmentVariable("PSX_TRACKROADHD") == "1";
        /// <summary>The colour a tinted road's material had (Lake Lure's pale road): given back by <see cref="Off"/>.</summary>
        static readonly Dictionary<Material, Color> tintWas = new Dictionary<Material, Color>();
        static readonly int ColorId = Shader.PropertyToID("_Color");

        // ---- THE ROAD BASE (TextureHDMap.Road; PSX/Lit _RoadBaseOn) ----
        public const string PaintSuffix = "_paint";
        /// <summary>The junction slabs drawn on the 4 m road base (true, so a
        /// fan matches the ribbons it meets) or with their own 12 m HD set
        /// (false; -psx-junction-hd in the player).</summary>
        public static bool JunctionOnBase = true;
        static readonly Dictionary<Texture, int> roadByOriginal = new Dictionary<Texture, int>();
        static readonly Dictionary<string, HDSet> baseSets = new Dictionary<string, HDSet>();
        static readonly Dictionary<string, Texture2D> masks = new Dictionary<string, Texture2D>();
        static readonly int RoadOnId = Shader.PropertyToID("_RoadBaseOn"), RoadTexId = Shader.PropertyToID("_RoadBaseTex"),
                            RoadPaintId = Shader.PropertyToID("_RoadPaint"), RoadRepeatId = Shader.PropertyToID("_RoadBaseRepeat"),
                            PaintWId = Shader.PropertyToID("_RoadPaintW"), PaintYId = Shader.PropertyToID("_RoadPaintY");

        static readonly int GutterTexId = Shader.PropertyToID("_GutterTex"), GutterNrmId = Shader.PropertyToID("_GutterNrm"),
                            RoadGutterId = Shader.PropertyToID("_RoadGutter"), PartsOnId = Shader.PropertyToID("_FacadePartsOn"),
                            PartsId = Shader.PropertyToID("_FacadeParts");

        /// <summary>A set with no game texture of its own (the gutter pan, the
        /// facade parts), loaded once by its key.</summary>
        static bool Special(string key, out HDSet s)
        {
            s = default;
            if (string.IsNullOrEmpty(key)) return false;
            if (baseSets.TryGetValue(key, out s) && s.col != null) return true;
            s.col = Load(key);
            if (s.col == null) return false;
            s.nrm = Load(key + NormalSuffix);
            s.rough = Load(key + RoughSuffix);
            s.ao = Load(key + AOSuffix);
            baseSets[key] = s;
            return true;
        }

        /// <summary>THE COLUMN 7 PARTS (round 2): the facade atlas keeps its tier
        /// for every column; column 7 (ground floors, furniture, skybridge bands,
        /// cornices, canopies) reads Codex's city_facade_parts set and its maps
        /// (PSX/Lit _FacadePartsOn; the other columns take no HD maps).</summary>
        static bool ApplyFacadeParts(Material m, bool on)
        {
            if (!m.HasProperty(PartsOnId)) return false;
            // (uptown-1224) a material saved with the parts on whose textures are gone (a test box fed from other art) reads Unity's
            // flat grey, 0.21 instead of 0.5: every rib, pier and cornice near black. Back to the atlas.
            if (on && m.GetFloat(PartsOnId) > 0.5f && m.GetTexture(PartsId) == null) SetF(m, PartsOnId, 0f);
            if (on && (m.GetFloat(PartsOnId) > 0.5f || m.GetFloat(FacArrOnId) > 0.5f)) return false;
            HDSet s = default;
            bool parts = buildingsHD && Special(map.facadeParts, out s);   // (LAB "bldgmat": column 7 is a building set)
            // round 3: the other columns from the three arrays (TextureHDMap.facadeCols)
            bool arrays = false;
            if (map.facadeCols != null && System.Array.IndexOf(map.facadeCols, true) >= 0 && !Skip(TextureHDMap.FacadeArrayKey))
            {
                if (facArrCol == null) { facArrCol = LoadArray(TextureHDMap.FacadeArrayKey + "_col"); facArrNrm = LoadArray(TextureHDMap.FacadeArrayKey + "_nrm"); facArrMask = LoadArray(TextureHDMap.FacadeArrayKey + "_mask"); }
                arrays = facArrCol != null && facArrNrm != null && facArrMask != null;
            }
            if (!parts && !arrays) return false;
            if (parts)
            {
                Set(m, PartsId, s.col);
                if (s.nrm != null) Set(m, NormalId, s.nrm);
                if (s.rough != null) Set(m, RoughId, s.rough);
                if (s.ao != null) Set(m, AOId, s.ao);
                SetF(m, PartsOnId, 1f);
            }
            if (arrays)
            {
                m.SetTexture(FacArrColId, facArrCol);
                m.SetTexture(FacArrNrmId, facArrNrm);
                m.SetTexture(FacArrMaskId, facArrMask);
                // the column's slice + 1 (0 = no art): the arrays hold the delivered
                // columns only, in column order (TextureHDTool.FacadeArrays)
                var onCols = new float[TextureHDMap.FacadeCols];
                int slice = 0;
                for (int c = 0; c < onCols.Length && c < map.facadeCols.Length; c++)
                {
                    if (!map.facadeCols[c]) continue;
                    ++slice;   // (the slice's place in the arrays, shown or not)
                    onCols[c] = buildingsHD || c < TextureHDMap.BuildingColsFrom ? slice : 0f;
                }
                // (srpbatch 12-22: four named vectors, not an array - PSX/Lit _FacadeHDOn0..3)
                for (int v = 0; v < FacOnColsIds.Length; v++) SetV(m, FacOnColsIds[v], new Vector4(onCols[v * 4], onCols[v * 4 + 1], onCols[v * 4 + 2], onCols[v * 4 + 3]));
                SetF(m, FacArrOnId, 1f);
                // the HD maps' shared sampler is the HD normal's: give it a texture
                // with the HD import (trilinear, 8x aniso) when column 7 has none
                if (!parts) foreach (var b in baseSets.Values) if (b.nrm != null) { Set(m, NormalId, b.nrm); break; }
                if (!parts && m.GetTexture(NormalId) == null)   // (no road set loaded yet: any set's normal has the import the sampler wants)
                    for (int k = 0; k < map.pairs.Length; k++) if (Get(k, out var ps) && ps.nrm != null) { Set(m, NormalId, ps.nrm); break; }
            }
            Kw(m, true);
            Applied++;
            return true;
        }
        // ---- UPTOWN'S OWN WALLS (uptown4 12-29) ----
        /// <summary>The Uptown look's material (UptownWear) carries the building columns and column 7's parts whatever LAB "bldgmat" says, and
        /// PSX/Lit shows them on Uptown's buildings alone (cltOn, _UptownAllCols): what Codex's R4 finish was drawn for. Off again: the
        /// material as LAB "bldgmat" wants it. Nothing to do while that row is on. Asked every frame: it writes only what differs.</summary>
        public static void LookColumns(Material m, bool on)
        {
            if (m == null || !m.HasProperty(PartsOnId)) return;
            if (buildingsHD || !Want || !EnsureMap() || !m.IsKeywordEnabled(Keyword)) { lookWas.Remove(m); return; }
            if (m.GetFloat(FacArrOnId) > 0.5f)
                for (int v = 0; v < FacOnColsIds.Length; v++) { var c = Cols(v, on); if (m.GetVector(FacOnColsIds[v]) != c) m.SetVector(FacOnColsIds[v], c); }
            bool has = m.GetFloat(PartsOnId) > 0.5f;
            if (has == on) return;
            if (!on)
            {
                m.SetFloat(PartsOnId, 0f);
                if (lookWas.TryGetValue(m, out var was)) { m.SetTexture(NormalId, was.n); m.SetTexture(RoughId, was.r); m.SetTexture(AOId, was.a); lookWas.Remove(m); }
                return;
            }
            if (!Special(map.facadeParts, out var s)) return;
            lookWas[m] = (m.GetTexture(NormalId), m.GetTexture(RoughId), m.GetTexture(AOId));
            m.SetTexture(PartsId, s.col);
            if (s.nrm != null) m.SetTexture(NormalId, s.nrm);
            if (s.rough != null) m.SetTexture(RoughId, s.rough);
            if (s.ao != null) m.SetTexture(AOId, s.ao);
            m.SetFloat(PartsOnId, 1f);
        }
        static readonly Dictionary<Material, (Texture n, Texture r, Texture a)> lookWas = new Dictionary<Material, (Texture, Texture, Texture)>();
        /// <summary>_FacadeHDOn0..3: a column's slice + 1 in the arrays, 0 = the atlas's own (all: the building columns too).</summary>
        static Vector4 Cols(int v, bool all)
        {
            var o = Vector4.zero; int slice = 0;
            for (int c = 0; c < TextureHDMap.FacadeCols && c < map.facadeCols.Length; c++)
            {
                if (!map.facadeCols[c]) continue;
                ++slice;
                if (c / 4 == v && (all || c < TextureHDMap.BuildingColsFrom)) o[c % 4] = slice;
            }
            return o;
        }
        static Texture2DArray facArrCol, facArrNrm, facArrMask;
        static readonly int FacArrColId = Shader.PropertyToID("_FacadeHDCol"), FacArrNrmId = Shader.PropertyToID("_FacadeHDNrm"),
                            FacArrMaskId = Shader.PropertyToID("_FacadeHDMask"),
                            FacArrOnId = Shader.PropertyToID("_FacadeHDArr");
        static readonly int[] FacOnColsIds = { Shader.PropertyToID("_FacadeHDOn0"), Shader.PropertyToID("_FacadeHDOn1"), Shader.PropertyToID("_FacadeHDOn2"), Shader.PropertyToID("_FacadeHDOn3") };

        /// <summary>Road base textures in the table (the log's count).</summary>
        public static int RoadCount => Roads(false);
        /// <summary>(eyes 12-21) ...and the rows of <see cref="TrackRoads"/>: stages, coast and circuits.</summary>
        public static int TrackRoadCount => Roads(true);
        static int Roads(bool track)
        {
            int n = 0;
            if (map != null && map.roads != null) foreach (var r in map.roads) if (r.track == track) n++;
            return n;
        }

        static bool ApplyRoad(Material m, int ri)
        {
            if (!m.HasProperty(RoadOnId)) return false;
            var r = map.roads[ri];
            if (!baseSets.TryGetValue(r.baseKey, out var s) || s.col == null)
            {
                s.col = Load(r.baseKey);
                if (s.col == null) return false;
                s.nrm = Load(r.baseKey + NormalSuffix);
                s.rough = Load(r.baseKey + RoughSuffix);
                s.ao = Load(r.baseKey + AOSuffix);
                baseSets[r.baseKey] = s;
            }
            Texture2D mask = null;
            if (!string.IsNullOrEmpty(r.paint) && !masks.TryGetValue(r.paint, out mask))
                masks[r.paint] = mask = Load(r.paint);
            Set(m, RoadTexId, s.col);
            Set(m, RoadPaintId, mask);
            if (s.nrm != null) Set(m, NormalId, s.nrm);
            if (s.rough != null) Set(m, RoughId, s.rough);
            if (s.ao != null) Set(m, AOId, s.ao);
            SetV(m, RoadRepeatId, new Vector4(r.repeat.x, r.repeat.y, mask != null ? 1f : 0f, TextureHDMap.BaseGain(r.baseKey)));
            HDSet gs = default;
            bool gut = r.gutter && Special(map.gutter, out gs);
            if (gut) { Set(m, GutterTexId, gs.col); Set(m, GutterNrmId, gs.nrm); }
            SetV(m, RoadGutterId, new Vector4(gut ? 1f : 0f, r.widthM, 0f, 0f));
            Vector4 pw = map.paintWhite, py = map.paintYellow;
            var tint = r.tint;
            if (deckGray && IsDeckRow(r)) tint = tint.x > 0f ? Vector3.Scale(tint, DeckTone) : DeckTone;
            if (tint.x > 0f && m.HasProperty(ColorId))
            {
                // the bare surface toned by the material's colour, the paint's own colour divided by it: the lines stay as painted
                if (!tintWas.ContainsKey(m)) tintWas[m] = m.GetColor(ColorId);
                var was = tintWas[m]; var lin = was.linear;
                var want = new Color(lin.r * tint.x, lin.g * tint.y, lin.b * tint.z).gamma; want.a = was.a;
                SetC(m, ColorId, want);
                for (int k = 0; k < 3; k++) { pw[k] /= tint[k]; py[k] /= tint[k]; }
            }
            SetV(m, PaintWId, pw);
            SetV(m, PaintYId, py);
            AsphaltLook.VectorsFor(r.original.name, out var lane, out var lane2);   // (asphalt-1221) the road surface reads its lanes
            SetV(m, AsphaltLook.LaneProp, lane);
            SetV(m, AsphaltLook.Lane2Prop, lane2);
            SetF(m, RoadOnId, 1f);
            Kw(m, true);
            Applied++;
            return true;
        }

        static void SetF(Material m, int id, float v)
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(m))
            {
                bool wasDirty = UnityEditor.EditorUtility.IsDirty(m);
                m.SetFloat(id, v);
                if (!wasDirty) UnityEditor.EditorUtility.ClearDirty(m);
                return;
            }
#endif
            m.SetFloat(id, v);
        }

        static void SetC(Material m, int id, Color v)
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(m))
            {
                bool wasDirty = UnityEditor.EditorUtility.IsDirty(m);
                m.SetColor(id, v);
                if (!wasDirty) UnityEditor.EditorUtility.ClearDirty(m);
                return;
            }
#endif
            m.SetColor(id, v);
        }

        static void SetV(Material m, int id, Vector4 v)
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(m))
            {
                bool wasDirty = UnityEditor.EditorUtility.IsDirty(m);
                m.SetVector(id, v);
                if (!wasDirty) UnityEditor.EditorUtility.ClearDirty(m);
                return;
            }
#endif
            m.SetVector(id, v);
        }

        static void Set(Material m, int id, Texture t)
        {
#if UNITY_EDITOR
            // a material ASSET must not keep a runtime swap (TextureTier's rule)
            if (UnityEditor.EditorUtility.IsPersistent(m))
            {
                bool wasDirty = UnityEditor.EditorUtility.IsDirty(m);
                m.SetTexture(id, t);
                if (!wasDirty) UnityEditor.EditorUtility.ClearDirty(m);
                return;
            }
#endif
            m.SetTexture(id, t);
        }
    }
}
