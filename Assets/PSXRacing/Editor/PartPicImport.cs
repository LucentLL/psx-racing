using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The parts shop's pictures, imported by path so that a new file needs nothing but its name:
    ///   Resources/PartPics/&lt;part&gt;[_&lt;stage&gt;].jpg or .png: a picture (PartShop.Pic). No mips
    ///     (it is drawn at one size), compressed, any size up to 1024 across.
    ///   Resources/PartIcons/&lt;name&gt;.png: our drawn icons (tools/part_icons.ps1), white with the
    ///     shape in the alpha; mipped, because one icon is drawn at 18 and at 100 units.
    /// </summary>
    class PartPicImport : AssetPostprocessor
    {
        const string Pics = "/Resources/PartPics/", Icons = "/Resources/PartIcons/";

        void OnPreprocessTexture()
        {
            string p = assetPath.Replace('\\', '/');
            bool pic = p.Contains(Pics), icon = p.Contains(Icons);
            if (!pic && !icon) return;
            var imp = (TextureImporter)assetImporter;
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.alphaSource = icon ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            imp.alphaIsTransparency = false;   // the icons' colour is white to the edge already
            imp.mipmapEnabled = icon;
            imp.filterMode = icon ? FilterMode.Trilinear : FilterMode.Bilinear;
            imp.anisoLevel = 1;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.isReadable = false;
            imp.maxTextureSize = icon ? 256 : 1024;
            imp.textureCompression = icon ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
            imp.crunchedCompression = false;
        }
    }
}
