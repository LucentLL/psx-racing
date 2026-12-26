using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE HANDSET'S FILES (Scripts/Devices/PhoneHandset.cs) with the import they need: the finished model under
    /// Resources/Devices/Phone and its base under PhoneBase, or the owner's placeholder under PhoneKit (tools/phone-kit.ps1;
    /// gitignored). Called by the PC player's build and by the picture tools, NOT an AssetPostprocessor: a new class of those makes
    /// Unity import every texture of the project again (RockTileImport.cs).
    ///
    /// THE PLACEHOLDER IS NOT OURS TO GIVE AWAY: its license is unknown. A build that carries it says so in its log, and one that
    /// is made for the public (PSX_PUBLIC_BUILD=1, and every web build) stops.
    /// </summary>
    public static class PhoneModelImport
    {
        const string Root = "Assets/PSXRacing/Resources/Devices/";
        static readonly string[] Folders = { "Phone", "PhoneBase", "PhoneKit" };

        static bool Has(string folder, string name)
        {
            string d = Root + folder;
            return Directory.Exists(d) && (File.Exists(d + "/" + name + ".fbx") || File.Exists(d + "/" + name + ".prefab"));
        }
        /// <summary>The placeholder is in this project.</summary>
        public static bool PlaceholderStaged => Has("PhoneKit", "handset_placeholder");
        public static bool Finished => Has("Phone", "handset");

        /// <summary>Why a player for the public cannot be made of this project, or null.</summary>
        public static string PublicRefusal => PlaceholderStaged
            ? "the placeholder handset is staged in " + Root + "PhoneKit (its license is unknown): tools\\phone-kit.ps1 -Dest <project> -Remove takes it out" : null;

        /// <summary>Sets what is not set yet; what to log.</summary>
        public static string Apply()
        {
            int all = 0, set = 0;
            foreach (var folder in Folders)
            {
                if (!Directory.Exists(Root + folder)) continue;
                foreach (var file in Directory.GetFiles(Root + folder))
                {
                    string p = file.Replace('\\', '/'), ext = Path.GetExtension(p).ToLowerInvariant();
                    if (ext == ".png" || ext == ".tga") { all++; if (Map(p)) set++; }
                    else if (ext == ".fbx") { all++; if (Model(p)) set++; }
                }
            }
            string which = Finished ? "the finished handset" : PlaceholderStaged ? "PLACEHOLDER HANDSET IN THIS BUILD (license unknown: his own test builds only)" : "the plain handset of ours";
            string at = Finished ? Root + "Phone/handset" : PlaceholderStaged ? Root + "PhoneKit/handset_placeholder" : null, odd = null;
            if (at != null) odd = Astray(AssetDatabase.LoadAssetAtPath<GameObject>(at + ".prefab") ?? AssetDatabase.LoadAssetAtPath<GameObject>(at + ".fbx"));
            return "PHONE: " + which + (all > 0 ? ", " + all + " files, " + set + " set now" : "") + (odd != null ? ". WARNING: " + odd : "");
        }

        /// <summary>
        /// What the game would not find, or find beside the phone, or null. An exporter that turns the axes ("bake space
        /// transform") turns a part inside a group twice: the keys then lie on the floor behind the housing.
        /// </summary>
        public static string Astray(GameObject model)
        {
            if (model == null) return "the handset cannot be read";
            Transform P(string n) => System.Array.Find(model.GetComponentsInChildren<Transform>(true), t => t.name == n);
            var body = P("Body") != null ? P("Body").GetComponent<Renderer>() : null;
            if (body == null) return "no part Body";
            var room = body.bounds;
            room.Expand(0.006f);
            string gone = "", out_ = "";
            foreach (var n in new[] { "Screen", "Key_0", "Key_1", "Key_2", "Key_3", "Key_4", "Key_5", "Key_6", "Key_7", "Key_8", "Key_9", "Key_Star", "Key_Pound", "Key_Talk", "Key_End" })
            {
                var r = P(n) != null ? P(n).GetComponent<Renderer>() : null;
                if (r == null) gone += " " + n;
                else if (!room.Contains(r.bounds.center)) out_ += " " + n;
            }
            return gone + out_ == "" ? null : (gone != "" ? "no part" + gone + ". " : "") + (out_ != "" ? "Beside the housing:" + out_ : "");
        }

        static bool Map(string p)
        {
            if (!(AssetImporter.GetAtPath(p) is TextureImporter ti)) return false;
            string n = Path.GetFileNameWithoutExtension(p);
            bool normal = n.EndsWith("_normal"), color = n.EndsWith("_color") || n.EndsWith("_glow");
            string before = EditorJsonUtility.ToJson(ti);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = color;
            ti.alphaSource = n.EndsWith("_metalsmooth") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 6;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            var a = ti.GetPlatformTextureSettings("Android");
            a.overridden = true; a.maxTextureSize = 1024; a.format = TextureImporterFormat.ASTC_5x5;
            ti.SetPlatformTextureSettings(a);
            if (EditorJsonUtility.ToJson(ti) == before) return false;
            ti.SaveAndReimport();
            return true;
        }

        static bool Model(string p)
        {
            if (!(AssetImporter.GetAtPath(p) is ModelImporter mi)) return false;
            string before = EditorJsonUtility.ToJson(mi);
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = false; mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.isReadable = false;
            if (EditorJsonUtility.ToJson(mi) == before) return false;
            mi.SaveAndReimport();
            return true;
        }

        /// <summary>Batch: the files as they are staged now (Unity.exe -batchmode -quit -executeMethod PSXRacing.EditorTools.PhoneModelImport.Run).</summary>
        public static void Run() { AssetDatabase.Refresh(); Debug.Log("[PhoneModel] " + Apply()); }
    }
}
