using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHEELS FOR THE SHOP OUT OF THEIR FOLDERS. Every folder WHL_NAME_vNN in Cars or Cars/_work (read only) is a wheel; of several versions the newest counts.
    /// A new folder needs no code: it must hold one .glb with the nodes Rim_Front, Rim_Wide, Rim_Front_Low, Rim_Wide_Low (same points, same order in front and
    /// wide; meters, +X outboard, the origin halfway between the flanges) and beside it, named as the .glb: .png (color, alpha = where the paint goes),
    /// _Low.png, _normal.png (+Y) and _orm.png (occlusion, roughness, metal).
    ///
    /// Written: Resources/Wheels/ID.prefab (WheelDesign) with its meshes, and its sheets in Generated/Wheels. Every sheet grows a strip at the foot with the
    /// tire on it, so that rim and tire are one material. The color sheet loses its alpha (the car shader cuts away what has none); the paint mask is a sheet of
    /// its own. ID is made from the folder's name and says nothing about the wheel: it ends up in careers, the name does not.
    /// WITHOUT A CARD (Resources/Wheels/ID.txt, written by hand once the owner has judged it) THE WHEEL IS NOT SOLD.
    ///
    ///   Batch: -executeMethod PSXRacing.EditorTools.WheelImport.Bake   PSX_ENG_ART = the Cars folder   log: PSXRacing_wheel_import.txt
    /// </summary>
    public static class WheelImport
    {
        const string Gen = "Assets/PSXRacing/Generated/Wheels", Out = "Assets/PSXRacing/Resources/Wheels";
        static string Cars => Environment.GetEnvironmentVariable("PSX_ENG_ART") ?? @"C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Cars";

        [Serializable] class Gltf { public Acc[] accessors; public View[] bufferViews; public MeshJ[] meshes; public Node[] nodes; }
        [Serializable] class Acc { public int bufferView, byteOffset, componentType, count; public string type; }
        [Serializable] class View { public int byteOffset, byteLength, byteStride; }
        [Serializable] class MeshJ { public Prim[] primitives; }
        [Serializable] class Prim { public Attr attributes; public int indices = -1; }
        [Serializable] class Attr { public int POSITION = -1, NORMAL = -1, TEXCOORD_0 = -1; }
        [Serializable] class Node { public string name; public int mesh = -1; }
        class Rim { public Vector3[] p, n; public Vector2[] uv; public int[] tri; }

        /// <summary>A folder's wheel without its version, and the version.</summary>
        static (string name, int version) Named(string folder) { var m = Regex.Match(Path.GetFileName(folder), @"^WHL_(.+?)(?:_v(\d+))?$"); return m.Success ? (m.Groups[1].Value, m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0) : (null, 0); }
        static string IdOf(string name) { uint h = 2166136261; foreach (char c in name.ToLowerInvariant()) { h ^= c; h *= 16777619; } return "w" + (h & 0xFFFFFF).ToString("x6"); }

        [MenuItem("PSX Racing/Cars/Import the Shop's Wheels")]
        public static void Bake()
        {
            var log = new List<string>(); int bad = 0;
            try
            {
                Directory.CreateDirectory(Gen); Directory.CreateDirectory(Out); var all = new List<string>();
                foreach (var root in new[] { Cars, Path.Combine(Cars, "_work") }) if (Directory.Exists(root)) all.AddRange(Directory.GetDirectories(root, "WHL_*"));
                var newest = all.Where(f => Named(f).name != null).GroupBy(f => Named(f).name.ToLowerInvariant()).Select(g => g.OrderBy(f => Named(f).version).ThenBy(f => f.Contains("_work") ? 0 : 1).Last()).ToList();
                log.Add(all.Count + " folders, " + newest.Count + " wheels"); foreach (var f in newest) try { log.Add(One(f)); } catch (Exception e) { bad++; log.Add("NOT IMPORTED " + Path.GetFileName(f) + ": " + e.Message); Debug.LogException(e); }
                AssetDatabase.SaveAssets();
            }
            catch (Exception e) { bad++; log.Add("EXCEPTION " + e); Debug.LogException(e); }
            finally { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_wheel_import.txt"), string.Join("\n", log)); Debug.Log("[WheelImport]\n" + string.Join("\n", log)); }
            if (Application.isBatchMode) EditorApplication.Exit(bad == 0 ? 0 : 3);
        }

        static string One(string dir)
        {
            var glbs = Directory.GetFiles(dir, "*.glb"); if (glbs.Length != 1) throw new Exception(glbs.Length + " .glb files, one is needed"); string stem = glbs[0].Substring(0, glbs[0].Length - 4), id = IdOf(Named(dir).name);
            var read = Read(File.ReadAllBytes(glbs[0])); Rim Need(string n) => read.TryGetValue(n, out var r) ? r : throw new Exception("no node " + n); Rim f = Need("Rim_Front"), w = Need("Rim_Wide"), fl = Need("Rim_Front_Low"), wl = Need("Rim_Wide_Low");
            Same(f, w, "Rim_Front and Rim_Wide"); Same(fl, wl, "Rim_Front_Low and Rim_Wide_Low"); foreach (var r in new[] { f, w, fl, wl }) Outward(r);
            string meshes = Out + "/" + id + "_meshes.asset"; if (AssetDatabase.LoadMainAssetAtPath(meshes) != null) AssetDatabase.DeleteAsset(meshes);
            // the sheets first: they say how far the rim's picture is pressed together for the tire's strip
            float keep = Sheets(stem, id, false, out var hd, out var maskHd), keepLow = Sheets(stem, id, true, out var low, out var maskLow); if (Mathf.Abs(keep - keepLow) > 1e-5f) throw new Exception("the two sheets are not the same shape");
            var go = new GameObject(id); var d = go.AddComponent<WheelDesign>(); d.id = id; d.front = Save(f, "front", true); d.wide = Save(w, "wide", false); d.frontLow = Save(fl, "frontLow", false); d.wideLow = Save(wl, "wideLow", false);
            Mesh Save(Rim r, string name, bool first)
            {
                var m = new Mesh { name = id + "_" + name, vertices = r.p, normals = r.n, uv = Array.ConvertAll(r.uv, t => new Vector2(t.x, 1f - keep + t.y * keep)), triangles = r.tri }; m.RecalculateBounds(); if (first) AssetDatabase.CreateAsset(m, meshes); else AssetDatabase.AddObjectToAsset(m, meshes); return m;
            }
            d.hd = hd; d.low = low; d.maskHd = maskHd; d.maskLow = maskLow; float strip = 1f - keep; d.rubber = new Vector2(strip * 0.10f, strip * 0.90f);
            d.frontMm = d.front.bounds.size.x * 1000f; d.wideMm = d.wide.bounds.size.x * 1000f; d.acrossMm = Mathf.Max(d.front.bounds.size.y, d.front.bounds.size.z) * 1000f; if (d.wideMm - d.frontMm < 10f) throw new Exception("the wide rim is not wider");
            PrefabUtility.SaveAsPrefabAsset(go, Out + "/" + id + ".prefab"); UnityEngine.Object.DestroyImmediate(go);
            return Path.GetFileName(dir) + " -> " + id + ": " + d_say(f, fl) + $", {f.p.Length} points, over the flanges {Mm(f)} and {Mm(w)} mm, across {Across(f)} mm, " + (File.Exists(Out + "/" + id + ".txt") ? "has its card" : "NO CARD: not sold");
        }
        static string d_say(Rim hd, Rim low) => hd.tri.Length / 3 + " triangles, light " + low.tri.Length / 3 + " and 192 for its tire";
        static string Mm(Rim r) => ((r.p.Max(q => q.x) - r.p.Min(q => q.x)) * 1000f).ToString("0.0"); static string Across(Rim r) => ((r.p.Max(q => q.z) - r.p.Min(q => q.z)) * 1000f).ToString("0.0");

        /// <summary>Front and wide must be one wheel: the same points and faces, moved along the axle only.</summary>
        static void Same(Rim a, Rim b, string what)
        {
            if (a.p.Length != b.p.Length || !a.tri.SequenceEqual(b.tri)) throw new Exception(what + " do not have the same points");
            for (int i = 0; i < a.p.Length; i++) if (Mathf.Abs(a.p[i].y - b.p[i].y) + Mathf.Abs(a.p[i].z - b.p[i].z) > 1e-4f || (a.uv[i] - b.uv[i]).sqrMagnitude > 1e-8f) throw new Exception(what + " differ across the axle at point " + i);
        }
        /// <summary>The faces look where their normals do, or the wheel would be seen from the inside.</summary>
        static void Outward(Rim r)
        {
            int turned = 0; for (int t = 0; t < r.tri.Length; t += 3) { var n = Vector3.Cross(r.p[r.tri[t + 1]] - r.p[r.tri[t]], r.p[r.tri[t + 2]] - r.p[r.tri[t]]); if (Vector3.Dot(n, r.n[r.tri[t]] + r.n[r.tri[t + 1]] + r.n[r.tri[t + 2]]) < 0f) turned++; }
            if (turned > r.tri.Length / 3 / 50) throw new Exception(turned + " of " + r.tri.Length / 3 + " faces look inward");
        }

        static Dictionary<string, Rim> Read(byte[] b)
        {
            if (BitConverter.ToUInt32(b, 0) != 0x46546C67) throw new Exception("not a GLB"); Gltf j = null; int bin = 0;
            for (int o = 12; o < b.Length;) { int len = BitConverter.ToInt32(b, o); uint kind = BitConverter.ToUInt32(b, o + 4); if (kind == 0x4E4F534A) j = JsonUtility.FromJson<Gltf>(Encoding.UTF8.GetString(b, o + 8, len)); else if (kind == 0x004E4942) bin = o + 8; o += 8 + len; }
            float[] F(int ai)
            {
                var a = j.accessors[ai]; var v = j.bufferViews[a.bufferView]; int n = a.type == "SCALAR" ? 1 : a.type == "VEC2" ? 2 : a.type == "VEC3" ? 3 : 4, size = a.componentType == 5123 ? 2 : a.componentType == 5121 ? 1 : 4, stride = v.byteStride > 0 ? v.byteStride : size * n, at = bin + v.byteOffset + a.byteOffset; var r = new float[a.count * n];
                for (int i = 0; i < a.count; i++) for (int c = 0; c < n; c++) { int q = at + i * stride + c * size; r[i * n + c] = a.componentType == 5126 ? BitConverter.ToSingle(b, q) : a.componentType == 5125 ? BitConverter.ToUInt32(b, q) : a.componentType == 5123 ? BitConverter.ToUInt16(b, q) : b[q]; } return r;
            }
            var all = new Dictionary<string, Rim>(); foreach (var nd in j.nodes)
            {
                if (nd.mesh < 0 || !nd.name.StartsWith("Rim_")) continue; var pr = j.meshes[nd.mesh].primitives; if (pr.Length != 1) throw new Exception(nd.name + ": more than one material"); var a = pr[0].attributes; if (a.NORMAL < 0 || a.TEXCOORD_0 < 0 || pr[0].indices < 0) throw new Exception(nd.name + ": normals, UVs or indices are missing");
                float[] p = F(a.POSITION), n = F(a.NORMAL), t = F(a.TEXCOORD_0), ix = F(pr[0].indices); int nv = p.Length / 3; var r = new Rim { p = new Vector3[nv], n = new Vector3[nv], uv = new Vector2[nv], tri = new int[ix.Length] };
                // (from a right-handed file: mirrored along the car, +X stays the outside; the faces turn round with it)
                for (int i = 0; i < nv; i++) { r.p[i] = new Vector3(p[i * 3], p[i * 3 + 1], -p[i * 3 + 2]); r.n[i] = new Vector3(n[i * 3], n[i * 3 + 1], -n[i * 3 + 2]).normalized; r.uv[i] = new Vector2(t[i * 2], 1f - t[i * 2 + 1]); }
                for (int i = 0; i < ix.Length; i += 3) { r.tri[i] = (int)ix[i]; r.tri[i + 1] = (int)ix[i + 2]; r.tri[i + 2] = (int)ix[i + 1]; } all[nd.name] = r;
            }
            return all;
        }

        // ---- the sheets ------------------------------------------------------------------------------------------------------------------------------------
        static Color32[] Png(string file, out int w, out int h)
        {
            if (!File.Exists(file)) throw new Exception("no " + Path.GetFileName(file)); var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); if (!t.LoadImage(File.ReadAllBytes(file))) throw new Exception(Path.GetFileName(file) + " cannot be read"); w = t.width; h = t.height; var p = t.GetPixels32(); UnityEngine.Object.DestroyImmediate(t); return p;
        }
        /// <summary>Writes the material of one tier. Returns the share of the sheet's height that is still the rim's picture.</summary>
        static float Sheets(string stem, string id, bool low, out Material mat, out Texture2D mask)
        {
            var c = Png(stem + (low ? "_Low.png" : ".png"), out int w, out int h); int strip = Mathf.Max(16, h / 16); int H = h + strip; string n = id + (low ? "_low" : "");
            // the picture on top, the tire's strip at the foot (Unity's rows run from the foot up)
            Color32[] Grow(Color32[] from, Func<int, int, Color32> tire) { var o = new Color32[w * H]; for (int y = 0; y < strip; y++) for (int x = 0; x < w; x++) o[y * w + x] = tire(x, y); Array.Copy(from, 0, o, strip * w, from.Length); return o; }
            var col = Array.ConvertAll(c, p => new Color32(p.r, p.g, p.b, 255)); var paint = Array.ConvertAll(c, p => new Color32(p.a, p.a, p.a, 255));
            var t0 = Tex(Grow(col, (x, y) => Rubber(x / (float)w, y / (float)strip)), w, H, n + "_color", TextureImporterType.Default, true, low ? TextureImporterFormat.DXT1 : TextureImporterFormat.BC7);
            mask = Tex(Grow(paint, (x, y) => new Color32(0, 0, 0, 255)), w, H, n + "_mask", TextureImporterType.Default, false, TextureImporterFormat.BC4);
            Texture2D nrm = null, orm = null; if (!low)
            {
                var a = Png(stem + "_normal.png", out int w1, out int h1); var b = Png(stem + "_orm.png", out int w2, out int h2); if (w1 != w || h1 != h || w2 != w || h2 != h) throw new Exception("its sheets are not one size");
                nrm = Tex(Grow(a, (x, y) => Groove(x / (float)w, w)), w, H, n + "_normal", TextureImporterType.NormalMap, false, TextureImporterFormat.BC5);
                // (alpha is the clear coat in the car shader: a wheel has none)
                orm = Tex(Grow(Array.ConvertAll(b, p => new Color32(p.r, p.g, p.b, 0)), (x, y) => { float s = x / (float)w; bool tread = s > 0.28f && s < 0.72f; return new Color32((byte)(InGroove(s, y / (float)strip) ? 110 : 255), (byte)(tread ? 242 : 214), 0, 0); }), w, H, n + "_orm", TextureImporterType.Default, false, TextureImporterFormat.BC7);
            }
            string mp = Gen + "/" + n + ".mat"; var sh = Shader.Find("PSX/CarPaint"); if (sh == null) throw new Exception("no PSX/CarPaint"); mat = AssetDatabase.LoadAssetAtPath<Material>(mp); if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, mp); }
            mat.shader = sh; mat.mainTexture = t0; mat.color = Color.white; mat.SetFloat("_Cutoff", 0f); mat.SetFloat("_Affine", 0f); mat.DisableKeyword(CarHD.Keyword);   // (CarHD.KeepOwn puts it on at run time)
            if (nrm == null) { nrm = Flat(id); orm = Plain(id, 0.304f, 0.681f); }   // (the light rim has no maps of its own: the even finish its maker gives for it)
            mat.SetTexture("_CarHDNormal", nrm); mat.SetTexture("_CarHDORM", orm); EditorUtility.SetDirty(mat); return h / (float)H;
        }
        static Texture2D Flat(string id) { var p = new Color32[16]; for (int i = 0; i < 16; i++) p[i] = new Color32(128, 128, 255, 255); return Tex(p, 4, 4, id + "_low_normal", TextureImporterType.NormalMap, false, TextureImporterFormat.BC5); }
        /// <summary>Roughness and metal of the light rim; the foot of it is rubber (as high as the strip, one seventeenth).</summary>
        static Texture2D Plain(string id, float rough, float metal)
        {
            const int W = 4, H = 68; var p = new Color32[W * H]; for (int i = 0; i < p.Length; i++) p[i] = i / W < 4 ? new Color32(255, 230, 0, 0) : new Color32(255, (byte)Mathf.RoundToInt(rough * 255f), (byte)Mathf.RoundToInt(metal * 255f), 0);
            return Tex(p, W, H, id + "_low_orm", TextureImporterType.Default, false, TextureImporterFormat.RGBA32);
        }

        /// <summary>The tire across the strip: bead, sidewall, shoulder, tread to 0.5 and the same back. Three grooves run round it, short cuts between them.</summary>
        static bool InGroove(float s, float t) { float m = Mathf.Abs(s - 0.5f); return m < 0.012f || Mathf.Abs(m - 0.085f) < 0.011f || Mathf.Abs(m - 0.155f) < 0.008f || m > 0.02f && m < 0.205f && Mathf.Abs(t - 0.5f + (m - 0.11f) * 1.2f) < 0.07f && (m < 0.07f || m > 0.10f); }
        static Color32 Rubber(float s, float t)
        {
            float m = Mathf.Abs(s - 0.5f); byte g = (byte)(InGroove(s, t) ? 13 : m < 0.22f ? 34 : 40); if (m > 0.452f && m < 0.460f || m > 0.335f && m < 0.341f) g = 30; return new Color32(g, g, (byte)(g + 1), 255);   // (two fine rings on the sidewall)
        }
        static Color32 Groove(float s, int w)
        {
            float d = 1.5f / w; float slope = (InGroove(s - d, 0f) ? 0f : 1f) - (InGroove(s + d, 0f) ? 0f : 1f); var n = new Vector3(slope * 0.6f, 0f, 1f).normalized; return new Color32((byte)Mathf.RoundToInt(127.5f + 127.5f * n.x), 128, (byte)Mathf.RoundToInt(127.5f + 127.5f * n.z), 255);
        }

        static Texture2D Tex(Color32[] p, int w, int h, string name, TextureImporterType type, bool srgb, TextureImporterFormat f)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, !srgb); t.SetPixels32(p); t.Apply(); string to = Gen + "/" + name + ".png"; File.WriteAllBytes(to, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t); AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(to); ti.textureType = type; ti.sRGBTexture = srgb; ti.npotScale = TextureImporterNPOTScale.None; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 8; ti.wrapMode = TextureWrapMode.Clamp; ti.isReadable = false; ti.maxTextureSize = 2048;
            ti.alphaSource = f == TextureImporterFormat.BC7 && !srgb || f == TextureImporterFormat.RGBA32 ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None; ti.alphaIsTransparency = false;
            var ps = ti.GetPlatformTextureSettings("Standalone"); ps.overridden = true; ps.maxTextureSize = 2048; ps.format = f; ti.SetPlatformTextureSettings(ps); ti.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }
    }
}
