using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE TOWN ROUND'S PROOF (lure-town, 2026-12-06), edit mode only (never play mode). One job, one or more
    /// builds of the Lake Lure stage from this code, each with its own switches, then for each build:
    ///   * chase-view frames at the owner's screen (3832 x 2054, the chase rig's own pose and field for that
    ///     shape) at the town stations, by day (the afternoon, the fall dress) and at night (the lamps lit as
    ///     the game lights them: NightGlow.PreviewAll);
    ///   * the town's triangles and draw calls (every renderer of a "Lure" mesh, by kind);
    ///   * an edit-mode render-time tour: the chase view every T2_TOUR_STEP metres over the whole stage, a warm
    ///     render then three timed (submit + a one-pixel read back), the median; and the town stations again
    ///     with the town's renderers off, so the town's own cost is read back to back in the same scene.
    /// Env: T2_OUT (folder), T2_PASSES ("old|PSX_STAGETOWN2=0;new|PSX_STAGETOWN2=1"), T2_STATIONS (route metres),
    /// T2_NOBUILD=1 (shoot the scene the last build left), T2_TOUR_STEP (200), T2_W / T2_H (3832 x 2054).
    ///   Unity -batchmode -executeMethod PSXRacing.EditorTools.LakeLureTown2Proof.Run
    /// </summary>
    public static class LakeLureTown2Proof
    {
        static string Env(string k, string d = null) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        public static void Run()
        {
            string outDir = Env("T2_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "T2Proof"));
            Directory.CreateDirectory(outDir);
            var report = new StringBuilder();
            string root = Path.GetDirectoryName(Application.dataPath);
            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == "LakeLure") def = d;
            foreach (var d in TrackCatalog.HeldBack) if (d.id == "LakeLure") def = d;
            if (def == null) { File.WriteAllText(Path.Combine(outDir, "t2_job.txt"), "no LakeLure venue"); return; }
            // T2_BOTH=1: ONE build with PSX_STAGETOWN2=both (TownOLD and TownNEW in one scene); each pass then shows
            // the root its name says ("old" / "new") and hides the other - the same scene, back to back
            bool both = Env("T2_BOTH") == "1";
            // T2_CONFIG=1: the Lake Lure art imported as a full build imports it (point, whole, mips where named)
            if (Env("T2_CONFIG") == "1") report.AppendLine($"Lake Lure art importers set as a full build sets them: {PSXRacingBuilder.Town2ConfigureLureImporters()} changed");
            if (both && Env("T2_NOBUILD") != "1")
            {
                var tb = System.DateTime.Now;
                System.Environment.SetEnvironmentVariable("PSX_STAGETOWN2", "both");
                try
                {
                    PSXRacingBuilder.BuildOneForLab(def);
                    string bdir = Path.Combine(outDir, "both"); Directory.CreateDirectory(bdir);
                    foreach (var f in new[] { "PSXRacing_lab_build_log.txt", "PSXRacing_bakedlight_LakeLure.txt" })
                        if (File.Exists(Path.Combine(root, f))) File.Copy(Path.Combine(root, f), Path.Combine(bdir, f), true);
                    report.AppendLine($"one build, both towns: {(System.DateTime.Now - tb).TotalMinutes:0.0} min");
                }
                catch (System.Exception e) { report.AppendLine("the build THREW " + e); File.WriteAllText(Path.Combine(outDir, "t2_job.txt"), report.ToString()); return; }
            }
            foreach (var pass in Env("T2_PASSES", "now|").Split(';'))
            {
                if (pass.Trim().Length == 0) continue;
                var parts = pass.Split('|');
                string name = parts[0].Trim();
                string dir = Path.Combine(outDir, name);
                Directory.CreateDirectory(dir);
                if (parts.Length > 1)
                    foreach (var kv in parts[1].Split(','))
                    {
                        int eq = kv.IndexOf('=');
                        if (eq <= 0) continue;
                        string v = kv.Substring(eq + 1).Trim();
                        System.Environment.SetEnvironmentVariable(kv.Substring(0, eq).Trim(), v.Length == 0 ? null : v);
                    }
                var t0 = System.DateTime.Now;
                try
                {
                    if (!both && Env("T2_NOBUILD") != "1")
                    {
                        PSXRacingBuilder.BuildOneForLab(def);
                        foreach (var f in new[] { "PSXRacing_lab_build_log.txt", "PSXRacing_bakedlight_LakeLure.txt" })
                            if (File.Exists(Path.Combine(root, f))) File.Copy(Path.Combine(root, f), Path.Combine(dir, f), true);
                    }
                    double buildMin = (System.DateTime.Now - t0).TotalMinutes;
                    string shots = Shots(def, dir, name, both ? name : null);
                    report.AppendLine($"pass {name}: built in {buildMin:0.0} min, shots + counts + tour in {(System.DateTime.Now - t0).TotalMinutes - buildMin:0.0} min");
                    report.AppendLine(shots);
                }
                catch (System.Exception e) { report.AppendLine($"pass {name} THREW {e}"); }
                File.WriteAllText(Path.Combine(outDir, "t2_job.txt"), report.ToString());
            }
            UnityEngine.Debug.Log("[Town2Proof] " + report);
        }

        static string Shots(TrackCatalog.TrackDef def, string dir, string pass, string show)
        {
            var sb = new StringBuilder();
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) return "no scene";
            if (show != null)
            {
                // a both-towns scene: this pass's town only (found while both are active, then one hidden)
                var tOld = GameObject.Find("TownOLD"); var tNew = GameObject.Find("TownNEW");
                if (tOld == null || tNew == null) return "no TownOLD / TownNEW in the scene";
                tOld.SetActive(show == "old"); tNew.SetActive(show == "new");
                sb.AppendLine($"  showing {(show == "old" ? "TownOLD" : "TownNEW")} of the both-towns scene");
            }
            var path = Object.FindFirstObjectByType<TrackPath>();
            if (path == null || path.Count < 4) return "no path";
            var sd = Object.FindFirstObjectByType<SeasonDress>();
            if (sd != null) sd.Apply(3);   // FALL, the PC103 drive's dress (day 290)
            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            var g = Object.FindFirstObjectByType<PSXGlobals>();
            int W = int.Parse(Env("T2_W", "3832")), H = int.Parse(Env("T2_H", "2054"));
            float aspect = W / (float)H;
            PSXScreenshotTool.HeightOverride = H;
            PSXScreenshotTool.AspectOverride = aspect;
            var t = player.transform;
            int home = path.NearestIndex(t.position);
            float lift = t.position.y - path.GetPoint(home).y;
            var frame = ChaseCamera.FrameOf(player);
            // route metres to path index (cumulative chord length)
            var cum = new float[path.Count];
            for (int i = 1; i < path.Count; i++) cum[i] = cum[i - 1] + Vector3.Distance(path.GetPoint(i), path.GetPoint(i - 1));
            int IndexAt(float m) { int lo = 0, hi = path.Count - 1; while (lo < hi) { int mid = (lo + hi) / 2; if (cum[mid] < m) lo = mid + 1; else hi = mid; } return Mathf.Clamp(lo, 0, path.Count - 2); }
            void Pose(float m, out Vector3 eye, out Quaternion rot, out float fov)
            {
                int i = IndexAt(m);
                Vector3 at = path.GetPoint(i);
                Vector3 fwd = path.GetPoint(i + 1) - path.GetPoint(Mathf.Max(0, i - 1)); fwd.y = 0f; fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                t.SetPositionAndRotation(at + right * (path.roadWidth * 0.25f) + Vector3.up * lift, Quaternion.LookRotation(fwd, Vector3.up));
                Physics.SyncTransforms();
                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, aspect, 0f, ChaseCamera.DefaultSpeedFullMps, t, frame, default, out eye, out rot, out fov, out _);
            }
            var stations = new List<float>();
            foreach (var s in Env("T2_STATIONS", "5170,5500,6510,6940,7400,7870").Split(',')) stations.Add(float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture));
            string shotDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots");
            float keepFov = cam.fieldOfView;
            foreach (var (hour, hname) in new[] { (TimeOfDay.Afternoon, "day"), (TimeOfDay.Night, "night") })
            {
                if (sun != null) TimeOfDay.Apply(hour, sun);
                if (g != null) g.Apply();
                PSXScreenshotTool.SetNightGlow(hour == TimeOfDay.Night);
                foreach (float m in stations)
                {
                    Pose(m, out var eye, out var rot, out float fov);
                    cam.fieldOfView = fov;
                    string fn = $"t2_{pass}_{hname}_{m:0}";
                    PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                    foreach (var ext in new[] { ".png", ".json" })
                    {
                        string from = Path.Combine(shotDir, fn + ext), to = Path.Combine(dir, fn + ext);
                        if (File.Exists(from)) { if (File.Exists(to)) File.Delete(to); File.Move(from, to); }
                    }
                    sb.AppendLine($"  frame {fn}: eye {eye.x:0.0},{eye.y:0.0},{eye.z:0.0} vfov {fov:0.0}");
                }
            }
            cam.fieldOfView = keepFov;
            PSXScreenshotTool.SetNightGlow(false);
            if (sun != null) TimeOfDay.Apply(TimeOfDay.Afternoon, sun);
            if (g != null) g.Apply();

            // ---- the town's triangles and draw calls
            string prefix = "LakeLure_Lure";
            var townR = new List<Renderer>();
            var byKind = new SortedDictionary<string, long[]>();
            long tris = 0, draws = 0, verts = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var m = mf.sharedMesh; var r = mf.GetComponent<MeshRenderer>();
                if (m == null || r == null || !m.name.StartsWith(prefix) || !mf.gameObject.activeInHierarchy || !r.enabled) continue;
                townR.Add(r);
                long tt = 0; for (int s = 0; s < m.subMeshCount; s++) tt += m.GetIndexCount(s) / 3;
                string key = m.name.Substring(prefix.Length); int us = key.IndexOf('_'); if (us > 0) key = key.Substring(0, us);
                if (!byKind.TryGetValue(key, out var a)) byKind[key] = a = new long[4];
                a[0] += tt; a[1] += m.subMeshCount; a[2] += m.vertexCount; a[3]++;
                tris += tt; draws += m.subMeshCount; verts += m.vertexCount;
            }
            int glows = 0; var lampRoot = GameObject.Find("TownLampLights");
            if (lampRoot != null) foreach (Transform c in lampRoot.transform) if (c.name == "Glow") glows++;
            sb.AppendLine($"  TOWN: {townR.Count} renderers, {tris} triangles, {draws} draw calls (submeshes), {verts} vertices; {glows} lamp Glow markers");
            foreach (var kv in byKind) sb.AppendLine($"    {kv.Key,-14} tris {kv.Value[0],8} draws {kv.Value[1],4} verts {kv.Value[2],8} renderers {kv.Value[3],3}");
            var allT = 0L; foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { var m = mf.sharedMesh; if (m == null) continue; for (int s = 0; s < m.subMeshCount; s++) allT += m.GetIndexCount(s) / 3; }
            sb.AppendLine($"  SCENE: {allT} triangles in all meshes");

            // ---- the render-time tour (edit mode: submit + one-pixel read back, wall clock)
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            double Time1(Vector3 pos, Quaternion rot)
            {
                cam.transform.SetPositionAndRotation(pos, rot);
                StreetLights.Push(pos, rot * Vector3.forward);
                PSXTexDecode.StampAll();
                var req = new RenderPipeline.StandardRequest { destination = rt };
                var sw = Stopwatch.StartNew();
                RenderPipeline.SubmitRenderRequest(cam, req);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply();
                RenderTexture.active = prev;
                return sw.Elapsed.TotalMilliseconds;
            }
            double Median3(Vector3 pos, Quaternion rot)
            {
                Time1(pos, rot);
                var a = new[] { Time1(pos, rot), Time1(pos, rot), Time1(pos, rot) };
                System.Array.Sort(a); return a[1];
            }
            float step = float.Parse(Env("T2_TOUR_STEP", "200"), System.Globalization.CultureInfo.InvariantCulture);
            var tour = new List<double>(); var townOn = new List<double>(); var townOff = new List<double>();
            var csv = new StringBuilder("m,ms\n");
            for (float m = 100f; m < cum[path.Count - 1] - 50f; m += step)
            {
                Pose(m, out var eye, out var rot, out float fov); cam.fieldOfView = fov;
                double ms = Median3(eye, rot); tour.Add(ms); csv.AppendLine($"{m:0},{ms:0.00}");
            }
            // the town's own cost, back to back: the town stations every 100 m, the town drawn, then not
            var townStations = new List<(Vector3, Quaternion, float)>();
            for (float m = 5000f; m <= 8000f; m += 100f) { Pose(m, out var eye, out var rot, out float fov); townStations.Add((eye, rot, fov)); }
            for (int rep = 0; rep < 2; rep++)
            {
                foreach (var r in townR) r.enabled = true;
                foreach (var (eye, rot, fov) in townStations) { cam.fieldOfView = fov; townOn.Add(Median3(eye, rot)); }
                foreach (var r in townR) r.enabled = false;
                foreach (var (eye, rot, fov) in townStations) { cam.fieldOfView = fov; townOff.Add(Median3(eye, rot)); }
                foreach (var r in townR) r.enabled = true;
            }
            File.WriteAllText(Path.Combine(dir, "tour_ms.csv"), csv.ToString());
            double Mean(List<double> l) { double s = 0; foreach (var x in l) s += x; return l.Count > 0 ? s / l.Count : 0; }
            double Pct(List<double> l, float p) { var c = new List<double>(l); c.Sort(); return c.Count > 0 ? c[Mathf.Clamp(Mathf.RoundToInt(p * (c.Count - 1)), 0, c.Count - 1)] : 0; }
            sb.AppendLine($"  TOUR ({tour.Count} chase views every {step:0} m, {W}x{H}, edit mode): mean {Mean(tour):0.00} ms, p50 {Pct(tour, 0.5f):0.00}, p90 {Pct(tour, 0.9f):0.00}, max {Pct(tour, 1f):0.00}");
            sb.AppendLine($"  TOWN ON/OFF ({townStations.Count} views 5000-8000 m x2): on {Mean(townOn):0.00} ms, off {Mean(townOff):0.00} ms, the town's own {Mean(townOn) - Mean(townOff):0.00} ms");
            rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(one);
            PSXScreenshotTool.HeightOverride = 0; PSXScreenshotTool.AspectOverride = 0f;
            File.WriteAllText(Path.Combine(dir, "numbers.txt"), sb.ToString());
            return sb.ToString();
        }
    }
}
