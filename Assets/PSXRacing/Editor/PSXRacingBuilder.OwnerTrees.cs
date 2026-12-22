using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE OWNER'S OWN TREE MODELS (trees-1217; "Why am I still seeing 2D tree cards in game on PC? These should
    /// all have been replaced with 3D models?"). Two kits of his (Codex, 2026-12-17), copied into the project by
    /// tools/owner-trees.ps1 with their .meta files and their TextureCredits.txt (gitignored: 470 MB):
    ///   Assets/CharlotteEdgeEvergreens   loblolly pine, eastern red cedar, southern magnolia (the city)
    ///   Assets/MountainConifers          hemlock, white pine, red spruce, Fraser fir, two snags (the stages)
    /// Both kits have one contract: three levels (about 6,400 / 2,600 / 1,300 triangles), bark in slot 0 and leaf in
    /// slot 1, the origin at grade with half a metre of trunk below it, 4,096 leaf atlases (read here at 2,048:
    /// 300 texels a metre, the size the pack beeches beside them have).
    ///
    /// THE CITY (<see cref="CTEvergreens"/>, <see cref="CTRows"/>): the eight forms join the city kit; and after
    /// them the cheap copies that stand where the crossed cards stood ("_row": a tree whose nearest level is its
    /// second one, for the rows behind a wood's edge and the trees deep in a wood) and the edge's brush ("_brush":
    /// the young magnolia drawn low and wide, a broad-leaved evergreen shrub). CityMeshTrees picks them by name.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        internal const string EvergreenDir = "Assets/CharlotteEdgeEvergreens";
        internal static readonly string[] EvergreenForms =
        {
            "LoblollyPine_Mature", "LoblollyPine_Edge", "LoblollyPine_Young",
            "EasternRedCedar_Mature", "EasternRedCedar_Edge", "EasternRedCedar_Young",
            "SouthernMagnolia_Mature", "SouthernMagnolia_Young",
        };
        const int OwnerTreeTexels = 2048;

        static bool HasOwnerTree(string dir, string form) => AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/Models/" + form + ".fbx") != null;

        /// <summary>A material of one of the owner's tree kits, under the same rules as the pack trees' (NMLitMat).</summary>
        static Material OwnerTreeMat(string name, string dir, string stem, bool leaves, Color tint)
        {
            foreach (var s in new[] { stem + "_overhaul1_hd", stem + "_overhaul1_hd_normal" })
            {
                string p = dir + "/Textures/" + s + ".png";
                if (!(AssetImporter.GetAtPath(p) is TextureImporter imp) || imp.maxTextureSize <= OwnerTreeTexels) continue;
                imp.maxTextureSize = OwnerTreeTexels;
                foreach (var pf in new[] { "Standalone", "Android", "WebGL" })
                {
                    var ps = imp.GetPlatformTextureSettings(pf);
                    if (ps.overridden && ps.maxTextureSize > OwnerTreeTexels) { ps.maxTextureSize = OwnerTreeTexels; imp.SetPlatformTextureSettings(ps); }
                }
                imp.SaveAndReimport();
            }
            return NMLitMat(name, dir + "/Textures", stem + "_overhaul1_hd", stem + "_overhaul1_hd_normal", null, leaves, tint);
        }

        /// <summary>One form of an owner's kit, stood on its ORIGIN (grade; LoadVariant stands a tree on its bark's low end,
        /// which here is the half metre under the ground).</summary>
        static MeshForest.Variant LoadOwnerTree(string dir, string form, Material bark, Material leaf)
        {
            var v = LoadVariant(dir + "/Models", form, bark, ".fbx");
            if (v == null) return null;
            var o = v.pre.MultiplyPoint3x4(Vector3.zero);
            v.pre = Matrix4x4.Translate(-o) * v.pre;
            v.height = Mathf.Max(0.3f, v.height - o.y);
            v.leafDress = new[] { leaf, leaf, leaf, leaf, leaf };   // (evergreen: no fall recolour, no bare winter)
            return v;
        }

        // ---- the city ------------------------------------------------------
        /// <summary>The leaf tints that set the new trees beside the kit's dark evergreens (PSX_CITY_TINT_LOBLOLLY / _CEDAR / _MAGNOLIA=r,g,b).</summary>
        static Color EvergreenTint(string sp) =>
            sp == "LoblollyPine" ? EnvColor("PSX_CITY_TINT_LOBLOLLY", new Color(0.70f, 0.72f, 0.66f)) :
            sp == "EasternRedCedar" ? EnvColor("PSX_CITY_TINT_CEDAR", new Color(0.70f, 0.72f, 0.68f)) :
                                      EnvColor("PSX_CITY_TINT_MAGNOLIA", new Color(0.74f, 0.76f, 0.70f));

        /// <summary>The city's evergreens into the city kit, under the owner's kit's names (CityMeshTrees picks them by name).
        /// (pines-1217) DEFAULT: the loblolly and the red cedar are the bought pines and firs the mountain stages wear
        /// (<see cref="CTPackEvergreens"/>; the owner's read as near-black lumpy columns in PC129), the magnolia the owner's.
        /// PSX_CITY_EVERGREENS=own: all eight of the owner's forms (PC129); =0: none (the pack pine stand-ins, PC128).
        /// False when neither set of files is in the project (the kit is then as before).</summary>
        static bool CTEvergreens(List<MeshForest.Variant> list, List<string> names, List<CityTreeKit.Role> roles, List<byte> groups)
        {
            var mode = System.Environment.GetEnvironmentVariable("PSX_CITY_EVERGREENS");
            if (mode == "0") return false;
            int n = mode == "own" ? 0 : CTPackEvergreens(list, names, roles, groups);
            // (codextrees-1217) the owner's forms are added below only where no pack form stands (the per-form list CityOwnForms)
            if (!HasOwnerTree(EvergreenDir, EvergreenForms[0]))
            {
                Log("City tree kit: no " + EvergreenDir + " (tools/owner-trees.ps1) - no owner's evergreen models");
                return n > 0;
            }
            foreach (var form in EvergreenForms)
            {
                if (names.Contains(form)) continue;
                string sp = form.Substring(0, form.IndexOf('_'));
                // (plants-1217) the mature and edge loblolly wear their own plate bark when Codex's delivery has it
                string barkStem = (form == "LoblollyPine_Mature" || form == "LoblollyPine_Edge") && AssetDatabase.LoadAssetAtPath<Texture2D>(EvergreenDir + "/Textures/LoblollyPineMature_Bark_overhaul1_hd.png") != null ? "LoblollyPineMature_Bark" : sp + "_Bark";
                var bark = OwnerTreeMat("CE_" + barkStem, EvergreenDir, barkStem, false, Color.white);
                var leaf = OwnerTreeMat("CE_" + sp + "_Leaf", EvergreenDir, sp + (sp == "SouthernMagnolia" ? "_Evergreen" : "_Needles"), true, EvergreenTint(sp));
                if (sp != "SouthernMagnolia") NeedleShade(leaf);
                EvergreenVivid(leaf);
                var v = LoadOwnerTree(EvergreenDir, form, bark, leaf);
                if (v == null) continue;
                list.Add(v); names.Add(form); roles.Add(CityTreeKit.Role.Pine); groups.Add(0); n++;
            }
            Log($"City tree kit: {n} evergreen forms in all (mode {(mode == "own" ? "own" : "pack")})");
            return n > 0;
        }

        /// <summary>(codextrees-1217) THE CITY'S PER-FORM CHOICE: the forms drawn with the owner's (Codex's) models; every other loblolly and
        /// cedar form is the bought pine or fir. PSX_CITY_OWN_FORMS = a comma list of the kit's form names ("all" = every one); the default
        /// is CityOwnDefault, set by picture. The magnolia has no pack form: it is always the owner's.</summary>
        internal const string CityOwnDefault = "SouthernMagnolia_Mature,SouthernMagnolia_Young";
        static bool CityOwnForm(string form)
        {
            var e = System.Environment.GetEnvironmentVariable("PSX_CITY_OWN_FORMS");
            e = string.IsNullOrEmpty(e) ? CityOwnDefault : e.Replace(" ", "");
            return e == "all" || System.Array.IndexOf(e.Split(','), form) >= 0;
        }

        /// <summary>(pines-1217) THE BOUGHT PINES AND FIRS AS THE CITY'S LOBLOLLY AND RED CEDAR, under the owner's kit's names.
        /// A loblolly: a tall bare red-brown bole, a high open rounded crown -> the Scots-type pack pines the stages' white pine
        /// wears (08 mature, 07 edge, the 00_C sapling young); bark the pack's own orange-brown sheets, a little dulled. A red
        /// cedar: a dense narrow dark cone -> the pack's Fraser fir forms (03 medium mature and edge, 02 small young), needles a
        /// duller olive. Needles at the city pine's light match (PSX_CITY_PINE_TINT) and the stages' own shade (NeedleShade).
        /// Env: PSX_CITY_LOB_BARK, PSX_CITY_CEDAR_TINT = r,g,b. Returns the forms added (0 = files not staged).</summary>
        static int CTPackEvergreens(List<MeshForest.Variant> list, List<string> names, List<CityTreeKit.Role> roles, List<byte> groups)
        {
            bool pines = AssetDatabase.LoadAssetAtPath<GameObject>(PineDir + "/Forest_pine_08.FBX") != null;
            bool firs = AssetDatabase.LoadAssetAtPath<GameObject>(FirDir + "/Fir_03_Medium.FBX") != null;
            if (!pines) { Log("City tree kit: no " + PineDir + " - the owner's loblolly"); }
            if (!firs) { Log("City tree kit: no " + FirDir + " - the owner's red cedar"); }
            var pineNeedles = NMLitMat("NM_City_Lob_Needles", PineDir, "T_Pine_atlas_01_BC", "T_Pine_atlas_01_N", null, true, CityPineTint());
            NeedleShade(pineNeedles); EvergreenVivid(pineNeedles);
            var cedarNeedles = NMLitMat("NM_City_Cedar_Needles", FirDir, "T_Fir_leaves_BC_T", "T_Fir_leaves_N", null, true,
                                        EnvColor("PSX_CITY_CEDAR_TINT", new Color(0.84f, 0.90f, 0.74f)));
            NeedleShade(cedarNeedles); EvergreenVivid(cedarNeedles);
            var forms = new (string name, string dir, string stem)[]
            {
                ("LoblollyPine_Mature", PineDir, "Forest_pine_08"), ("LoblollyPine_Edge", PineDir, "Forest_pine_07"), ("LoblollyPine_Young", PineDir, "Forest_pine_tree_00_C"),
                ("EasternRedCedar_Mature", FirDir, "Fir_03_Medium"), ("EasternRedCedar_Edge", FirDir, "Fir_03_Medium"), ("EasternRedCedar_Young", FirDir, "Fir_02_Small"),
            };
            int n = 0;
            foreach (var f in forms)
            {
                bool pine = f.dir == PineDir;
                if (pine ? !pines : !firs) continue;
                if (CityOwnForm(f.name)) continue;   // (codextrees-1217) this form is the owner's
                if (list.Count >= 127) break;   // (the gpu cull's chunk masks hold 128 species)
                Material BarkOf(string stem) => pine
                    ? NMLitMat("NM_City_Lob_" + stem, PineDir, stem + "_BC", stem + "_N", null, false, EnvColor("PSX_CITY_LOB_BARK", new Color(0.74f, 0.64f, 0.58f)))
                    : NMLitMat("NM_City_Cedar_" + stem, FirDir, stem + "_BC", stem + "_N", null, false, new Color(0.80f, 0.70f, 0.64f));
                var v = LoadVariant(f.dir, f.stem, BarkOf(pine ? PineTrunkFor(f.stem) : "T_Fir_bark_01"), ".FBX", 0);
                if (v == null) continue;
                // COST: no heavier near than the owner's forms it replaces (about 6,400 triangles): a heavier first level is skipped
                if (Tris(v.lods[0]) > EnvF(pine ? "PSX_CITY_EVERGREEN_MAXTRIS" : "PSX_CITY_CEDAR_MAXTRIS", pine ? 7000f : 3000f) && v.lods[1] != v.lods[0])   // (a cedar is dense: its second level near)
                {
                    var v1 = LoadVariant(f.dir, f.stem, BarkOf(pine ? PineTrunkFor(f.stem) : "T_Fir_bark_01"), ".FBX", 1);
                    if (v1 != null) { Log($"City tree kit: {f.stem} level 0 skipped ({Tris(v.lods[0])} tris)"); v = v1; }
                }
                // the needles' submesh and each bark submesh by the FBX's own material names, as the stages' conifers read them
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(f.dir + "/" + f.stem + ".FBX");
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
                if (leafByName >= 0) for (int s = 0; s < subs; s++) v.leafSub[s] = s == leafByName;
                for (int s = 0; s < subs; s++)
                    if (!v.leafSub[s]) v.mats[s] = BarkOf(pine ? PineTrunkFor(f.stem) : FirBarkFor(slot != null && s < slot.Length ? slot[s] : null));
                var nd = pine ? pineNeedles : cedarNeedles;
                v.leafDress = new[] { nd, nd, nd, nd, nd };   // evergreen: the same needles in every dress
                list.Add(v); names.Add(f.name); roles.Add(CityTreeKit.Role.Pine); groups.Add(0); n++;
                Log($"City tree kit: {f.name} = the pack's {f.stem} {v.height:0.0} m, tris {Tris(v.lods[0])}/{Tris(v.lods[1])}/{Tris(v.lods[2])}");
            }
            return n;
        }

        /// <summary>The saturation of the dark evergreens beside them (the pine stand-ins' 0.85), not the beeches' 1.3: by picture at
        /// I-485 the sunlit pines stood out a vivid green over the wood (trees-1217).</summary>
        static void EvergreenVivid(Material m) { var lv = m.GetVector("_LeafVivid"); lv.x = EnvF("PSX_CITY_EVERGREEN_SAT", 0.85f); m.SetVector("_LeafVivid", lv); EditorUtility.SetDirty(m); }

        /// <summary>The trees that take the crossed cards' places, after the far cards are made (they share them).</summary>
        static void CTRows(List<MeshForest.Variant> list, List<string> names, List<CityTreeKit.Role> roles, List<byte> groups)
        {
            int rows = 0, brush = 0;
            void Put(string from, string tag, System.Func<MeshForest.Variant, MeshForest.Variant> make, ref int n)
            {
                int i = names.IndexOf(from);
                if (i < 0 || list.Count >= 127) { Log("WARN: city trees: no " + from + " for a " + tag); return; }
                var c = make(list[i]);
                list.Add(c); names.Add(from + tag); roles.Add(CityTreeKit.Role.Pine); groups.Add(0); n++;
            }
            MeshForest.Variant Copy(MeshForest.Variant v)
            {
                var c = new MeshForest.Variant();
                foreach (var f in typeof(MeshForest.Variant).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)) f.SetValue(c, f.GetValue(v));
                c.lods = (Mesh[])v.lods.Clone();
                return c;
            }
            foreach (var s in new[] { "LoblollyPine_Mature", "LoblollyPine_Edge", "beech_tree_06", "beech_tree_07", "05_Poplar_skan" })
                Put(s, "_row", v => { var c = Copy(v); c.lods[0] = v.lods[1]; c.lods[1] = c.lods[2] = v.lods[2]; return c; }, ref rows);
            foreach (var s in new[] { "SouthernMagnolia_Young", "EasternRedCedar_Young" })
                Put(s, "_brush", v =>
                {
                    var c = Copy(v);
                    // (pines-1217) a pack fir's brush wears its lowest level (Fir_02's second, 1,871 tris, put Uptown's start over PC129's 0.61 M)
                    bool packFir = c.leafDress[0] != null && c.leafDress[0].name.StartsWith("NM_City_Cedar");
                    c.lods = new[] { packFir ? v.lods[2] : v.lods[1], v.lods[2], v.lods[2], null };
                    c.matchLod = null; c.matchDress = null; c.impostorDress = null;
                    bool mag = v.height > 0f && c.leafDress[0] != null && c.leafDress[0].name.Contains("Magnolia");
                    var k = mag ? new Vector3(1.45f, 0.80f, 1.45f) : new Vector3(1.25f, 0.85f, 1.25f);
                    c.pre = Matrix4x4.Scale(k) * v.pre; c.height = v.height * k.y;
                    c.maxDist = 190f; c.thin = 0.55f; c.shadows = false;
                    return c;
                }, ref brush);
            // the brush stands in the wood's own shade at the driver's feet: a lighter leaf than the trees' (the laurel it replaces was a board lit flat)
            foreach (var sp in new[] { "SouthernMagnolia", "EasternRedCedar" })
            {
                int bi = names.IndexOf(sp + "_Young_brush");
                if (bi < 0) continue;
                if (list[bi].leafDress[0] == null || !list[bi].leafDress[0].name.StartsWith("CE_"))
                {
                    // (pines-1217) a pack fir's brush: its own needles, lighter, as the owner's brush is lighter than its tree
                    var pb = NMLitMat("NM_City_Cedar_Brush", FirDir, "T_Fir_leaves_BC_T", "T_Fir_leaves_N", null, true, EnvColor("PSX_CITY_TINT_BRUSH_PACK", new Color(1.02f, 1.08f, 0.88f)));
                    EvergreenVivid(pb);
                    list[bi].leafDress = new[] { pb, pb, pb, pb, pb };
                    continue;
                }
                var bl = OwnerTreeMat("CE_" + sp + "_Brush", EvergreenDir, sp + (sp == "SouthernMagnolia" ? "_Evergreen" : "_Needles"), true, EnvColor("PSX_CITY_TINT_BRUSH", new Color(1.30f, 1.28f, 1.12f)));
                EvergreenVivid(bl);
                list[bi].leafDress = new[] { bl, bl, bl, bl, bl };
            }
            // (plants-1217) Codex's thicket and bramble in the brush's places (PSX_CITY_THICKET=0: the owner's magnolia and cedar brush)
            if (CityThicketOn)
                foreach (var (bn, bramble) in new[] { ("SouthernMagnolia_Young_brush", false), ("EasternRedCedar_Young_brush", true) })
                {
                    int bi = names.IndexOf(bn); if (bi < 0) continue;
                    var nv = CityBrush(bramble); if (nv != null) list[bi] = nv;
                }
            // (verge-1217) Codex's grass for the understory's grass cards (CityMeshTrees.RealVerge), by name only (group 9)
            int verge = 0;
            if (CityVergeOn)
                foreach (var form in CityVergeForms)
                {
                    if (list.Count >= 127) { Log("WARN: city tree kit full: no " + form); break; }
                    var v = CityVerge(form); if (v == null) continue;
                    list.Add(v); names.Add("RP_" + form); roles.Add(CityTreeKit.Role.Shrub); groups.Add(CityVergeGroup); verge++;
                    Log($"City tree kit: RP_{form} {v.height:0.00} m, tris {Tris(v.lods[0])}/{(v.lods[1] != null ? Tris(v.lods[1]) : 0)}/{(v.lods[2] != null ? Tris(v.lods[2]) : 0)}");
                }
            // (verge-1217 round 3) Codex's evergreen shrubs for the single shrubs of lawns, medians and beds (CityMeshTrees.AddBrush)
            if (CityShrubsOn)
                foreach (var form in CityShrubForms)
                {
                    if (list.Count >= 127) { Log("WARN: city tree kit full: no " + form); break; }
                    var v = CityShrub(form); if (v == null) continue;
                    list.Add(v); names.Add("RP_" + form); roles.Add(CityTreeKit.Role.Shrub); groups.Add(CityVergeGroup);
                    Log($"City tree kit: RP_{form} {v.height:0.00} m, tris {Tris(v.lods[0])}");
                }
            Log($"City tree kit: {rows} row trees (their second level nearest) and {brush} brush shrubs in the crossed cards' places; {verge} grass forms (REAL GRASS)");
        }

        // ---- the stages ----------------------------------------------------
        internal const string ConiferDir = "Assets/MountainConifers";
        /// <summary>The species drawn with the owner's round-2 conifers (the rest keep the pack's): PSX_CONIFER_OWNER =
        /// a list of hemlock, pine, spruce, fir, snags. DEFAULT NONE, by picture (12-17, the same sites, the pack's model | his round 2):
        /// his spruce, fir and hemlock read as lumpy columns, black low down, beside the pack's layered boughs, which the stages have worn
        /// since PC89; his white pine and snags were not seen well enough to judge.</summary>
        // (codextrees-1217, by picture in the standing scenes, the pack's | Codex's 11:11 revision, 15/40/100 m, noon and low sun):
        // red spruce and Fraser fir IN (narrow layered spires, fewer triangles than the pack firs); hemlock OUT (not clearly better where it
        // stands, edge form lopsided); white pine OUT (+47 % triangles over Forest_pine_08, and not seen clearly better); snags not judged.
        // (12-17 18:15, the owner on PC130 at Mount Mitchell: "What is wrong with these trees ... They look awful." His edge forms are bare
        // on the road side by our own November brief - a ladder of naked limbs, the needles behind it. NONE again until an all-round edge form lands.)
        const string ConiferOwnerDefault = "none";
        static bool OwnerConiferKey(string key)
        {
            string e = System.Environment.GetEnvironmentVariable("PSX_CONIFER_OWNER");
            e = (string.IsNullOrEmpty(e) ? ConiferOwnerDefault : e).Trim().ToLowerInvariant();
            return System.Array.IndexOf(e.Replace(" ", "").Split(','), key) >= 0;
        }
        static bool OwnerConifer(int s) => OwnerConiferKey(ConiferKeys[s]) && HasOwnerTree(ConiferDir, ConiferSpecies[s] + "_Mature");
        static bool OwnerSnags() => OwnerConiferKey("snags") && HasOwnerTree(ConiferDir, "EasternHemlock_Snag");

        /// <summary>The owner's needles beside the beeches' leaves (PSX_CONIFER_OWNTINT_HEMLOCK / _PINE / _SPRUCE / _FIR=r,g,b).</summary>
        static Color OwnerConiferTint(int s) => EnvColor("PSX_CONIFER_OWNTINT_" + ConiferKeys[s].ToUpperInvariant(),
            s == 0 ? new Color(0.72f, 0.76f, 0.70f) : s == 1 ? new Color(0.80f, 0.86f, 0.80f) : s == 2 ? new Color(0.58f, 0.70f, 0.68f) : new Color(0.72f, 0.78f, 0.72f));

        internal static bool HasPsxLit() { if (psxLit == null) psxLit = Shader.Find("PSX/Lit"); return psxLit != null; }
        /// <summary>The pack conifers' needle materials as the pack's builder writes them (tools: a scene not built again, whose
        /// materials an earlier run of this round overwrote in the sandbox).</summary>
        internal static void RepairPackNeedles()
        {
            for (int s = 0; s < 4; s++)
            {
                string sd = SpeciesDir(s), bc = s == 1 ? "T_Pine_atlas_01_BC" : "T_Fir_leaves_BC_T", n = s == 1 ? "T_Pine_atlas_01_N" : "T_Fir_leaves_N";
                NeedleShade(NMLitMat("NM_Fir_Needles_" + ConiferSpecies[s], sd, bc, n, null, true, ConiferTint(s)));
                NeedleShade(SnowNeedles("NM_Fir_SnowNeedles_" + ConiferSpecies[s], sd, bc, n, ConiferTint(s)));
            }
            NeedleShade(NMLitMat("NM_Fir_Needles_Snag", FirDir, "T_Fir_leaves_BC_T", "T_Fir_leaves_N", null, true, SnagNeedleTint));
            NeedleShade(SnowNeedles("NM_Fir_SnowNeedles_Snag", FirDir, "T_Fir_leaves_BC_T", "T_Fir_leaves_N", SnagNeedleTint));
            AssetDatabase.SaveAssets();
        }

        static int AddOwnerConifer(string form, Material bark, Material leaf, Material snow, List<MeshForest.Variant> list, List<MeshForest.Variant> added, List<string> names)
        {
            if (list.Count >= MeshForest.MaxKinds) { Log("WARN: conifers: no room for " + form + " (" + MeshForest.MaxKinds + " species)"); return -1; }
            var v = LoadOwnerTree(ConiferDir, form, bark, leaf);
            if (v == null) return -1;
            v.leafDress = new[] { leaf, leaf, leaf, leaf, snow };
            v.conifer = true;
            int vi = list.Count;
            list.Add(v); added.Add(v); names.Add("Owner_" + form);
            coniferLeafLow[vi] = LeafLowOf(v); coniferHeight[vi] = v.height;
            Log($"Conifers: the owner's {form} {v.height:0.0} m, lowest needles {coniferLeafLow[vi]:0.0} m, tris {Tris(v.lods[0])}/{Tris(v.lods[1])}/{Tris(v.lods[2])}");
            return vi;
        }

        /// <summary>TOOLS (Trees1217Stage): a standing scene's pack conifer turned into the owner's, in memory, at its own sites.</summary>
        internal static bool SwapConifer(MeshForest.Variant v)
        {
            var lm = v.leafDress != null && v.leafDress.Length > 2 ? v.leafDress[2] : null;
            if (!v.conifer || lm == null || !lm.name.StartsWith("NM_Fir_Needles_")) return false;
            string sp = lm.name.Substring(15), mesh = v.lods[0] != null ? v.lods[0].name.ToLowerInvariant() : "";
            bool snag = sp.EndsWith("Snag");
            if (!snag && System.Array.IndexOf(ConiferSpecies, sp) < 0) return false;
            string form = snag ? (sp == "PineSnag" ? "EasternHemlock_Snag" : "FraserFir_Snag")
                : sp + "_" + (mesh.Contains("plant") || mesh.Contains("small") || mesh.Contains("pine_tree_00") ? "Young" : mesh.Contains("standalone") || mesh.Contains("pine_07") ? "Edge" : "Mature");
            string bs = snag ? form.Replace("_Snag", "Snag") + "_Bark" : sp + "_Bark";
            var leaf = OwnerTreeMat("NM_Fir_Needles_" + sp + "_Own", ConiferDir, snag ? "Dead_Twigs" : sp + "_Needles", true, snag ? Color.white : OwnerConiferTint(System.Array.IndexOf(ConiferSpecies, sp)));
            if (!snag) { NeedleShade(leaf); EvergreenVivid(leaf); }
            var o = LoadOwnerTree(ConiferDir, form, OwnerTreeMat("MC_" + bs, ConiferDir, bs, false, Color.white), leaf);
            if (o == null) return false;
            float k = Mathf.Clamp(v.height / o.height, 0.75f, 1.3f);
            v.lods[0] = o.lods[0]; v.lods[1] = o.lods[1]; v.lods[2] = o.lods[2];
            v.mats = o.mats; v.leafSub = o.leafSub; v.leafDress = o.leafDress;
            v.pre = Matrix4x4.Scale(new Vector3(k, k, k)) * o.pre; v.height = o.height * k;
            return true;
        }

        /// <summary>[young, mature, edge] of one species from the owner's kit. The needles' materials are NM_Fir_Needles_&lt;species&gt;_Own
        /// (the LAB row reads the species off the name; the pack's own materials stay as they are, so a stage not built again keeps its look).</summary>
        static int[] AddOwnerConifers(int s, List<MeshForest.Variant> list, List<MeshForest.Variant> added, List<string> names)
        {
            string sp = ConiferSpecies[s];
            var tint = OwnerConiferTint(s);
            var bark = OwnerTreeMat("MC_" + sp + "_Bark", ConiferDir, sp + "_Bark", false, Color.white);
            var leaf = OwnerTreeMat("NM_Fir_Needles_" + sp + "_Own", ConiferDir, sp + "_Needles", true, tint);
            var snow = SnowNeedles("NM_Fir_SnowNeedles_" + sp + "_Own", ConiferDir + "/Textures", sp + "_Needles_overhaul1_hd", sp + "_Needles_overhaul1_hd_normal", tint);
            NeedleShade(leaf); NeedleShade(snow); EvergreenVivid(leaf); EvergreenVivid(snow);
            var forms = new int[3];
            for (int f = 0; f < 3; f++) forms[f] = AddOwnerConifer(sp + "_" + ConiferForms[f], bark, leaf, snow, list, added, names);
            return forms;
        }

        static void AddOwnerSnags(List<MeshForest.Variant> list, List<MeshForest.Variant> added, List<string> names, out int low, out int high)
        {
            var dead = OwnerTreeMat("NM_Fir_Needles_Snag_Own", ConiferDir, "Dead_Twigs", true, Color.white);
            var snow = SnowNeedles("NM_Fir_SnowNeedles_Snag_Own", ConiferDir + "/Textures", "Dead_Twigs_overhaul1_hd", "Dead_Twigs_overhaul1_hd_normal", Color.white);
            low = AddOwnerConifer("EasternHemlock_Snag", OwnerTreeMat("MC_EasternHemlockSnag_Bark", ConiferDir, "EasternHemlockSnag_Bark", false, Color.white), dead, snow, list, added, names);
            high = AddOwnerConifer("FraserFir_Snag", OwnerTreeMat("MC_FraserFirSnag_Bark", ConiferDir, "FraserFirSnag_Bark", false, Color.white), dead, snow, list, added, names);
        }
    }
}