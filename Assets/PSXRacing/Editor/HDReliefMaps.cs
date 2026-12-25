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
    /// round. In the cured frame their bumps are right from side to side and wrong from top to bottom, so Unity turns the channel at import; the
    /// pack's file stays as it came. In the OLD frame, which turned both axes, they were right from top to bottom by accident: turned there, they
    /// are lit from below. So the import follows the row's default (<see cref="HDRelief.Default"/>), both ways, and never the live switch.
    /// How they were found: <see cref="HDRelief.Green"/>, and for the bricks the pack's own height map (12-25: 378 maps tested).
    /// </summary>
    public sealed class HDReliefMaps : IPreprocessBuildWithReport
    {
        const string Store = "Assets/StoreAssets/";
        static readonly string[] Files =
        {
            Store + "OE/Oak/barkOak001_N.png", Store + "OE/Oak/BranchesOak001_N.png", Store + "OE/Poplar/Poplar_Bark001_N.png",
            Store + "OE/Poplar/BranchesPoplar001_N.tga", Store + "Meadow/Willow/T_Grey_willow_N.tga",
            TextureHD.EditorSrcRoot + "house_brick_old_normal.png", TextureHD.EditorSrcRoot + "house_brick_paint_normal.png",
        };

        /// <summary>Does this HD set want its green turned at import? (TextureHDTool.Copy. PBR Bricks' Brick01 is the one; its Brick02, our
        /// house_brick_red, points up.)</summary>
        public static bool Turned(string set) => HDRelief.Default && System.Array.IndexOf(HDRelief.GreenDown, set) >= 0;

        public int callbackOrder => -49;
        public void OnPreprocessBuild(BuildReport report) { if (report.summary.platform == BuildTarget.StandaloneWindows64) Turn(HDRelief.Default); }

        /// <summary>The maps with green up (true) or as their packs drew them (false); a file that is not here is left out. Says what it found.</summary>
        public static string Turn(bool up)
        {
            int n = 0, here = 0; var sb = new System.Text.StringBuilder();
            foreach (var p in Files)
            {
                if (!File.Exists(p) || !(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                here++;
                if (ti.flipGreenChannel != up) { ti.flipGreenChannel = up; ti.SaveAndReimport(); n++; }
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p); if (t != null) sb.Append($" {t.name} {HDRelief.Green(t):+0.00;-0.00}");
            }
            string said = $"[HDRelief] {here} of {Files.Length} green-down normal maps are here, {n} imported again {(up ? "turned up" : "as drawn")}; green now:{sb}";
            Debug.Log(said); return said;
        }
    }
}
