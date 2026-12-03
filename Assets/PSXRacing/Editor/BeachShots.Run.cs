using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing;
using Debug = UnityEngine.Debug;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BEACH ROUND'S PROOF (edit mode, batch, no play mode): per venue (BS_VENUES, default EmeraldIsle) the scene
    /// built OLD (PSX_BEACH_DUNES=0) then NEW, and from each the same cameras - the start-line chase view, the chase
    /// view every 100 m along the run, one from the dune crest toward the sea, a 300 m plan from above - at noon
    /// clear, overcast and dusk, 1920x1080. NEW also without its plants (the plant mask). Per view and build a class
    /// map from rays (ground, sand, marsh, sea, road, verge, other; near / middle / far / horizon) for the light
    /// measure (tools/beach_measure.py), and the start-line frame cost OLD | NEW.
    /// </summary>
    public static partial class BeachShots
    {
        public static void Run()
        {
            Directory.CreateDirectory(OutDir);
            var rep = new StringBuilder();
            string modes = Env("BS_MODES", "old,new");
            foreach (var raw in Env("BS_VENUES", "EmeraldIsle").Split(','))
            {
                string id = raw.Trim();
                TrackCatalog.TrackDef def = null;
                foreach (var d in TrackCatalog.Scened) if (d.id == id) def = d;
                if (def == null) { rep.AppendLine("no venue " + id); continue; }
                foreach (var mode in modes.Split(','))
                {
                    try
                    {
                        System.Environment.SetEnvironmentVariable("PSX_BEACH_DUNES", mode == "old" ? "0" : "1");
                        // "plants": the dress with PSX_BEACH_PLANTS=1 (off by default)
                        System.Environment.SetEnvironmentVariable("PSX_BEACH_PLANTS", mode == "plants" ? "1" : "0");
                        if (Env("BS_SKIPBUILD", "0") != "1")
                        {
                            var t0 = System.DateTime.Now;
                            PSXRacingBuilder.BuildOneForLab(def);
                            string blog = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log.txt");
                            if (File.Exists(blog)) File.Copy(blog, Path.Combine(OutDir, $"buildlog_{id}_{mode}.txt"), true);
                            rep.AppendLine($"{id} {mode}: built in {(System.DateTime.Now - t0).TotalMinutes:0.0} min");
                        }
                        Shoot(def, mode, rep);
                    }
                    catch (System.Exception e) { rep.AppendLine($"{id} {mode}: EXCEPTION {e}"); }
                    File.WriteAllText(Path.Combine(OutDir, "report.txt"), rep.ToString());
                }
            }
            System.Environment.SetEnvironmentVariable("PSX_BEACH_DUNES", null);
            File.WriteAllText(Path.Combine(OutDir, "report.txt"), rep.ToString());
            Debug.Log("[BeachShots] " + rep);
        }

        struct View { public string name; public Vector3 eye; public Quaternion rot; public bool plan; }

        static void Shoot(TrackCatalog.TrackDef def, string mode, StringBuilder rep)
        {
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) { rep.AppendLine("open failed " + def.id); return; }
            var path = Object.FindFirstObjectByType<TrackPath>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var plants = GameObject.Find("BeachPlants");
            var forest = plants != null ? plants.GetComponent<MeshForest>() : null;
            // colliders on everything under the ground (far ring, horizon, sea) for the class rays; never saved
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (mr.GetComponent<Collider>() != null) continue;
                var mfl = mr.GetComponent<MeshFilter>();
                if (mfl == null || mfl.sharedMesh == null) continue;
                string n = mr.name;
                if (n.StartsWith("GroundF_") || n.StartsWith("Horizon") || n == "Sea" || n.StartsWith("Sea") || n.StartsWith("GroundN_"))
                    mr.gameObject.AddComponent<MeshCollider>().sharedMesh = mfl.sharedMesh;
            }
            Physics.SyncTransforms();

            // THE VIEWS
            var views = new List<View>();
            var pf = player.transform.forward; pf.y = 0f; pf.Normalize();
            Vector3 carP = player.transform.position;
            Quaternion Chase(Vector3 fwd) => Quaternion.LookRotation(fwd) * Quaternion.Euler(6f, 0f, 0f);
            views.Add(new View { name = "a_start", eye = carP - pf * 6.2f + Vector3.up * 2.0f, rot = Chase(pf) });
            int n0 = NearestStation(path, carP);
            float spacing = Vector3.Distance(path.GetPoint(0), path.GetPoint(1));
            int step = Mathf.Max(1, Mathf.RoundToInt(100f / Mathf.Max(0.5f, spacing)));
            int k = 1;
            for (int i = n0 + step; i < path.Count - 4 && k <= 6; i += step, k++)
            {
                var p = path.GetPoint(i); var t = path.GetTangent(i); t.y = 0f; t.Normalize();
                views.Add(new View { name = $"b_run{k * 100:000}", eye = p - t * 6.2f + Vector3.up * 2.4f, rot = Chase(t) });
            }
            // the dune crest nearest the start: the highest ground 60-400 m south of the start line
            Vector3 crest = Vector3.zero; float best = float.MinValue;
            for (float dz = 60f; dz < 420f; dz += 4f)
                for (float dx = -120f; dx <= 120f; dx += 8f)
                {
                    var o = new Vector3(carP.x + dx, 300f, carP.z - dz);
                    if (!Physics.Raycast(o, Vector3.down, out var h, 600f) || !h.collider.name.StartsWith("GroundN_")) continue;
                    if (h.point.y > best) { best = h.point.y; crest = h.point; }
                }
            if (best > float.MinValue)
                views.Add(new View { name = "c_dune", eye = crest + Vector3.up * 1.7f, rot = Quaternion.LookRotation(Vector3.back) * Quaternion.Euler(8f, 0f, 0f) });
            // the plan: 300 m wide from the road to the sea, low enough that the plants are within their draw range
            views.Add(new View { name = "d_plan", eye = carP + Vector3.up * 150f + Vector3.back * 130f, rot = Quaternion.Euler(90f, 0f, 0f), plan = true });
            rep.AppendLine($"{def.id} {mode}: start at {carP}, crest {(best > float.MinValue ? crest.ToString() : "none")}, {views.Count} views, plants {(forest != null ? forest.inst.Length.ToString() : "none")}");

            // the class maps (geometry: the same at every hour)
            foreach (var v in views) ClassMap(cam, v, $"{def.id}_{v.name}_{mode}");

            // the game's own look switches (edit mode never pushed them): the leaf light as the player has it
            RainLook.LeafLight = Env("PSX_LEAFLIGHT", "0") == "1";
            int oldW = RaceHandoff.WeatherOverride; RaceHandoff.WeatherOverride = -1;
            PSXScreenshotTool.HeightOverride = 1080;
            try
            {
                foreach (var (hour, sky, tag) in new[] { (TimeOfDay.Noon, SkyKind.Clear, "noon"), (TimeOfDay.Noon, SkyKind.Overcast, "overcast"), (TimeOfDay.Dusk, SkyKind.Clear, "dusk") })
                {
                    Seasons.Forced = null; Seasons.Invalidate();
                    var w = Seasons.Now; w.fog = false; w.sky = sky; w.precip = PrecipKind.None; w.precipRate = 0f;
                    Seasons.Forced = w;
                    TimeOfDay.Apply(hour, sun);
                    var globals = Object.FindFirstObjectByType<PSXGlobals>();
                    if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
                    foreach (var v in views)
                    {
                        string nm = $"bs_{def.id}_{v.name}_{tag}_{mode}";
                        Frame(cam, v, nm, forest);
                        if (forest != null && v.name != "d_plan")
                        {
                            plants.SetActive(false);
                            Frame(cam, v, nm + "_noplants", null);
                            plants.SetActive(true);
                        }
                    }
                }
                // THE COST at the start line, noon clear: 60 renders back to back
                {
                    Seasons.Forced = null; Seasons.Invalidate();
                    var w = Seasons.Now; w.sky = SkyKind.Clear; Seasons.Forced = w;
                    TimeOfDay.Apply(TimeOfDay.Noon, sun);
                    float ms = Cost(cam, views[0], forest, 60);
                    float msRun = views.Count > 3 ? Cost(cam, views[3], forest, 60) : 0f;
                    rep.AppendLine($"{def.id} {mode}: COST start view {ms:0.00} ms a frame, run view {views[Mathf.Min(3, views.Count - 1)].name} {msRun:0.00} ms (edit mode, 1920x1080, wall time incl. readback sync; {SystemInfo.graphicsDeviceName})");
                    if (forest != null)
                    {
                        rep.AppendLine($"{def.id} {mode}: PLANTS near the start view: {PlantTris(forest, views[0].eye)}");
                        // the edit-mode CPU bucket alone (the game culls on the GPU where it can): 60 DrawNow, no render
                        Place(cam, views[0]);
                        var sw = Stopwatch.StartNew();
                        for (int i = 0; i < 60; i++) forest.DrawNow(cam);
                        sw.Stop();
                        rep.AppendLine($"{def.id} {mode}: of which the edit-mode CPU bucketing (DrawNow alone) {sw.Elapsed.TotalMilliseconds / 60:0.00} ms a frame");
                    }
                }
            }
            finally
            {
                Seasons.Forced = null; Seasons.Invalidate();
                RaceHandoff.WeatherOverride = oldW;
                PSXScreenshotTool.HeightOverride = 0;
            }
            // move the frames into the out folder
            string shots = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots");
            foreach (var f in Directory.GetFiles(shots, "bs_" + def.id + "_*"))
            {
                string dst = Path.Combine(OutDir, Path.GetFileName(f));
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(f, dst);
            }
        }

        static int NearestStation(TrackPath path, Vector3 p)
        {
            int bi = 0; float bd = float.MaxValue;
            for (int i = 0; i < path.Count; i++) { float d = (path.GetPoint(i) - p).sqrMagnitude; if (d < bd) { bd = d; bi = i; } }
            return bi;
        }

        static void Place(Camera cam, View v)
        {
            cam.transform.SetPositionAndRotation(v.eye, v.rot);
            cam.orthographic = v.plan;
            if (v.plan) cam.orthographicSize = 150f / (16f / 9f);
        }

        static void Frame(Camera cam, View v, string name, MeshForest forest)
        {
            bool ortho = cam.orthographic; float os = cam.orthographicSize; float far = cam.farClipPlane;
            Place(cam, v);
            if (v.plan) cam.farClipPlane = Mathf.Max(far, 1200f);
            if (forest != null) { MeshForest.MeshTreesOn = true; forest.DrawNow(cam); }
            PSXScreenshotTool.ShotAs(cam, name, v.eye, v.rot);
            cam.orthographic = ortho; cam.orthographicSize = os; cam.farClipPlane = far;
        }

        /// <summary>Rays through a 192x108 grid: R = class (0 sky, 1 ground, 2 sand, 3 marsh, 4 sea, 5 road, 6 verge,
        /// 7 other) x 30, G = layer (0 near &lt; 60 m, 1 middle &lt; 250, 2 far &lt; 900, 3 horizon) x 60.</summary>
        static void ClassMap(Camera cam, View v, string name)
        {
            bool ortho = cam.orthographic; float os = cam.orthographicSize;
            Place(cam, v);
            const int W = 192, H = 108;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var ray = cam.ViewportPointToRay(new Vector3((x + 0.5f) / W, (y + 0.5f) / H, 0f));
                    byte cls = 0, layer = 3;
                    if (Physics.Raycast(ray, out var hit, 20000f))
                    {
                        cls = ClassOf(hit);
                        float d = v.plan ? Vector3.Distance(new Vector3(hit.point.x, 0f, hit.point.z), new Vector3(v.eye.x, 0f, v.eye.z)) : hit.distance;
                        layer = (byte)(d < 60f ? 0 : d < 250f ? 1 : d < 900f ? 2 : 3);
                    }
                    px[y * W + x] = new Color32((byte)(cls * 30), (byte)(layer * 60), 0, 255);
                }
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, "cls_" + name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            cam.orthographic = ortho; cam.orthographicSize = os;
        }

        static byte ClassOf(RaycastHit hit)
        {
            var r = hit.collider.GetComponent<Renderer>();
            string n = hit.collider.name;
            if (r == null) return 7;
            Material mat = r.sharedMaterial;
            if (hit.collider is MeshCollider mc && mc.sharedMesh != null && mc.sharedMesh.subMeshCount > 1 && hit.triangleIndex >= 0)
            {
                var mesh = mc.sharedMesh; int ti = hit.triangleIndex * 3;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var sd = mesh.GetSubMesh(s);
                    if (ti >= sd.indexStart && ti < sd.indexStart + sd.indexCount) { mat = s < r.sharedMaterials.Length ? r.sharedMaterials[s] : mat; break; }
                }
            }
            string mn = mat != null ? mat.name : "";
            if (mn.EndsWith("_Sand")) return 2;
            if (mn.EndsWith("_Marsh")) return 3;
            if (mn.Contains("Sea") || n.StartsWith("Sea")) return 4;
            if (mn.EndsWith("_RoadEdge")) return 6;
            if (mn.EndsWith("_Ground") || mn.EndsWith("_GroundFar")) return 1;
            if (mn.EndsWith("_Road") || mn.EndsWith("_Kerb") || n.StartsWith("Road") || n.StartsWith("Kerb")) return 5;
            return 7;
        }

        static float Cost(Camera cam, View v, MeshForest forest, int frames)
        {
            Place(cam, v);
            var rt = new RenderTexture(1920, 1080, 32, RenderTextureFormat.ARGB32); rt.Create();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            void Sync() { var prev = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev; }
            for (int i = 0; i < 5; i++) { if (forest != null) forest.DrawNow(cam); UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); }
            Sync();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++) { if (forest != null) forest.DrawNow(cam); UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); }
            Sync();
            sw.Stop();
            rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(one);
            cam.orthographic = false;
            return (float)sw.Elapsed.TotalMilliseconds / frames;
        }

        /// <summary>Plants within each level's distance of the eye and their triangles at that level (MEDIUM).</summary>
        static string PlantTris(MeshForest f, Vector3 eye)
        {
            float q = ForestDetailPrefs.Scale;
            float l0 = f.lod0To * q * 1.85f, l1 = f.lod1To * q, l2 = f.meshRange * q;
            long[] tris = new long[3]; int[] n = new int[3];
            for (int i = 0; i < f.inst.Length; i++)
            {
                var p = f.inst[i];
                float d = Vector3.Distance(eye, new Vector3(p.x, p.y, p.z));
                var v = f.variants[(int)f.instScaleVar[i].y];
                float lim = v.maxDist > 0f ? Mathf.Min(v.maxDist * q, l2) : l2;
                if (d > lim) continue;
                int l = d < l0 ? 0 : d < l1 ? 1 : 2;
                var m = v.lods[Mathf.Min(l, v.lods.Length - 1)] ?? v.lods[0];
                long t = 0; for (int s = 0; s < m.subMeshCount; s++) t += m.GetIndexCount(s) / 3;
                tris[l] += t; n[l]++;
            }
            return $"in range (all directions) {n[0]}/{n[1]}/{n[2]} plants at LOD0/1/2 = {tris[0] / 1000}k/{tris[1] / 1000}k/{tris[2] / 1000}k tris ({(tris[0] + tris[1] + tris[2]) / 1000}k; the view cone draws about a third), {f.variants.Length} species = at most {f.variants.Length * 3} instanced draws a pass";
        }
    }
}
