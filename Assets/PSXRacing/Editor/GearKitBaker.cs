using System.Collections.Generic;
using System.IO;
using System.Linq;
using PSX.RunningGearHD;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A shell's running gear (civic154): gear.json, gear.bin and the sheets that tools/carmodels/prep/civic_gear.py took out of the
    /// delivery become Art/RunningGearHD/&lt;key&gt; and Resources/RunningGearHD/&lt;key&gt;.prefab, what InspectionGear draws on the lift, with a
    /// wheel off and on the roof. Measured off the baked shell: bake the shell first.
    ///   PSX_GEAR_SRC = that folder, PSX_GEAR_KEY = the shell (civic_eg). Batch: -executeMethod PSXRacing.EditorTools.GearKitBaker.Run
    /// </summary>
    public static class GearKitBaker
    {
        [System.Serializable] class Piece { public string node, name, sheet; public int at, verts, tris; }
        [System.Serializable] class File_ { public Piece[] nodes; }
        public static readonly List<string> Log = new List<string>();
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static void Say(string s) { Log.Add(s); Debug.Log("[GearKit] " + s); }

        public static void Run() { bool ok = false; try { ok = Bake(Env("PSX_GEAR_KEY", "civic_eg"), Env("PSX_GEAR_SRC", "")); } catch (System.Exception e) { Debug.LogException(e); } EditorApplication.Exit(ok ? 0 : 1); }

        public static bool Bake(string key, string src)
        {
            Log.Clear();
            string dir = "Assets/PSXRacing/Art/RunningGearHD/" + key, like = "Assets/PSXRacing/Art/RunningGearHD/fastback_96/";
            var def = CarModelLibrary.Load(key);
            if (def == null || def.key != key || !File.Exists(src + "/gear.json")) { Say("FAIL no shell or no source: " + key + " " + src); return false; }
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/PSXRacing/Art/RunningGearHD", key);
            string json = File.ReadAllText(src + "/gear.json");
            var pieces = JsonUtility.FromJson<File_>(json).nodes;
            var bin = File.ReadAllBytes(src + "/gear.bin");
            int from = json.IndexOf("\"profile\":") + 10, to = json.LastIndexOf("\"nodes\":");
            File.WriteAllText(dir + "/" + key + "_gear.json", json.Substring(from, json.LastIndexOf(',', to) - from).Trim() + "\n");
            var tags = pieces.Select(p => p.sheet).Distinct().ToArray();
            foreach (var t in tags) foreach (var k in new[] { "Color", "Mask", "Normal" }) File.Copy($"{src}/{t}_{k}.png", $"{dir}/{t}_{k}.png", true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // ---- sheets and materials, as the 180SX shape's are
            var mats = new Dictionary<string, Material>();
            foreach (var t in tags)
            {
                foreach (var k in new[] { "Color", "Mask", "Normal" })
                {
                    var a = (TextureImporter)AssetImporter.GetAtPath($"{dir}/{t}_{k}.png"); var b = (TextureImporter)AssetImporter.GetAtPath($"{like}Suspension_0_{k}.png");
                    EditorUtility.CopySerialized(b, a); a.SaveAndReimport();
                }
                string mp = $"{dir}/Gear_{t}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                var model = AssetDatabase.LoadAssetAtPath<Material>(like + "URP_Suspension0.mat");
                if (m == null) { m = new Material(model); AssetDatabase.CreateAsset(m, mp); } else m.CopyPropertiesFromMaterial(model);
                m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{t}_Color.png"));
                m.SetTexture("_CarHDORM", AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{t}_Mask.png"));
                m.SetTexture("_CarHDNormal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{t}_Normal.png"));
                EditorUtility.SetDirty(m); mats[t] = m;
            }

            // ---- the nodes; the solver itself puts them at rest, then each gets its meshes as they lie in the car
            var root = new GameObject(key);
            try
            {
                var profile = AssetDatabase.LoadAssetAtPath<TextAsset>(dir + "/" + key + "_gear.json");
                foreach (var n in pieces.Select(p => p.node).Distinct()) new GameObject(n).transform.SetParent(root.transform, false);
                var motion = new GearMotion(root.transform, profile, false);
                string store = dir + "/Gear_Meshes.asset"; AssetDatabase.DeleteAsset(store); Mesh first = null; int tris = 0;
                Mesh Keep(Mesh m) { m.UploadMeshData(false); if (first == null) { AssetDatabase.CreateAsset(m, store); first = m; } else AssetDatabase.AddObjectToAsset(m, store); return m; }
                foreach (var p in pieces)
                {
                    var node = root.transform.Find(p.node); int o = p.at;
                    float F() { float f = System.BitConverter.ToSingle(bin, o); o += 4; return f; }
                    var v = new Vector3[p.verts]; var nn = new Vector3[p.verts]; var uv = new Vector2[p.verts]; var ix = new int[p.tris * 3];
                    // (nose to +Z here: z is turned round, and with it the way round of every triangle; the sheets' V runs up)
                    for (int i = 0; i < p.verts; i++) { float x = F(), y = F(), z = F(); v[i] = node.InverseTransformPoint(new Vector3(x, y, -z)); }
                    for (int i = 0; i < p.verts; i++) { float x = F(), y = F(), z = F(); nn[i] = node.InverseTransformDirection(new Vector3(x, y, -z)).normalized; }
                    for (int i = 0; i < p.verts; i++) { float a = F(), b = F(); uv[i] = new Vector2(a, 1f - b); }
                    for (int i = 0; i < p.tris; i++) { int a = System.BitConverter.ToInt32(bin, o), b = System.BitConverter.ToInt32(bin, o + 4), c = System.BitConverter.ToInt32(bin, o + 8); o += 12; ix[i * 3] = a; ix[i * 3 + 1] = c; ix[i * 3 + 2] = b; }
                    var m = new Mesh { name = p.name + "_" + p.sheet, indexFormat = p.verts > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                    m.vertices = v; m.normals = nn; m.uv = uv; m.triangles = ix; m.RecalculateTangents(); m.RecalculateBounds(); Keep(m); tris += p.tris;
                    var go = new GameObject(p.name); go.transform.SetParent(node, false);
                    go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterial = mats[p.sheet];
                }

                // ---- the shell without the painted floor where the real pan, the engine and the gearbox are to be seen
                var pan = root.transform.Find("Still/Floor_Cabin").GetComponent<MeshFilter>().sharedMesh.bounds;
                float scale = def.wheelbase / (motion.Socket(0).z - motion.Socket(2).z);
                // (shut it is the car that opens with everything on it: the closed shell has no bay, and from below one would look out through its hood)
                Mesh Shut(Mesh open)
                {
                    var all = new List<Mesh> { open }; if (def.openingParts != null) all.AddRange(def.openingParts.Select(x => x.mesh)); if (def.looseParts != null) all.AddRange(def.looseParts.Select(x => x.mesh));
                    var m = new Mesh { name = open.name + "_shut", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.CombineMeshes(all.Where(x => x != null).Select(x => new CombineInstance { mesh = x, transform = Matrix4x4.identity }).ToArray(), true, false); return m;
                }
                Mesh Cut(Mesh whole, string name)
                {
                    var toKit = Matrix4x4.Rotate(Quaternion.Euler(0, def.bodyYaw, 0)) ; var v = whole.vertices; var t = whole.triangles; var keep = new List<int>(t.Length); int gone = 0;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = toKit.MultiplyPoint3x4(v[t[i]]) / scale, b = toKit.MultiplyPoint3x4(v[t[i + 1]]) / scale, c = toKit.MultiplyPoint3x4(v[t[i + 2]]) / scale, mid = (a + b + c) / 3f, n = Vector3.Cross(b - a, c - a).normalized;
                        bool under = n.y < -0.3f && mid.y < 0.40f && Mathf.Abs(mid.x) < pan.extents.x + 0.01f && mid.z > pan.min.z - 0.01f && mid.z < 1.60f;      // (from the pan's tail end to the front bumper's lip)
                        if (under) gone++; else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                    }
                    var m = Object.Instantiate(whole); m.name = name; m.triangles = keep.ToArray(); m.RecalculateBounds(); Say($"{name}: {whole.name} {t.Length / 3}t, {gone} of its floor away"); return m;
                }
                var kit = root.AddComponent<InspectionKit>(); kit.profile = profile; kit.finalDrive = 4.4f;
                var worn = new List<(Mesh, string)> { (def.bodyMesh, "Cutaway"), (def.bodyOpenMesh, "Cutaway_open"), (def.lampsUpMesh, "Cutaway_lampsup"), (def.bodyOpenUpMesh, "Cutaway_open_up") }.Where(x => x.Item1 != null).ToList();
                Mesh Whole((Mesh m, string n) x) => x.n == "Cutaway" && def.bodyOpenMesh != null ? Shut(def.bodyOpenMesh) : x.n == "Cutaway_lampsup" && def.bodyOpenUpMesh != null ? Shut(def.bodyOpenUpMesh) : x.m;
                kit.closed = worn.Select(x => x.Item1).ToArray();
                kit.cutaway = worn.Select(x => { string cp = dir + "/" + x.Item2 + ".asset"; AssetDatabase.DeleteAsset(cp); var m = Cut(Whole(x), x.Item2); AssetDatabase.CreateAsset(m, cp); return m; }).ToArray();

                // ---- the engine from below: the one the game puts into this bay, where it puts it (drawn here only while the bay itself is not)
                var body = new GameObject("body"); var bf = body.AddComponent<MeshFilter>(); bf.sharedMesh = def.bodyMesh; body.AddComponent<MeshRenderer>().sharedMaterials = new Material[1];
                bool was = CarParts.On; CarParts.On = true;
                try
                {
                    var spec = CarCatalog.Get(CarModelLibrary.Load(key).key == "civic_eg" ? "honda_civic_sir_ii__eg___91" : "") ?? CarCatalog.All.First(c => CarModelLibrary.KeyFor(c) == key);
                    var bay = CarEngineBay.Preload(bf, def, spec); var r = bay != null ? bay.EngineRenderer : null;
                    if (r == null) { Say("FAIL no engine for this bay"); return false; }
                    var eng = new GameObject("Engine"); eng.transform.SetParent(root.transform, false);
                    var local = Matrix4x4.Scale(Vector3.one / scale) * Matrix4x4.Rotate(Quaternion.Euler(0, def.bodyYaw, 0)) * body.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    eng.transform.localPosition = local.GetColumn(3); eng.transform.localRotation = local.rotation; eng.transform.localScale = local.lossyScale;
                    kit.engine = eng; int laid = 0;
                    // (piece by piece, by their own names: the page lights them, and the bay's merged mesh is no asset)
                    var model = CarEngineBay.EngineAssets.Get(EngineReal.Engine(bay.Choice));
                    foreach (var q in model.pieces) if (q.hd != null) { var g = new GameObject(q.name); g.transform.SetParent(eng.transform, false); g.AddComponent<MeshFilter>().sharedMesh = q.hd; g.AddComponent<MeshRenderer>().sharedMaterial = model.material; laid++; }
                    Say($"engine {bay.Choice.key} at {eng.transform.localPosition} x{eng.transform.localScale.x:0.000}, {laid} pieces");
                }
                finally { CarEngineBay.Release(bf); Object.DestroyImmediate(body); CarParts.On = was; }

                root.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, "Assets/PSXRacing/Resources/RunningGearHD/" + key + ".prefab"); AssetDatabase.SaveAssets();
                Say($"{key}: {pieces.Length} meshes, {tris} triangles, scale {scale:0.0000}, drop {motion.Drop} rise {motion.Rise}");
                return true;
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
