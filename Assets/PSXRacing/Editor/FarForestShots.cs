using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// FAR FOREST 2's pictures and numbers (lure-far 12-06), EDIT MODE, no play mode, no sound. A mountain stage
    /// built from this code (FF_BUILD=1: PSXRacingBuilder.BuildOneForLab first), opened as the PC build has it,
    /// the player's car stood in its lane at a route station and the game's own CHASE pose
    /// (ChaseCamera.SteadyPose at the owner's 3832 x 2054: vertical field 55.7 degrees, lens shift applied),
    /// the dress and the hour applied (SeasonDress, TimeOfDay, PSXGlobals, a clear sky), the GPU forest and the
    /// sun map drawn for the eye, the frame through the game's dither (PSXScreenshotTool.Dithered).
    ///
    ///   -executeMethod PSXRacing.EditorTools.FarForestShots.Run
    ///   FF_OUT       the folder to write to
    ///   FF_BUILD     1 = build FF_VENUE first          FF_VENUE  LakeLure
    ///   FF_SETS      frames,variants,tour,perf,other
    ///   FF_STATIONS  route metres ("2480,3576,...")     FF_HOURS  noon,afternoon    FF_DRESSES  fall,winter
    ///   FF_MODES     old,new,air  (old = OLD; new = FarForest2 NEW; air = NEW + the far air option)
    ///   FF_VARIANTS  "name|ENV=v,ENV=v;..." (PSX_FF2_* overrides, NEW, noon, at FF_VSTATIONS)
    ///   FF_TOUR      "from,to,step" (NEW, fall afternoon, jpg)   FF_PERF  stations for OLD|NEW timing
    ///   FF_OTHER     "Venue:m,m" (a scene already built in this sandbox; frames only, not rebuilt)
    ///   FF_H         frame height (2054)                FF_ASPECT  width / height (3832 / 2054)
    /// Writes &lt;name&gt;.png (frames) / .jpg (tour) and farforest_log.txt into FF_OUT.
    /// </summary>
    public static class FarForestShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static readonly StringBuilder log = new StringBuilder();
        static string outDir;
        static int H = 2054;
        static float Aspect = 3832f / 2054f;

        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static float F(string s) => float.Parse(s, Ci);

        class Scene
        {
            public string id; public Camera cam; public GameObject player; public TrackPath path; public Light sun;
            public PSXGlobals globals; public SeasonDress dressing; public MeshForest forest; public StageCulling sc;
        }

        public static void Run()
        {
            outDir = Env("FF_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "farforest"));
            Directory.CreateDirectory(outDir);
            H = int.Parse(Env("FF_H", "2054"), Ci);
            Aspect = F(Env("FF_ASPECT", (3832f / 2054f).ToString("0.000000", Ci)));
            log.Clear();
            log.AppendLine("FARFOREST " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + $"  PC {PlatformProfile.PC}  frame {Mathf.RoundToInt(H * Aspect) & ~1} x {H}");
            var sets = new HashSet<string>(Env("FF_SETS", "frames").Split(','));
            string venue = Env("FF_VENUE", "LakeLure");
            bool wasOn = FarForest2.On;
            try
            {
                if (Env("FF_BUILD", "0") == "1")
                {
                    var t0 = System.DateTime.Now;
                    var def = Def(venue);
                    string path = PSXRacingBuilder.BuildOneForLab(def);
                    log.AppendLine($"BUILT {venue} -> {path} in {(System.DateTime.Now - t0).TotalMinutes:0.0} min");
                    string blog = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log.txt");
                    // the ridge fringe's sheets as this build wrote them (for the tile check: U repeats, V is a card's height)
                    foreach (var fr in Directory.GetFiles(Application.dataPath, "FarLand_Fringe*.png", SearchOption.AllDirectories))
                        File.Copy(fr, Path.Combine(outDir, Path.GetFileName(fr)), true);
                    if (File.Exists(blog))
                    {
                        File.Copy(blog, Path.Combine(outDir, "build_log_" + venue + ".txt"), true);
                        foreach (var line in File.ReadAllLines(blog))
                            if (line.Contains("Stage horizon") || line.Contains("far forest") || line.Contains("ridge fringe") || line.Contains("Tree match: card atlas"))
                                log.AppendLine("  | " + (line.Length > 400 ? line.Substring(0, 400) : line));
                    }
                }
                var stations = Floats(Env("FF_STATIONS", "2480,3576,4772,5328,5664,6512"));
                var hours = Env("FF_HOURS", "noon,afternoon").Split(',');
                var dresses = Env("FF_DRESSES", "fall,winter").Split(',');
                var modes = Env("FF_MODES", "old,new,air").Split(',');
                var s = Open(venue);
                if (s != null)
                {
                    if (sets.Contains("frames")) Frames(s, stations, dresses, hours, modes, "");
                    // the other dresses at a few stations (per-season palette): FF_EXTRA = "summer:3576,5328;spring:..."
                    if (sets.Contains("frames"))
                        foreach (var spec in Env("FF_EXTRA", "summer:3576,5328").Split(';'))
                        {
                            var kv = spec.Split(':');
                            if (kv.Length == 2) Frames(s, Floats(kv[1]), new[] { kv[0].Trim() }, new[] { "noon" }, new[] { "old", "new" }, "");
                        }
                    if (sets.Contains("variants")) Variants(s);
                    if (sets.Contains("perf")) Perf(s, Floats(Env("FF_PERF", "3576,5328,6512")));
                    if (sets.Contains("tour")) Tour(s);
                }
                if (sets.Contains("other"))
                    foreach (var spec in Env("FF_OTHER", "BlueRidge:3000,9000").Split(';'))
                    {
                        var kv = spec.Split(':');
                        if (kv.Length != 2) continue;
                        var o = Open(kv[0].Trim());
                        if (o == null) continue;
                        Frames(o, Floats(kv[1]), new[] { "fall", "winter" }, new[] { "noon" }, new[] { "old", "new" }, "");
                    }
            }
            catch (System.Exception e) { log.AppendLine("THREW " + e); }
            finally
            {
                Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                FarForest2.On = wasOn;
                LookChoices.AerialForce = null;
                Seasons.Forced = null;
                File.WriteAllText(Path.Combine(outDir, "farforest_log.txt"), log.ToString());
                Debug.Log("[FarForestShots] " + log);
            }
        }

        static float[] Floats(string csv)
        {
            var l = new List<float>();
            foreach (var p in csv.Split(',')) if (p.Trim().Length > 0) l.Add(F(p.Trim()));
            return l.ToArray();
        }

        static TrackCatalog.TrackDef Def(string id)
        {
            foreach (var d in TrackCatalog.Scened) if (d.id == id) return d;
            foreach (var d in TrackCatalog.HeldBack) if (d.id == id) return d;
            return null;
        }

        static Scene Open(string id)
        {
            var def = Def(id);
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { log.AppendLine("no scene " + id); return null; }
            var s = new Scene
            {
                id = id, cam = cam, player = player, path = Object.FindAnyObjectByType<TrackPath>(), sun = GameObject.Find("Sun")?.GetComponent<Light>(),
                globals = Object.FindAnyObjectByType<PSXGlobals>(), dressing = Object.FindAnyObjectByType<SeasonDress>(),
                forest = Object.FindAnyObjectByType<MeshForest>(), sc = cam.GetComponent<StageCulling>(),
            };
            if (s.path == null || s.globals == null || s.sun == null) { log.AppendLine("scene parts missing in " + id); return null; }
            if (s.sc != null) s.sc.Configure(cam);
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                if (c.isRootCanvas && c.gameObject.name != "DisplayCanvas" && c.enabled) c.enabled = false;
            FarCanopySwitch.ApplyAll();
            int horizon = LayerMask.NameToLayer(StageCulling.HorizonLayerName), fringeMeshes = 0, fringeTris = 0, crowns = 0;
            var seen = new HashSet<Material>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                if (r.gameObject.layer != horizon) continue;
                if (r.gameObject.name.StartsWith("Fringe"))
                {
                    fringeMeshes++;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) fringeTris += (int)(mf.sharedMesh.GetIndexCount(0) / 3);
                }
                foreach (var m in r.sharedMaterials)
                    if (m != null && seen.Add(m) && m.HasProperty("_HorizonCrowns") && m.GetFloat("_HorizonCrowns") > 0.5f) crowns++;
            }
            log.AppendLine($"== {id}: far plane {cam.farClipPlane:0} m, horizon {TimeOfDay.HorizonM:0} m, far-canopy materials {crowns}, fringe meshes {fringeMeshes} ({fringeTris} triangles), " +
                           $"route {s.path.Count} waypoints x {s.path.spacing} m, forest {(s.forest != null ? "yes" : "no")}");
            return s;
        }

        static void Mode(string mode)
        {
            FarForest2.On = mode != "old";
            LookChoices.AerialForce = mode == "air";
        }

        static void Condition(Scene s, string dress, string hourName, Vector3 eye)
        {
            int d = dress == "winter" ? (int)Season.Winter : dress == "summer" ? (int)Season.Summer : dress == "spring" ? (int)Season.Spring : (int)Season.Fall;
            RaceHandoff.CalendarDay = dress == "winter" ? 340 : dress == "summer" ? 190 : dress == "spring" ? 110 : 290;
            if (s.dressing != null)
            {
                typeof(SeasonDress).GetMethod("Register", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(s.dressing, null);
                s.dressing.Apply(d);
            }
            RaceHandoff.WeatherOverride = -1;
            Seasons.Forced = null; Seasons.Invalidate();
            var w = Seasons.Now;
            w.fog = false; w.precip = PrecipKind.None; w.precipRate = 0f; w.sky = SkyKind.Clear;
            Seasons.Forced = w;
            int hour = 0;
            for (int h = 0; h < TimeOfDay.Count; h++) if (TimeOfDay.At(h).name.ToLower() == hourName.ToLower()) hour = h;
            if (s.sc != null) s.sc.Configure(s.cam);
            FarCanopySwitch.ApplyAll();
            TimeOfDay.Apply(hour, s.sun);
            s.globals.Apply();
            FarForest2.PushDress(d);
            DynamicSky.PrimeClouds(eye);
        }

        /// <summary>The car in its lane at route metre m, and the game's chase pose behind it.</summary>
        static void Pose(Scene s, float m, out Vector3 eye, out Quaternion rot, out float vfov, out float shift)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(m / s.path.spacing), 2, s.path.Count - 3);
            Vector3 p = s.path.GetPoint(i), fwd = s.path.GetTangent(i); fwd.y = 0f; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            var pos = p + right * 1.75f;
            if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var hit, 10f)) pos = hit.point;
            pos += Vector3.up * 0.45f;
            var crot = Quaternion.LookRotation(fwd);
            var car = s.player.GetComponent<CarController>();
            if (car != null) car.TeleportTo(pos, crot); else s.player.transform.SetPositionAndRotation(pos, crot);
            Physics.SyncTransforms();
            vfov = ChaseCamera.HoldWide(58f, Aspect); shift = 0f;
            try
            {
                var chase = s.cam.GetComponent<ChaseCamera>() ?? Object.FindAnyObjectByType<ChaseCamera>();
                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, Aspect, 0f, chase != null ? chase.speedFullMps : 50f, s.player.transform,
                                       ChaseCamera.FrameOf(s.player), ChaseCamera.LiveDials(), out eye, out rot, out vfov, out shift);
            }
            catch (System.Exception ex)
            {
                log.AppendLine("  chase pose fallback: " + ex.Message);
                eye = pos - fwd * 6.5f + Vector3.up * 2.3f;
                rot = Quaternion.LookRotation(pos + Vector3.up * 0.8f + fwd * 12f - eye);
            }
        }

        /// <summary>Render the pose at H lines; returns ms of the render (editor).</summary>
        static void Grab(Scene s, string name, Vector3 eye, Quaternion rot, float vfov, float shift, bool jpg)
        {
            s.cam.transform.SetPositionAndRotation(eye, rot);
            if (s.sc != null) s.sc.Configure(s.cam);
            s.cam.fieldOfView = vfov;
            int w = Mathf.RoundToInt(H * Aspect) & ~1;
            s.cam.projectionMatrix = ChaseCamera.ShiftedProjection(vfov, (float)w / H, s.cam.nearClipPlane, s.cam.farClipPlane, shift);
            SunShadows.RenderFor(s.cam);
            if (s.forest != null) s.forest.DrawNow(s.cam);
            var rt = new RenderTexture(w, H, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            PSXTexDecode.StampAll();
            StreetLights.Push(eye, rot * Vector3.forward);
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (!RenderPipeline.SupportsRenderRequest(s.cam, req)) { log.AppendLine("render request unsupported"); return; }
            RenderPipeline.SubmitRenderRequest(s.cam, req);
            var shown = PSXScreenshotTool.Dithered(rt);
            var prev = RenderTexture.active;
            RenderTexture.active = shown;
            var tex = new Texture2D(w, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            if (shown != rt) { shown.Release(); Object.DestroyImmediate(shown); }
            File.WriteAllBytes(Path.Combine(outDir, name + (jpg ? ".jpg" : ".png")), jpg ? tex.EncodeToJPG(92) : tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release(); Object.DestroyImmediate(rt);
            s.cam.ResetProjectionMatrix();
        }

        static void Frames(Scene s, float[] stations, string[] dresses, string[] hours, string[] modes, string suffix)
        {
            foreach (var m in stations)
            {
                Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                log.AppendLine($"  station {m:0} m: eye ({eye.x:0.0},{eye.y:0.0},{eye.z:0.0}) yaw {rot.eulerAngles.y:0.0} pitch {rot.eulerAngles.x:0.0} vfov {vfov:0.0} shift {shift:0.000}");
                foreach (var dress in dresses)
                {
                    foreach (var hour in hours)
                        foreach (var mode in modes)
                        {
                            Mode(mode);
                            Condition(s, dress.Trim(), hour.Trim(), eye);
                            var t0 = System.DateTime.Now;
                            string name = $"{s.id}_{m:0}_{dress.Trim()}_{hour.Trim()}_{mode.Trim()}{suffix}";
                            Grab(s, name, eye, rot, vfov, shift, false);
                            log.AppendLine($"    {name} ({(System.DateTime.Now - t0).TotalSeconds:0.0} s)");
                        }
                    // the measuring masks (PSX/Lit _PSXFF2Debug): which pixel is far land, fringe, far card, other foliage
                    if (suffix.Length == 0)
                        foreach (var mm in new[] { "old", "new" })
                        {
                            Mode(mm);
                            Condition(s, dress.Trim(), hours[0].Trim(), eye);
                            Shader.SetGlobalFloat("_PSXFF2Debug", 1f);
                            Grab(s, $"{s.id}_{m:0}_{dress.Trim()}_mask{mm}", eye, rot, vfov, shift, false);
                            Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                        }
                }
            }
        }

        /// <summary>NEW with other constants (PSX_FF2_* overrides), fall and winter noon, at FF_VSTATIONS.</summary>
        static void Variants(Scene s)
        {
            var stations = Floats(Env("FF_VSTATIONS", "3576,5328,5664"));
            foreach (var spec in Env("FF_VARIANTS", "").Split(';'))
            {
                var parts = spec.Split('|');
                if (parts.Length < 2 || parts[0].Trim().Length == 0) continue;
                var set = new List<string>();
                foreach (var kv in parts[1].Split(','))
                {
                    // values carry commas themselves: ENV=a/b/c/d
                    int eq = kv.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = kv.Substring(0, eq).Trim();
                    System.Environment.SetEnvironmentVariable(k, kv.Substring(eq + 1).Trim().Replace('/', ','));
                    set.Add(k);
                }
                FarForest2.Init();
                log.AppendLine($"  variant {parts[0]}: {parts[1]}");
                Frames(s, stations, new[] { "fall", "winter" }, new[] { "noon" }, new[] { "new" }, "_v" + parts[0].Trim());
                foreach (var k in set) System.Environment.SetEnvironmentVariable(k, null);
                FarForest2.Init();
            }
        }

        /// <summary>A drive's worth of stations, NEW only (fall afternoon): what appears between one and the next.</summary>
        static void Tour(Scene s)
        {
            foreach (var range in Env("FF_TOUR", "0,11800,200;5000,5800,10").Split(';'))
            {
                var t = Floats(range);
                if (t.Length < 3) continue;
                Mode("new");
                int n = 0;
                var t0 = System.DateTime.Now;
                for (float m = t[0]; m <= t[1] + 0.1f; m += t[2])
                {
                    Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                    if (n == 0) Condition(s, "fall", "afternoon", eye);
                    else DynamicSky.PrimeClouds(eye);
                    Grab(s, $"tour{t[2]:0}_{s.id}_{m:00000}", eye, rot, vfov, shift, true);
                    // a dense run also keeps each pose's mask (which pixel is far land / far card): the pop check
                    // compares only the far layers from one pose to the next
                    if (t[2] <= 20f)
                    {
                        Shader.SetGlobalFloat("_PSXFF2Debug", 1f);
                        Grab(s, $"tmask{t[2]:0}_{s.id}_{m:00000}", eye, rot, vfov, shift, false);
                        Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                    }
                    n++;
                }
                log.AppendLine($"  tour {t[0]:0}-{t[1]:0} m every {t[2]:0} m, NEW, fall afternoon: {n} frames in {(System.DateTime.Now - t0).TotalMinutes:0.0} min");
            }
        }

        /// <summary>The pose drawn N times OLD and NEW in turn (ABAB), each draw waited on with a one-pixel read:
        /// editor ms a frame at the frame size; the difference is the number.</summary>
        static void Perf(Scene s, float[] stations)
        {
            int w = Mathf.RoundToInt(H * Aspect) & ~1;
            var rt = new RenderTexture(w, H, 32, RenderTextureFormat.ARGB32);
            rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            const int N = 12;
            foreach (var m in stations)
            {
                Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                Mode("new");
                Condition(s, "fall", "afternoon", eye);
                s.cam.transform.SetPositionAndRotation(eye, rot);
                s.cam.fieldOfView = vfov;
                double Time(string mode)
                {
                    Mode(mode);
                    if (s.sc != null) s.sc.Configure(s.cam);
                    var req = new RenderPipeline.StandardRequest { destination = rt };
                    for (int k = 0; k < 3; k++) { if (s.forest != null) s.forest.DrawNow(s.cam); RenderPipeline.SubmitRenderRequest(s.cam, req); }
                    var prev0 = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev0;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int k = 0; k < N; k++)
                    {
                        if (s.forest != null) s.forest.DrawNow(s.cam);
                        RenderPipeline.SubmitRenderRequest(s.cam, req);
                        var prev = RenderTexture.active; RenderTexture.active = rt;
                        one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply();
                        RenderTexture.active = prev;
                    }
                    return sw.Elapsed.TotalMilliseconds / N;
                }
                double o1 = Time("old"), n1 = Time("new"), o2 = Time("old"), n2 = Time("new"), o3 = Time("old"), n3 = Time("new");
                log.AppendLine($"  PERF {s.id} {m:0} m fall afternoon {w}x{H}, editor ms a frame (render + 1 px read, {N} each, ABABAB): " +
                               $"OLD {o1:0.00} / {o2:0.00} / {o3:0.00}  NEW {n1:0.00} / {n2:0.00} / {n3:0.00}  NEW-OLD {(n1 + n2 + n3 - o1 - o2 - o3) / 3:0.00} ms");
            }
            Object.DestroyImmediate(one);
            rt.Release(); Object.DestroyImmediate(rt);
        }
    }
}
