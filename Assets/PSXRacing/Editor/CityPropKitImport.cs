using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The owner's street props into the kit (CityPropKit; props-1217). The delivery (Charlotte_Models\Street_Props:
    /// one GLB per socket name, levels &lt;name&gt;_LOD0/1/2, the _COL node's extras.boxes, one HD texture set each) is first
    /// converted outside Unity by <c>tools/street-props.ps1</c> (Blender: tools/city/street_props_convert.py) into a
    /// staging folder: &lt;name&gt;.obj (the three levels, glTF frame), &lt;name&gt;.boxes.json, and Textures\ (the PNGs).
    /// This importer, for every socket name found there:
    ///   - copies the OBJ and its textures to Assets/PSXRacing/Art/CityProps/&lt;name&gt;/ (gitignored: the owner's art),
    ///     colour sRGB, the data maps linear (the normal as a normal map), clamp, mips;
    ///   - makes one material per slot, the names kept: EMIT_* on PSX/PropEmit (lit by the kit after dark, never by
    ///     day), Glass_Laminated on PSX/LitTransparent, every other slot (Canvas_Tint, Ped_Blank, the finishes) on
    ///     PSX/Lit, the shader the city's props use, with the colour map multiplied by the delivered AO (PSX/Lit reads
    ///     no AO, normal, roughness or metal map for a mesh of its own: those maps are imported, not yet read);
    ///   - saves Resources/CityProps/&lt;name&gt;.prefab: children &lt;name&gt;_LOD0/1/2 (LOD0's renderer alone on; the kit picks
    ///     the level by distance) and &lt;name&gt;_COL with one BoxCollider per delivered box (X mirrored with the mesh: the
    ///     OBJ importer turns glTF's right-handed frame into Unity's by negating X).
    /// Then the city tiles holding a placement of an imported kind need the partial rebuild (CityPropRebake).
    /// Menu: PSX Racing &gt; City &gt; Import street props. Batch: -executeMethod PSXRacing.EditorTools.CityPropKitImport.ImportAll
    /// (PSX_PROPS_SRC = the staging folder; default C:\Users\mcgee\PSXWork\streetprops_fbx). Writes Screenshots/cityprops_import.txt.
    /// </summary>
    public static class CityPropKitImport
    {
        const string DefaultSrc = @"C:\Users\mcgee\PSXWork\streetprops_fbx";
        const string ArtDir = "Assets/PSXRacing/Art/CityProps";
        const string PrefabDir = "Assets/PSXRacing/Resources/CityProps";

        [System.Serializable] class BoxJ { public float[] c; public float[] s; }
        [System.Serializable] class BoxesJ { public BoxJ[] boxes; }

        /// <summary>The kinds the generator does not stand yet: not imported. (The two signal heads stand since LIGHTS, 12-21, but not
        /// through this kit: Scripts/SignalHeads.cs hangs them on the baked signals from files tools/signal-heads.ps1 writes.)</summary>
        static readonly HashSet<string> NotYet = new HashSet<string> { "SM_SignalHead3_A", "SM_SignalHeadPed_A",
            // (RAIL-1219) the crossing parts CityRail does not stand yet (it stands SM_RxrGateMast_A)
            "SM_RxrSignalMast_A", "SM_RxrCrossbuckPost_A", "SM_RxrCantilever_A", "SM_RxrRelayCabinet_A", "SM_RxrGateMastDown_A" };

        [MenuItem("PSX Racing/City/Import street props")]
        public static void ImportAll()
        {
            string src = System.Environment.GetEnvironmentVariable("PSX_PROPS_SRC");
            if (string.IsNullOrEmpty(src)) src = DefaultSrc;
            var log = new System.Text.StringBuilder();
            if (!Directory.Exists(src)) { Debug.LogWarning("[CityPropKit] no staging folder: " + src); return; }
            Directory.CreateDirectory(PrefabDir);
            int n = 0, fail = 0;
            foreach (var name in CityPropKit.Names)
            {
                if (NotYet.Contains(name)) { log.AppendLine(name + ": NOT imported (no generator socket yet)"); continue; }
                if (!File.Exists(Path.Combine(src, name + ".obj"))) { log.AppendLine(name + ": not delivered"); continue; }
                try { log.AppendLine(ImportOne(src, name)); n++; }
                catch (System.Exception e) { log.AppendLine(name + ": FAILED " + e.Message); fail++; Debug.LogException(e); }
            }
            AssetDatabase.SaveAssets();
            log.AppendLine($"{(fail == 0 ? "OK" : "FAILED")}  imported {n} street prop(s) from {src}, {fail} failed");
            string root = Path.GetDirectoryName(Application.dataPath);
            Directory.CreateDirectory(Path.Combine(root, "Screenshots"));
            File.WriteAllText(Path.Combine(root, "Screenshots", "cityprops_import.txt"), log.ToString());
            Debug.Log("[CityPropKit] " + log);
        }

        /// <summary>A street prop's picture as this kit wants it (ArtImportRepair calls it too). False: no picture there.</summary>
        internal static bool TextureSettings(string png)
        {
            if (!(AssetImporter.GetAtPath(png) is TextureImporter ti)) return false;
            ti.sRGBTexture = png.EndsWith("_hd.png") || png.EndsWith("_lit.png");
            ti.textureType = png.EndsWith("_normal.png") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Trilinear;
            ti.maxTextureSize = 2048;
            ti.textureCompression = png.EndsWith("_lit.png") || png.EndsWith("_hd.png") ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
            ti.SaveAndReimport();
            return true;
        }

        static string ImportOne(string src, string name)
        {
            string dir = ArtDir + "/" + name;
            Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(src, name + ".obj"), dir + "/" + name + ".obj", true);
            if (File.Exists(Path.Combine(src, name + ".mtl"))) File.Copy(Path.Combine(src, name + ".mtl"), dir + "/" + name + ".mtl", true);
            string tex = Path.Combine(src, "Textures");
            if (Directory.Exists(tex))
                foreach (var png in Directory.GetFiles(tex, name + "_overhaul1_hd*.png"))
                    File.Copy(png, dir + "/" + Path.GetFileName(png), true);
            AssetDatabase.Refresh();

            foreach (var png in Directory.GetFiles(dir, "*.png"))
            {
                TextureSettings(png.Replace('\\', '/'));
            }
            string colPath = dir + "/" + name + "_overhaul1_hd.png", aoPath = dir + "/" + name + "_overhaul1_hd_ao.png";
            string litPath = dir + "/" + name + "_lit.png";
            BakeColourAO(colPath, aoPath, litPath);
            var rawCol = AssetDatabase.LoadAssetAtPath<Texture2D>(colPath);
            var colTex = AssetDatabase.LoadAssetAtPath<Texture2D>(litPath) ?? rawCol;

            string model = dir + "/" + name + ".obj";
            if (AssetImporter.GetAtPath(model) is ModelImporter mi)
            {
                mi.globalScale = 1f; mi.useFileScale = true; mi.importCameras = false; mi.importLights = false;
                mi.importAnimation = false; mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.importNormals = ModelImporterNormals.Import; mi.isReadable = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.SaveAndReimport();
            }
            var slots = ObjSlots(model);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(model);
            if (go == null) throw new System.Exception("no model " + model);

            var mats = new Dictionary<string, Material>();
            Material MatFor(string slot)
            {
                if (mats.TryGetValue(slot, out var m)) return m;
                string path = dir + "/" + slot + ".mat";
                bool emit = slot.StartsWith("EMIT_"), glass = slot.StartsWith("Glass");
                var sh = Shader.Find(emit ? "PSX/PropEmit" : glass ? "PSX/LitTransparent" : "PSX/Lit");
                if (sh == null) throw new System.Exception("no shader for " + slot);
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
                m.shader = sh;
                m.mainTexture = emit || glass ? rawCol : colTex;
                if (m.HasProperty("_Color")) m.SetColor("_Color", glass ? new Color(1f, 1f, 1f, 0.45f) : Color.white);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                mats[slot] = m;
                return m;
            }

            var root = new GameObject(name);
            int tris0 = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                string nm = mf.gameObject.name;
                int li = nm.Contains("_LOD0") ? 0 : nm.Contains("_LOD1") ? 1 : nm.Contains("_LOD2") ? 2 : -1;
                if (li < 0 || mf.sharedMesh == null) continue;
                var child = new GameObject(name + "_LOD" + li);
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = mf.transform.localPosition;
                child.transform.localRotation = mf.transform.localRotation;
                child.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var mr = child.AddComponent<MeshRenderer>();
                var list = new List<Material>();
                if (SlotsOf(slots, nm, out var sl)) foreach (var s in sl) list.Add(MatFor(s));
                while (list.Count < mf.sharedMesh.subMeshCount) list.Add(MatFor(name + "_Finish"));
                mr.sharedMaterials = list.ToArray();
                mr.enabled = li == 0;
                if (li == 0) tris0 = mf.sharedMesh.triangles.Length / 3;
            }
            if (tris0 == 0)
            {
                var names = new List<string>(); foreach (var t in go.GetComponentsInChildren<Transform>(true)) names.Add(t.name);
                throw new System.Exception("no _LOD0 mesh in " + model + " (children: " + string.Join(", ", names) + ")");
            }
            var bj = JsonUtility.FromJson<BoxesJ>(File.ReadAllText(Path.Combine(src, name + ".boxes.json")));
            int nb = 0;
            if (bj != null && bj.boxes != null && bj.boxes.Length > 0)
            {
                var col = new GameObject(name + "_COL");
                col.transform.SetParent(root.transform, false);
                foreach (var b in bj.boxes)
                {
                    if (b.c == null || b.s == null || b.c.Length < 3 || b.s.Length < 3) continue;
                    var bc = col.AddComponent<BoxCollider>();
                    bc.center = new Vector3(-b.c[0], b.c[1], b.c[2]);
                    bc.size = new Vector3(b.s[0], b.s[1], b.s[2]);
                    nb++;
                }
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return $"{name}: LOD0 {tris0} tris, {mats.Count} materials [{string.Join(", ", mats.Keys)}], {nb} collision boxes";
        }

        static bool SlotsOf(Dictionary<string, List<string>> slots, string nm, out List<string> sl)
        {
            if (slots.TryGetValue(nm, out sl)) return true;
            foreach (var kv in slots) if (nm.Contains(kv.Key) || kv.Key.Contains(nm)) { sl = kv.Value; return true; }
            return false;
        }

        /// <summary>Per OBJ object, its usemtl names in first-use order (the importer's submesh order).</summary>
        static Dictionary<string, List<string>> ObjSlots(string path)
        {
            var d = new Dictionary<string, List<string>>();
            List<string> cur = null;
            foreach (var line in File.ReadLines(path))
            {
                if (line.StartsWith("o ") || line.StartsWith("g ")) { string key = line.Substring(2).Trim(); if (d.TryGetValue(key, out cur)) continue; cur = new List<string>(); d[key] = cur; }
                else if (line.StartsWith("usemtl ") && cur != null) { string s = line.Substring(7).Trim(); if (!cur.Contains(s)) cur.Add(s); }
            }
            return d;
        }

        static void BakeColourAO(string colPath, string aoPath, string outPath)
        {
            if (!File.Exists(colPath) || !File.Exists(aoPath)) return;
            var c = new Texture2D(2, 2, TextureFormat.RGBA32, false, false); c.LoadImage(File.ReadAllBytes(colPath));
            var a = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); a.LoadImage(File.ReadAllBytes(aoPath));
            if (a.width != c.width || a.height != c.height) return;
            var cp = c.GetPixels32(); var ap = a.GetPixels32();
            for (int i = 0; i < cp.Length; i++)
            {
                float k = ap[i].r / 255f;
                cp[i].r = (byte)(cp[i].r * k); cp[i].g = (byte)(cp[i].g * k); cp[i].b = (byte)(cp[i].b * k);
            }
            c.SetPixels32(cp);
            File.WriteAllBytes(outPath, c.EncodeToPNG());
            AssetDatabase.ImportAsset(outPath);
            if (AssetImporter.GetAtPath(outPath) is TextureImporter ti)
            {
                ti.sRGBTexture = true; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear;
                ti.maxTextureSize = 2048; ti.SaveAndReimport();
            }
        }
    }
}
