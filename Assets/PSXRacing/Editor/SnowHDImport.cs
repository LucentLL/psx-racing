using UnityEditor;

namespace PSXRacing
{
    /// <summary>(snow 12-21) The pack's snow under Resources/SnowHD (SnowHD.cs) ships in every player: 2048 on PC
    /// (1,024 texels a metre at the 2 m tile; the pack's 4096 adds nothing at a driver's eye), 1024 colour on
    /// Android and its normal map at 32 (the phone draws no HD normal; Resources cannot leave it out).</summary>
    class SnowHDImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/SnowHD/")) return;
            var ti = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_N.png");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;
            ti.mipmapEnabled = true;
            ti.wrapMode = UnityEngine.TextureWrapMode.Repeat;
            ti.filterMode = UnityEngine.FilterMode.Trilinear;
            ti.anisoLevel = 8;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            var a = ti.GetPlatformTextureSettings("Android");
            a.overridden = true;
            a.maxTextureSize = normal ? 32 : 1024;
            a.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(a);
        }
    }
}
