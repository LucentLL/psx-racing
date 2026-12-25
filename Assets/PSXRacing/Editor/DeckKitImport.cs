using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The parking decks' kit (decks2-1224) out of its stage (tools/deck-kit.ps1; made from the owner's bought underground garage, so
    /// nothing of it is ever in the repo) into a project, all gitignored:
    ///   Assets/PSXRacing/Art/CityDeck/deck_room.png          the surfaces of PSX/DeckRoom (R wall, G ceiling, B floor, A column);
    ///   Assets/PSXRacing/Art/CityDeck/deck_floor.png         a drivable deck's floor (tools/deck_floor_art.py: slab, oil, rubber, polish);
    ///   Assets/PSXRacing/Art/CityProps/bldg/bk_deck.png ...  the pieces' picture, two materials and their meshes;
    ///   Assets/PSXRacing/Resources/CityProps/deck_*.prefab   the pieces, as the street-prop kit loads them.
    /// Without the stage nothing is written and the decks keep the shader's plain surfaces and no piece.
    /// Batch: -executeMethod PSXRacing.EditorTools.DeckKitImport.ImportAll (PSX_DECKKIT_SRC = the stage). Writes
    /// Screenshots/deckkit_import.txt (a line a piece, last line OK / FAILED).
    /// </summary>
    public static class DeckKitImport
    {
        const string DefaultSrc = @"D:\Claude Code\deckkit";
        public const string RoomTex = "Assets/PSXRacing/Art/CityDeck/deck_room.png", FloorTex = "Assets/PSXRacing/Art/CityDeck/deck_floor.png";
        static string Src() { string s = System.Environment.GetEnvironmentVariable("PSX_DECKKIT_SRC"); return string.IsNullOrEmpty(s) ? DefaultSrc : s; }

        [MenuItem("PSX Racing/City/Import parking deck pieces")]
        public static void ImportAll() { Import(out _); }

        /// <summary>Batch: the city kit alone, with the decks' two slots (a project without the stage).</summary>
        public static void KitSlots() { var kit = PSXRacingBuilder.EnsureCityKit(); AssetDatabase.SaveAssets(); Debug.Log($"[DeckKit] city kit: {(kit != null && kit.slots != null ? kit.slots.Length : 0)} slots"); }

        /// <summary>The kit's pictures as the shaders want them (also after a scene build's own sweep over the art).</summary>
        internal static void TextureSettings()
        {
            if (AssetImporter.GetAtPath(RoomTex) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = false;
                ti.wrapMode = TextureWrapMode.Repeat; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 8; ti.maxTextureSize = 1024;
                ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport();
            }
            if (AssetImporter.GetAtPath(FloorTex) is TextureImporter tf)
            {
                tf.textureType = TextureImporterType.Default; tf.sRGBTexture = false; tf.alphaSource = TextureImporterAlphaSource.FromInput; tf.alphaIsTransparency = false;
                tf.wrapMode = TextureWrapMode.Repeat; tf.mipmapEnabled = true; tf.filterMode = FilterMode.Trilinear; tf.anisoLevel = 12; tf.maxTextureSize = 2048;
                tf.textureCompression = TextureImporterCompression.CompressedHQ; tf.SaveAndReimport();
            }
            if (AssetImporter.GetAtPath(BldgKitImport.Dir + "/bk_deck.png") is TextureImporter tp)
            {
                tp.textureType = TextureImporterType.Default; tp.sRGBTexture = true; tp.wrapMode = TextureWrapMode.Clamp; tp.mipmapEnabled = true; tp.filterMode = FilterMode.Trilinear;
                tp.anisoLevel = 6; tp.maxTextureSize = 1024; tp.textureCompression = TextureImporterCompression.CompressedHQ; tp.SaveAndReimport();
            }
        }

        public static bool Import(out string report)
        {
            var log = new System.Text.StringBuilder(); string src = Src(); bool ok = true; int done = 0;
            try
            {
                if (!File.Exists(src + "/deck_room.png") || !File.Exists(src + "/bk_deck.png")) throw new System.Exception("no stage at " + src);
                Directory.CreateDirectory(Path.GetDirectoryName(RoomTex)); Directory.CreateDirectory(BldgKitImport.Dir); Directory.CreateDirectory(BldgKitImport.PrefabDir);
                File.Copy(src + "/deck_room.png", RoomTex, true);
                if (File.Exists(src + "/deck_floor.png")) File.Copy(src + "/deck_floor.png", FloorTex, true); else log.AppendLine("no deck_floor.png in the stage: the drivable decks keep the plain floor");
                File.Copy(src + "/bk_deck.png", BldgKitImport.Dir + "/bk_deck.png", true);
                AssetDatabase.Refresh();
                TextureSettings();
                var mats = new Dictionary<string, Material>();
                foreach (var key in new[] { "bk_deck", "EMIT_bk_deck" })
                {
                    var sh = Shader.Find(key.StartsWith("EMIT_") ? "PSX/PropEmit" : "PSX/DeckPiece"); if (sh == null) throw new System.Exception("no shader for " + key);
                    string path = BldgKitImport.Dir + "/" + key + ".mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
                    mat.shader = sh; mat.name = key; mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(BldgKitImport.Dir + "/bk_deck.png");
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                    if (mat.HasProperty("_HouseTint")) mat.SetFloat("_HouseTint", 1f);
                    mat.enableInstancing = true; EditorUtility.SetDirty(mat); mats[key] = mat;
                }
                foreach (var f in Directory.GetFiles(src, "deck_*.kit.json"))
                {
                    var k = JsonUtility.FromJson<BldgKitImport.Kit>(File.ReadAllText(f));
                    log.AppendLine(BldgKitImport.One(k, File.ReadAllBytes(f.Replace(".kit.json", ".kit.bin")), mats)); done++;
                }
                if (done != City.CityPropKit.DeckPieces) throw new System.Exception($"{done} of {City.CityPropKit.DeckPieces} pieces in {src}");
                PSXRacingBuilder.CityDeckMat();
                // (the city kit has two slots more than before the decks: rebuilt here, so a project is ready after this one command)
                var kit = PSXRacingBuilder.EnsureCityKit();
                log.AppendLine($"city kit: {(kit != null && kit.slots != null ? kit.slots.Length : 0)} slots");
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            }
            catch (System.Exception e) { log.AppendLine("FAILED " + e.Message); ok = false; Debug.LogException(e); }
            log.AppendLine($"{(ok ? "OK" : "FAILED")}  {done} parking deck pieces from {src}");
            string root = Path.GetDirectoryName(Application.dataPath);
            Directory.CreateDirectory(Path.Combine(root, "Screenshots"));
            File.WriteAllText(Path.Combine(root, "Screenshots", "deckkit_import.txt"), log.ToString());
            Debug.Log("[DeckKit] " + log); report = log.ToString();
            return ok;
        }
    }
}
