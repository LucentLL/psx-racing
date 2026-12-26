using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (winter145) THE BEECHES IN WINTER, near and far, stages and Charlotte (Scripts/WinterTrees.cs, LAB row "winterlook"): the leaf
    /// cards' material - bare twigs (tools/bare-twigs.py: the old "bare" sheet still had every leaf's outline, half filled, and read
    /// as dark brown leaves), dull held leaves on the small beech - and two far cards a species, the tree match's own bake of the
    /// same mesh in that leaf, winter and snow, cut to the frame of the far card the scenes and the city kit already hold. No stage
    /// scene, no kit and no city tile is built again.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        const string WinterTreesPath = Root + "/Resources/" + WinterTrees.ResourcePath + ".asset";
        const string WinterTwigStem = "Gen/T_beech_atlas_twigs";
        /// <summary>A stage's beech that keeps its brown leaves (the small one, one tree in 150); every other stands in bare twigs.</summary>
        const string WinterHeld = "beech_tree_01";

        /// <summary>Batch entry: the winter crowns now (PSX_PC_CONTENT=1, with a graphics device: it draws the far cards), exit 0 when
        /// written. Under a minute; no scene is opened or built.</summary>
        public static void BuildWinterTrees()
        {
            int code = 1;
            try { var a = EnsureWinterTrees(true); if (a != null && a.trees.Length >= NMTrees.Length) code = 0; else Debug.LogError("[WinterTrees] not written (PSX_PC_CONTENT=1? store files? -nographics?)"); }
            catch (System.Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        internal static WinterTrees EnsureWinterTrees(bool force = false)
        {
            var have = AssetDatabase.LoadAssetAtPath<WinterTrees>(WinterTreesPath);
            if (!PCContent || AssetDatabase.LoadAssetAtPath<GameObject>(NMTreeDir + "/" + NMTrees[0].tree + ".FBX") == null || FindTex(NMDir, WinterTwigStem) == null)
            {
                if (have != null) { AssetDatabase.DeleteAsset(WinterTreesPath); Log("Winter trees: removed (not a PC content pass, no store files, or no twig sheet: tools/bare-twigs.py)"); }
                return null;
            }
            if (!force && have != null && have.twigs != null && have.trees.Length >= NMTrees.Length && System.Array.TrueForAll(have.trees, t => t.leaf != null && t.far != null && t.farSnow != null)) return have;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Log("WARN: winter trees: no graphics device, the far cards cannot be drawn (run PSXRacingBuilder.BuildWinterTrees)"); return have; }
            if (psxLit == null) psxLit = Shader.Find("PSX/Lit");
            EnsureFolders();
            if (!AssetDatabase.IsValidFolder(Root + "/Resources")) AssetDatabase.CreateFolder(Root, "Resources");
            Directory.CreateDirectory(TMDir);
            var bare = NMLitMat("NM_beech_bare145", NMDir, WinterTwigStem, null, null, true, new Color(0.86f, 0.82f, 0.78f));
            var twigTex = WinterTwigTexture();
            if (twigTex != null) bare.mainTexture = twigTex;
            bare.SetVector("_LeafVivid", new Vector4(1f, 1f, 0f, 0f));
            KitSnowCopy(AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/NM_beech_twigs.mat"), bare);
            EditorUtility.SetDirty(bare);
            Material held = null;
            if (FindTex(NMTreeDir, "T_beech_atlas_winter_BC_M") != null)
            {
                held = NMLitMat("NM_beech_leaves_held", NMTreeDir, "T_beech_atlas_winter_BC_M", "T_beech_atlas_N", null, true, PaintedWinterTint);
                held.SetVector("_LeafVivid", new Vector4(0.80f, 1.10f, 1f, 0f));
                held.SetColor("_LeafTulip", GreenSpread);
                held.SetVector("_LeafSnow", new Vector4(-KitSnowHeld, 0.30f, 0.75f, ConiferSnow.w));
                EditorUtility.SetDirty(held);
            }
            var limbs = AssetDatabase.LoadAssetAtPath<StageBeechLimbs>(StageLimbsPath);

            string prefix = WorldKit.MeshPrefix; WorldKit.MeshPrefix = "";
            var camGo = new GameObject("WinterTreesBakeCam") { hideFlags = HideFlags.HideAndDontSave };
            var list = new List<WinterTrees.Tree>();
            var todo = new List<(WinterTrees.Tree t, Material leaf, string key, string gain, string win, string snow, Vector3 at)>();
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.cullingMask = 1 << TMLayer; cam.allowHDR = false; cam.allowMSAA = false;
                void Bake(MeshForest.Variant v, MeshForest.Variant shown, Material leaf, string card, Vector3 size)
                {
                    if (!TMFrame(v, out float halfW, out float yLo, out float yHi, out float reach, out int cw, out int ch)) return;
                    var made = new Vector3(2f * halfW, yHi - yLo, 2f * halfW);
                    if (size != Vector3.zero && (size - made).sqrMagnitude > 0.01f) { Log($"WARN: winter trees: {card} is {size}, measured {made}: left as it was"); return; }
                    string key = card.Substring(3) + "_" + TMSafe(leaf.name);
                    var paths = new string[2];
                    for (int s = 0; s < 2; s++)
                    {
                        Shader.SetGlobalFloat("_PSXSnowCover", s == 1 ? 2f : 0f);
                        paths[s] = TMBakeSheet(cam, shown, leaf, halfW, yLo, yHi, reach, cw, ch, key + (s == 1 ? "_snow" : ""), out float cover);
                        Shader.SetGlobalFloat("_PSXSnowCover", 0f);
                        Log($"Winter trees: {key}{(s == 1 ? "_snow" : "")}: {2f * halfW:0.0} x {yHi - yLo:0.0} m, {cw * TMViews} x {ch} px, cover {cover * 100f:0.0} %");
                    }
                    if (paths[0] == null || paths[1] == null) { Log("WARN: winter trees: " + card + " drew nothing"); return; }
                    var tr = new WinterTrees.Tree { card = card, size = made, leaf = leaf };
                    // (the gain measured for this tree in the old twigs: the same mesh, the same card, the same light)
                    todo.Add((tr, leaf, key, "TM_" + card.Substring(3) + "_NM_beech_twigs", paths[0], paths[1], (Vector3)v.pre.GetColumn(3))); list.Add(tr);
                }
                foreach (var (tree, bark) in NMTrees)
                {
                    var trunk = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/NM_" + bark + ".mat");   // (not made again: the stage's own snow load is on it)
                    var v = trunk != null ? LoadVariant(NMTreeDir, tree, trunk) : null;
                    var leaf = tree == WinterHeld ? held : bare;
                    if (v == null || leaf == null) { Log("WARN: winter trees: " + tree + " did not load"); continue; }
                    // the frame is the stage's own far card's: off the pack's LOW mesh, as the stage kit measured it; the picture is of
                    // the mesh the stage draws (the bark above the scan: StageBeechLimbs)
                    var shown = v;
                    if (limbs != null) foreach (var l in limbs.trees) if (l != null && l.pack == v.lods[0].name && l.slots == v.mats.Length && l.limb != null) shown = v.WithLimbs(l.lods, l.limb);
                    Bake(v, shown, leaf, "TM_stage_" + TMSafe(v.lods[0].name), Vector3.zero);
                }
                // Charlotte's: every species of its kit that stood in the old twigs, as the kit has it
                var city = AssetDatabase.LoadAssetAtPath<CityTreeKit>(Root + "/Resources/" + CityTreeKit.ResourcePath + ".asset");
                if (city != null && city.variants != null)
                    foreach (var v in city.variants)
                        if (v != null && v.matchLod != null && v.leafDress != null && v.leafDress.Length == 5 && v.leafDress[0] != null && v.leafDress[0].name == "NM_beech_twigs" &&
                            !list.Exists(x => x.card == v.matchLod.name))
                            Bake(v, v, bare, v.matchLod.name, v.matchLod.bounds.size);
            }
            finally
            {
                Shader.SetGlobalFloat("_PSXIdOn", 0f); Shader.SetGlobalFloat("_PSXSnowCover", 0f);
                Object.DestroyImmediate(camGo); WorldKit.MeshPrefix = prefix;
            }
            AssetDatabase.Refresh();
            foreach (var q in todo)
            {
                q.t.far = TMMaterial(q.key, q.win, q.leaf, (int)Season.Winter, q.at);
                q.t.farSnow = TMMaterial(q.key + "_snow", q.snow, q.leaf, Seasons.DressSnow, q.at);
                if (q.leaf == bare && TMGains().TryGetValue(q.gain, out float g)) { q.t.far.color = q.t.farSnow.color = new Color(g, g, g); EditorUtility.SetDirty(q.t.far); EditorUtility.SetDirty(q.t.farSnow); }
            }
            var a = have != null ? have : ScriptableObject.CreateInstance<WinterTrees>();
            a.trees = list.ToArray(); a.twigs = bare;
            if (have == null) AssetDatabase.CreateAsset(a, WinterTreesPath);
            EditorUtility.SetDirty(a); AssetDatabase.SaveAssets();
            Log($"Winter trees: {list.Count} beeches ({string.Join(", ", list.ConvertAll(x => x.card + " " + x.leaf.name))})");
            return a;
        }

        /// <summary>The twig sheet with the smaller sizes tools/bare-twigs.py drew for it: whole twigs, fewer the smaller (the import's own
        /// keep the knots and lose the lines: black specks in a crown 60 ft off). Null without them: the sheet as it is imported.</summary>
        static Texture2D WinterTwigTexture()
        {
            string proj = Directory.GetParent(Application.dataPath).FullName, stem = NMDir + "/" + WinterTwigStem;
            string big = Path.Combine(proj, stem + ".png"), small = Path.Combine(proj, stem + "_mips.png");
            if (!File.Exists(big) || !File.Exists(small)) { Log("WARN: winter trees: no " + stem + "_mips.png: the sheet's own mips"); return null; }
            var a = new Texture2D(2, 2, TextureFormat.RGBA32, false); var b = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            a.LoadImage(File.ReadAllBytes(big)); b.LoadImage(File.ReadAllBytes(small));
            int S = a.width;
            if (a.height != S || b.width != S || b.height != S / 2) { Log("WARN: winter trees: the twig sheet's sizes do not fit"); Object.DestroyImmediate(a); Object.DestroyImmediate(b); return null; }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = Path.GetFileName(stem) + "145", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 1 };
            t.SetPixels32(a.GetPixels32(), 0);
            for (int k = 1, x = 0; k < t.mipmapCount; x += S >> k, k++) t.SetPixels(b.GetPixels(x, S / 2 - (S >> k), S >> k, S >> k), k);
            t.Apply(false, false);
            EditorUtility.CompressTexture(t, TextureFormat.DXT5, TextureCompressionQuality.Best);
            Object.DestroyImmediate(a); Object.DestroyImmediate(b);
            string path = stem + "145.asset";
            var had = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (had != null) { EditorUtility.CopySerialized(t, had); Object.DestroyImmediate(t); t = had; }
            else AssetDatabase.CreateAsset(t, path);
            var so = new SerializedObject(t); var rd = so.FindProperty("m_IsReadable"); if (rd != null) { rd.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            EditorUtility.SetDirty(t); AssetDatabase.SaveAssetIfDirty(t);
            Log($"Winter trees: twigs {S} px with {t.mipmapCount} drawn sizes, {t.format}");
            return t;
        }

        /// <summary>The snow load of one leaf material on another.</summary>
        static void KitSnowCopy(Material from, Material to)
        {
            if (from != null && from.HasProperty("_LeafSnow")) to.SetVector("_LeafSnow", from.GetVector("_LeafSnow"));
        }
    }
}
