using System.Linq;
using UnityEditor;
using UnityEngine;
namespace PSXRacing.EditorTools
{
    /// <summary>MTNROADS, box only (never committed): are the scripts alive, then one stage build.</summary>
    public static class MtnBoxRun
    {
        static string Sc() => "Assets/PSXRacing/Scenes/" + (System.Environment.GetEnvironmentVariable("PSX_MTN_SCENE") ?? "BlowingRock") + ".unity";
        static float[][] boxes; static float[][] Boxes() => boxes ??= (System.Environment.GetEnvironmentVariable("PSX_MTN_BOX") ?? "540,-1000,1580,520").Split('|').Select(b => b.Split(',').Select(q => float.Parse(q, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToArray();
        /// <summary>Outside every box (PSX_MTN_BOX: "x0,z0,x1,z1;...").</summary>
        static bool Out(float x0, float x1, float z0, float z1) { foreach (var b in Boxes()) if (!(x1 < b[0] || x0 > b[2] || z1 < b[1] || z0 > b[3])) return false; return true; }
        public static int Alive()
        {
            int n = 0, all = 0;
            foreach (var g in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" }))
            { all++; var m = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(g)); if (m != null && m.GetClass() != null) n++; }
            Debug.Log($"[MtnBox] scripts with a class: {n} of {all}");
            return n;
        }
        public static void Build()
        {
            if (Alive() < 300)
            {
                AssetDatabase.ImportAsset("Assets/PSXRacing/Scripts", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate | ForceSync);
                Debug.Log("[MtnBox] scripts imported again: start once more"); EditorApplication.Exit(7); return;
            }
            BankLab.BuildOnly();
            Debug.Log("[MtnBox] build done"); EditorApplication.Exit(0);
        }
        public static void BuildDump()
        {
            if (Alive() < 300) { AssetDatabase.ImportAsset("Assets/PSXRacing/Scripts", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate | ForceSync); EditorApplication.Exit(7); return; }
            BankLab.BuildOnly(); Debug.Log("[MtnBox] build done"); DumpGround();
        }
        public static void BuildPrint()
        {
            if (Alive() < 300) { AssetDatabase.ImportAsset("Assets/PSXRacing/Scripts", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate | ForceSync); EditorApplication.Exit(7); return; }
            BankLab.BuildOnly(); PrintScene(); EditorApplication.Exit(0);
        }
        /// <summary>Everything the built scene holds, one line a component, without the numbers Unity makes anew for each build.</summary>
        /// <summary>What the built scene draws under the points of PSX_MTN_PTS (lines "P x z"): the highest surfaces there, by name.</summary>
        public static void Under()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Sc());
            var ls = System.IO.File.ReadAllLines(System.Environment.GetEnvironmentVariable("PSX_MTN_PTS")); var P = new System.Collections.Generic.List<Vector2>(); var F = new System.Globalization.CultureInfo("en-US");
            foreach (var l in ls) if (l.StartsWith("P ")) { var q = l.Split(' '); P.Add(new Vector2(float.Parse(q[1], F), float.Parse(q[2], F))); }
            var hit = new System.Collections.Generic.List<(float y, string n)>[P.Count]; for (int i = 0; i < P.Count; i++) hit[i] = new System.Collections.Generic.List<(float, string)>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                var r = mf.GetComponent<MeshRenderer>(); if (r == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue; var b = r.bounds; System.Collections.Generic.List<int> k = null;
                for (int i = 0; i < P.Count; i++) if (P[i].x >= b.min.x && P[i].x <= b.max.x && P[i].y >= b.min.z && P[i].y <= b.max.z) (k = k ?? new System.Collections.Generic.List<int>()).Add(i);
                if (k == null) continue; var v = mf.sharedMesh.vertices; var t = mf.sharedMesh.triangles; var m = mf.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                for (int j = 0; j + 2 < t.Length; j += 3)
                {
                    Vector3 A = v[t[j]], B = v[t[j + 1]], C = v[t[j + 2]]; float d = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (d > -1e-8f && d < 1e-8f) continue;
                    foreach (int i in k) { float X = P[i].x - A.x, Z = P[i].y - A.z, u = (X * (C.z - A.z) - (C.x - A.x) * Z) / d, w = ((B.x - A.x) * Z - X * (B.z - A.z)) / d; if (u >= -1e-5f && w >= -1e-5f && u + w <= 1.00001f) hit[i].Add((A.y + u * (B.y - A.y) + w * (C.y - A.y), mf.name + (d < 0f ? "" : " (from below)"))); }
                }
            }
            var o = new System.Text.StringBuilder(); int at = 0;
            foreach (var l in ls) { if (!l.StartsWith("P ")) { o.AppendLine(l); continue; } hit[at].Sort((x, y) => y.y.CompareTo(x.y)); o.Append("  ").Append(l).Append(": "); for (int i = 0; i < hit[at].Count && i < 5; i++) o.Append(hit[at][i].n).Append(' ').Append(hit[at][i].y.ToString("0.00", F)).Append("; "); o.AppendLine(hit[at].Count == 0 ? "NOTHING" : ""); at++; }
            System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("PSX_MTN_PRINT"), o.ToString()); UnityEditor.EditorApplication.Exit(0);
        }
        /// <summary>The whole outline of the new surfaces (PSX_MTN_RIMS, rimpts.py): what is drawn uppermost just inside, 1 in outside and 1 ft outside of it.</summary>
        public static void Rims()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Sc()); RimsNow(); UnityEditor.EditorApplication.Exit(0);
        }
        static void RimsNow()
        {
            var F = new System.Globalization.CultureInfo("en-US"); var ls = System.IO.File.ReadAllLines(System.Environment.GetEnvironmentVariable("PSX_MTN_RIMS")); int n = ls.Length * 3; var px = new float[n]; var pz = new float[n]; var y = new float[n]; var nm = new string[n];
            var cell = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>>(); long Key(int a, int b) => ((long)a << 32) ^ (uint)b;
            for (int i = 0; i < ls.Length; i++)
            {
                var q = ls[i].Split(' '); for (int k = 0; k < 3; k++) { int j = i * 3 + k; px[j] = float.Parse(q[3 + 2 * k], F); pz[j] = float.Parse(q[4 + 2 * k], F); y[j] = -1e9f; long c = Key(Mathf.FloorToInt(px[j]), Mathf.FloorToInt(pz[j])); if (!cell.TryGetValue(c, out var l)) cell[c] = l = new System.Collections.Generic.List<int>(); l.Add(j); }
            }
            var skip = new System.Text.RegularExpressions.Regex("Forest|Crown|Tree|Grass|Fern|Shrub|Card|StandIn|Bush|Trunk|Leaves|Weed|Rail|Fence|Signal|Lamp|Bridge|Pier|Post|Sign|Pole|Wire|Boulder|Decal");
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                var r = mf.GetComponent<MeshRenderer>(); if (r == null || !r.enabled || mf.sharedMesh == null || !mf.sharedMesh.isReadable || skip.IsMatch(mf.name)) continue; var b = r.bounds; if (b.max.x < 300f || b.min.x > 1900f || b.max.z < -1300f || b.min.z > 800f) continue;
                var v = mf.sharedMesh.vertices; var t = mf.sharedMesh.triangles; var m = mf.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                for (int j = 0; j + 2 < t.Length; j += 3)
                {
                    Vector3 A = v[t[j]], B = v[t[j + 1]], C = v[t[j + 2]]; float d = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (d > -1e-8f) continue;   // seen from above only
                    int x0 = Mathf.FloorToInt(Mathf.Min(A.x, Mathf.Min(B.x, C.x))), x1 = Mathf.FloorToInt(Mathf.Max(A.x, Mathf.Max(B.x, C.x))), z0 = Mathf.FloorToInt(Mathf.Min(A.z, Mathf.Min(B.z, C.z))), z1 = Mathf.FloorToInt(Mathf.Max(A.z, Mathf.Max(B.z, C.z))); if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 250000) continue;
                    for (int cx = x0; cx <= x1; cx++) for (int cz = z0; cz <= z1; cz++) if (cell.TryGetValue(Key(cx, cz), out var l)) foreach (int i in l)
                    { float X = px[i] - A.x, Z = pz[i] - A.z, u = (X * (C.z - A.z) - (C.x - A.x) * Z) / d, w = ((B.x - A.x) * Z - X * (B.z - A.z)) / d; if (u < -1e-5f || w < -1e-5f || u + w > 1.00001f) continue; float h = A.y + u * (B.y - A.y) + w * (C.y - A.y); if (h > y[i]) { y[i] = h; nm[i] = mf.name; } }
                }
            }
            using (var o = new System.IO.StreamWriter(System.Environment.GetEnvironmentVariable("PSX_MTN_RIMOUT"))) for (int i = 0; i < ls.Length; i++) { var q = ls[i].Split(' '); o.Write(q[0] + " " + q[1] + " " + q[2]); for (int k = 0; k < 3; k++) o.Write(" " + y[i * 3 + k].ToString("0.000", F) + " " + (nm[i * 3 + k] ?? "NOTHING").Replace(' ', '_')); o.WriteLine(); }
        }
        /// <summary>The ground, the lap's road and the other side roads round the new surfaces, triangle by triangle (PSX_MTN_PRINT).</summary>
        public static void DumpGround()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Sc()); var F = new System.Globalization.CultureInfo("en-US"); var ok = new System.Text.RegularExpressions.Regex(System.Environment.GetEnvironmentVariable("PSX_MTN_ALL") == "1" ? "^(?!.*(Forest|Crown|Tree|Grass|Fern|Shrub|Card|StandIn|Bush|Trunk|Leaves|Weed|Sky|Cloud|Far|Car|Wheel|Backdrop|Ridge))" : "^(GroundN|SideRoad_|RoadEdge|Road$|Road_|Kerb|Shoulder)");
            var all = new System.Collections.Generic.HashSet<string>(); using (var o = new System.IO.StreamWriter(System.Environment.GetEnvironmentVariable("PSX_MTN_PRINT")))
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                {
                    var r = mf.GetComponent<MeshRenderer>(); if (r == null || !r.enabled || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue; var b = r.bounds; if (Out(b.min.x, b.max.x, b.min.z, b.max.z)) continue; all.Add(System.Text.RegularExpressions.Regex.Replace(mf.name, "[-0-9_]+", "#"));
                    if (!ok.IsMatch(mf.name)) continue; var v = mf.sharedMesh.vertices; var m = mf.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]); o.WriteLine("M " + mf.name);
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) { var t = mf.sharedMesh.GetTriangles(s); var mt = s < r.sharedMaterials.Length && r.sharedMaterials[s] != null ? r.sharedMaterials[s].name.Replace(' ', '_') : "-"; o.WriteLine("S " + mt); for (int j = 0; j + 2 < t.Length; j += 3) { Vector3 A = v[t[j]], B = v[t[j + 1]], C = v[t[j + 2]]; if (Out(Mathf.Min(A.x, Mathf.Min(B.x, C.x)), Mathf.Max(A.x, Mathf.Max(B.x, C.x)), Mathf.Min(A.z, Mathf.Min(B.z, C.z)), Mathf.Max(A.z, Mathf.Max(B.z, C.z)))) continue; o.WriteLine(string.Join(" ", new[] { A.x, A.y, A.z, B.x, B.y, B.z, C.x, C.y, C.z }.Select(x => x.ToString("0.###", F)))); } }
                }
            // the plants: where each one stands (root), its height, its model
            var mfs = Object.FindFirstObjectByType<PSXRacing.MeshForest>(); if (mfs != null && mfs.inst != null) using (var o = new System.IO.StreamWriter(System.Environment.GetEnvironmentVariable("PSX_MTN_PRINT") + ".plants"))
                for (int i = 0; i < mfs.inst.Length; i++)
                {
                    var p = mfs.transform.TransformPoint(mfs.inst[i]); if (Out(p.x, p.x, p.z, p.z)) continue; var sv = mfs.instScaleVar[i]; var vr = mfs.variants[(int)sv.y]; string nm = "-"; foreach (var l in vr.lods) if (l != null) { nm = l.name.Replace(' ', '_'); break; }
                    o.WriteLine(p.x.ToString("0.00", F) + " " + p.y.ToString("0.00", F) + " " + p.z.ToString("0.00", F) + " " + (vr.height * sv.x).ToString("0.00", F) + " " + nm);
                }
            // how coarse the player's half precision makes the land's texture coordinates (metres of ground a step)
            float worst = 0f; int over = 0, seen_ = 0; string wn = "";
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable || !System.Text.RegularExpressions.Regex.IsMatch(mf.name, "^(GroundN|SideRoad_[0-9]|SideRoad_W[0-9]+_(KerbLand|Floor|Bed)|RoadEdge)")) continue; float mx = 0f; foreach (var q in mf.sharedMesh.uv) mx = Mathf.Max(mx, Mathf.Max(Mathf.Abs(q.x), Mathf.Abs(q.y)));
                float st = Mathf.Pow(2f, Mathf.Floor(Mathf.Log(Mathf.Max(mx, 1f), 2f)) - 10f) * 13f; seen_++; if (st > 0.45f) over++; if (st > worst) { worst = st; wn = mf.name; }
            }
            Debug.Log($"[MtnBox] UVCHECK {(over == 0 ? "ok" : "FAIL")}: {over} of {seen_} land meshes with steps over 18 in in the player, worst {worst:0.00} m ({wn})");
            Debug.Log("[MtnBox] names there: " + string.Join(" ", all)); UnityEditor.EditorApplication.Exit(0);
        }
        public static void PrintScene()
        {
            var sc = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Sc()); var seen = new System.Collections.Generic.Dictionary<Mesh, string>(); int lines = 0;
            var id = new System.Text.RegularExpressions.Regex("\"(instanceID|fileID)\":-?[0-9]+"); var wd = new System.Text.RegularExpressions.Regex("\"(wideL|wideR|laneF|laneB|ownMid|wideFlag)\":\\[\\],?"); var md = System.Security.Cryptography.MD5.Create();
            string MeshId(Mesh m)
            {
                if (m == null) return "none"; if (seen.TryGetValue(m, out var h)) return h; var x = new Hash128();
                x.Append(m.vertices); x.Append(m.normals); x.Append(m.tangents); x.Append(m.colors32); for (int c = 0; c < 4; c++) { var u = new System.Collections.Generic.List<Vector4>(); m.GetUVs(c, u); x.Append(u); }
                for (int k = 0; k < m.subMeshCount; k++) x.Append(m.GetIndices(k)); return seen[m] = m.name + " v" + m.vertexCount + " " + x;
            }
            using (var w = new System.IO.StreamWriter(System.Environment.GetEnvironmentVariable("PSX_MTN_PRINT")))
            {
                void Go(Transform t, string path)
                {
                    var p = t.localPosition; var q = t.localRotation; var c = t.localScale; var g = t.gameObject;
                    w.WriteLine($"{path} | GO {g.activeSelf} {g.layer} {g.tag} {(int)GameObjectUtility.GetStaticEditorFlags(g)} {p.x:R} {p.y:R} {p.z:R} {q.x:R} {q.y:R} {q.z:R} {q.w:R} {c.x:R} {c.y:R} {c.z:R}"); lines++;
                    foreach (var k in g.GetComponents<Component>())
                    {
                        if (k == null || k is Transform) continue; string js = wd.Replace(id.Replace(EditorJsonUtility.ToJson(k), "#"), ""), more = "";
                        if (k is MeshFilter mf) more = MeshId(mf.sharedMesh); else if (k is MeshCollider mc) more = MeshId(mc.sharedMesh); else if (k is Renderer r) { foreach (var mt in r.sharedMaterials) more += (mt != null ? mt.name : "none") + ","; }
                        w.WriteLine($"{path} | {k.GetType().Name} {more} {js.Length} {System.BitConverter.ToString(md.ComputeHash(System.Text.Encoding.UTF8.GetBytes(js))).Replace("-", "")}"); lines++;
                    }
                    for (int i = 0; i < t.childCount; i++) Go(t.GetChild(i), path + "/" + t.GetChild(i).name + "#" + i);
                }
                foreach (var r in sc.GetRootGameObjects()) Go(r.transform, r.name);
            }
            Debug.Log("[MtnBox] printed " + lines + " lines, " + seen.Count + " meshes");
        }
        /// <summary>The places (PSX_SHOT_SPOTS), then tiles from straight above, north up (PSX_MTN_TILES: "x0,z0,size,ppm;...").</summary>
        public static void Shots()
        {
            var t0 = System.DateTime.Now;
            Views();
            Debug.Log("[MtnBox] views after " + (System.DateTime.Now - t0).TotalSeconds.ToString("0") + " s");
            string tiles = System.Environment.GetEnvironmentVariable("PSX_MTN_TILES") ?? "";
            string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Screenshots");
            if (tiles.Length > 0)
            {
                var path = Object.FindFirstObjectByType<PSXRacing.TrackPath>();
                bool fog = RenderSettings.fog; RenderSettings.fog = false;
                Shader.SetGlobalFloat("_PSXFogOff", 1f);
                foreach (var n in new[] { "Track/Forest", "Track/ForestNear", "Track/ForestFar" }) { var g = GameObject.Find(n); if (g != null) g.SetActive(false); }
                var go = new GameObject("mtnTop"); var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.orthographic = true; cam.nearClipPlane = 1f; cam.farClipPlane = 400f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.magenta;
                foreach (var part in tiles.Split(';'))
                {
                    var f = part.Split(','); if (f.Length < 4) continue;
                    float P(int k) => float.Parse(f[k], System.Globalization.CultureInfo.InvariantCulture);
                    float x0 = P(0), z0 = P(1), size = P(2), ppm = P(3); int px = Mathf.RoundToInt(size * ppm);
                    float y = path.GetPoint(path.NearestIndex(new Vector3(x0 + size / 2, 0, z0 + size / 2))).y;
                    cam.orthographicSize = size / 2; cam.aspect = 1f;
                    go.transform.SetPositionAndRotation(new Vector3(x0 + size / 2, y + 200f, z0 + size / 2), Quaternion.LookRotation(Vector3.down, Vector3.forward));
                    var rt = new RenderTexture(px, px, 32, RenderTextureFormat.ARGB32); rt.Create();
                    var rq = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, rq);
                    var was = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(px, px, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, px, px), 0, 0); tex.Apply(); RenderTexture.active = was;
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"mtn_top_{f[0]}_{f[1]}.jpg"), tex.EncodeToJPG(90));
                    Object.DestroyImmediate(tex); rt.Release();
                }
                RenderSettings.fog = fog;
            }
            Dump(System.IO.Path.Combine(dir, "mtn_wide_mesh.txt"));
            Debug.Log("[MtnBox] shots done after " + (System.DateTime.Now - t0).TotalSeconds.ToString("0") + " s"); EditorApplication.Exit(0);
        }
        /// <summary>The PC picture (PCLook) at PSX_SHOT_SPOTS "wp:name,...": the driver's eye and one from 14 m up behind it, the race cars away, noon.</summary>
        static void Views()
        {
            var log = new System.Text.StringBuilder();
            var def = System.Array.Find(TrackCatalog.All, x => x.id == (System.Environment.GetEnvironmentVariable("PSX_MTN_SCENE") ?? "BlowingRock"));
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Debug.LogError("[MtnBox] no scene"); return; }
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.enabled = false;
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None)) cv.PreviewShow(false);
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None)) cc.gameObject.SetActive(false);
            Light sun = null; foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            if (sun != null) TimeOfDay.Apply(int.TryParse(System.Environment.GetEnvironmentVariable("PSX_MTN_HOUR"), out int hh) ? hh : TimeOfDay.Noon, sun);
            var pg = Object.FindFirstObjectByType<PSXGlobals>(); if (pg != null) pg.Apply();
            var keep = PSXQuality.Current; PSXQuality.Current = PSXPixels.HD;
            PCLook.On(log); Debug.Log("[MtnBox] " + log);
            var path = Object.FindFirstObjectByType<PSXRacing.TrackPath>();
            string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Screenshots", System.Environment.GetEnvironmentVariable("PSX_MTN_OUT") ?? "mtn"); System.IO.Directory.CreateDirectory(dir);
            bool first = true;
            foreach (var part in (System.Environment.GetEnvironmentVariable("PSX_SHOT_SPOTS") ?? "2025:v8100").Split(','))
            {
                var kv = part.Split(':'); int i = int.Parse(kv[0]);
                Vector3 at = path.GetPoint(i), fwd = path.GetPoint(i + 1) - path.GetPoint(i - 1); fwd.y = 0f; fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                Vector3 seat = at + right * 1.6f + Vector3.up * 1.25f - right * 0.35f;
                var way = Quaternion.LookRotation(fwd + Vector3.down * 0.03f, Vector3.up);
                foreach (var (nm, eye, rot, fov) in new[] { ("driver", seat, way, 50f), ("high", at - fwd * 22f + Vector3.up * 14f, Quaternion.LookRotation(fwd * 40f + Vector3.down * 12f, Vector3.up), 60f) })
                {
                    cam.transform.SetPositionAndRotation(eye, rot); cam.fieldOfView = fov;
                    int n = PCLook.Trees(cam); if (first) { Debug.Log("[MtnBox] forests drawn " + n); var warm = PCLook.Shot(cam); Object.DestroyImmediate(warm); first = false; }
                    var tex = PCLook.Shot(cam);
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"{kv[1]}_{nm}.png"), tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                }
            }
            string cf = System.Environment.GetEnvironmentVariable("PSX_MTN_WORK") + "/" + (System.Environment.GetEnvironmentVariable("PSX_MTN_CAMFILE") ?? "cams.txt"); var ic = System.Globalization.CultureInfo.InvariantCulture;
            // PSX_MTN_DRESSES "0,1,2,3,4,3b": the views once per season as the game wears it (SeasonDress never wakes in an opened scene: base materials = the fall floor under undressed trees). "b" = the fall floor without its copper
            var dresses = (System.Environment.GetEnvironmentVariable("PSX_MTN_DRESSES") ?? "").Split(',');
            foreach (var ds in dresses)
            {
            string tail = "";
            if (ds.Length > 0) { Dress(ds[0] - '0', ds.EndsWith("b")); tail = "_" + ds; }
            if (System.IO.File.Exists(cf) && System.Environment.GetEnvironmentVariable("PSX_MTN_CAMS") == "1") foreach (var l in System.IO.File.ReadLines(cf))
            {
                // name, station, metres right of the line, metres up; the point looked at the same way; field of view
                var f = l.Split(' '); if (f.Length < 8) continue; float N(int k) => float.Parse(f[k], ic);
                Vector3 At(float st, float v, float h) { float u = st / path.spacing; int i = Mathf.FloorToInt(u); Vector3 a = path.GetPoint(i), b = path.GetPoint(i + 1), d = b - a; d.y = 0f; d.Normalize(); return Vector3.Lerp(a, b, u - i) + Vector3.Cross(Vector3.up, d) * v + Vector3.up * h; }
                Vector3 e = At(N(1), N(2), N(3)); cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(At(N(4), N(5), N(6)) - e, Vector3.up)); cam.fieldOfView = N(7);
                PCLook.Trees(cam); var tex = PCLook.Shot(cam); System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "cam_" + f[0] + tail + ".png"), tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                if (f[0].StartsWith("teeth"))
                {   // the same view with curbs and lawns throwing shadows, as they did before 12-27
                    var rs = System.Array.FindAll(Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None), r => r.name.StartsWith("SideRoad_W") && (r.name.EndsWith("_Curbs") || r.name.EndsWith("_Land"))); foreach (var r in rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    var t2 = PCLook.Shot(cam); System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "cam_" + f[0] + "_before.png"), t2.EncodeToPNG()); Object.DestroyImmediate(t2); foreach (var r in rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            }
            if (floorWas != null) foreach (var kv in floorWas) { kv.Key.SetColor("_Color", kv.Value.Item1); kv.Key.SetColor("_BlendTint", kv.Value.Item2); }
            PSXQuality.Current = keep;
        }
        static System.Collections.Generic.Dictionary<Material, (Color, Color)> floorWas;
        /// <summary>The season's dress on the opened scene, by the game's own SeasonDress; brown = the leaf floor's copper tint taken off (in memory, put back at the end).</summary>
        static void Dress(int dress, bool brown)
        {
            var sd = Object.FindFirstObjectByType<PSXRacing.SeasonDress>(FindObjectsInactive.Include); if (sd == null) { Debug.LogError("[MtnBox] no SeasonDress"); return; }
            var fl = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            typeof(PSXRacing.SeasonDress).GetField("current", fl).SetValue(null, sd); typeof(PSXRacing.SeasonDress).GetMethod("Register", fl).Invoke(sd, null); sd.Apply(dress, dress, false);
            if (floorWas != null) { foreach (var kv in floorWas) { kv.Key.SetColor("_Color", kv.Value.Item1); kv.Key.SetColor("_BlendTint", kv.Value.Item2); } floorWas = null; }
            var log = new System.Text.StringBuilder("[MtnBox] dress " + dress + (brown ? " brown" : "") + ":"); var seen = new System.Collections.Generic.HashSet<Material>(); if (brown) floorWas = new System.Collections.Generic.Dictionary<Material, (Color, Color)>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) foreach (var m in r.sharedMaterials)
            {
                if (m == null || !seen.Add(m) || !(m.name.Contains("_Ground") || m.name.Contains("_RoadEdge") || m.name.Contains("_Bank"))) continue;
                if (brown && (m.name.Contains("_Ground") || m.name.Contains("_RoadEdge")) && m.HasProperty("_BlendTint"))
                {
                    bool edge = m.name.Contains("_RoadEdge"); floorWas[m] = (m.GetColor("_Color"), m.GetColor("_BlendTint"));
                    if (edge) m.SetColor("_BlendTint", new Color(BrownFloor.r / 1.10f, BrownFloor.g / 0.98f, BrownFloor.b / 0.80f, 1f)); else { m.SetColor("_Color", BrownFloor); m.SetColor("_BlendTint", new Color(1f / BrownFloor.r, 1f / BrownFloor.g, 1f / BrownFloor.b, 1f)); }
                }
                log.Append(" " + m.name + "=" + (m.mainTexture != null ? m.mainTexture.name : "-") + m.color);
            }
            Debug.Log(log.ToString());
        }
        static readonly Color BrownFloor = new Color(0.86f, 0.80f, 0.70f, 1f);
        /// <summary>No card needed: the pieces to a file, and what a ray from 40 m up meets over every square metre of the paved area (the file C:/.../need.txt: "x z y").</summary>
        public static void Census()
        {
            var def = System.Array.Find(TrackCatalog.All, x => x.id == "BlowingRock");
            if (!PSXScreenshotTool.Open(def, out _, out _)) { Debug.LogError("[MtnBox] no scene"); EditorApplication.Exit(5); return; }
            var ic = System.Globalization.CultureInfo.InvariantCulture; string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Screenshots"); System.IO.Directory.CreateDirectory(dir);
            Dump(System.IO.Path.Combine(dir, "mtn_wide_mesh.txt")); Physics.SyncTransforms();
            var hits = new RaycastHit[64];
            using (var w = new System.IO.StreamWriter(System.IO.Path.Combine(dir, "mtn_census.txt")))
                foreach (var l in System.IO.File.ReadLines(System.Environment.GetEnvironmentVariable("PSX_MTN_WORK") + "/census_pts.txt"))
                {
                    var f = l.Split(' '); float x = float.Parse(f[0], ic), z = float.Parse(f[1], ic), y = float.Parse(f[2], ic);
                    int n = Physics.RaycastNonAlloc(new Vector3(x, y + 40f, z), Vector3.down, hits, 60f);
                    System.Array.Sort(hits, 0, n, System.Collections.Generic.Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));
                    w.Write(l); for (int k = 0; k < n; k++) w.Write(" | " + hits[k].collider.name + " " + (hits[k].point.y - y).ToString("0.00", ic)); w.WriteLine();
                }
            // every renderer whose box stands over the piece, with its name (what has no collider)
            using (var w = new System.IO.StreamWriter(System.IO.Path.Combine(dir, "mtn_rend.txt")))
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                { var b = r.bounds; w.WriteLine($"{r.name}|{(r.transform.parent != null ? r.transform.parent.name : "")}|{b.min.x.ToString("0.0", ic)}|{b.min.z.ToString("0.0", ic)}|{b.max.x.ToString("0.0", ic)}|{b.max.z.ToString("0.0", ic)}|{b.min.y.ToString("0.0", ic)}|{b.max.y.ToString("0.0", ic)}"); }
            Debug.Log("[MtnBox] census done"); EditorApplication.Exit(0);
        }
        /// <summary>What stands in the scene: every piece of the wide road, material by material, in world metres.</summary>
        static void Dump(string file)
        {
            var root = GameObject.Find("WideRoad"); if (root == null) { Debug.Log("[MtnBox] no WideRoad in the scene"); return; }
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            using (var w = new System.IO.StreamWriter(file))
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                {
                    var m = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>(); if (m == null || mr == null) continue;
                    var v = m.vertices; var tr = mf.transform;
                    for (int s = 0; s < m.subMeshCount && s < mr.sharedMaterials.Length; s++)
                    {
                        var t = m.GetTriangles(s); w.WriteLine($"M {mf.name} | {(mr.sharedMaterials[s] != null ? mr.sharedMaterials[s].name : "none")} | {t.Length / 3}");
                        for (int k = 0; k < t.Length; k++) { var q = tr.TransformPoint(v[t[k]]); w.Write(q.x.ToString("0.###", ic)); w.Write(' '); w.Write(q.y.ToString("0.###", ic)); w.Write(' '); w.Write(q.z.ToString("0.###", ic)); w.Write(k % 3 == 2 ? '\n' : ' '); }
                    }
                }
        }
        const ImportAssetOptions ForceSync = ImportAssetOptions.ForceSynchronousImport;
    }
}
