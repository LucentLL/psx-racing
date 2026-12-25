using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (PC139, 12-24) THE PICTURES THAT KEEP THEIR OWN IMPORT, looked at before a player is built. The scene build's sweep had put the
    /// street props (since 12-21) and the new building pieces (12-23) at 256 pixels, point-sampled and unmipped, and nothing said so.
    /// Run looks at every picture PSXTextureCaps.KeepsItsImport names, as Unity LOADS it (size, mip maps, filter); where one is small it
    /// gives the street props and the building pieces their kits' settings again (no mesh, material or prefab is touched) and looks once more.
    /// Batch: -executeMethod PSXRacing.EditorTools.ArtImportRepair.Run -quit (exit 0: every picture is whole).
    /// Report: Screenshots/art_import_check.txt, last line OK / FAILED.
    /// </summary>
    public static class ArtImportRepair
    {
        const string Art = "Assets/PSXRacing/Art", Props = Art + "/CityProps/";

        [MenuItem("PSX Racing/City/Check the pictures' import")]
        public static void Run()
        {
            var sb = new StringBuilder(); bool ok = false;
            try
            {
                var bad = Look(out int n);
                sb.AppendLine($"looked at {n} pictures: {bad.Count} are not as they should be");
                foreach (var b in bad.GetRange(0, Mathf.Min(8, bad.Count))) sb.AppendLine("  " + b);
                if (bad.Count > 0)
                {
                    int street = 0, bldg = BldgKitImport.RepairTextures();
                    foreach (var d in Directory.GetDirectories(Props, "SM_*"))
                        foreach (var f in Directory.GetFiles(d, "*.png")) if (CityPropKitImport.TextureSettings(f.Replace('\\', '/'))) street++;
                    if (bad.Exists(b => b.StartsWith("CityDeck/"))) DeckKitImport.TextureSettings();   // (12-25: the parking decks' two sheets)
                    AssetDatabase.SaveAssets();
                    bad = Look(out n);
                    sb.AppendLine($"imported again: {bldg} pictures of the building pieces, {street} of the street props; now {bad.Count} of {n} are not as they should be");
                    foreach (var b in bad) sb.AppendLine("  " + b);
                }
                ok = bad.Count == 0 && n > 0;
            }
            catch (System.Exception e) { sb.AppendLine("FAILED " + e); Debug.LogException(e); }
            sb.AppendLine(ok ? "OK" : "FAILED");
            Directory.CreateDirectory("Screenshots"); File.WriteAllText("Screenshots/art_import_check.txt", sb.ToString());
            Debug.Log("[ArtImport] " + sb);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static List<string> Look(out int n)
        {
            var bad = new List<string>(); n = 0; long mem = 0;
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { Art }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (!PSXTextureCaps.KeepsItsImport(p) || !(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p); if (t == null) { bad.Add(p + ": does not load"); continue; }
                n++; ti.GetSourceTextureWidthAndHeight(out int w, out int h); mem += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
                bool night = p.Contains("_night"), data = p.EndsWith("_n.png") || p.EndsWith("_r.png");   // (the kit's own: masks unmipped, relief and roughness at 512)
                int want = Mathf.Min(Mathf.Max(w, h), data ? 512 : 1024), have = Mathf.Max(t.width, t.height);
                string why = have * 10 < want * 7 ? $"{t.width}x{t.height} of {w}x{h}" : !night && t.mipmapCount < 2 && want > 64 ? "no mip maps" : !night && t.filterMode == FilterMode.Point ? "point-sampled" : null;
                if (why != null) bad.Add($"{p.Substring(Art.Length + 1)}: {why}");
            }
            Debug.Log($"[ArtImport] {n} pictures, {mem / 1048576} MB loaded in the editor");
            return bad;
        }
    }
}
