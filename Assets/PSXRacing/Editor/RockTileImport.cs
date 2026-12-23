using UnityEditor;

namespace PSXRacing
{
    /// <summary>(rocktile-1222) The rock tile under Resources/RockTile (RockTile.cs) ships in every player: 4096 on PC (600
    /// texels a metre at 6.8 m, a face two metres from the lens), 32 on Android, whose rock is another shader path and never
    /// reads it (Resources cannot leave it out).</summary>
    class RockTileImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            string p = assetPath.Replace('\\', '/');
            if (!p.Contains("/Resources/RockTile/")) return;
            var ti = (TextureImporter)assetImporter;
            bool normal = p.EndsWith("_N.tga");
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
        }
    }
}
