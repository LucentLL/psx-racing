using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (snow 12-21) SNOW HD. The owner 12-21: "Snow still looks extremely low res, like PSX, even though I bought the
    /// high res snowy terrain assets." Cause: every snowy ground in the game - Charlotte's lawns, verges and medians,
    /// the coast, the circuits, every stage's near ground and road edge that is not the pack floor - wears ONE
    /// generated texture, Art/BRP/Gen/Turf_Snow.png, 128 x 128 px with grey clumps, stretched over the mesh's own uv
    /// (PSXRacingBuilder.Season SnowTurfPath); the pack's snow floor (PSX_WINTER_GROUND, LAB "snowfloor") reaches only
    /// the forest floor of pack-built mountain stages, and is OFF by default.
    ///
    /// Now, live and at runtime (no scene or city bake): in the snow dress every material that wears the snow turf is
    /// drawn with Forest 2's "Snow and Ice" terrain snow (the no-tracks sets its own winter terrain paints with):
    /// T_snow_01 (colour + normal) on the WORLD ground plane at a 2.3 m tile (the pack paints it at 2 m), its deep
    /// T_snow_02 in broad soft patches over it at a 2.7 m tile, so neither grid lines up and no tile repeats over
    /// distance. Same brightness as the turf (pack mean linear 0.75, turf 0.74), the turf's own material tint kept.
    /// The textures are store files: staged by tools\store-assets.ps1 -Only "Forest 2" under a Resources folder,
    /// never in the repo; without them this does nothing (the turf as before).
    ///
    /// LAB row "snowhd"; env PSX_SNOW_HD 0/1 at start. The normal map needs PSX_HD (the Windows player); on Android
    /// the colour sets alone.
    /// </summary>
    public static class SnowHD
    {
        /// <summary>The row's default: ONE static.</summary>
        public static readonly bool Default = true;
        static bool live = EnvOr("PSX_SNOW_HD", Default);
        static bool EnvOr(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }

        /// <summary>THE LAB ROW "snowhd", LIVE: true = the pack's snow on every snowy ground; false = OLD, the turf.</summary>
        public static bool Live
        {
            get => live;
            set { if (live == value) return; live = value; PushTrees(); PushGlobals(); SeasonDress.Redress(); }
        }

        // ---- (fleet 5.6, LIVE136) THE LATER PARTS, each its own LAB row and its own cost, OFF until its own pictures and
        // cost are in. With all of them off the snow is what PC136 draws, and nothing of them runs. ----
        public static readonly bool NearDefault = false, BankDefault = false, TreesDefault = false, TownDefault = false;
        static bool near = EnvOr("PSX_SNOW_NEAR", NearDefault), bank = EnvOr("PSX_SNOW_BANK", BankDefault), trees = EnvOr("PSX_SNOW_TREES", TreesDefault),
                    town = EnvOr("PSX_SNOW_TOWN", TownDefault);
        /// <summary>LAB "snownear": the crust within 15 m of the eye, sparkle in sun, the road's own snow cover sharp.</summary>
        public static bool Near { get => near; set { if (near == value) return; near = value; PushGlobals(); } }
        /// <summary>LAB "snowbank": the ploughed snow along a stage road's edges (SnowWindrow).</summary>
        public static bool Bank { get => bank; set { if (bank == value) return; bank = value; if (SeasonDress.AppliedGround >= 0) SyncWindrow(SeasonDress.AppliedGround); } }
        /// <summary>LAB "snowtrees": snow on the limbs and held leaves of Charlotte's tree models.</summary>
        public static bool Trees { get => trees; set { if (trees == value) return; trees = value; PushTrees(); } }
        /// <summary>LAB "snowtown": a mountain town's roofs, lawns, beds and beach.</summary>
        public static bool Town { get => town; set { if (town == value) return; town = value; SeasonDress.Redress(); } }

        /// <summary>(snowcar2-1222) LAB "snowsteep": snow on a cut bank or the lip of a rock wall laid from the side the
        /// face looks to, thinning to the bare ground where it is too steep to lie (PSX/Lit _PSXSnowSteep). A global: live.</summary>
        public const bool SteepDefault = false;   // (ON once the game's own pictures of a PC138 candidate show it)
        static bool steep = EnvOr("PSX_SNOW_STEEP", SteepDefault);
        public static bool Steep { get => steep; set { steep = value; PushGlobals(); } }

        /// <summary>For the LAB row: what this build has ("NOT STAGED" when the pack's files are missing).</summary>
        public static string Built => Ensure() ? null : "NOT STAGED";

        public const string ResDir = "SnowHD/";
        /// <summary>Repeats a metre: the main snow (2.3 m) and the deep snow's patches (2.7 m); non-integer ratio.</summary>
        public static float MainRepeat = 1f / EnvF("PSX_SNOW_HD_TILE_M", 2.3f);
        public static float PatchRepeat = 1f / 2.7f;
        /// <summary>The deep snow's patches: their size (m) and their share of the ground.</summary>
        public static float PatchM = EnvF("PSX_SNOW_HD_PATCH_M", 11f), PatchCover = EnvF("PSX_SNOW_HD_PATCH_COVER", 0.45f);
        static float EnvF(string k, float d) { var v = System.Environment.GetEnvironmentVariable(k); return float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : d; }

        static Texture2D snowBC, snowN, deepBC;
        static bool tried, ok;
        static readonly Dictionary<Material, Material> made = new Dictionary<Material, Material>();
        static readonly HashSet<Material> mine = new HashSet<Material>();
        static readonly Dictionary<Material, Material> back = new Dictionary<Material, Material>();
        static readonly HashSet<Material> roofs = new HashSet<Material>();
        /// <summary>The ploughed edge's grime on the snow (a stage's RoadEdge strip).</summary>
        public static Color PloughTint = new Color(1f, 1f, 1f);
        /// <summary>(snow 12-21) the roofs' load: x the load, y..z the facing band (N.y), w the snow's albedo.</summary>
        public static Vector4 RoofSnow = new Vector4(0.95f, 0.30f, 0.70f, 0.92f);
        /// <summary>Charlotte's roof materials (CityWorld.MatFor marks them): they carry snow in the snow dress.</summary>
        public static void MarkRoof(Material m) { if (m != null) roofs.Add(m); }
        public static bool IsStageRoof(string n) =>
            n.EndsWith("TownShingle") || n.EndsWith("TownTileRed") || n.EndsWith("TownMetalGreen") || n.EndsWith("TownMetalRed") || n.EndsWith("TownMetalGrey");
        static readonly HashSet<Material> townMats = new HashSet<Material>();
        static readonly HashSet<Material> notTurf = new HashSet<Material>();   // (a material's texture never changes to the turf at runtime)
        /// <summary>(fleet 5.6) A TOWN'S LAWNS, BEDS AND BEACH: PSXRacingBuilder.StageTown makes them outside the season
        /// wardrobe, so in snow Lake Lure's lawns stood bright green in a white valley. By name, as the roofs.</summary>
        static bool IsStageLawn(string n) => n.EndsWith("TownGrass") || n.EndsWith("BankGrass") || n.EndsWith("TownMulch") || n.EndsWith("TownSand");
        static readonly Color SnowTint = new Color(0.85f, 0.85f, 0.867f);   // PSXRacingBuilder.SnowGroundTint: every snowy ground's

        static bool Ensure()
        {
            if (tried) return ok;
            tried = true;
            snowBC = Resources.Load<Texture2D>(ResDir + "T_snow_01_noT_BC");
            deepBC = Resources.Load<Texture2D>(ResDir + "T_snow_02_noT_BC");
            snowN = Application.isMobilePlatform ? null : Resources.Load<Texture2D>(ResDir + "T_snow_01_noT_N");
            ok = snowBC != null;
            Debug.Log(ok ? "[SnowHD] the pack's snow is in (" + snowBC.width + " px, normal " + (snowN != null) + ", deep " + (deepBC != null) + ")"
                         : "[SnowHD] the pack's snow is not staged (tools\\store-assets.ps1 -Only \"Forest 2\"): the snow turf as before");
            return ok;
        }

        /// <summary>(weatherlayers-1223) the pack's snow colour, or null where it is not staged or the row is off (PatchySnow).</summary>
        public static Texture2D Colour => live && Ensure() ? snowBC : null;

        /// <summary>(round 3) the ploughed windrow along a stage road's edges (SnowWindrow), in the stage's own snow.</summary>
        public static void SyncWindrow(int dress)
        {
            if (!bank) { SnowWindrow.Drop(); return; }
            Material m = null;
            foreach (var kv in made)
            {
                if (kv.Key == null || kv.Value == null || roofs.Contains(kv.Key)) continue;   // (a previous scene's are gone)
                m = kv.Value;
                if (kv.Key.name.Contains("RoadEdge")) break;
            }
            SnowWindrow.Sync(dress, m);
        }

        /// <summary>(round 3) the road cover's near grain: the pack's snow relief as a global (PSXWet.cginc), PC only.</summary>
        public static void PushGlobals()
        {
            bool on = live && near && SeasonDress.AppliedGround == Seasons.DressSnow && Ensure() && snowN != null;
            if (on) Shader.SetGlobalTexture("_PSXSnowGrain", snowN);
            Shader.SetGlobalFloat("_PSXSnowGrainOn", on ? 1f : 0f);
            Shader.SetGlobalFloat("_PSXSnowNear", near ? 1f : 0f);
            Shader.SetGlobalFloat("_PSXSnowSteep", steep ? 1f : 0f);
        }

        /// <summary>(cost bench) the deep-snow patches (PSX_GROUNDBLEND on the twins) on or off, live.</summary>
        public static bool DeepBlend
        {
            get => deepBlend;
            set
            {
                deepBlend = value;
                foreach (var kv in made)
                    if (kv.Value != null && kv.Key != null && !roofs.Contains(kv.Key) && deepBC != null)
                    {
                        // (fleet 5.6: the keyword carries the crust and the bank's grit too, so the bench takes the patches'
                        // cover to nothing instead: no pixel reads the second texture)
                        var p = kv.Value.GetVector("_BlendParams");
                        kv.Value.SetVector("_BlendParams", new Vector4(p.x, p.y, value ? Mathf.Abs(p.z) : -Mathf.Abs(p.z), p.w));
                    }
            }
        }
        static bool deepBlend = true;
        /// <summary>(cost bench) the twins with or without the HD path (normal map, per-pixel sun, crust), live.</summary>
        public static bool BenchHD
        {
            set
            {
                foreach (var kv in made)
                    if (kv.Value != null && kv.Key != null && !roofs.Contains(kv.Key) && snowN != null)
                    { if (value) kv.Value.EnableKeyword("PSX_HD"); else kv.Value.DisableKeyword("PSX_HD"); }
            }
        }
        /// <summary>(cost bench) every twin given its turf's own properties in place, and back: OLD and NEW without a
        /// re-dress, so the renderers, their batches and their materials are the same on both sides.</summary>
        public static void BenchOld(bool old)
        {
            foreach (var kv in made)
            {
                if (kv.Value == null || kv.Key == null) continue;
                if (old)
                {
                    if (!benchKeep.TryGetValue(kv.Value, out var k) || k == null) benchKeep[kv.Value] = new Material(kv.Value) { hideFlags = HideFlags.DontSave };
                    kv.Value.CopyPropertiesFromMaterial(kv.Key);
                }
                else if (benchKeep.TryGetValue(kv.Value, out var b) && b != null) kv.Value.CopyPropertiesFromMaterial(b);
            }
        }
        static readonly Dictionary<Material, Material> benchKeep = new Dictionary<Material, Material>();

        /// <summary>Is this the old snow turf (or its Enhanced twin)?</summary>
        public static bool IsTurf(Material m)
        {
            if (m == null || !m.HasProperty("_MainTex")) return false;
            var t = m.mainTexture;
            if (t == null) return false;
            t = TextureTier.OriginalOf(t);
            return t != null && t.name == "Turf_Snow";
        }

        /// <summary>The material to draw in place of <paramref name="m"/>: its HD twin when the row is on, the dress
        /// is snow and <paramref name="m"/> wears the turf; <paramref name="m"/> itself otherwise.</summary>
        public static Material For(Material m, int dress)
        {
            if (m == null || !live || dress != Seasons.DressSnow || mine.Contains(m) || notTurf.Contains(m)) return m;
            bool townMat = townMats.Contains(m);
            if (!townMat && !made.ContainsKey(m) && !roofs.Contains(m))
            {
                // (round 3; fleet 5.6: and its lawns) a mountain town's materials, by their names: the town builders are other
                // branches' files, so the season dress finds them here, without touching theirs. LAB "snowtown".
                string n = m.name;
                if (IsStageRoof(n) || IsStageLawn(n)) { townMats.Add(m); townMat = true; if (IsStageRoof(n)) roofs.Add(m); }
            }
            if (townMat && !town) return m;
            if (made.TryGetValue(m, out var hd) && hd != null) return hd;
            if (roofs.Contains(m) && m.HasProperty("_LeafSnow"))
            {
                // ROOFS: the snow load on what faces the sky (PSX/Lit's _LeafSnow term, worn with SNOW ON THE
                // CONIFERS on): a pitched roof white, a flat roof white, the walls under them as they were
                hd = new Material(m) { name = m.name + "_SnowRoof", hideFlags = HideFlags.DontSave };
                hd.SetVector("_LeafSnow", RoofSnow);
                PSXTexDecode.Stamp(hd);
                made[m] = hd; back[hd] = m; mine.Add(hd);
                return hd;
            }
            bool lawn = townMat;   // (its roofs are done above)
            if (!lawn && !IsTurf(m)) { notTurf.Add(m); return m; }
            if (!Ensure()) return m;
            hd = new Material(m) { name = m.name + "_SnowHD", hideFlags = HideFlags.DontSave };
            if (lawn) hd.color = SnowTint;   // (its own tint was the grass's)
            hd.mainTexture = snowBC;
            hd.mainTextureScale = Vector2.one; hd.mainTextureOffset = Vector2.zero;
            hd.SetFloat("_SnowWorld", MainRepeat);
            if (hd.HasProperty("_GroundTri") && hd.GetFloat("_GroundTri") > 0f) hd.SetFloat("_GroundTri", MainRepeat);   // a bank's side planes at the same tile
            if (hd.HasProperty("_Affine")) hd.SetFloat("_Affine", 0f);   // the HD ground is perspective-correct
            if (snowN != null)
            {
                hd.SetTexture("_HDNormal", snowN);
                hd.EnableKeyword("PSX_HD");
            }
            else hd.DisableKeyword("PSX_HD");
            // (fleet 5.6) the keyword carries the crust and the bank's grit too: worn with or without the second texture (no cover then)
            if (hd.HasProperty("_BlendTex"))
            {
                hd.SetTexture("_BlendTex", deepBC != null ? deepBC : snowBC);
                hd.SetVector("_BlendParams", new Vector4(PatchRepeat, PatchM, deepBC != null ? PatchCover : -1f, 1f));   // w 1: one cheap octave
                if (hd.HasProperty("_BlendTint")) hd.SetColor("_BlendTint", Color.white);
                hd.EnableKeyword("PSX_GROUNDBLEND");
            }
            // (snowcar2-1222) what shows through where a face is too steep for snow: the stage's own bare winter ground, at the
            // tile it has there (its uv unit is 13 m, _GroundTri's)
            if (hd.HasProperty("_SnowEarth") && SeasonDress.WinterOf(m) is Material wm && wm.mainTexture is Texture wt && wt.width >= 1024)
            {
                float tri = LeafSize.EarthRepeat(m, wm);
                hd.SetTexture("_SnowEarth", wt);
                hd.SetFloat("_SnowEarthS", tri);
            }
            // THE PLOUGHED EDGE: a stage's road-edge strip (the builder's "RoadEdge" material, the metres beside the
            // asphalt) is the plough's thrown snow - packed, greyer, with road grime - not the fresh field beyond
            if (m.name.Contains("RoadEdge"))
            {
                hd.color = new Color(m.color.r * PloughTint.r, m.color.g * PloughTint.g, m.color.b * PloughTint.b, m.color.a);
                if (hd.IsKeywordEnabled("PSX_GROUNDBLEND") && deepBC != null) hd.SetVector("_BlendParams", new Vector4(PatchRepeat, 4f, 0.35f, 1f));
            }
            PSXTexDecode.Stamp(hd);
            TerrainDetail.Stamp(hd);
            Debug.Log("[SnowHD] twin " + hd.name + " colour " + hd.color + " HD " + hd.IsKeywordEnabled("PSX_HD") + " blend " + hd.IsKeywordEnabled("PSX_GROUNDBLEND")
                      + " wet " + (hd.HasProperty("_Wet") ? hd.GetFloat("_Wet").ToString("0.00") : "-") + " affine " + (hd.HasProperty("_Affine") ? hd.GetFloat("_Affine").ToString("0.00") : "-"));
            made[m] = hd;
            back[hd] = m;
            mine.Add(hd);
            return hd;
        }

        /// <summary>The turf material an HD twin stands in for (the row turned off); <paramref name="m"/> otherwise.</summary>
        public static Material Original(Material m)
        {
            return m != null && back.TryGetValue(m, out var o) && o != null ? o : m;
        }

        /// <summary>(snow 12-21, round 3) THE CITY TREES' SNOW LOAD: Charlotte's mesh-tree kit was built without PSX/Lit's
        /// _LeafSnow (7 of its 324 materials carry one; the stage kit's carry it since 12-03), so in snow its limbs were
        /// bare and dark. Each variant's barks and its snow-dress leaves get the kit-plant load (x &lt; 0: drawn only in the
        /// snow dress with SNOW ON EVERY PLANT AND ROCK on, so every other dress is untouched). The far cards are left as
        /// they are (their snow sheets are baked). Live with the row: off puts zero back on what it set.</summary>
        public static void LoadTrees(MeshForest.Variant[] variants)
        {
            if (variants == null) return;
            int n = 0;
            foreach (var v in variants)
            {
                if (v == null) continue;
                if (v.mats != null)
                    for (int i = 0; i < v.mats.Length; i++)
                        if (v.leafSub == null || i >= v.leafSub.Length || !v.leafSub[i]) n += Load(v.mats[i], BarkSnow);
                if (v.leafDress != null && v.leafDress.Length > Seasons.DressSnow) n += Load(v.leafDress[Seasons.DressSnow], LeafSnow);
            }
            if (n > 0) Debug.Log("[SnowHD] city mesh trees: a snow load on " + n + " materials");
        }
        /// <summary>The load on a limb (what faces up from about 35 degrees) and on held leaves / twigs.</summary>
        public static Vector4 BarkSnow = new Vector4(-0.9f, 0.30f, 0.75f, 0.92f), LeafSnow = new Vector4(-0.7f, 0.35f, 0.85f, 0.92f);
        static readonly HashSet<Material> treeLoaded = new HashSet<Material>();
        static int Load(Material m, Vector4 v)
        {
            if (m == null || !m.HasProperty("_LeafSnow") || m.GetVector("_LeafSnow").x != 0f || !treeLoaded.Add(m)) return 0;
#if UNITY_EDITOR
            // a material ASSET in the editor: the load is not saved into it
            bool was = UnityEditor.EditorUtility.IsDirty(m);
            m.SetVector("_LeafSnow", live && trees ? v : Vector4.zero);
            if (!was && UnityEditor.EditorUtility.IsPersistent(m)) UnityEditor.EditorUtility.ClearDirty(m);
#else
            m.SetVector("_LeafSnow", live && trees ? v : Vector4.zero);
#endif
            treeLoads[m] = v;
            return 1;
        }
        static readonly Dictionary<Material, Vector4> treeLoads = new Dictionary<Material, Vector4>();
        static void PushTrees()
        {
            if (treeLoads.Count == 0) return;
            foreach (var kv in treeLoads) if (kv.Key != null) kv.Key.SetVector("_LeafSnow", live && trees ? kv.Value : Vector4.zero);
            foreach (var f in Object.FindObjectsByType<MeshForest>(FindObjectsInactive.Include)) f.RefreshSnowLoad();   // (it draws with copies)
        }

        /// <summary>How many snowy materials wear the pack's snow now (the self-test, the log).</summary>
        public static int Count => made.Count;
    }
}
