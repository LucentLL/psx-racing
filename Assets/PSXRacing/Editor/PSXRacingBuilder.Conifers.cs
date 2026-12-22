using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// MOUNTAIN CONIFERS AS MODELS. The owner, from the driver's seat at dusk (11-27): "I'm still seeing x-shaped
    /// tree cards on PC. Am I missing 3D models for tree types?" Every stage conifer was two crossed cards. The
    /// Codex conifers (round of 11-27) failed on looks and stay out; on 11-30 the owner bought NatureManufacture
    /// "Mountain Trees - Dynamic Nature" (one fir, eight forms, four levels each, a snow atlas). tools/store-assets.ps1
    /// (-Only "Mountain Trees") stages the eight FBX files, the needle atlas (+ normal, + snow) and barks 01 / 02 / 07
    /// into the gitignored Assets/StoreAssets/NMMountain/Trees.
    ///
    /// THE SWITCH (a scene build; since trees-1217 unset = all of them): PSX_CONIFER_MODELS = a comma list of the species to draw as
    /// models - hemlock, pine, spruce, fir, snags - or "all". Empty or "0": every conifer stays crossed cards
    /// exactly as before (the kit is not even loaded). White pine: the Mountain Environment pine (Scots-pine type,
    /// Assets/StoreAssets/NMMountainEnv/Pines, -Only "Mountain Environment"); each species needs only its own pack
    /// staged. The ridge pines (pitch, Table Mountain, Virginia) have no species slot yet. The LAB row "conifers" says what the build has.
    ///
    /// Each conifer site keeps the stream, the trunk, the collider and the card it always had (the card goes to
    /// the chunk's B mesh that MeshForest hides where it draws meshes); the model is picked by real elevation and
    /// the card's own species cell:
    ///   above 1,500 m: the fir cell -> Fraser fir, the two spruce cells -> red spruce;
    ///   1,350-1,500 m: red spruce, the dark spruce cell -> hemlock;
    ///   below: the spruce and fir cells -> hemlock, the dark spruce cell -> white pine (cards);
    ///   a few sites (by hash) a standing snag (Fir_08_Dead): small above 1,500 m (Fraser fir snag), tall below.
    /// The form by the wanted height and the road: a short (understory) tree the young form; within EdgeFormM of
    /// the road the "edge" form (the pack's standalone firs, branched to the ground); otherwise the mature form,
    /// a second mature / edge form picked by hash where the table has one. The pack's firs are round: no turning.
    /// One species shares one atlas, so each species has its own needle tint (spruce lighter and yellower,
    /// hemlock darker). The snow dress (snow lying) wears the green needles a little lighter and cooler (SnowFrost). No fall recolour: the same needles in fall.
    /// The foot is LoadVariant's (the trunk's 2nd percentile, as the NM beeches); Fir_04 / Fir_05 skip their
    /// heaviest level. The far card is each tree's own picture (tree match), as the beeches'.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        internal const string FirDir = "Assets/StoreAssets/NMMountain/Trees";
        /// <summary>The Mountain Environment pines (tools/store-assets.ps1 -Only "Mountain Environment").</summary>
        internal const string PineDir = "Assets/StoreAssets/NMMountainEnv/Pines";
        /// <summary>The tall pine snag: the low (hemlock) snag below 1,500 m when the pines are staged.</summary>
        internal const string PineSnagStem = "Forest_pine_10_dead";
        static string SpeciesDir(int s) => s == 1 ? PineDir : FirDir;
        /// <summary>The pines' bark (each tree's own baked trunk sheet) tint: env PSX_CONIFER_PINEBARK=r,g,b.</summary>
        /// (Default: red cut, blue kept: the trunk sheets are grey-brown with an orange Scots-pine upper bole; eastern
        /// white pine is dark grey-brown.)
        static Color PineBarkTint() => EnvColor("PSX_CONIFER_PINEBARK", new Color(0.82f, 0.88f, 1.0f));
        static Color EnvColor(string key, Color d)
        {
            var env = System.Environment.GetEnvironmentVariable(key);
            if (string.IsNullOrEmpty(env)) return d;
            var p = env.Split(',');
            var ci = System.Globalization.CultureInfo.InvariantCulture; var ns = System.Globalization.NumberStyles.Float;
            if (p.Length == 3 && float.TryParse(p[0], ns, ci, out float r) && float.TryParse(p[1], ns, ci, out float g) && float.TryParse(p[2], ns, ci, out float b))
                return new Color(r, g, b);
            return d;
        }
        /// <summary>A pine's trunk sheet: Forest_pine_tree_00_x -> trunk 01, Forest_pine_NN(_dead) -> trunk NN.</summary>
        static string PineTrunkFor(string stem)
        {
            if (stem.StartsWith("Forest_pine_tree_")) return "T_Pine_trunk_01";
            string n = stem.Substring("Forest_pine_".Length, 2);
            return "T_Pine_trunk_" + n;
        }
        /// <summary>Within this many metres of the road's centre a conifer stands as its edge form.</summary>
        const float EdgeFormM = 28f;
        /// <summary>The share of conifer sites that are standing snags.</summary>
        const float ConiferSnagShare = 0.06f;

        internal static readonly string[] ConiferSpecies = { "EasternHemlock", "EasternWhitePine", "RedSpruce", "FraserFir" };
        static readonly string[] ConiferKeys = { "hemlock", "pine", "spruce", "fir" };
        internal static readonly string[] ConiferForms = { "Young", "Mature", "Edge" };

        /// <summary>THE FORM TABLE: species (hemlock, pine, spruce, fir) x form (young, mature, edge) -> the pack's FBX
        /// stems (the first by default, the second by hash). Null: no stand-in (stays cards).</summary>
        internal static readonly string[][][] FirForms =
        {
            new[] { new[] { "Fir_02_Small" }, new[] { "Fir_07_Forest", "Fir_04_Standalone" }, new[] { "Fir_04_Standalone" } },
            new[] { new[] { "Forest_pine_tree_00_C", "Forest_pine_tree_00_B" }, new[] { "Forest_pine_08", "Forest_pine_09" }, new[] { "Forest_pine_07" } },
            new[] { new[] { "Fir_02_Small" }, new[] { "Fir_06_Forest", "Fir_07_Forest" }, new[] { "Fir_05_Standalone", "Fir_04_Standalone" } },
            new[] { new[] { "Fir_01_Plant" }, new[] { "Fir_03_Medium" }, new[] { "Fir_03_Medium" } },
        };
        internal const string SnagStem = "Fir_08_Dead";

        /// <summary>The needle tint per species (multiplies the pack atlas, before PSX/Lit's leaf gain). Env
        /// PSX_CONIFER_TINT_&lt;KEY&gt;=r,g,b overrides one for a look test.</summary>
        static Color ConiferTint(int s)
        {
            Color c = s == 0 ? new Color(0.80f, 0.84f, 0.80f)      // hemlock: darker
                    : s == 2 ? new Color(1.04f, 1.05f, 0.88f)      // red spruce: lighter, yellower
                    : s == 3 ? new Color(0.94f, 0.98f, 1.00f)      // Fraser fir: the pack's fir, a touch cool
                    : s == 1 ? new Color(0.86f, 0.98f, 1.04f)      // white pine: soft blue-green
                    : Color.white;
            // (trees 12-01b) THE EVERGREEN'S OWN GREEN, never teal: the owner's winter frames read every fir one bright
            // teal (the blue sky on a blue-green needle, nothing shading it). The needles x(0.92, 0.92, 0.80): a little
            // darker, the blue out (measured on Mount Mitchell in winter, ConiferShots LightMatch).
            c = new Color(c.r * NeedleGreen.r, c.g * NeedleGreen.g, c.b * NeedleGreen.b, 1f);
            var env = System.Environment.GetEnvironmentVariable("PSX_CONIFER_TINT_" + ConiferKeys[s].ToUpperInvariant());
            if (!string.IsNullOrEmpty(env))
            {
                var p = env.Split(',');
                if (p.Length == 3 && float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r)
                    && float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float g)
                    && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float b))
                    c = new Color(r, g, b);
            }
            return c;
        }
        static readonly Color NeedleGreen = new Color(0.92f, 0.92f, 0.80f);
        static readonly Color SnagNeedleTint =new Color(0.78f, 0.64f, 0.50f);
        /// <summary>THE SNOW DRESS: the green needles, a little lighter and cooler (frost). The pack's snow atlas
        /// (T_Fir_snow_leaves_BC_T) is every spray rimed white (55 % of its texels over 170 in every channel): through
        /// PSX/Lit's leaf gain the firs read pale grey (proof\snow) and dimmed to 0.7 olive (proof\snow2); the crossed
        /// cards' winter is dark green with white tops, which the pack draws only by its own shader's up-facing blend.</summary>
        static Color SnowFrost(Color c) => new Color(c.r * 1.10f, c.g * 1.16f, c.b * 1.26f, 1f);

        /// <summary>(trees 12-01) SNOW ON THE MODELS. The owner's PC89 frame: the conifer models stood plain green in a
        /// snowy wood while the cards and the ground carried snow. Now the snow dress's needles wear PSX/Lit's _LeafSnow:
        /// what faces the sky white, fading to the needles' own green under the boughs (x the load, y..z the band of the
        /// needle's normal.y it fades over, w the snow's albedo). PSX_CONIFER_SNOW="x,y,z,w" overrides; "0" = the old
        /// frosted green (SnowFrost). Only the snow dress's materials carry it: every other dress, species and user of
        /// the shader reads 0 and skips the term.</summary>
        internal static Vector4 ConiferSnow
        {
            get
            {
                var e = System.Environment.GetEnvironmentVariable("PSX_CONIFER_SNOW");
                if (e != null && e.Trim() == "0") return Vector4.zero;
                var v = LeafSnowDefault;
                if (!string.IsNullOrEmpty(e))
                {
                    var p = e.Split(',');
                    for (int i = 0; i < 4 && i < p.Length; i++)
                        if (float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) v[i] = f;
                }
                return v;
            }
        }
        internal static readonly Vector4 LeafSnowDefault = new Vector4(1f, 0.25f, 0.60f, 0.62f);

        /// <summary>(trees 12-01b) A CONIFER'S OWN SHADE (PSX/Lit _NeedleShade): its needles shade their own cone - the
        /// core, the undersides, the low tiers - in every dress (the owner, winter: the firs "very bright", lit evenly
        /// top to bottom once the beeches round them were bare). PSX_NEEDLE_SHADE = the strength (default 1; 0 = off).</summary>
        internal static float NeedleShadeK => EnvF("PSX_NEEDLE_SHADE", 1f);
        static void NeedleShade(Material m)
        {
            if (m == null || !m.HasProperty("_NeedleShade")) return;
            m.SetVector("_NeedleShade", new Vector4(NeedleShadeK, 0f, 0f, 0f));
            EditorUtility.SetDirty(m);
        }

        /// <summary>The snow dress's needles of one species: the snow on what faces up (or the old frost when off).</summary>
        static Material SnowNeedles(string name, string dir, string bc, string n, Color tint)
        {
            var sn = ConiferSnow;
            var m = NMLitMat(name, dir, bc, n, null, true, sn.x > 0f ? tint : SnowFrost(tint));
            m.SetVector("_LeafSnow", sn);
            EditorUtility.SetDirty(m);
            return m;
        }

        const string ConiferModelsDefault = "hemlock,pine,spruce,fir,snags";
        /// <summary>The switch as the builder reads it: which species (0..3) and the snags.</summary>
        internal static bool[] ConiferModelsWanted(out bool snags)
        {
            snags = false;
            var want = new bool[4];
            // (trees-1217: ON unless the switch says otherwise - a scene pass that forgot it planted crossed cards)
            string env = (System.Environment.GetEnvironmentVariable("PSX_CONIFER_MODELS") ?? ConiferModelsDefault).Trim().ToLowerInvariant();
            if (env.Length == 0 || env == "0" || env == "off") return want;
            foreach (var part in env.Split(','))
            {
                string p = part.Trim();
                if (p == "all" || p == "1" || p == "on") { for (int i = 0; i < 4; i++) want[i] = true; snags = true; continue; }
                if (p == "snags" || p == "snag") { snags = true; continue; }
                for (int i = 0; i < 4; i++) if (p == ConiferKeys[i]) want[i] = true;
            }
            return want;
        }

        /// <summary>The bark stem for one of the pack's FBX bark materials: each .mat's main texture (read from the
        /// pack: M_Fir_Bark_01 / _01_06 / _03_01 -> bark 01; M_Fir_Bark_02 / _04_02 -> bark 02), and the dead fir's
        /// dead branches (M_Fir_Bark_02_07) the grey dead wood 07.</summary>
        static string FirBarkFor(string fbxMat)
        {
            string n = (fbxMat ?? "").ToLowerInvariant();
            if (n.Contains("dead")) return "T_Fir_bark_07";
            if (n.Contains("02")) return "T_Fir_bark_02";
            return "T_Fir_bark_01";
        }

        /// <summary>The conifer variants into the kit's list (after every other plant: no existing index moves).
        /// Returns the new variants for the tree-match pass, or null when the switch is off or the files are missing.</summary>
        static List<MeshForest.Variant> AddConiferVariants(MeshTreeKit kit, List<MeshForest.Variant> list)
        {
            kit.conifer = new int[4][];
            kit.coniferSnag = new int[2] { -1, -1 };
            coniferLeafLow.Clear(); coniferHeight.Clear(); coniferSunk = 0; coniferBuried = 0; coniferResunkDropped = 0;
            var want = ConiferModelsWanted(out bool snags);
            bool any = snags; foreach (var w in want) any |= w;
            if (!any) return null;
            // THE FILES, PER SPECIES: the firs (Mountain Trees) and the pines (Mountain Environment) are staged apart
            bool firs = AssetDatabase.LoadAssetAtPath<GameObject>(FirDir + "/Fir_03_Medium.FBX") != null;
            bool pines = AssetDatabase.LoadAssetAtPath<GameObject>(PineDir + "/Forest_pine_08.FBX") != null;
            if (!firs) Log("WARN: PSX_CONIFER_MODELS: " + FirDir + " has no firs (tools/store-assets.ps1 -Only \"Mountain Trees\") - hemlock, spruce, fir and the fir snag stay cards");
            if (!pines && want[1]) Log("WARN: PSX_CONIFER_MODELS: " + PineDir + " has no pines (tools/store-assets.ps1 -Only \"Mountain Environment\") - white pine stays cards");
            bool own = OwnerConifer(0) || OwnerConifer(1) || OwnerConifer(2) || OwnerConifer(3);
            if (!firs && !pines && !own) return null;
            var added = new List<MeshForest.Variant>();
            var names = new List<string>();
            var have = new Dictionary<string, int>();
            var barkMats = new Dictionary<string, Material>();
            Material Bark(string dir, string stem)
            {
                if (!barkMats.TryGetValue(stem, out var m))
                    barkMats[stem] = m = NMLitMat("NM_" + stem, dir, stem + "_BC", stem + "_N", null, false, dir == PineDir ? PineBarkTint() : Color.white);
                return m;
            }
            // the gpu cull's chunk masks hold MeshForest.MaxKinds species
            int Load(string key, string dir, string stem, Material needles, Material snow)
            {
                string id = key + "_" + stem;
                if (have.TryGetValue(id, out int got)) return got;
                if (list.Count >= MeshForest.MaxKinds) { Log("WARN: conifers: no room for " + id + " (" + MeshForest.MaxKinds + " species)"); return -1; }
                // Fir_04 / Fir_05 (15,900 / 15,640 tris at LOD0): their heaviest level skipped
                int skip = stem.Contains("Standalone") ? 1 : 0;
                bool pine = dir == PineDir;
                var v = LoadVariant(dir, stem, pine ? Bark(dir, PineTrunkFor(stem)) : Bark(dir, "T_Fir_bark_01"), ".FBX", skip);
                if (v == null) return -1;
                // THE SUBMESHES BY THE FBX'S OWN MATERIAL NAMES (three on the big firs: trunk bark, branch bark, needles)
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/" + stem + ".FBX");
                string[] slot = null;
                foreach (var mf in asset.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh == v.lods[0])
                    {
                        var mr = mf.GetComponent<MeshRenderer>();
                        if (mr != null) { var sm = mr.sharedMaterials; slot = new string[sm.Length]; for (int i = 0; i < sm.Length; i++) slot[i] = sm[i] != null ? sm[i].name : null; }
                    }
                int subs = v.mats.Length, leafByName = -1;
                if (slot != null && slot.Length == subs)
                    for (int s = 0; s < subs; s++) if (slot[s] != null && slot[s].ToLowerInvariant().Contains("leaves")) leafByName = s;
                int leafGeo = System.Array.IndexOf(v.leafSub, true);
                if (leafByName >= 0 && leafByName != leafGeo)
                {
                    Log($"WARN: conifers: {stem} leaves by name = submesh {leafByName}, by geometry {leafGeo}: the name wins");
                    for (int s = 0; s < subs; s++) v.leafSub[s] = s == leafByName;
                }
                var barkNames = new List<string>();
                for (int s = 0; s < subs; s++)
                {
                    if (v.leafSub[s]) { barkNames.Add("needles"); continue; }
                    string fbxMat = slot != null && s < slot.Length ? slot[s] : null;
                    string bs = pine ? PineTrunkFor(stem) : fbxMat != null ? FirBarkFor(fbxMat) : (stem.Contains("Standalone") || stem.Contains("Dead") ? "T_Fir_bark_02" : "T_Fir_bark_01");
                    v.mats[s] = Bark(dir, bs);
                    barkNames.Add((fbxMat ?? "?") + "->" + bs);
                }
                // EVERGREEN: the needles in winter, spring, summer and fall (no recolour); the snow needles in the
                // SNOW dress (4: snow lying on the ground)
                v.leafDress = new[] { needles, needles, needles, needles, snow };
                v.conifer = true;
                int vi = list.Count;
                list.Add(v); added.Add(v); names.Add(id); have[id] = vi;
                coniferLeafLow[vi] = LeafLowOf(v); coniferHeight[vi] = v.height;
                Log($"Conifers: {id} {v.height:0.0} m{(skip > 0 ? " (LOD0 skipped)" : "")}, submeshes [{string.Join(", ", barkNames)}]");
                return vi;
            }
            for (int s = 0; s < 4; s++)
            {
                if (!want[s]) continue;
                if (OwnerConifer(s)) { kit.conifer[s] = AddOwnerConifers(s, list, added, names); continue; }
                if (FirForms[s] == null) { Log($"Conifers: {ConiferSpecies[s]} has no stand-in in the owned packs - stays cards"); continue; }
                if (s == 1 ? !pines : !firs) continue;
                var tint = ConiferTint(s);
                string sdir = SpeciesDir(s);
                // (the material keeps the NM_Fir_Needles_<Species> name for every species: the LAB row and the shots read the species off it)
                var needles = s == 1 ? NMLitMat("NM_Fir_Needles_" + ConiferSpecies[s], sdir, "T_Pine_atlas_01_BC", "T_Pine_atlas_01_N", null, true, tint)
                                     : NMLitMat("NM_Fir_Needles_" + ConiferSpecies[s], sdir, "T_Fir_leaves_BC_T", "T_Fir_leaves_N", null, true, tint);
                // (trees 12-01: the pine too - the snow is the shader's, not an atlas)
                var snow = s == 1 ? SnowNeedles("NM_Fir_SnowNeedles_" + ConiferSpecies[s], sdir, "T_Pine_atlas_01_BC", "T_Pine_atlas_01_N", tint)
                                  : SnowNeedles("NM_Fir_SnowNeedles_" + ConiferSpecies[s], sdir, "T_Fir_leaves_BC_T", "T_Fir_leaves_N", tint);
                // [young, mature, edge, young alt, mature alt, edge alt]
                var forms = new int[6] { -1, -1, -1, -1, -1, -1 };
                for (int f = 0; f < 3; f++)
                    for (int a = 0; a < FirForms[s][f].Length && a < 2; a++)
                        forms[f + 3 * a] = Load(ConiferSpecies[s], sdir, FirForms[s][f][a], needles, snow);
                NeedleShade(needles); NeedleShade(snow);
                kit.conifer[s] = forms;
            }
            if (snags)
            {
                int sv = -1, pv = -1;
                if (OwnerSnags()) AddOwnerSnags(list, added, names, out pv, out sv);
                else if (firs)
                {
                    var dead = NMLitMat("NM_Fir_Needles_Snag", FirDir, "T_Fir_leaves_BC_T", "T_Fir_leaves_N", null, true, SnagNeedleTint);
                    var deadSnow = SnowNeedles("NM_Fir_SnowNeedles_Snag", FirDir, "T_Fir_leaves_BC_T", "T_Fir_leaves_N", SnagNeedleTint);
                    NeedleShade(dead); NeedleShade(deadSnow);
                    sv = Load("Snag", FirDir, SnagStem, dead, deadSnow);
                }
                // the tall pine snag (24.5 m) for the low (hemlock) snag, when the pines are staged and wanted
                if (pv < 0 && pines && want[1])
                {
                    var pdead = NMLitMat("NM_Fir_Needles_PineSnag", PineDir, "T_Pine_atlas_01_BC", "T_Pine_atlas_01_N", null, true, SnagNeedleTint);
                    pv = Load("PineSnag", PineDir, PineSnagStem, pdead, SnowNeedles("NM_Fir_SnowNeedles_PineSnag", PineDir, "T_Pine_atlas_01_BC", "T_Pine_atlas_01_N", SnagNeedleTint));
                }
                kit.coniferSnag[0] = pv >= 0 ? pv : sv; kit.coniferSnag[1] = sv >= 0 ? sv : pv;
            }
            Log($"Conifers as models (PSX_CONIFER_MODELS={System.Environment.GetEnvironmentVariable("PSX_CONIFER_MODELS")}): {added.Count} forms " +
                $"({string.Join(", ", names)}), {list.Count} species in the forest.");
            coniferNames = names;
            return added.Count > 0 ? added : null;
        }

        static List<string> coniferNames;

        /// <summary>Each conifer model's lowest needle over its foot (m, at scale 1), by variant index.</summary>
        static readonly Dictionary<int, float> coniferLeafLow = new Dictionary<int, float>();
        /// <summary>Each conifer model's height (m, at scale 1), by variant index.</summary>
        static readonly Dictionary<int, float> coniferHeight = new Dictionary<int, float>();
        internal static int coniferSunk, coniferBuried;
        /// <summary>The margin under the lowest ground round the trunk (the lattice against the ground's collider).</summary>
        const float ConiferFootMargin = 0.1f;

        /// <summary>NO FLOATING TREES (owner): the root flare of a conifer model at or under the lowest ground within
        /// 0.6 m x scale of its trunk (eight directions and the centre, on the stage lattice), less a margin. False
        /// when the uphill ground would then stand over its lowest needles by more than 30 % of its height (0.3 to 1.5 m): the site is skipped.</summary>
        static bool ConiferFoot(int vi, float x, float z, float sc, ref float y)
        {
            float r = 0.6f * sc, lo = StageLatticeY(x, z), hi = lo;
            for (int a = 0; a < 8; a++)
            {
                float an = a * Mathf.PI * 0.25f;
                float g = StageLatticeY(x + Mathf.Cos(an) * r, z + Mathf.Sin(an) * r);
                lo = Mathf.Min(lo, g); hi = Mathf.Max(hi, g);
            }
            float need = lo - ConiferFootMargin;
            if (y > need) { y = need; coniferSunk++; }
            // (coordinator 11-30) the skirt of a young conifer rests on a slope: the uphill ground may stand over the
            // lowest needles by 30 % of the tree's height (0.3 m at least, 1.5 m at most). At a flat 0.3 m, 825 of
            // 6,994 sites on Beech Gap were skipped (the young firs on slopes: 247 -> 7).
            float allow = Mathf.Clamp((coniferHeight.TryGetValue(vi, out float ht) ? ht : 0f) * sc * 0.3f, 0.3f, 1.5f);
            if (coniferLeafLow.TryGetValue(vi, out float leaf) && hi - y > leaf * sc + allow) { coniferBuried++; return false; }
            return true;
        }

        static float LeafLowOf(MeshForest.Variant v)
        {
            int leaf = System.Array.IndexOf(v.leafSub, true);
            if (leaf < 0 || !TreeKit.Read(v.lods[0], leaf, out var vs, out var ts)) return 0f;
            float lo = float.MaxValue;
            foreach (int i in ts) lo = Mathf.Min(lo, v.pre.MultiplyPoint3x4(vs[i]).y);
            return lo == float.MaxValue ? 0f : Mathf.Max(0f, lo);
        }

        /// <summary>The far cards of the conifer models: each its own LOW mesh, every dress (the beeches' tree match).</summary>
        static void ConiferMatchCards(List<MeshForest.Variant> added)
        {
            if (added == null || added.Count == 0) return;
            int made = TreeMatchKit(added, coniferNames, "stageconifer", added[0].leafDress, true);
            Log($"Conifers: {made} far cards made from their own meshes.");
        }

        /// <summary>The model for a conifer site, or -1 (stays a card). <paramref name="cell"/> is the StageTrees
        /// index (12 spruce, 13 dark spruce, 14 fir); <paramref name="elevM"/> the real elevation; <paramref name="want"/>
        /// the wanted height in the mesh trees' scale.</summary>
        static int PickConifer(MeshTreeKit kit, int cell, float elevM, float want, float roadD, bool young, int hsh, out float scale, out bool edge)
        {
            scale = 1f; edge = false;   // the pack's firs are round: never turned to the road
            if (kit == null || kit.conifer == null) return -1;
            bool high = elevM >= 1500f, mid = elevM >= 1350f;
            // a standing snag, now and then: a Fraser fir snag of 9-12 m up high (its own floor, 0.5), a tall one below
            if (kit.coniferSnag != null && ((hsh >> 3) % 1000) < ConiferSnagShare * 1000f && !young)
            {
                int sv = kit.coniferSnag[high ? 1 : 0];
                if (sv >= 0)
                {
                    float wantSnag = high ? Mathf.Min(want, 12f) : want;
                    scale = Mathf.Clamp(wantSnag / kit.variants[sv].height, high ? 0.5f : 0.75f, 1.25f);
                    return sv;
                }
            }
            int s = high ? (cell == 14 ? 3 : 2)
                  : mid ? (cell == 13 ? 0 : 2)
                  : (cell == 13 ? 1 : 0);
            var forms = kit.conifer[s];
            if (forms == null) return -1;
            int f = young ? 0 : roadD <= EdgeFormM ? 2 : 1;
            int vi = forms[f];
            if (forms.Length > f + 3 && forms[f + 3] >= 0 && ((hsh >> 11) & 1) == 1) vi = forms[f + 3];
            if (vi < 0) vi = forms[1] >= 0 ? forms[1] : forms[0];
            if (vi < 0) return -1;
            // the species' real size wins over the card's game height: a model scaled by no more than 0.7-1.25
            scale = Mathf.Clamp(want / kit.variants[vi].height, 0.7f, 1.25f);
            edge = f == 2 && OwnerConifer(s);   // (the owner's edge forms are open on the side away from local -X: turned to the road)
            return vi;
        }

        /// <summary>The yaw that turns an edge form's open side (its local -X) toward the road point.</summary>
        static float EdgeYawToward(float x, float z, Vector3 roadPt, float fallback)
        {
            float dx = roadPt.x - x, dz = roadPt.z - z;
            if (dx * dx + dz * dz < 1e-4f) return fallback;
            return Mathf.Atan2(dz, -dx) * Mathf.Rad2Deg;
        }
    }
}
