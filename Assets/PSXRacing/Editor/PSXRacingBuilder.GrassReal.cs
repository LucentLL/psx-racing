using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (grass-1221) GRASS AT REAL SIZE. The owner, 12-21: "Grass still looks low res and extremely large (blades of grass
    /// are feet long and inches wide)". What was measured from the files (handback SP\fleet1221\grass\DONE.md):
    ///   * the CITY LAWN: grass_7_city, ENHANCED 512 px over the ground's 24 m UV unit = 21 px a metre, point-filtered: a
    ///     texel is 4.7 cm, a "blade" stroke 5 cm wide and 25-50 cm long. -> <see cref="CityLawnHD"/> (live LAB "citylawn").
    ///   * the STAGES' GROUND COVER: NatureManufacture's forest grass tufts (native 0.19-0.44 m tall, blades 4-9 mm) were
    ///     planted at 1.5-2.6x (AddGroundCover), and the ledges' and swaps' cover at up to 2.4x: tufts up to 1.1 m with
    ///     blades 1-2.4 cm wide and a metre long. -> <see cref="StageGrassScale"/>: 0.9-1.45x (0.2-0.6 m, the roadside
    ///     rough), a second tuft beside each one so the cover stays closed.
    ///   * the STAGES' MOWN VERGE: the owner's Grass01_BigUV at 1.5 repeats a 9-13 m UV unit = 6-9 m a repeat, blades
    ///     1 cm x 15-18 cm. -> a 4 m repeat (5 mm x 8-10 cm, a mown verge).
    /// Stage changes are baked into the stage scenes: PSX_STAGE_GRASSREAL (default OFF until judged in the game; "1" = on), a scene build.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        // ---- the stages ----
        internal static bool StageGrassReal => System.Environment.GetEnvironmentVariable("PSX_STAGE_GRASSREAL") == "1";   // (OFF until judged in the game)
        /// <summary>The mown verge's repeat (m) with the switch on.</summary>
        static float VergeRepeatM => EnvFG("PSX_STAGE_VERGE_M", 4f);
        /// <summary>The mown verge's repeats per ground UV unit (theme.groundTile m a unit).</summary>
        static float VergeGrassScale => StageGrassReal ? Mathf.Max(1f, theme.groundTile) / VergeRepeatM : 1.5f;
        /// <summary>A forest grass tuft's scale with the switch on: 0.9-1.45 (the pack's 0.19-0.44 m tufts at 0.2-0.6 m).</summary>
        const float GrassTuftS0 = 0.9f, GrassTuftS1 = 1.45f;
        static float EnvFG(string k, float d) =>
            float.TryParse(System.Environment.GetEnvironmentVariable(k) ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : d;

        /// <summary>The kit's forest grass tufts (their variant indices, set as the kit loads its cover).</summary>
        static readonly HashSet<int> nmGrassIdx = new HashSet<int>();
        /// <summary>Whether a kit variant is one of the forest pack's grass tufts.</summary>
        static bool IsNMGrass(MeshTreeKit kit, int vi)
        {
            if (kit == null || kit.variants == null || vi < 0 || vi >= kit.variants.Length) return false;
            if (nmGrassIdx.Contains(vi)) return true;
            var v = kit.variants[vi];
            var m = v != null && v.lods != null && v.lods.Length > 0 ? v.lods[0] : null;
            return m != null && m.name.StartsWith("grass_beech_forest");
        }

        public static int StageGrassCapped, StageGrassExtra;
        /// <summary>The cap over EVERY plant placed (ledges, swaps, banks): a forest grass tuft is never above
        /// <see cref="GrassTuftS1"/>. Runs after every placer, before the instances are written.</summary>
        static void StageGrassScale(MeshTreeKit kit, List<Vector4> inst, List<Vector2> sv)
        {
            if (!StageGrassReal || kit == null) return;
            int n = 0;
            for (int i = 0; i < sv.Count; i++)
            {
                int vi = (int)sv[i].y;
                if (sv[i].x <= GrassTuftS1 || !IsNMGrass(kit, vi)) continue;
                uint h = (uint)Mathf.FloorToInt(inst[i].x * 7.31f) * 73856093u ^ (uint)Mathf.FloorToInt(inst[i].z * 7.31f) * 19349663u;
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                sv[i] = new Vector2(Mathf.Lerp(GrassTuftS0, GrassTuftS1, (h & 1023u) / 1023f), vi);
                n++;
            }
            StageGrassCapped += n;
            Log($"Stage grass at real size (PSX_STAGE_GRASSREAL): {n} forest grass tufts brought to {GrassTuftS0}-{GrassTuftS1}x, {StageGrassExtra} second tufts planted; the mown verge {VergeRepeatM:0.#} m a repeat");
        }

        // ---- the city lawn ----
        internal static bool CityLawnHDOn => System.Environment.GetEnvironmentVariable("PSX_CITY_LAWNHD_BUILD") != "0";
        /// <summary>The lawn's repeat (m) and the patch layer's (an unrelated length, so the two grids never meet).</summary>
        static float LawnRepeatM => EnvFG("PSX_CITY_LAWN_M", 3.25f);
        /// <summary>(round 3) the lawn laid in world space from above (PSX/Lit _GroundWorldUV): the ground meshes' UVs run
        /// stretched in strips. PSX_CITY_LAWN_WORLDUV=1: on (default off).</summary>
        static bool LawnWorldUV => System.Environment.GetEnvironmentVariable("PSX_CITY_LAWN_WORLDUV") == "1";   // (round 3: no visible gain over the mesh UVs in the frames: OFF)
        static float LawnPatchRepeatM => EnvFG("PSX_CITY_LAWN_PATCH_M", 6.7f);
        /// <summary>Linear mean of the ENHANCED city grass over the pack sheet's, per channel (scratch measure 12-21:
        /// 0.108 / 0.144 / 0.050 against 0.083 / 0.108 / 0.035): the colour scale that keeps each dress's tint.</summary>
        static readonly Color LawnMatch = new Color(1.30f, 1.33f, 1.44f).gamma;
        const string LawnSetPath = Root + "/Resources/CityLawnSet.asset";

        /// <summary>The city's grass materials (the fall base, winter, spring, summer; the snow dress is the SNOW work's)
        /// wear the owner's photographed lawn at a 4 m repeat, with its patches at 6.7 m over it; OLD kept in
        /// Resources/CityLawnSet for the LAB row. PC only (the store sheet is not in a phone build): without it the asset
        /// is removed and the lawn stays as before. PSX_CITY_LAWNHD_BUILD=0: not built.</summary>
        static void CityLawnHD()
        {
            var big = AssetDatabase.LoadAssetAtPath<Texture2D>(OEGrassVerge);
            if (!CityLawnHDOn || !PCContent || big == null)
            {
                if (AssetDatabase.LoadAssetAtPath<CityLawnSet>(LawnSetPath) != null) AssetDatabase.DeleteAsset(LawnSetPath);
                Log("City lawn: as before (" + (!CityLawnHDOn ? "PSX_CITY_LAWNHD_BUILD=0" : !PCContent ? "not a PC build" : "no " + OEGrassVerge + ": tools/store-assets.ps1 -Only \"Grass Flowers\"") + ")");
                return;
            }
            LawnSheetSharp();
            var mats = new List<Material>();
            foreach (var d in new[] { "", "_Winter", "_Spring", "_Summer" })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/CityGround" + d + ".mat");
                if (m != null) mats.Add(m);
            }
            int c = mats.Count;
            var s = ScriptableObject.CreateInstance<CityLawnSet>();
            s.mats = mats.ToArray();
            s.oldTex = new Texture[c]; s.newTex = new Texture[c]; s.oldBlendTex = new Texture[c]; s.newBlendTex = new Texture[c]; s.oldHDNormal = new Texture[c];
            s.oldScale = new Vector2[c]; s.newScale = new Vector2[c]; s.oldColor = new Color[c]; s.newColor = new Color[c];
            s.oldBlendParams = new Vector4[c]; s.newBlendParams = new Vector4[c];
            s.oldBlend = new bool[c]; s.newBlend = new bool[c]; s.oldHD = new bool[c];
            float scale = 24f / Mathf.Max(0.5f, LawnRepeatM);
            s.newWorldUV = LawnWorldUV ? 1f / Mathf.Max(0.5f, LawnRepeatM) : 0f;
            var had = AssetDatabase.LoadAssetAtPath<CityLawnSet>(LawnSetPath);
            for (int i = 0; i < c; i++)
            {
                var m = mats[i];
                int hi = had != null && had.mats != null ? System.Array.IndexOf(had.mats, m) : -1;
                if (m.mainTexture == big && hi >= 0)
                {
                    // (built NEW already, the kit not remade: the OLD the last build kept)
                    s.oldTex[i] = had.oldTex[hi]; s.oldScale[i] = had.oldScale[hi]; s.oldColor[i] = had.oldColor[hi];
                    s.oldBlend[i] = had.oldBlend[hi]; s.oldHD[i] = had.oldHD[hi]; s.oldBlendTex[i] = had.oldBlendTex[hi];
                    s.oldBlendParams[i] = had.oldBlendParams[hi]; s.oldHDNormal[i] = had.oldHDNormal[hi];
                }
                else
                {
                    s.oldTex[i] = m.mainTexture; s.oldScale[i] = m.mainTextureScale; s.oldColor[i] = m.color;
                    s.oldBlend[i] = m.IsKeywordEnabled("PSX_GROUNDBLEND"); s.oldHD[i] = m.IsKeywordEnabled("PSX_HD");
                    s.oldBlendTex[i] = m.HasProperty("_BlendTex") ? m.GetTexture("_BlendTex") : null;
                    s.oldBlendParams[i] = m.HasProperty("_BlendParams") ? m.GetVector("_BlendParams") : Vector4.zero;
                    s.oldHDNormal[i] = m.HasProperty("_HDNormal") ? m.GetTexture("_HDNormal") : null;
                }
                // each dress keeps its tint, scaled from the old sheet's mean to the new one's
                var col = s.oldColor[i] * LawnMatch; col.a = s.oldColor[i].a;
                s.newTex[i] = big; s.newScale[i] = new Vector2(scale, scale); s.newColor[i] = col;
                s.newBlend[i] = true; s.newBlendTex[i] = big;
                // x: repeats a metre; y: patch size (m); z: cover; w 1: the one-octave noise (the cheap one)
                s.newBlendParams[i] = new Vector4(1f / LawnPatchRepeatM, 9f, 0.45f, 1f);
                m.mainTexture = big; m.mainTextureScale = s.newScale[i]; m.color = col;
                if (m.HasProperty("_BlendTex")) m.SetTexture("_BlendTex", big);
                if (m.HasProperty("_BlendParams")) m.SetVector("_BlendParams", s.newBlendParams[i]);
                if (m.HasProperty("_BlendTint")) m.SetColor("_BlendTint", Color.white);
                m.EnableKeyword("PSX_GROUNDBLEND");
                if (m.HasProperty("_HDNormal")) m.SetTexture("_HDNormal", null);
                m.DisableKeyword("PSX_HD");
                if (m.HasProperty("_GroundWorldUV")) m.SetFloat("_GroundWorldUV", s.newWorldUV);
                EditorUtility.SetDirty(m);
            }
            if (had != null) AssetDatabase.DeleteAsset(LawnSetPath);
            AssetDatabase.CreateAsset(s, LawnSetPath);
            AssetDatabase.SaveAssets();
            Log($"City lawn: the owner's Grass01_BigUV ({big.width} px) at {LawnRepeatM:0.#} m a repeat on {c} grass materials, patches at {LawnPatchRepeatM:0.#} m; OLD kept in {LawnSetPath} (LAB citylawn)");
        }

        /// <summary>(round 3) The lawn sheet stays sharp near the car: within ~6 m the ground is seen at a grazing angle and
        /// the plain mip choice (the larger of the two footprints) dropped it to a 1-2 cm texel - the "smeared" blotches. The
        /// sheet's import gets anisotropic 16 and trilinear (store meta: default filter, aniso unset). Import settings only.</summary>
        internal static void LawnSheetSharp()
        {
            var imp = AssetImporter.GetAtPath(OEGrassVerge) as TextureImporter;
            if (imp == null) return;
            if (imp.anisoLevel == 16 && imp.filterMode == FilterMode.Trilinear) return;
            imp.anisoLevel = 16; imp.filterMode = FilterMode.Trilinear;
            imp.SaveAndReimport();
            Log("City lawn: Grass01_BigUV import anisotropic 16, trilinear");
        }

        /// <summary>(the shots) A copy of a city grass material as CityLawnHD builds it, at a given repeat and patch repeat.</summary>
        internal static Material LawnCopy(Material src, float repeatM, float patchM, bool worldUV = false)
        {
            var big = AssetDatabase.LoadAssetAtPath<Texture2D>(OEGrassVerge);
            if (big == null) return null;
            var m = new Material(src) { name = src.name + "_lawn" + repeatM.ToString("0.##") };
            var col = src.color * LawnMatch; col.a = src.color.a;
            m.mainTexture = big; m.mainTextureScale = Vector2.one * (24f / repeatM); m.color = col;
            if (m.HasProperty("_BlendTex")) m.SetTexture("_BlendTex", big);
            if (m.HasProperty("_BlendParams")) m.SetVector("_BlendParams", new Vector4(1f / patchM, 9f, 0.45f, 1f));
            if (m.HasProperty("_BlendTint")) m.SetColor("_BlendTint", Color.white);
            if (patchM > 0f) m.EnableKeyword("PSX_GROUNDBLEND"); else m.DisableKeyword("PSX_GROUNDBLEND");
            if (m.HasProperty("_HDNormal")) m.SetTexture("_HDNormal", null);
            m.DisableKeyword("PSX_HD");
            if (m.HasProperty("_GroundWorldUV")) m.SetFloat("_GroundWorldUV", worldUV ? 1f / repeatM : 0f);
            PSXTexDecode.Stamp(m);
            return m;
        }
    }
}
