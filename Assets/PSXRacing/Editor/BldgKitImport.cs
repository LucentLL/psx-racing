using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The owner's Charlotte building pieces into the street-prop kit (CityPropKit.Bldg.cs; 2026-12-21). The delivery
    /// (Carolina_Fidelity_R3, Models/Charlotte: 27 GLBs, three levels each) is first converted outside Unity by
    /// tools/bldg-kit.ps1 (tools/city/bldg_kit_convert.py) into a staging folder: &lt;name&gt;.kit.json / .kit.bin and the pictures
    /// bk_*.png. This makes, all gitignored (the owner's art never enters the repo):
    ///   Assets/PSXRacing/Art/CityProps/bldg/   the pictures, one material a picture, the meshes;
    ///   Assets/PSXRacing/Resources/CityProps/&lt;name&gt;.prefab   children &lt;name&gt;_LOD0/1/2 and &lt;name&gt;_COL with its boxes;
    ///   Assets/PSXRacing/Resources/CityProps/BldgKitMaps.asset   the normal and roughness maps (read on a PC only).
    /// Batch: -executeMethod PSXRacing.EditorTools.BldgKitImport.ImportAll (PSX_BLDGKIT_SRC = the staging folder). Writes
    /// Screenshots/bldgkit_import.txt (a line a piece, last line OK / FAILED).
    /// </summary>
    public static class BldgKitImport
    {
        const string DefaultSrc = @"C:\Users\mcgee\PSXWork\dd\bldgkit";
        internal const string Dir = "Assets/PSXRacing/Art/CityProps/bldg";
        internal const string PrefabDir = "Assets/PSXRacing/Resources/CityProps";

        [System.Serializable] internal class Sub { public string mat; public int at, n; }
        [System.Serializable] internal class Lod { public int verts, at; public Sub[] subs; }
        [System.Serializable] internal class Mat { public string key, tex, wrap; public bool mask, emit; }
        [System.Serializable] internal class Box { public float[] c, s; }
        [System.Serializable] internal class Kit { public string name; public Lod[] lods; public Mat[] mats; public Box[] boxes; }

        [MenuItem("PSX Racing/City/Import building pieces")]
        public static void ImportAll() { Import(out _); }

        /// <summary>Import when the staged kit is not the one this project holds (a picture job's first step); true when the kit stands.</summary>
        public static bool Ensure(out string report)
        {
            string src = Src(), stampFile = Dir + "/kit_stamp.txt", stamp = Stamp(src);
            if (stamp == null) { report = "no staged kit at " + src; return File.Exists(PrefabDir + "/house_porch_post_square.prefab"); }
            if (File.Exists(stampFile) && File.ReadAllText(stampFile).Trim() == stamp && File.Exists(PrefabDir + "/house_porch_post_square.prefab"))
            { report = "the staged kit is already in"; return true; }
            return Import(out report);
        }

        static string Src()
        {
            string s = System.Environment.GetEnvironmentVariable("PSX_BLDGKIT_SRC");
            return string.IsNullOrEmpty(s) ? DefaultSrc : s;
        }

        const string Version = "5";
        static string Stamp(string src)
        {
            if (!Directory.Exists(src)) return null;
            long sum = 0; int n = 0;
            foreach (var f in Directory.GetFiles(src)) if (f.EndsWith(".kit.bin") || f.EndsWith(".png") || f.EndsWith(".kit.json")) { sum += new FileInfo(f).Length * (n % 97 + 1); n++; }
            return n == 0 ? null : Version + ";" + n + ";" + sum;
        }

        /// <summary>The kit's pictures as the pieces want them. (12-24) Its own function: the scene build's sweep had put them all at 256,
        /// point and unmipped after the import, and ArtImportRepair puts them back without touching a mesh or a prefab.</summary>
        static int TextureSettings(Dictionary<string, (bool clamp, bool mask)> texWrap)
        {
            int n = 0;
            foreach (var kv in texWrap)
                foreach (var suf in new[] { "", "_n", "_r", "_night" })
                {
                    if (!(AssetImporter.GetAtPath(Dir + "/" + kv.Key + suf + ".png") is TextureImporter ti)) continue;
                    ti.textureType = suf == "_n" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    ti.sRGBTexture = suf == "";
                    ti.alphaIsTransparency = kv.Value.mask && suf == "";
                    ti.mipMapsPreserveCoverage = kv.Value.mask && suf == ""; ti.alphaTestReferenceValue = 0.4f;
                    ti.wrapMode = kv.Value.clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                    ti.mipmapEnabled = suf != "_night"; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 6;
                    ti.npotScale = TextureImporterNPOTScale.ToNearest;
                    ti.maxTextureSize = suf == "" ? (kv.Key == "bk_shop_views" ? 4096 : kv.Key == "bk_strip_signs" ? 2048 : 1024) : suf == "_night" ? 1024 : 512;
                    ti.textureCompression = suf == "" ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
                    ti.SaveAndReimport(); n++;
                }
            return n;
        }

        /// <summary>The settings alone, for the kit that is staged. The number of pictures; -1 without a staged kit.</summary>
        internal static int RepairTextures()
        {
            string src = Src(); if (!Directory.Exists(src)) return -1;
            var tw = new Dictionary<string, (bool clamp, bool mask)>();
            foreach (var f in Directory.GetFiles(src, "*.kit.json")) foreach (var m in JsonUtility.FromJson<Kit>(File.ReadAllText(f)).mats) tw[m.tex] = (m.wrap == "clamp", m.mask);
            return TextureSettings(tw);
        }

        static bool Import(out string report)
        {
            var log = new System.Text.StringBuilder();
            string src = Src(); bool ok = true; int done = 0;
            try
            {
                if (!Directory.Exists(src)) throw new System.Exception("no staging folder: " + src);
                Directory.CreateDirectory(Dir); Directory.CreateDirectory(PrefabDir);
                // ---- the pictures
                var kits = new List<(Kit k, byte[] bin)>();
                foreach (var f in Directory.GetFiles(src, "*.kit.json"))
                    kits.Add((JsonUtility.FromJson<Kit>(File.ReadAllText(f)), File.ReadAllBytes(f.Replace(".kit.json", ".kit.bin"))));
                kits.Sort((a, b) => string.CompareOrdinal(a.k.name, b.k.name));
                var texWrap = new Dictionary<string, (bool clamp, bool mask)>();
                foreach (var (k, _) in kits) foreach (var m in k.mats) texWrap[m.tex] = (m.wrap == "clamp", m.mask);
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (var t in texWrap.Keys)
                        foreach (var suf in new[] { "", "_n", "_r", "_night" })
                        {
                            string from = Path.Combine(src, t + suf + ".png");
                            if (File.Exists(from)) File.Copy(from, Dir + "/" + t + suf + ".png", true);
                        }
                }
                finally { AssetDatabase.StopAssetEditing(); }
                AssetDatabase.Refresh();
                TextureSettings(texWrap);
                // ---- the materials: one a picture
                var mats = new Dictionary<string, Material>();
                foreach (var (k, _) in kits)
                    foreach (var m in k.mats)
                    {
                        if (mats.ContainsKey(m.key)) continue;
                        // (the sash sheet is lit window by window, by the game's own rule, not as one glowing face)
                        bool win = m.key == "EMIT_bk_windows", emit = m.emit && !win;
                        string nm = win ? "bk_windows" : m.key, path = Dir + "/" + nm + ".mat";
                        var sh = Shader.Find(emit ? "PSX/PropEmit" : "PSX/Lit");
                        if (sh == null) throw new System.Exception("no shader for " + nm);
                        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
                        mat.shader = sh; mat.name = nm;
                        mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + m.tex + ".png");
                        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                        if (mat.HasProperty("_HouseTint")) mat.SetFloat("_HouseTint", 1f);   // the paint is the vertex colour
                        if (m.mask) { mat.SetFloat("_Cutoff", 0.4f); mat.SetFloat("_Cull", 0f); mat.renderQueue = 2450; }
                        if (win)
                        {
                            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + m.tex + "_night.png");
                            mat.SetTexture("_NightMask", mask); mat.SetFloat("_NightWin", mask != null ? 1f : 0f);
                        }
                        if (m.key == "bk_strip_signs" || m.key == "bk_shop_views" || m.key == "bk_display_a4a6")   // (the last: the restaurant's dining room)
                        {
                            // (a lit cabinet: its face in its own colours after dark, as bright as its mask says)
                            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + m.key + "_night.png");
                            mat.SetTexture("_NightMask", mask); mat.SetFloat("_NightWin", mask != null ? 1f : 0f); mat.SetFloat("_NightFace", mask != null ? 1f : 0f);
                        }
                        mat.enableInstancing = true;
                        EditorUtility.SetDirty(mat);
                        mats[m.key] = mat;
                    }
                // ---- the pieces
                foreach (var (k, bin) in kits)
                {
                    try { log.AppendLine(One(k, bin, mats)); done++; }
                    catch (System.Exception e) { log.AppendLine(k.name + ": FAILED " + e.Message); ok = false; Debug.LogException(e); }
                }
                // ---- the relief maps, for a PC
                {
                    string ap = PrefabDir + "/BldgKitMaps.asset";
                    var a = AssetDatabase.LoadAssetAtPath<BldgKitMaps>(ap);
                    if (a == null) { a = ScriptableObject.CreateInstance<BldgKitMaps>(); AssetDatabase.CreateAsset(a, ap); }
                    var ml = new List<Material>(); var nl = new List<Texture2D>(); var rl = new List<Texture2D>();
                    foreach (var kv in mats)
                    {
                        if (kv.Value.shader.name != "PSX/Lit") continue;
                        string t = kv.Key.Replace("EMIT_", "");
                        var n = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + t + "_n.png");
                        if (n == null) continue;
                        ml.Add(kv.Value); nl.Add(n); rl.Add(AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + t + "_r.png"));
                    }
                    a.mats = ml.ToArray(); a.nrm = nl.ToArray(); a.rough = rl.ToArray();
                    EditorUtility.SetDirty(a);
                    log.AppendLine($"maps: {ml.Count} materials with a normal map");
                }
                AssetDatabase.SaveAssets();
                if (ok) File.WriteAllText(Dir + "/kit_stamp.txt", Stamp(src));
                AssetDatabase.Refresh();
            }
            catch (System.Exception e) { log.AppendLine("FAILED " + e.Message); ok = false; Debug.LogException(e); }
            log.AppendLine($"{(ok ? "OK" : "FAILED")}  {done} building pieces from {src}");
            string root = Path.GetDirectoryName(Application.dataPath);
            Directory.CreateDirectory(Path.Combine(root, "Screenshots"));
            File.WriteAllText(Path.Combine(root, "Screenshots", "bldgkit_import.txt"), log.ToString());
            Debug.Log("[BldgKit] " + log);
            report = log.ToString();
            return ok;
        }

        internal static string One(Kit k, byte[] bin, Dictionary<string, Material> mats)
        {
            var root = new GameObject(k.name);
            var tris = new List<int>();
            for (int li = 0; li < k.lods.Length; li++)
            {
                var L = k.lods[li];
                int o = L.at, n = L.verts;
                var p = new Vector3[n]; var nr = new Vector3[n]; var uv = new Vector2[n]; var c = new Color32[n];
                for (int i = 0; i < n; i++) p[i] = new Vector3(F(bin, o + i * 12), F(bin, o + i * 12 + 4), F(bin, o + i * 12 + 8));
                o += n * 12;
                for (int i = 0; i < n; i++) nr[i] = new Vector3(F(bin, o + i * 12), F(bin, o + i * 12 + 4), F(bin, o + i * 12 + 8));
                o += n * 12;
                for (int i = 0; i < n; i++) uv[i] = new Vector2(F(bin, o + i * 8), F(bin, o + i * 8 + 4));
                o += n * 8;
                for (int i = 0; i < n; i++) c[i] = new Color32(bin[o + i * 4], bin[o + i * 4 + 1], bin[o + i * 4 + 2], bin[o + i * 4 + 3]);
                var mesh = new Mesh { name = k.name + "_LOD" + li };
                mesh.vertices = p; mesh.normals = nr; mesh.uv = uv; mesh.colors32 = c;
                mesh.subMeshCount = L.subs.Length;
                var ml = new Material[L.subs.Length]; int tt = 0;
                for (int s = 0; s < L.subs.Length; s++)
                {
                    var ix = new int[L.subs[s].n];
                    for (int i = 0; i < ix.Length; i++) ix[i] = System.BitConverter.ToInt32(bin, L.subs[s].at + i * 4);
                    mesh.SetTriangles(ix, s); tt += ix.Length / 3;
                    ml[s] = mats[L.subs[s].mat];
                }
                mesh.RecalculateBounds();
                mesh.UploadMeshData(false);
                string mp = Dir + "/" + mesh.name + ".asset";
                var old = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                if (old != null) { old.Clear(); EditorUtility.CopySerialized(mesh, old); mesh = old; EditorUtility.SetDirty(old); }
                else AssetDatabase.CreateAsset(mesh, mp);
                var child = new GameObject(k.name + "_LOD" + li);
                child.transform.SetParent(root.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = child.AddComponent<MeshRenderer>();
                mr.sharedMaterials = ml; mr.enabled = li == 0;
                tris.Add(tt);
            }
            if (k.boxes != null && k.boxes.Length > 0)
            {
                var col = new GameObject(k.name + "_COL");
                col.transform.SetParent(root.transform, false);
                foreach (var b in k.boxes)
                {
                    var bc = col.AddComponent<BoxCollider>();
                    bc.center = new Vector3(b.c[0], b.c[1], b.c[2]); bc.size = new Vector3(b.s[0], b.s[1], b.s[2]);
                }
            }
            var size = root.transform.GetChild(0).GetComponent<MeshFilter>().sharedMesh.bounds;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + k.name + ".prefab");
            Object.DestroyImmediate(root);
            return $"{k.name}: tris {string.Join(" / ", tris)}, size {size.size.x:0.00} x {size.size.y:0.00} x {size.size.z:0.00}, centre {size.center.x:0.00},{size.center.y:0.00},{size.center.z:0.00}, {k.mats.Length} materials, {(k.boxes?.Length ?? 0)} boxes";
        }

        static float F(byte[] b, int at) => System.BitConverter.ToSingle(b, at);
    }
}
