using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (winter145) THE STAGES' BEECHES IN WINTER, near and far (Scripts/WinterTrees.cs, LAB row "winterlook"): for the species that
    /// change there, the leaf cards' material and two far cards - the tree match's own bake of the same mesh in that leaf, winter and
    /// snow, cut to the frame of the far card the stage scenes already hold. No stage scene and no kit is built again.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        const string WinterTreesPath = Root + "/Resources/" + WinterTrees.ResourcePath + ".asset";
        /// <summary>The pack's tree, and whether it keeps its brown leaves (the small beech) or stands in bare twigs.</summary>
        static readonly (string tree, bool held)[] WinterBeech = { ("beech_tree_01", true), ("beech_tree_03", false), ("beech_tree_07", false) };

        /// <summary>Batch entry: the winter crowns now (PSX_PC_CONTENT=1, with a graphics device: it draws the far cards), exit 0 when
        /// written. Under a minute; no scene is opened or built.</summary>
        public static void BuildWinterTrees()
        {
            int code = 1;
            try { var a = EnsureWinterTrees(true); if (a != null && a.trees.Length == WinterBeech.Length) code = 0; else Debug.LogError("[WinterTrees] not written (PSX_PC_CONTENT=1? store files? -nographics?)"); }
            catch (System.Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        internal static WinterTrees EnsureWinterTrees(bool force = false)
        {
            var have = AssetDatabase.LoadAssetAtPath<WinterTrees>(WinterTreesPath);
            if (!PCContent || AssetDatabase.LoadAssetAtPath<GameObject>(NMTreeDir + "/" + NMTrees[0].tree + ".FBX") == null || FindTex(NMDir, "Gen/T_beech_atlas_bare") == null)
            {
                if (have != null) { AssetDatabase.DeleteAsset(WinterTreesPath); Log("Winter trees: removed (not a PC content pass, or no store files)"); }
                return null;
            }
            if (!force && have != null && have.trees.Length == WinterBeech.Length && System.Array.TrueForAll(have.trees, t => t.leaf != null && t.far != null && t.farSnow != null)) return have;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Log("WARN: winter trees: no graphics device, the far cards cannot be drawn (run PSXRacingBuilder.BuildWinterTrees)"); return have; }
            if (psxLit == null) psxLit = Shader.Find("PSX/Lit");
            EnsureFolders();
            if (!AssetDatabase.IsValidFolder(Root + "/Resources")) AssetDatabase.CreateFolder(Root, "Resources");
            Directory.CreateDirectory(TMDir);
            // the bare twigs the other beeches wear (made again exactly as the kits make it), and the small beech's own dull leaf
            var bare = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/NM_beech_twigs.mat");
            if (bare == null)
            {
                bare = NMLitMat("NM_beech_twigs", NMDir, "Gen/T_beech_atlas_bare", null, null, true, new Color(0.86f, 0.82f, 0.78f));
                bare.SetVector("_LeafVivid", new Vector4(1f, 1f, 0f, 0f));
            }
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
            var todo = new List<(WinterTrees.Tree t, MeshForest.Variant v, Material leaf, string key, string win, string snow, Vector3 at)>();
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.cullingMask = 1 << TMLayer; cam.allowHDR = false; cam.allowMSAA = false;
                foreach (var (tree, keeps) in WinterBeech)
                {
                    string bark = null;
                    foreach (var (t0, b0) in NMTrees) if (t0 == tree) bark = b0;
                    var trunk = bark != null ? AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/NM_" + bark + ".mat") : null;   // (not made again: the stage's own snow load is on it)
                    var v = trunk != null ? LoadVariant(NMTreeDir, tree, trunk) : null;
                    var leaf = keeps ? held : bare;
                    if (v == null || leaf == null) { Log("WARN: winter trees: " + tree + " did not load"); continue; }
                    // the frame of the stage's own far card: off the pack's LOW mesh, as the stage kit measured it ...
                    if (!TMFrame(v, out float halfW, out float yLo, out float yHi, out float reach, out int cw, out int ch)) continue;
                    // ... its picture off the mesh the stage draws (the bark above the scan: StageBeechLimbs)
                    var shown = v;
                    if (limbs != null) foreach (var l in limbs.trees) if (l != null && l.pack == v.lods[0].name && l.slots == v.mats.Length && l.limb != null) shown = v.WithLimbs(l.lods, l.limb);
                    string card = "TM_stage_" + TMSafe(v.lods[0].name), key = "stage_" + TMSafe(v.lods[0].name) + "_" + TMSafe(leaf.name);
                    var paths = new string[2];
                    for (int s = 0; s < 2; s++)
                    {
                        Shader.SetGlobalFloat("_PSXSnowCover", s == 1 ? 2f : 0f);
                        paths[s] = TMBakeSheet(cam, shown, leaf, halfW, yLo, yHi, reach, cw, ch, key + (s == 1 ? "_snow" : ""), out float cover);
                        Shader.SetGlobalFloat("_PSXSnowCover", 0f);
                        Log($"Winter trees: {key}{(s == 1 ? "_snow" : "")}: {2f * halfW:0.0} x {yHi - yLo:0.0} m, {cw * TMViews} x {ch} px, cover {cover * 100f:0.0} %");
                    }
                    if (paths[0] == null || paths[1] == null) { Log("WARN: winter trees: " + tree + " drew nothing"); continue; }
                    var at = (Vector3)v.pre.GetColumn(3);
                    var tr = new WinterTrees.Tree { card = card, size = new Vector3(2f * halfW, yHi - yLo, 2f * halfW), leaf = leaf };
                    todo.Add((tr, v, leaf, key, paths[0], paths[1], at)); list.Add(tr);
                }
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
            }
            var a = have != null ? have : ScriptableObject.CreateInstance<WinterTrees>();
            a.trees = list.ToArray();
            if (have == null) AssetDatabase.CreateAsset(a, WinterTreesPath);
            EditorUtility.SetDirty(a); AssetDatabase.SaveAssets();
            Log($"Winter trees: {list.Count} beeches ({string.Join(", ", list.ConvertAll(x => x.card + " " + x.leaf.name))})");
            return a;
        }
    }
}
