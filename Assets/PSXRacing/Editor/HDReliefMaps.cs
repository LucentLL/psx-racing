using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (relief 12-25, HDRelief.cs) THE NORMAL MAPS WHOSE GREEN POINTS DOWN. PSX/Lit reads green as "leans toward the top of the picture", and so
    /// are nearly all maps drawn: the HD sets, Codex's, the building kit's and the forest packs'. These few come from packs drawn the other way
    /// round; under the cured frame their bumps would be right from side to side and wrong from top to bottom. Unity turns the channel at import:
    /// the pack's file stays as it came. How it was found: a relief has one height, so the slope across, taken upward, must equal the slope
    /// upward, taken across; the bricks also against the pack's own height map (12-25: 378 maps tested).
    /// The HD sets are asked for in TextureHDTool.Copy, the trees' here, before every Windows player. Nothing is deleted or written but the .meta.
    /// </summary>
    public sealed class HDReliefMaps : IPreprocessBuildWithReport
    {
        /// <summary>PBR Bricks' Brick01 (the pack's Brick02, our house_brick_red, points up).</summary>
        static readonly string[] Sets = { "house_brick_old_normal", "house_brick_paint_normal" };
        static readonly string[] Trees =
        {
            "Assets/StoreAssets/OE/Oak/barkOak001_N.png", "Assets/StoreAssets/OE/Oak/BranchesOak001_N.png",
            "Assets/StoreAssets/OE/Poplar/Poplar_Bark001_N.png", "Assets/StoreAssets/OE/Poplar/BranchesPoplar001_N.tga",
            "Assets/StoreAssets/Meadow/Willow/T_Grey_willow_N.tga",
        };

        public static bool GreenDown(string set) => System.Array.IndexOf(Sets, set) >= 0;

        public int callbackOrder => -49;
        public void OnPreprocessBuild(BuildReport report) { if (report.summary.platform == BuildTarget.StandaloneWindows64) Turn(); }

        /// <summary>The trees' maps the right way up (a project without the pack: nothing to do). Returns how many were imported again.</summary>
        public static int Turn()
        {
            int n = 0, here = 0;
            foreach (var p in Trees)
            {
                if (!File.Exists(p) || !(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                here++;
                if (ti.flipGreenChannel) continue;
                ti.flipGreenChannel = true; ti.SaveAndReimport(); n++;
            }
            Debug.Log($"[HDRelief] {here} of {Trees.Length} tree normal maps with green pointing down are here, {n} turned now");
            return n;
        }
    }
}
