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
            // (bldgmtn, 12-21) THE PC'S PICTURE: PSX_PROFILE=PC, PSX_HD=1, PSX_PC_CONTENT=1, PSX_TEX=enhanced come from the job's
            // environment; T2_HDIMPORT=1 imports the HD sets first (PSX_HD_SRC, as the player build does), or PSX_HD=1 does
            // nothing in a sandbox that never ran a player build. The line below is the tier's proof.
            if (Env("T2_HDIMPORT") == "1")
            {
                string err = TextureHDTool.Import(out int hdSets);
                TextureHD.ResetMap();
                report.AppendLine($"HD sets imported from {Env("PSX_HD_SRC", "the default release folder")}: {hdSets} {err}");
            }
            report.AppendLine($"TIER: profile PC {PlatformProfile.PC}, PSX_HD {TextureHD.Want} ({TextureHD.SetCount} sets in the map), PSX_TEX {Env("PSX_TEX", "classic")}, PSX_PC_CONTENT {Env("PSX_PC_CONTENT", "0")}, lab bundle {Env("PSX_LAB_BUNDLE", "0")}, {Env("T2_W", "3832")}x{Env("T2_H", "2054")}");
            File.WriteAllText(Path.Combine(outDir, "t2_job.txt"), report.ToString());
            if (both && Env("T2_NOBUILD") != "1")
            {
                var tb = System.DateTime.Now;
                // (bldgmtn) T2_BOTHVAR: the switch whose "both" builds TownOLD + TownNEW (PSX_STAGETOWN3: round 3 vs round 2)
                System.Environment.SetEnvironmentVariable(Env("T2_BOTHVAR", "PSX_STAGETOWN2"), "both");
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
            // (bldgmtn) T2_WINTER=1: a third set by day in the winter dress (SeasonDress 0), then fall again
            var hours = new List<(int, string, int)> { (TimeOfDay.Afternoon, "day", 3), (TimeOfDay.Night, "night", 3) };
            if (Env("T2_WINTER") == "1") hours.Add((TimeOfDay.Afternoon, "winter", 0));
            // (bldgmtn, 12-21) T2_HOURS "name:hour:dress,..." replaces the three sets (TimeOfDay's numbers); T2_ST_<name> / T2_SD_<name>
            // give one set its own stations / side views (else the common ones; "-" = none)
            if (Env("T2_HOURS") != null)
            {
                hours.Clear();
                foreach (var hs in Env("T2_HOURS").Split(',')) { var q = hs.Split(':'); if (q.Length == 3) hours.Add((int.Parse(q[1]), q[0].Trim(), int.Parse(q[2]))); }
            }
            var allStations = stations;
            foreach (var (hour, hname, dress) in hours)
            {
                string stE = Env("T2_ST_" + hname), sdE = Env("T2_SD_" + hname, Env("T2_SIDE", ""));
                stations = allStations;
                if (stE != null) { stations = new List<float>(); if (stE != "-") foreach (var x in stE.Split(',')) stations.Add(float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)); }
                if (sd != null) sd.Apply(dress);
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
                // (bldgmtn) T2_SIDE "m:yaw,...": the driver's eye (1.15 m over the car's place in its lane, vfov 42) turned
                // yaw degrees from the road's heading (+ right), as a driver glances at the buildings beside the road
                foreach (var spec in sdE.Split(','))
                {
                    var sp = spec.Trim().Split(':');
                    if (sp.Length != 2) continue;
                    float m = float.Parse(sp[0], System.Globalization.CultureInfo.InvariantCulture), yaw = float.Parse(sp[1], System.Globalization.CultureInfo.InvariantCulture);
                    Pose(m, out _, out _, out _);
                    Vector3 eye = t.position + Vector3.up * (1.15f - lift) + t.forward * 0.3f;
                    Quaternion rot = Quaternion.LookRotation(Quaternion.AngleAxis(yaw, Vector3.up) * t.forward, Vector3.up) * Quaternion.Euler(2f, 0f, 0f);
                    cam.fieldOfView = 42f;
                    // the player car is not in a driver's view of the roadside
                    var pr = player.GetComponentsInChildren<Renderer>(); var was = new bool[pr.Length];
                    for (int k = 0; k < pr.Length; k++) { was[k] = pr[k].enabled; pr[k].enabled = false; }
                    string fn = $"t2_{pass}_{hname}_side_{m:0}_{(yaw < 0 ? "L" : "R")}{Mathf.Abs(yaw):0}";
                    PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                    for (int k = 0; k < pr.Length; k++) pr[k].enabled = was[k];
                    foreach (var ext in new[] { ".png", ".json" })
                    {
                        string from = Path.Combine(shotDir, fn + ext), to = Path.Combine(dir, fn + ext);
                        if (File.Exists(from)) { if (File.Exists(to)) File.Delete(to); File.Move(from, to); }
                    }
                    sb.AppendLine($"  frame {fn}: eye {eye.x:0.0},{eye.y:0.0},{eye.z:0.0} yaw {yaw:0}");
                }
            }
            stations = allStations;
            sb.AppendLine($"  HD tier on {TextureHD.Applied} materials in these frames");
            if (sd != null) sd.Apply(3);   // (bldgmtn) back to fall after the winter set
            // ---- the fix round (12-06 late): the detail ceiling masks (every pass), and for the NEW pass the pop-in
            // drive, the night tile boards and lamp-lit facades, and the Enhanced / HD binding check
            if (Env("T2_MASKS") == "1") sb.Append(Masks(cam, dir, pass, stations, Pose, sun, g));
            // T2_EXTRA_PASS: the passes that get the extras, comma separated ("old,new" drives both towns over the
            // same eyes, so a culling difference can be put down to the town that has it or to the stage)
            if (("," + Env("T2_EXTRA_PASS", "new") + ",").Contains("," + pass + ","))
            {
                if (Env("T2_TILES") == "1") sb.Append(NightTiles(cam, dir, path, Pose, sun, g));
                if (Env("T2_TIERS") == "1") sb.Append(Tiers());
                // (bldgmtn) T2_DRIVE_RANGES "a-b,c-d" (else T2_DRIVE_FROM / _TO); T2_DRIVE_W / _H the drive's frame size
                if (Env("T2_DRIVE") == "1")
                    foreach (var rg in Env("T2_DRIVE_RANGES", Env("T2_DRIVE_FROM", "4900") + "-" + Env("T2_DRIVE_TO", "8100")).Split(','))
                    {
                        var ab = rg.Split('-'); if (ab.Length != 2) continue;
                        sb.Append(Drive(cam, dir, Pose, sun, g, int.Parse(Env("T2_DRIVE_W", W.ToString())), int.Parse(Env("T2_DRIVE_H", H.ToString())),
                            float.Parse(ab[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(ab[1], System.Globalization.CultureInfo.InvariantCulture)));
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

        delegate void PoseFn(float m, out Vector3 eye, out Quaternion rot, out float fov);

        static void MoveShot(string fn, string dir)
        {
            string shotDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots");
            foreach (var ext in new[] { ".png", ".json" })
            {
                string from = Path.Combine(shotDir, fn + ext), to = Path.Combine(dir, fn + ext);
                if (File.Exists(from)) { if (File.Exists(to)) File.Delete(to); File.Move(from, to); }
            }
        }

        /// <summary>The town's drawn renderers: <paramref name="roundB"/> = what this round changed (the buildings,
        /// the furniture, the wires), else every mesh the town generator makes (walks, lawns, rocks, river ...).</summary>
        static List<Renderer> TownRenderers(bool roundB)
        {
            const string prefix = "LakeLure_Lure";
            var l = new List<Renderer>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var m = mf.sharedMesh; var r = mf.GetComponent<MeshRenderer>();
                if (m == null || r == null || !r.enabled || !mf.gameObject.activeInHierarchy || !m.name.StartsWith(prefix)) continue;
                string k = m.name.Substring(prefix.Length);
                if (roundB && !(k.StartsWith("Buildings") || k.StartsWith("Town2B") || k.StartsWith("Furniture") || k.StartsWith("Town2Wires"))) continue;
                l.Add(r);
            }
            return l;
        }

        /// <summary>THE DETAIL CEILING: each day station shot as it is, without this round's renderers (buildings,
        /// furniture, wires) and without anything the town generator makes, so the detail measure can be split
        /// into the pixels the town owns and the rest (road, car, sky, trees, mountains).</summary>
        static string Masks(Camera cam, string dir, string pass, List<float> stations, PoseFn pose, Light sun, PSXGlobals g)
        {
            if (sun != null) TimeOfDay.Apply(TimeOfDay.Afternoon, sun);
            if (g != null) g.Apply();
            PSXScreenshotTool.SetNightGlow(false);
            var bld = TownRenderers(true); var all = TownRenderers(false);
            foreach (float m in stations)
            {
                pose(m, out var eye, out var rot, out float fov);
                cam.fieldOfView = fov;
                string b = $"t2_{pass}_mask_{m:0}";
                PSXScreenshotTool.ShotAs(cam, b + "_on", eye, rot); MoveShot(b + "_on", dir);
                foreach (var r in bld) r.enabled = false;
                PSXScreenshotTool.ShotAs(cam, b + "_nobld", eye, rot); MoveShot(b + "_nobld", dir);
                foreach (var r in all) r.enabled = false;
                PSXScreenshotTool.ShotAs(cam, b + "_notown", eye, rot); MoveShot(b + "_notown", dir);
                foreach (var r in all) r.enabled = true;
            }
            return $"  MASKS: {stations.Count} day stations shot as is / without the round's {bld.Count} renderers / without the town's {all.Count}\n";
        }

        /// <summary>
        /// THE POP-IN DRIVE (NEW): the chase view every 2.5 m (25 m/s, a 0.1 s frame) from <paramref name="m0"/> to
        /// <paramref name="m1"/>, by day and at night, with the camera's own culling set as the game sets it
        /// (StageCulling.Configure: the layer distances and the detail dissolve, which edit mode never runs).
        ///  * CULLING: every 4th step (10 m) the view is drawn twice from the same eye, culled as the game culls it
        ///    and with no layer distance at all; any pixel that differs is something the culling takes away while it
        ///    can still be seen - what pops when it comes back. Counted at a quarter of the owner's screen.
        ///  * LAMPS (night): the lamp table StreetLights pushes for each eye (the game's per-frame table, the same in
        ///    play and edit mode under NoPop); the largest step of any one lamp's weight between two frames, as a
        ///    share of that lamp's peak. A lamp switching on in one frame is a step of 1.
        ///  * SNAPS every 25 m (a quarter of the owner's screen, culled as the game culls) for the contact sheets.
        /// </summary>
        static string Drive(Camera cam, string dir, PoseFn pose, Light sun, PSXGlobals g, int W, int H, float m0, float m1)
        {
            var sb = new StringBuilder();
            // the state the stations and the tour use (edit mode: no culling), put back after the drive
            var keepCull = (float[])cam.layerCullDistances.Clone(); float keepFar = cam.farClipPlane; bool keepSph = cam.layerCullSpherical;
            var keepFade = Shader.GetGlobalVector("_PSXDetailFade"); float keepEdge = TimeOfDay.FarEdgeM, keepHor = TimeOfDay.HorizonM;
            var sc = cam.GetComponent<StageCulling>();
            if (sc != null) sc.Configure(cam);
            var cullD = (float[])cam.layerCullDistances.Clone();
            float farA = cam.farClipPlane;
            int setLayers = 0; foreach (var d in cullD) if (d > 0f) setLayers++;
            var fade = Shader.GetGlobalVector("_PSXDetailFade");
            sb.AppendLine($"  DRIVE {m0:0}-{m1:0} m every 2.5 m: StageCulling {(sc != null ? "configured as the game does" : "MISSING")}, far plane {farA:0} m, {setLayers} layers with a distance, detail dissolve {fade.x:0}-{fade.y:0} m, lamp slots {StreetLights.StreetCapNow}, NoPop {StreetLights.NoPop}");
            string ddir = Path.Combine(dir, $"drive_{m0:0}"); Directory.CreateDirectory(ddir);
            int qw = W / 4, qh = H / 4;
            var full = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); full.Create();
            var half = new RenderTexture(W / 2, H / 2, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear }; half.Create();
            var quarter = new RenderTexture(qw, qh, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear }; quarter.Create();
            var read = new Texture2D(qw, qh, TextureFormat.RGB24, false);
            Color32[] Render(Vector3 eye, Quaternion rot)
            {
                cam.transform.SetPositionAndRotation(eye, rot);
                StreetLights.Push(eye, rot * Vector3.forward);
                PSXTexDecode.StampAll();
                RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = full });
                Graphics.Blit(full, half); Graphics.Blit(half, quarter);   // two bilinear halvings: a 4 x 4 box
                var prev = RenderTexture.active; RenderTexture.active = quarter;
                read.ReadPixels(new Rect(0, 0, qw, qh), 0, 0); read.Apply();
                RenderTexture.active = prev;
                return read.GetPixels32();
            }
            float Y(Color32 c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
            var noCull = new float[32];
            float horizonFar = sc != null && sc.horizonFarClip > farA ? sc.horizonFarClip : farA;
            var posId = Shader.PropertyToID("_PSXLampPos"); var colId = Shader.PropertyToID("_PSXLampColor"); var cntId = Shader.PropertyToID("_PSXLampCount");
            foreach (var (hour, hname) in new[] { (TimeOfDay.Afternoon, "day"), (TimeOfDay.Night, "night") })
            {
                if (sun != null) TimeOfDay.Apply(hour, sun);
                if (g != null) g.Apply();
                PSXScreenshotTool.SetNightGlow(hour == TimeOfDay.Night);
                int k = 0, abN = 0, abPop = 0; long abPx = 0; int worstPx = 0; float worstAt = -1f, worstBlock = 0f, worstBlockAt = -1f;
                Color32[] worstA = null, worstB = null, blockA = null, blockB = null;
                var abCsv = new StringBuilder("m,px_over_8,largest_block\n");
                var tables = new List<(float m, Dictionary<Vector3Int, float> w)>();
                int maxPushed = 0;
                for (float m = m0; m <= m1 + 0.01f; m += 2.5f, k++)
                {
                    pose(m, out var eye, out var rot, out float fov);
                    cam.fieldOfView = fov;
                    if (hour == TimeOfDay.Night)
                    {
                        StreetLights.Push(eye, rot * Vector3.forward);
                        int n = Mathf.RoundToInt(Shader.GetGlobalFloat(cntId)); maxPushed = Mathf.Max(maxPushed, n);
                        var P = Shader.GetGlobalVectorArray(posId); var C = Shader.GetGlobalVectorArray(colId);
                        var w = new Dictionary<Vector3Int, float>();
                        if (P != null && C != null)
                            for (int i = 0; i < n && i < P.Length && i < C.Length; i++)
                            {
                                var key = new Vector3Int(Mathf.RoundToInt(P[i].x * 10f), Mathf.RoundToInt(P[i].y * 10f), Mathf.RoundToInt(P[i].z * 10f));
                                w[key] = (w.TryGetValue(key, out float o) ? o : 0f) + C[i].x + C[i].y + C[i].z;
                            }
                        tables.Add((m, w));
                    }
                    bool snap = k % 10 == 0, ab = k % 4 == 0;
                    if (!snap && !ab) continue;
                    cam.layerCullDistances = cullD; cam.farClipPlane = farA;
                    var A = Render(eye, rot);
                    if (snap) File.WriteAllBytes(Path.Combine(ddir, $"drive_{hname}_{m:0000}.jpg"), read.EncodeToJPG(88));
                    if (!ab) continue;
                    cam.layerCullDistances = noCull; cam.farClipPlane = horizonFar;
                    var B = Render(eye, rot);
                    cam.layerCullDistances = cullD; cam.farClipPlane = farA;
                    int px = 0; float blk = 0f;
                    for (int by = 0; by + 8 <= qh; by += 8)
                        for (int bx = 0; bx + 8 <= qw; bx += 8)
                        {
                            float s = 0f;
                            for (int yy = by; yy < by + 8; yy++)
                                for (int xx = bx; xx < bx + 8; xx++)
                                {
                                    int i = yy * qw + xx; float dY = Mathf.Abs(Y(A[i]) - Y(B[i]));
                                    s += dY; if (dY > 8f) px++;
                                }
                            blk = Mathf.Max(blk, s / 64f);
                        }
                    abN++; abPx += px; if (px > 0) abPop++;
                    abCsv.AppendLine($"{m:0.0},{px},{blk:0.0}");
                    if (px > worstPx) { worstPx = px; worstAt = m; worstA = A; worstB = B; }
                    if (blk > worstBlock) { worstBlock = blk; worstBlockAt = m; blockA = A; blockB = B; }
                }
                File.WriteAllText(Path.Combine(ddir, $"cull_ab_{hname}.csv"), abCsv.ToString());
                if (blockA != null)
                {
                    var t = new Texture2D(qw, qh, TextureFormat.RGB24, false);
                    t.SetPixels32(blockA); t.Apply(); File.WriteAllBytes(Path.Combine(ddir, $"block_{hname}_culled.png"), t.EncodeToPNG());
                    t.SetPixels32(blockB); t.Apply(); File.WriteAllBytes(Path.Combine(ddir, $"block_{hname}_unculled.png"), t.EncodeToPNG());
                    Object.DestroyImmediate(t);
                }
                sb.AppendLine($"  DRIVE {hname}: {k} frames; CULLING A/B at {abN} eyes: {abPop} with any pixel off by > 8 levels (the worst {worstPx} px of {qw * qh} at {worstAt:0} m), the largest 8x8 block mean step {worstBlock:0.0} levels at {worstBlockAt:0} m; {abPx} px in all");
                if (worstA != null)
                {
                    var t = new Texture2D(qw, qh, TextureFormat.RGB24, false);
                    t.SetPixels32(worstA); t.Apply(); File.WriteAllBytes(Path.Combine(ddir, $"worst_{hname}_culled.png"), t.EncodeToPNG());
                    t.SetPixels32(worstB); t.Apply(); File.WriteAllBytes(Path.Combine(ddir, $"worst_{hname}_unculled.png"), t.EncodeToPNG());
                    Object.DestroyImmediate(t);
                }
                if (hour == TimeOfDay.Night)
                {
                    // each lamp's peak over the drive, then the largest frame-to-frame step of its weight as a share of it
                    var peak = new Dictionary<Vector3Int, float>();
                    foreach (var (_, w) in tables) foreach (var kv in w) peak[kv.Key] = Mathf.Max(peak.TryGetValue(kv.Key, out float p) ? p : 0f, kv.Value);
                    float worstStep = 0f, worstStepAt = -1f; int pops = 0, lampsSeen = peak.Count;
                    var csv = new StringBuilder("m,lamps,largest_step\n");
                    for (int i = 1; i < tables.Count; i++)
                    {
                        var a = tables[i - 1].w; var b = tables[i].w; float st = 0f;
                        foreach (var kv in peak)
                        {
                            if (kv.Value <= 1e-5f) continue;
                            float wa = a.TryGetValue(kv.Key, out float x) ? x : 0f, wb = b.TryGetValue(kv.Key, out float y) ? y : 0f;
                            st = Mathf.Max(st, Mathf.Abs(wb - wa) / kv.Value);
                        }
                        if (st > 0.5f) pops++;
                        if (st > worstStep) { worstStep = st; worstStepAt = tables[i].m; }
                        csv.AppendLine($"{tables[i].m:0.0},{b.Count},{st:0.000}");
                    }
                    File.WriteAllText(Path.Combine(ddir, "lamp_steps_night.csv"), csv.ToString());
                    sb.AppendLine($"  DRIVE night LAMPS: {tables.Count} tables, {lampsSeen} lamps lit along the way, at most {maxPushed} in a table (of {StreetLights.MaxLamps}); the largest frame-to-frame step of one lamp {worstStep:0.000} of its peak at {worstStepAt:0} m; {pops} frames with a step over 0.5 (a switch)");
                }
            }
            cam.layerCullDistances = keepCull; cam.farClipPlane = keepFar; cam.layerCullSpherical = keepSph;
            Shader.SetGlobalVector("_PSXDetailFade", keepFade); TimeOfDay.FarEdgeM = keepEdge; TimeOfDay.HorizonM = keepHor;
            full.Release(); half.Release(); quarter.Release();
            Object.DestroyImmediate(full); Object.DestroyImmediate(half); Object.DestroyImmediate(quarter); Object.DestroyImmediate(read);
            return sb.ToString();
        }

        /// <summary>
        /// NIGHT TILE CHECK: a 3 x 3 board of each wall and roof material (its own tile size, so the board shows
        /// three repeats each way) stood 2.5 m behind a real NEW lantern at the 7,400 m station, at night with the
        /// lamps lit as the game lights them, shot across the street at the owner's screen; then the same board
        /// offset half a tile. And the real lamp-lit NEW facades behind the lanterns nearest each station, at night
        /// (the night window mask across a repeated facade).
        /// </summary>
        static string NightTiles(Camera cam, string dir, TrackPath path, PoseFn pose, Light sun, PSXGlobals g)
        {
            var sb = new StringBuilder();
            if (sun != null) TimeOfDay.Apply(TimeOfDay.Night, sun);
            if (g != null) g.Apply();
            PSXScreenshotTool.SetNightGlow(true);
            var lampRoot = GameObject.Find("TownLampLights");
            if (lampRoot == null) return "  NIGHT TILES: no TownLampLights in the scene\n";
            var glows = new List<Transform>();
            foreach (Transform c in lampRoot.transform) if (c.name == "Glow") glows.Add(c);
            var mats = new Dictionary<string, Material>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                foreach (var mm in r.sharedMaterials)
                    if (mm != null && mm.name.Contains("Town2_")) { string kk = mm.name.Substring(mm.name.IndexOf("Town2_") + 6); if (!mats.ContainsKey(kk)) mats[kk] = mm; }
            Transform NearestGlow(Vector3 p) { Transform best = null; float bd = float.MaxValue; foreach (var gl in glows) { float d = (gl.position - p).sqrMagnitude; if (d < bd) { bd = d; best = gl; } } return best; }
            void Frame(Vector3 at, out Vector3 G, out Vector3 P, out Vector3 o, out Vector3 fwd)
            {
                var gl = NearestGlow(at); G = gl.position;
                int i = path.NearestIndex(G); P = path.GetPoint(i);
                fwd = path.GetPoint(Mathf.Min(path.Count - 1, i + 1)) - path.GetPoint(Mathf.Max(0, i - 1)); fwd.y = 0f; fwd.Normalize();
                o = G - P; o.y = 0f; o = o.sqrMagnitude > 1e-4f ? o.normalized : Vector3.Cross(Vector3.up, fwd);
            }
            // ---- the boards, at the lantern nearest the 7,400 m station
            pose(7400f, out var e74, out _, out float fov74);
            var near = e74; Frame(near, out var G0, out var P0, out var o0, out var f0);
            (string key, float tile)[] boards = { ("SidingWhite", 4f), ("BoardBrown", 4f), ("Logs", 4f), ("Shake", 4f), ("Brick", 4f), ("StoneWall", 4f), ("StuccoTan", 4f), ("Shingle", 3f), ("MetalGreen", 2.5f) };
            int shot = 0;
            foreach (var (key, tile) in boards)
            {
                if (!mats.TryGetValue(key, out var mat)) { sb.AppendLine($"  NIGHT TILES: no Town2_{key} material in the scene"); continue; }
                float S = tile * 3f;
                Vector3 n = -o0, right = Vector3.Cross(Vector3.up, n).normalized;
                Vector3 c0 = new Vector3(G0.x, P0.y, G0.z) + o0 * 2.5f;
                foreach (var (tag, off) in new[] { ("3x3", 0f), ("half", 0.5f) })
                {
                    var mesh = new Mesh { name = "T2TileBoard" };
                    mesh.vertices = new[] { c0 - right * S * 0.5f, c0 + right * S * 0.5f, c0 + right * S * 0.5f + Vector3.up * S, c0 - right * S * 0.5f + Vector3.up * S };
                    mesh.uv = new[] { new Vector2(off, off), new Vector2(3f + off, off), new Vector2(3f + off, 3f + off), new Vector2(off, 3f + off) };
                    mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                    mesh.normals = new[] { n, n, n, n };
                    var tg = new Vector4(right.x, right.y, right.z, 1f); mesh.tangents = new[] { tg, tg, tg, tg };
                    // clockwise as the eye sees it (Unity's front face); fix1 had them the other way round and the
                    // board was culled as a back face: its night frames show no board
                    mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                    mesh.RecalculateBounds();
                    var go = new GameObject("T2TileBoard"); go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                    // the eye across the street, a little along it so the post stands to one side of the board
                    Vector3 eye = P0 - o0 * 4f + f0 * 3f + Vector3.up * 1.6f;
                    Vector3 look = c0 + Vector3.up * (S * 0.5f);
                    float dist = Vector3.Distance(eye, look);
                    cam.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(S * 0.62f / dist) * Mathf.Rad2Deg, 30f, 80f);
                    string fn = $"t2_tile_night_{key}_{tag}";
                    PSXScreenshotTool.ShotAs(cam, fn, eye, Quaternion.LookRotation(look - eye, Vector3.up)); MoveShot(fn, dir);
                    Object.DestroyImmediate(go); Object.DestroyImmediate(mesh);
                    shot++;
                }
                // flip the face check: a board facing away would render nothing; the shot is its own proof
            }
            sb.AppendLine($"  NIGHT TILES: {shot} board frames (3x3 and half-tile) behind the lantern at {G0.x:0.0},{G0.y:0.0},{G0.z:0.0}");
            // ---- the real facades behind the lanterns nearest the stations, at night
            int fac = 0;
            foreach (float m in new[] { 5170f, 5500f, 6510f, 6940f, 7400f, 7870f })
            {
                pose(m, out var em, out _, out _);
                Frame(em, out var G, out var P, out var o, out var f);
                // both sides of the street (fix1 looked only past the lantern, and most lanterns stand on the
                // park / lake side: no facade in 5 of its 6 frames)
                foreach (var (side, s) in new[] { ("lamp", 1f), ("far", -1f) })
                {
                    Vector3 eye = P - o * (3f * s) + Vector3.up * 1.7f;
                    Vector3 look = P + o * (14f * s); look.y = P.y + 3.2f;
                    cam.fieldOfView = 55.7f;
                    string fn = $"t2_facade_night_{m:0}_{side}";
                    PSXScreenshotTool.ShotAs(cam, fn, eye, Quaternion.LookRotation(look - eye, Vector3.up)); MoveShot(fn, dir);
                    fac++;
                }
            }
            sb.AppendLine($"  NIGHT FACADES: {fac} frames across the street at the lantern nearest each station");
            return sb.ToString();
        }

        /// <summary>THE TIERS BOUND: the manifest's Lake Lure Tex2 rows resolve as TextureTierTool.BuildMap resolves
        /// them (the original's GUID at its path, an Enhanced twin twice its size) and sit in the committed map; and
        /// each staged HD set (T2_HD_STAGE, the release layout) names a game texture as TextureHDTool's import finds
        /// one, at 4x, with its normal, roughness and AO.</summary>
        static string Tiers()
        {
            var sb = new StringBuilder();
            int ok = 0, bad = 0;
            var origs = new HashSet<string>();
            foreach (var line in File.ReadAllLines("Assets/PSXRacing/Editor/TextureTierManifest.txt"))
            {
                if (line.Length == 0 || line[0] == '#' || !line.Contains("/LakeLure/Tex2/")) continue;
                var c = line.Split('\t');
                string at = AssetDatabase.GUIDToAssetPath(c[0]);
                var o = AssetDatabase.LoadAssetAtPath<Texture2D>(c[1]); var e = AssetDatabase.LoadAssetAtPath<Texture2D>(c[2]);
                var oi = AssetImporter.GetAtPath(c[1]) as TextureImporter; var ei = AssetImporter.GetAtPath(c[2]) as TextureImporter;
                int ow = 0, oh = 0, ew = 0, eh = 0;
                if (oi != null) oi.GetSourceTextureWidthAndHeight(out ow, out oh);
                if (ei != null) ei.GetSourceTextureWidthAndHeight(out ew, out eh);
                bool good = at == c[1] && o != null && e != null && ew == 2 * ow && eh == 2 * oh;
                if (good) { ok++; origs.Add(c[1]); } else { bad++; sb.AppendLine($"  ENHANCED ROW FAILS: {c[1]} (guid at '{at}', enhanced {ew}x{eh} vs {ow}x{oh})"); }
            }
            int inMap = 0;
            var map = AssetDatabase.LoadAssetAtPath<TextureTierMap>("Assets/PSXRacing/Resources/TextureTierMap.asset");
            if (map != null && map.pairs != null)
                foreach (var p in map.pairs) if (p.original != null && origs.Contains(AssetDatabase.GetAssetPath(p.original))) inMap++;
            sb.AppendLine($"  ENHANCED: {ok} Lake Lure Tex2 manifest rows resolve (original GUID at its path, twin 2x), {bad} fail; {inMap} of them in the committed TextureTierMap");
            string hd = Env("T2_HD_STAGE");
            if (string.IsNullOrEmpty(hd) || !Directory.Exists(hd)) { sb.AppendLine("  HD: no T2_HD_STAGE folder"); return sb.ToString(); }
            int hok = 0, hbad = 0, full = 0;
            foreach (var f in Directory.GetFiles(hd, "*_overhaul1_hd.png"))
            {
                string key = Path.GetFileNameWithoutExtension(f); key = key.Substring(0, key.Length - "_overhaul1_hd".Length);
                string found = null;
                foreach (var guid in AssetDatabase.FindAssets(key + " t:Texture2D", new[] { "Assets/PSXRacing" }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (p.Contains("/HDSrc/") || p.Contains("/EnhancedSrc/") || Path.GetFileNameWithoutExtension(p) != key) continue;
                    found = p;
                }
                var src = new Texture2D(2, 2); src.LoadImage(File.ReadAllBytes(f));
                int ow = 0, oh = 0; if (found != null) (AssetImporter.GetAtPath(found) as TextureImporter)?.GetSourceTextureWidthAndHeight(out ow, out oh);
                bool size = found != null && src.width == 4 * ow && src.height == 4 * oh;
                string stem = f.Substring(0, f.Length - 4);
                bool pbr = File.Exists(stem + "_normal.png") && File.Exists(stem + "_rough.png") && File.Exists(stem + "_ao.png");
                if (found != null && size) hok++; else { hbad++; sb.AppendLine($"  HD SET FAILS: {key} (game texture '{found}', {src.width}x{src.height} vs {ow}x{oh})"); }
                if (pbr) full++;
                Object.DestroyImmediate(src);
            }
            sb.AppendLine($"  HD: {hok} staged sets name a game texture at 4x as TextureHDTool's import finds them, {hbad} fail; {full} carry normal + roughness + AO");
            return sb.ToString();
        }
    }
}
