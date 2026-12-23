using UnityEditor;

namespace PSXRacing
{
    /// <summary>(rocktile-1222) The rock tile under Resources/RockTile (RockTile.cs) ships in every player: 4096 on PC (600
    /// texels a metre at 6.8 m, a face two metres from the lens), 32 on Android, whose rock is another shader path and never
    /// reads it (Resources cannot leave it out).
    /// Set by the build step RockShadePass, NOT by an AssetPostprocessor: a new class with OnPreprocessTexture makes Unity import
    /// every texture of the project again (seen 2026-12-23 in a sandbox: over 400 in five minutes and not a quarter done).</summary>
    static class RockTileImport
    {
        /// <summary>Sets the two files if they are staged and not set yet. Returns what to log.</summary>
        internal static string Apply()
        {
            int set = 0, all = 0;
            foreach (var id in AssetDatabase.FindAssets("T_Flat_rock_01_tiled"))
            {
                string p = AssetDatabase.GUIDToAssetPath(id).Replace('\\', '/');
                if (!p.Contains("/Resources/RockTile/") || !(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                all++;
                bool normal = System.IO.Path.GetFileNameWithoutExtension(p).EndsWith("_N");
                string before = EditorJsonUtility.ToJson(ti);
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = !normal;
                ti.alphaSource = TextureImporterAlphaSource.None;   // (the colour's alpha is a height this shader does not read)
                ti.mipmapEnabled = true;
                ti.wrapMode = UnityEngine.TextureWrapMode.Repeat;
                ti.filterMode = UnityEngine.FilterMode.Trilinear;
                ti.anisoLevel = 8;
                ti.maxTextureSize = 4096;
                ti.textureCompression = normal ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
                var s = ti.GetPlatformTextureSettings("Standalone");
                s.overridden = false;
                ti.SetPlatformTextureSettings(s);
                var a = ti.GetPlatformTextureSettings("Android");
                a.overridden = true;
                a.maxTextureSize = 32;
                a.format = TextureImporterFormat.ASTC_6x6;
                ti.SetPlatformTextureSettings(a);
                if (EditorJsonUtility.ToJson(ti) == before) continue;
                ti.SaveAndReimport();
                set++;
            }
            return all == 0 ? "ROCK TILE: not staged" : $"ROCK TILE: {all} files, {set} set now";
        }
    }
}
