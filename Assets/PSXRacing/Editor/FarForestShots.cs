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
    /// THE SKY (fix 12-06): the owner's own player draws the DYNAMIC sky (his player prefs psx.skyDynamic = 1;
    /// this editor's prefs say photo, which drew an amber overcast) - FF_SKY 1 (default) sets it for the run
    /// (SkyModePrefs.ToolSky, never written to any prefs); -1 = this editor's prefs.
    ///
    ///   -executeMethod PSXRacing.EditorTools.FarForestShots.Run
    ///   FF_OUT       the folder to write to
    ///   FF_BUILD     1 = build FF_VENUE first          FF_VENUE  LakeLure
    ///   FF_SETS      match,frames,variants,perf,pop,other
    ///   FF_STATIONS  route metres ("2480,3576,...")     FF_HOURS  noon,afternoon    FF_DRESSES  fall,winter
    ///   FF_MODES     old,new  (old = OLD; new = FarForest2 NEW)
    ///   FF_MATCH     "m:dress:hour;..." frames at 1920 x 1080 beside the built game's (PC93 / PC103) pictures
    ///   FF_VARIANTS  "name|ENV=v,ENV=v;..." (PSX_FF2_* overrides, NEW, at FF_VSTATIONS, both hours)
    ///   FF_POP       "from,to,every,step": the drive's pop check (pairs: the same rotation, the eye moved on)
    ///   FF_PERF      stations for OLD|NEW timing        FF_OTHER  "Venue:m,m" (FF_OTHER_BUILD=1 builds it first)
    ///   FF_H         frame height (2054)                FF_ASPECT  width / height (3832 / 2054)
    /// Writes &lt;name&gt;.png (frames) / .jpg (pop tour) and farforest_log.txt into FF_OUT.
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

        static void Flush() { try { File.WriteAllText(Path.Combine(outDir, "farforest_log.txt"), log.ToString()); } catch { } }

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
            bool wasOn = FarForest2.On, was3 = FarForest3.On;
            int sky = int.Parse(Env("FF_SKY", "1"), Ci);
            SkyModePrefs.ToolSky = sky;
            log.AppendLine($"sky: ToolSky {sky} (dynamic {SkyModePrefs.Dynamic})");
            try
            {
                if (Env("FF_BUILD", "0") == "1") Build(venue);
                var stations = Floats(Env("FF_STATIONS", "2480,3576,4772,5328,5664,5732,6512"));
                var hours = Env("FF_HOURS", "noon,afternoon").Split(',');
                var dresses = Env("FF_DRESSES", "fall,winter").Split(',');
                var modes = Env("FF_MODES", "old,new").Split(',');
                var s = Open(venue);
                if (s != null)
                {
                    // (lure-far3) the crown sheets re-baked from this scene's own far plantings (no scene build)
                    if (sets.Contains("rebake")) { log.AppendLine("  REBAKE " + PSXRacingBuilder.RebakeFarForest3Sheets(venue)); Flush(); }
                    // (fix 12-07, D9) the row OFF costs nothing: what it draws and binds, OFF against the base
                    if (sets.Contains("d9"))
                    {
                        bool async0 = ShaderUtil.allowAsyncCompilation;
                        ShaderUtil.allowAsyncCompilation = false;
                        try { OffProof(s, Floats(Env("FF_D9", "3576,5328,6512"))); }
                        finally { ShaderUtil.allowAsyncCompilation = async0; }
                        Flush();
                    }
                    if (sets.Contains("calib")) Calibrate(s, stations);
                    if (sets.Contains("match")) Match(s);
                    Flush();
                    if (sets.Contains("frames")) Frames(s, stations, dresses, hours, modes, "", true);
                    // the other dresses at a few stations (per-season palette): FF_EXTRA = "summer:3576,5328;spring:..."
                    if (sets.Contains("frames"))
                        foreach (var spec in Env("FF_EXTRA", "summer:3576,5328;spring:5328").Split(';'))
                        {
                            var kv = spec.Split(':');
                            if (kv.Length == 2) Frames(s, Floats(kv[1]), new[] { kv[0].Trim() }, new[] { "noon" }, new[] { "old", "new" }, "", true);
                        }
                    Flush();
                    if (sets.Contains("variants")) Variants(s);
                    Flush();
                    // (fix 12-07: the timing runs last - f2's GPU device error in a timing run took the rest with it)
                    if (sets.Contains("sheets")) Sheets(venue);
                    Flush();
                    if (sets.Contains("drive")) Drive(s);
                    Flush();
                    if (sets.Contains("pop")) PopTour(s);
                    Flush();
                    // (fix 12-07, D9) the row OFF against the base's shader, the same clone method
                    if (sets.Contains("perf3base"))
                    {
                        string was = System.Environment.GetEnvironmentVariable("FF_PERF_PAIR");
                        System.Environment.SetEnvironmentVariable("FF_PERF_PAIR", "base,old");
                        try { PerfClone(s, Floats(Env("FF_PERF_BASE", Env("FF_PERF", "3576,5328,6512")))); }
                        finally { System.Environment.SetEnvironmentVariable("FF_PERF_PAIR", was); }
                    }
                    Flush();
                    if (sets.Contains("perf")) Perf(s, Floats(Env("FF_PERF", "3576,5328,6512")));
                    Flush();
                    if (sets.Contains("perf3")) PerfClone(s, Floats(Env("FF_PERF", "3576,5328,6512")));
                    Flush();
                }
                if (sets.Contains("other"))
                    foreach (var spec in Env("FF_OTHER", "GillespieGap:1500,3500,5500").Split(';'))
                    {
                        var kv = spec.Split(':');
                        if (kv.Length != 2) continue;
                        string id = kv[0].Trim();
                        if (Env("FF_OTHER_BUILD", "0") == "1") Build(id);
                        var o = Open(id);
                        if (o == null) continue;
                        var at = kv[1].Trim() == "auto" ? AutoStations(o) : Floats(kv[1]);
                        Frames(o, at, new[] { "fall", "winter" }, new[] { "noon", "afternoon" }, new[] { "old", "new" }, "", true);
                        Flush();
                    }
            }
            catch (System.Exception e) { log.AppendLine("THREW " + e); }
            finally
            {
                Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                BaseShader(false);
                FarForest2.On = wasOn;
                FarForest3.On = was3;
                Seasons.Forced = null;
                SkyModePrefs.ToolSky = -1;
                Flush();
                Debug.Log("[FarForestShots] " + log);
            }
        }

        /// <summary>(lure-far3) Run, then the sampler budget (SamplerBudgetCheck.Run, which quits the editor) in the
        /// same editor session: one start-up less under the lock.</summary>
        public static void RunThenSamplers()
        {
            Run();
            SamplerBudgetCheck.Run();
        }

        static void Build(string venue)
        {
            var t0 = System.DateTime.Now;
            var def = Def(venue);
            if (def == null) { log.AppendLine("no venue " + venue); return; }
            string path = PSXRacingBuilder.BuildOneForLab(def);
            log.AppendLine($"BUILT {venue} -> {path} in {(System.DateTime.Now - t0).TotalMinutes:0.0} min");
            string blog = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log.txt");
            if (File.Exists(blog))
            {
                File.Copy(blog, Path.Combine(outDir, "build_log_" + venue + ".txt"), true);
                foreach (var line in File.ReadAllLines(blog))
                    if (line.Contains("Stage horizon") || line.Contains("far forest") || line.Contains("ridge fringe") || line.Contains("Far forest 3") || line.StartsWith("  Winter:") || line.StartsWith("  Fall:") || line.StartsWith("  Spring:") || line.StartsWith("  Summer:") || line.StartsWith("  Snow:"))
                        log.AppendLine("  | " + (line.Length > 900 ? line.Substring(0, 900) : line));
            }
            Flush();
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
            int horizon = LayerMask.NameToLayer(StageCulling.HorizonLayerName), crowns = 0, apronOn = 0, apronVerts = 0;
            var seen = new HashSet<Material>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                if (r.gameObject.layer != horizon) continue;
                if (r.gameObject.name.StartsWith("Apron") && r.gameObject.activeInHierarchy && r.enabled)
                {
                    apronOn++;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) apronVerts += mf.sharedMesh.vertexCount;
                }
                foreach (var m in r.sharedMaterials)
                    if (m != null && seen.Add(m) && m.HasProperty("_HorizonCrowns") && m.GetFloat("_HorizonCrowns") > 0.5f) crowns++;
            }
            log.AppendLine($"== {id}: far plane {cam.farClipPlane:0} m, horizon {TimeOfDay.HorizonM:0} m, far-canopy materials {crowns}, apron drawn {apronOn} chunks ({apronVerts} verts), " +
                           $"route {s.path.Count} waypoints x {s.path.spacing} m, forest {(s.forest != null ? "yes" : "no")}");
            return s;
        }

        /// <summary>(lure-far3 12-07) old = both rows off; new = FAR FOREST 3 (farforest3); ff2 = round A's farforest2;
        /// both = the two rows on (farforest3 wins).</summary>
        static void Mode(string mode)
        {
            FarForest2.On = mode == "ff2" || mode == "both";
            FarForest3.On = mode == "new" || mode == "both";
            BaseShader(mode == "base");
            // (fix 12-07) a cost clone of a treeline renderer follows the row as its original does
            foreach (var c in lineClones) if (c != null) c.enabled = FarForest3.On;
        }

        /// <summary>(fix 12-07, D9) "base": the row OFF and every Horizon-layer material on the BASE's PSX/Lit (the branch
        /// point's shader, copied in as "PSX/LitBaseFF3" by the job for the run): what the game drew before far forest 3.</summary>
        static Shader baseShader, litShader;
        static readonly List<Material> swapped = new List<Material>();
        static readonly List<MeshRenderer> lineClones = new List<MeshRenderer>();
        static bool baseWarned;
        static void BaseShader(bool on)
        {
            if (on == (swapped.Count > 0)) return;
            if (!on) { foreach (var m in swapped) if (m != null) m.shader = litShader; swapped.Clear(); return; }
            if (baseShader == null) baseShader = Shader.Find("PSX/LitBaseFF3");
            litShader = Shader.Find("PSX/Lit");
            if (baseShader == null || litShader == null) { if (!baseWarned) log.AppendLine("  BASE: no PSX/LitBaseFF3 shader in the project - base = the branch's own OFF"); baseWarned = true; return; }
            int hl = LayerMask.NameToLayer(StageCulling.HorizonLayerName);
            var seen = new HashSet<Material>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (r.gameObject.layer == hl)
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.shader == litShader && seen.Add(m)) { m.shader = baseShader; swapped.Add(m); }
        }

        /// <summary>(fix 12-07, D9) THE ROW OFF COSTS NOTHING: (1) the scene's far forest 3 parts with the row OFF / ON /
        /// OFF - treeline renderers drawn, materials with a sheet bound; (2) at each station the row OFF against the scene
        /// with every far forest 3 part taken out (treeline inactive, no material carrying a sheet: a scene built with
        /// PSX_FF3_BUILD=0) and against the BASE's shader (the branch point's PSX/Lit), pixel for pixel, with a repeat of
        /// OFF for the floor.</summary>
        static void OffProof(Scene s, float[] stations)
        {
            var fs = Object.FindObjectsByType<FarForest3Scene>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (fs.Length == 0) { log.AppendLine("  D9: no FarForest3Scene in the scene (built before the fix?)"); return; }
            foreach (bool on in new[] { false, true, false })
            {
                Mode(on ? "new" : "old");
                int drawn = 0, all = 0, bound = 0, mats = 0, culled = 0;
                foreach (var f in fs)
                {
                    if (f.lines != null) foreach (var r in f.lines) { if (r == null) continue; all++; if (r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy) drawn++; else culled++; }
                    if (f.mats != null) foreach (var m in f.mats) { if (m == null) continue; mats++; if (m.GetTexture("_FF3Crowns") != null) bound++; }
                    if (f.lineMat != null) { mats++; if (f.lineMat.GetTexture("_FF3Crowns") != null) bound++; }
                }
                // any material in the scene (any renderer) holding a crown sheet at all
                int anyBound = 0;
                var seen = new HashSet<Material>();
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    foreach (var m in r.sharedMaterials)
                        if (m != null && seen.Add(m) && m.HasProperty("_FF3Crowns") && m.GetTexture("_FF3Crowns") != null) anyBound++;
                log.AppendLine($"  D9 row {(on ? "ON " : "OFF")}: treeline renderers drawn {drawn} of {all} (off {culled}); far forest 3 materials with a sheet bound {bound} of {mats}; scene materials holding a crown sheet {anyBound} of {seen.Count}");
            }
            Mode("old");
            int h0 = H;
            H = int.Parse(Env("FF_D9_H", "1027"), Ci);
            try
            {
                foreach (var m in stations)
                {
                    Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                    Mode("old");
                    Condition(s, "fall", "afternoon", eye);
                    var a = Render(s, eye, rot, vfov, shift);
                    var a2 = Render(s, eye, rot, vfov, shift);
                    // stripped: the treeline's objects inactive, no material carrying a sheet (_FF3On 0)
                    var actives = new List<GameObject>();
                    var onMats = new List<Material>();
                    foreach (var f in fs)
                    {
                        if (f.lines != null) foreach (var r in f.lines) if (r != null && r.gameObject.activeSelf) { r.gameObject.SetActive(false); actives.Add(r.gameObject); }
                        if (f.mats != null) foreach (var mm in f.mats) if (mm != null && mm.GetFloat("_FF3On") > 0.5f) { mm.SetFloat("_FF3On", 0f); onMats.Add(mm); }
                    }
                    var b = Render(s, eye, rot, vfov, shift);
                    foreach (var g in actives) g.SetActive(true);
                    foreach (var mm in onMats) mm.SetFloat("_FF3On", 1f);
                    Mode("base");
                    var c = Render(s, eye, rot, vfov, shift);
                    Mode("old");
                    string Diff(Texture2D p, Texture2D q)
                    {
                        if (p == null || q == null) return "n/a";
                        var pp = p.GetPixels32(); var qq = q.GetPixels32();
                        int n = 0, mx = 0;
                        for (int k = 0; k < pp.Length; k++)
                        {
                            int dd = Mathf.Max(Mathf.Abs(pp[k].r - qq[k].r), Mathf.Max(Mathf.Abs(pp[k].g - qq[k].g), Mathf.Abs(pp[k].b - qq[k].b)));
                            if (dd > 0) n++;
                            mx = Mathf.Max(mx, dd);
                        }
                        return $"{n} px differ (max {mx})";
                    }
                    log.AppendLine($"  D9 {s.id} {m:0} m fall afternoon {a.width}x{a.height}: OFF vs OFF again {Diff(a, a2)}; OFF vs far forest 3 taken out {Diff(a, b)}; OFF vs the base's shader {Diff(a, c)}");
                    if (a != null) File.WriteAllBytes(Path.Combine(outDir, $"d9_{s.id}_{m:0}_off.png"), a.EncodeToPNG());
                    if (c != null) File.WriteAllBytes(Path.Combine(outDir, $"d9_{s.id}_{m:0}_base.png"), c.EncodeToPNG());
                    foreach (var t in new[] { a, a2, b, c }) if (t != null) Object.DestroyImmediate(t);
                    Flush();
                }
            }
            finally { H = h0; Mode("old"); }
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
            FarForest3.PushDress(d);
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

        /// <summary>Render the pose at H lines into a readable texture (the caller destroys it).</summary>
        static Texture2D Render(Scene s, Vector3 eye, Quaternion rot, float vfov, float shift)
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
            if (!RenderPipeline.SupportsRenderRequest(s.cam, req)) { log.AppendLine("render request unsupported"); rt.Release(); Object.DestroyImmediate(rt); return null; }
            RenderPipeline.SubmitRenderRequest(s.cam, req);
            var shown = PSXScreenshotTool.Dithered(rt);
            var prev = RenderTexture.active;
            RenderTexture.active = shown;
            var tex = new Texture2D(w, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            if (shown != rt) { shown.Release(); Object.DestroyImmediate(shown); }
            rt.Release(); Object.DestroyImmediate(rt);
            s.cam.ResetProjectionMatrix();
            return tex;
        }

        static void Grab(Scene s, string name, Vector3 eye, Quaternion rot, float vfov, float shift, bool jpg)
        {
            var tex = Render(s, eye, rot, vfov, shift);
            if (tex == null) return;
            File.WriteAllBytes(Path.Combine(outDir, name + (jpg ? ".jpg" : ".png")), jpg ? tex.EncodeToJPG(92) : tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static void Frames(Scene s, float[] stations, string[] dresses, string[] hours, string[] modes, string suffix, bool masks)
        {
            foreach (var m in stations)
            {
                Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                log.AppendLine($"  station {s.id} {m:0} m: eye ({eye.x:0.0},{eye.y:0.0},{eye.z:0.0}) yaw {rot.eulerAngles.y:0.0} pitch {rot.eulerAngles.x:0.0} vfov {vfov:0.0} shift {shift:0.000}");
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
                    // the measuring masks (PSX/Lit _PSXFF2Debug): which pixel is far land, far card, other foliage
                    if (masks)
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

        /// <summary>The stations of a stage that SEE its far land: the mask (far land, magenta) at 540 lines every
        /// FF_SCAN metres of the route, the three with the most far land at least 600 m apart.</summary>
        static float[] AutoStations(Scene s)
        {
            int h0 = H;
            H = 540;
            var share = new List<KeyValuePair<float, float>>();
            try
            {
                float len = s.path.Count * s.path.spacing, step = F(Env("FF_SCAN", "150"));
                bool first = true;
                for (float m = 100f; m < len - 100f; m += step)
                {
                    Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                    Mode("new");
                    if (first) { Condition(s, "fall", "noon", eye); first = false; }
                    Shader.SetGlobalFloat("_PSXFF2Debug", 1f);
                    var t = Render(s, eye, rot, vfov, shift);
                    Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                    if (t == null) break;
                    int n = 0;
                    var px = t.GetPixels32();
                    foreach (var p in px) if (p.r > 200 && p.g < 60 && p.b > 200) n++;
                    Object.DestroyImmediate(t);
                    share.Add(new KeyValuePair<float, float>(m, 100f * n / px.Length));
                }
            }
            finally { H = h0; }
            share.Sort((a, b) => b.Value.CompareTo(a.Value));
            var pick = new List<float>();
            foreach (var kv in share)
            {
                bool far = true;
                foreach (var q in pick) if (Mathf.Abs(q - kv.Key) < 600f) far = false;
                if (far) pick.Add(kv.Key);
                if (pick.Count == 3) break;
            }
            var sb = new StringBuilder($"  {s.id}: far land on screen per station (scan every {Env("FF_SCAN", "150")} m), best:");
            for (int i = 0; i < Mathf.Min(8, share.Count); i++) sb.Append($" {share[i].Key:0} m {share[i].Value:0.0} %");
            log.AppendLine(sb.ToString());
            log.AppendLine("  picked " + string.Join(", ", pick.ConvertAll(v => v.ToString("0", Ci))));
            pick.Sort();
            return pick.ToArray();
        }

        /// <summary>THE LIGHT MATCH: OLD and NEW at 1920 x 1080 (the built game's own picture size in the PC93 / PC103
        /// tours) at the stations of its pictures, for the side-by-side measure.</summary>
        static void Match(Scene s)
        {
            int h0 = H; float a0 = Aspect;
            H = 1080; Aspect = 1920f / 1080f;
            try
            {
                foreach (var spec in Env("FF_MATCH", "3576:fall:afternoon;5328:fall:noon;5664:fall:noon;5732:winter:afternoon").Split(';'))
                {
                    var p = spec.Split(':');
                    if (p.Length < 3) continue;
                    float m = F(p[0]);
                    Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                    log.AppendLine($"  match {m:0} m: eye ({eye.x:0.0},{eye.y:0.0},{eye.z:0.0}) yaw {rot.eulerAngles.y:0.0} vfov {vfov:0.0}");
                    foreach (var mode in new[] { "old", "new" })
                    {
                        Mode(mode);
                        Condition(s, p[1], p[2], eye);
                        Grab(s, $"match_{s.id}_{m:0}_{p[1]}_{p[2]}_{mode}", eye, rot, vfov, shift, false);
                    }
                }
            }
            finally { H = h0; Aspect = a0; }
        }

        /// <summary>NEW with other constants (PSX_FF2_* overrides), fall and winter, both hours, at FF_VSTATIONS.</summary>
        static void Variants(Scene s)
        {
            var stations = Floats(Env("FF_VSTATIONS", "2480,3576,4772,5328,5664,5732,6512"));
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
                FarForest2.Init(); FarForest3.Init();
                log.AppendLine($"  variant {parts[0]}: {parts[1]}");
                Frames(s, stations, Env("FF_VDRESSES", "fall,winter").Split(','), Env("FF_VHOURS", "noon,afternoon").Split(','), new[] { "new" }, "_v" + parts[0].Trim(), false);
                foreach (var k in set) System.Environment.SetEnvironmentVariable(k, null);
                FarForest2.Init(); FarForest3.Init();
                Flush();
            }
        }

        static float[] Luma(Texture2D t)
        {
            var px = t.GetPixels32();
            var l = new float[px.Length];
            for (int i = 0; i < px.Length; i++) l[i] = 0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b;
            return l;
        }

        static float[] Box3(float[] a, int w, int h)
        {
            var o = new float[a.Length];
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    o[i] = (a[i - w - 1] + a[i - w] + a[i - w + 1] + a[i - 1] + a[i] + a[i + 1] + a[i + w - 1] + a[i + w] + a[i + w + 1]) * (1f / 9f);
                }
            return o;
        }

        /// <summary>THE DRIVE'S POP CHECK (fix 12-06). Every FF_POP "every" metres of the route (the 330 s tour's
        /// 0-10.56 km), the chase pose A and a pose B with the SAME rotation and the eye moved "step" metres along its
        /// own view (a far point moves at most a pixel or so): what differs between A and B in the far layers (the
        /// mask: far land, far cards) is something changing, not the view turning. Per 16 x 16 tile, the mean
        /// |dLuma| after a 3 x 3 blur; NEW and OLD on the same pairs (OLD = the motion's own floor). A NEW frame per
        /// sample is kept (half size) for the eye.</summary>
        static void PopTour(Scene s)
        {
            var t = Floats(Env("FF_POP", "0,10560,48,1.5"));
            if (t.Length < 4) return;
            int w = Mathf.RoundToInt(H * Aspect) & ~1, tw = w / 16, th = H / 16;
            var rows = new StringBuilder("m\tmode\tfar_tiles\tp50\tp99\tmax\tmax_x\tmax_y\n");
            var t0 = System.DateTime.Now;
            int n = 0;
            for (float m = t[0]; m <= t[1] + 0.1f; m += t[2])
            {
                Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                if (n == 0) { Mode("new"); Condition(s, "fall", "afternoon", eye); }
                else DynamicSky.PrimeClouds(eye);
                var eyeB = eye + rot * Vector3.forward * t[3];
                // the far layers' mask at A
                Mode("new");
                Shader.SetGlobalFloat("_PSXFF2Debug", 1f);
                var mk = Render(s, eye, rot, vfov, shift);
                Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                if (mk == null) break;
                var mpx = mk.GetPixels32();
                Object.DestroyImmediate(mk);
                var far = new bool[tw * th];
                for (int ty = 0; ty < th; ty++)
                    for (int tx = 0; tx < tw; tx++)
                    {
                        int c = 0;
                        for (int y = ty * 16; y < ty * 16 + 16; y += 4)
                            for (int x = tx * 16; x < tx * 16 + 16; x += 4)
                            {
                                var p = mpx[y * w + x];
                                bool land = p.r > 200 && p.g < 60 && p.b > 200, card = p.r < 60 && p.g > 200 && p.b > 200;
                                if (land || card) c++;
                            }
                        far[ty * tw + tx] = c == 16;   // the whole tile is far land or far card
                    }
                foreach (var mode in new[] { "new", "old" })
                {
                    Mode(mode);
                    var a = Render(s, eye, rot, vfov, shift);
                    var b = Render(s, eyeB, rot, vfov, shift);
                    if (a == null || b == null) break;
                    if (mode == "new")
                    {
                        // the eye's copy: half size
                        var half = new RenderTexture(w / 2, H / 2, 0);
                        Graphics.Blit(a, half);
                        var prev = RenderTexture.active; RenderTexture.active = half;
                        var ht = new Texture2D(w / 2, H / 2, TextureFormat.RGB24, false);
                        ht.ReadPixels(new Rect(0, 0, w / 2, H / 2), 0, 0); ht.Apply();
                        RenderTexture.active = prev;
                        File.WriteAllBytes(Path.Combine(outDir, $"pop_{s.id}_{m:00000}.jpg"), ht.EncodeToJPG(88));
                        Object.DestroyImmediate(ht); half.Release(); Object.DestroyImmediate(half);
                    }
                    var la = Box3(Luma(a), w, H);
                    var lb = Box3(Luma(b), w, H);
                    var vals = new List<float>();
                    float best = -1f; int bx = 0, by = 0;
                    for (int ty = 1; ty < th - 1; ty++)
                        for (int tx = 1; tx < tw - 1; tx++)
                        {
                            if (!far[ty * tw + tx]) continue;
                            float sum = 0f;
                            for (int y = ty * 16; y < ty * 16 + 16; y++)
                                for (int x = tx * 16; x < tx * 16 + 16; x++)
                                    sum += Mathf.Abs(la[y * w + x] - lb[y * w + x]);
                            float v = sum / 256f;
                            vals.Add(v);
                            if (v > best) { best = v; bx = tx; by = ty; }
                        }
                    vals.Sort();
                    float P(float q) => vals.Count == 0 ? 0f : vals[Mathf.Clamp(Mathf.RoundToInt(q * (vals.Count - 1)), 0, vals.Count - 1)];
                    rows.Append($"{m:0}\t{mode}\t{vals.Count}\t{P(0.5f):0.00}\t{P(0.99f):0.00}\t{best:0.00}\t{bx * 16}\t{H - by * 16 - 16}\n");
                    // the worst tile's neighbourhood, A and B side by side, when it stands out
                    if (mode == "new" && best > 6f)
                    {
                        int cx = Mathf.Clamp(bx * 16 - 56, 0, w - 128), cy = Mathf.Clamp(by * 16 - 56, 0, H - 128);
                        var crop = new Texture2D(256, 128, TextureFormat.RGB24, false);
                        crop.SetPixels(0, 0, 128, 128, a.GetPixels(cx, cy, 128, 128));
                        crop.SetPixels(128, 0, 128, 128, b.GetPixels(cx, cy, 128, 128));
                        crop.Apply();
                        File.WriteAllBytes(Path.Combine(outDir, $"popcrop_{s.id}_{m:00000}.png"), crop.EncodeToPNG());
                        Object.DestroyImmediate(crop);
                    }
                    Object.DestroyImmediate(a); Object.DestroyImmediate(b);
                }
                n++;
                if (n % 20 == 0) { File.WriteAllText(Path.Combine(outDir, "pop_pairs.tsv"), rows.ToString()); Flush(); }
            }
            File.WriteAllText(Path.Combine(outDir, "pop_pairs.tsv"), rows.ToString());
            log.AppendLine($"  pop tour {t[0]:0}-{t[1]:0} m every {t[2]:0} m, pairs {t[3]:0.0} m apart, fall afternoon: {n} samples in {(System.DateTime.Now - t0).TotalMinutes:0.0} min");
        }

        /// <summary>(fix 12-07, D7) THE SLOW DRIVE: every FF_DRIVE "every" metres from "from" to "to" (route metres), the
        /// chase pose and its masks OLD and NEW at FF_DRIVE_H lines: far card pixels, SKY-BACKED card pixels (sky within
        /// 3 px above), treeline pixels (the mask's yellow) and far land pixels, into drive.tsv - frame to frame, what
        /// appears or goes as the car moves on. A half-size NEW frame per sample is kept for the eye.</summary>
        static void Drive(Scene s)
        {
            var t = Floats(Env("FF_DRIVE", "5300,5800,20"));
            if (t.Length < 3) return;
            int h0 = H;
            H = int.Parse(Env("FF_DRIVE_H", "1027"), Ci);
            var rows = new StringBuilder("m\tmode\tcard\tcard_skybacked\ttreeline\tfarland\n");
            var t0 = System.DateTime.Now;
            int n = 0;
            try
            {
                bool first = true;
                for (float m = t[0]; m <= t[1] + 0.1f; m += t[2])
                {
                    Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                    foreach (var mode in new[] { "old", "new" })
                    {
                        Mode(mode);
                        if (first) { Condition(s, "fall", "afternoon", eye); first = false; }
                        else DynamicSky.PrimeClouds(eye);
                        Shader.SetGlobalFloat("_PSXFF2Debug", 1f);
                        var mk = Render(s, eye, rot, vfov, shift);
                        Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                        if (mk == null) continue;
                        var px = mk.GetPixels32();
                        int w = mk.width, hh = mk.height;
                        Object.DestroyImmediate(mk);
                        bool Sky(Color32 p)
                        {
                            bool cy = p.r < 60 && p.g > 200 && p.b > 200, mg = p.r > 200 && p.g < 60 && p.b > 200, ye = p.r > 200 && p.g > 200 && p.b < 60;
                            bool gr = p.r < 60 && p.g > 200 && p.b < 60, bk = p.r < 25 && p.g < 25 && p.b < 25;
                            return !(cy || mg || ye || gr || bk);
                        }
                        int card = 0, sb = 0, tl = 0, land = 0;
                        for (int y = 0; y < hh; y++)
                            for (int x = 0; x < w; x++)
                            {
                                var p = px[y * w + x];
                                if (p.r > 200 && p.g < 60 && p.b > 200) land++;
                                else if (p.r > 200 && p.g > 200 && p.b < 60) tl++;
                                else if (p.r < 60 && p.g > 200 && p.b > 200)
                                {
                                    card++;
                                    // (the texture's rows run bottom up: "above" is a higher y)
                                    for (int k = 1; k <= 3 && y + k < hh; k++) if (Sky(px[(y + k) * w + x])) { sb++; break; }
                                }
                            }
                        rows.Append($"{m:0}\t{mode}\t{card}\t{sb}\t{tl}\t{land}\n");
                        if (mode == "new")
                        {
                            var fr = Render(s, eye, rot, vfov, shift);
                            if (fr != null) { File.WriteAllBytes(Path.Combine(outDir, $"drive_{s.id}_{m:00000}.jpg"), fr.EncodeToJPG(88)); Object.DestroyImmediate(fr); }
                        }
                    }
                    n++;
                }
            }
            finally { H = h0; Mode("old"); }
            File.WriteAllText(Path.Combine(outDir, "drive.tsv"), rows.ToString());
            log.AppendLine($"  slow drive {t[0]:0}-{t[1]:0} m every {t[2]:0} m, fall afternoon, masks OLD | NEW: {n} samples in {(System.DateTime.Now - t0).TotalMinutes:0.0} min");
        }

        /// <summary>(lure-far3) THE MEASURED MATCH: per dress, at the stations at noon and in the afternoon, NEW frames
        /// and their masks; the far land's interior (magenta, 2 px in) against the far tree cards' (cyan) in the same
        /// frames, mean sRGB luma and saturation; the grade's luminance gain moved by (cards / land)^2.2 and its
        /// saturation gain by the saturations' ratio, twice. The result is logged (to become FarForest3.GradeDefault)
        /// and kept for the rest of the run.</summary>
        static void Calibrate(Scene s, float[] stations)
        {
            var dresses = Env("FF_CAL_DRESSES", "fall,winter,summer,spring").Split(',');
            int h0 = H; H = int.Parse(Env("FF_CAL_H", "1027"), Ci);
            try
            {
                foreach (var dress in dresses)
                {
                    int d = dress == "winter" ? (int)Season.Winter : dress == "summer" ? (int)Season.Summer : dress == "spring" ? (int)Season.Spring : (int)Season.Fall;
                    var at = dress == "fall" || dress == "winter" ? stations : Floats(Env("FF_CAL_EXTRA", "3576,5328,6512"));
                    var hr = new List<float>();
                    var frameLines = new StringBuilder();
                    for (int it = 0; it < 2; it++)
                    {
                        var lr = new List<float>(); var sr = new List<float>();
                        foreach (var m in at)
                            foreach (var hour in new[] { "noon", "afternoon" })
                            {
                                Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                                Mode("new");
                                Condition(s, dress, hour, eye);
                                Shader.SetGlobalFloat("_PSXFF2Debug", 1f);
                                var mk = Render(s, eye, rot, vfov, shift);
                                Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                                var fr = Render(s, eye, rot, vfov, shift);
                                if (mk == null || fr == null) continue;
                                var mp = mk.GetPixels32(); var fp = fr.GetPixels32();
                                int w = mk.width, hh = mk.height;
                                double[] land = new double[4], card = new double[4];
                                // THE BAND AS SEEN: the far cards' pixels AND the land showing between them (a pixel of
                                // land within 3 px of a card along its row) - a leafless band is twigs over the land
                                // between them, and that mix is what meets the land past it; the LAND: far-land pixels
                                // 12 px and more from any card along the row, 2 px in from any other key
                                var near = new int[w];
                                for (int y = 2; y < hh - 2; y++)
                                {
                                    int last = -100000;
                                    for (int x = 0; x < w; x++) { if (Key(mp[y * w + x]) == 2) last = x; near[x] = x - last; }
                                    last = 100000;
                                    for (int x = w - 1; x >= 0; x--) { if (Key(mp[y * w + x]) == 2) last = x; near[x] = Mathf.Min(near[x], last - x); }
                                    for (int x = 2; x < w - 2; x++)
                                    {
                                        int i = y * w + x;
                                        int k = Key(mp[i]);
                                        if (k == 0) continue;
                                        double[] acc = null;
                                        if (k == 2 || near[x] <= 3) acc = card;
                                        else if (near[x] >= 12 && Key(mp[i - 2]) == 1 && Key(mp[i + 2]) == 1 && Key(mp[i - 2 * w]) == 1 && Key(mp[i + 2 * w]) == 1) acc = land;
                                        if (acc == null) continue;
                                        acc[0] += fp[i].r; acc[1] += fp[i].g; acc[2] += fp[i].b; acc[3]++;
                                    }
                                }
                                Object.DestroyImmediate(mk); Object.DestroyImmediate(fr);
                                if (land[3] < 2000 || card[3] < 2000) continue;
                                float L(double[] a) => (float)((0.299 * a[0] + 0.587 * a[1] + 0.114 * a[2]) / a[3]);
                                float Sat(double[] a) { double mx = System.Math.Max(a[0], System.Math.Max(a[1], a[2])), mn = System.Math.Min(a[0], System.Math.Min(a[1], a[2])); return mx <= 0 ? 0f : (float)((mx - mn) / mx); }
                                lr.Add(L(land) / Mathf.Max(1f, L(card)));
                                sr.Add(Sat(land) / Mathf.Max(0.01f, Sat(card)));
                                // (fix 12-07, D5) the hue too: degrees between the land's mean colour and the cards'
                                Color.RGBToHSV(new Color((float)(land[0] / land[3] / 255.0), (float)(land[1] / land[3] / 255.0), (float)(land[2] / land[3] / 255.0)), out float hl, out _, out _);
                                Color.RGBToHSV(new Color((float)(card[0] / card[3] / 255.0), (float)(card[1] / card[3] / 255.0), (float)(card[2] / card[3] / 255.0)), out float hc, out _, out _);
                                float dh = Mathf.Abs(hl - hc) * 360f; if (dh > 180f) dh = 360f - dh;
                                hr.Add(dh);
                                frameLines.Append(string.Format(Ci, " {0:0}{1}:{2:0.00}/{3:0}deg", m, hour == "noon" ? "n" : "a", lr[lr.Count - 1], dh));
                            }
                        if (lr.Count == 0) { log.AppendLine($"  CALIB {dress}: no frame with both far land and far cards"); break; }
                        log.AppendLine($"  CALIB {dress} pass {it} per frame (station, hour: land / cards luma / hue apart):" + frameLines);
                        frameLines.Clear();
                        hr.Sort();
                        log.AppendLine(string.Format(Ci, "  CALIB {0} pass {1}: hue apart median {2:0.0} deg (max {3:0.0})", dress, it, hr[hr.Count / 2], hr[hr.Count - 1]));
                        hr.Clear();
                        lr.Sort(); sr.Sort();
                        float r = lr[lr.Count / 2], q = sr[sr.Count / 2];
                        var g = FarForest3.Grade[d];
                        log.AppendLine(string.Format(Ci, "  CALIB {0} pass {1}: {2} frames, land / cards luma median {3:0.000} (range {4:0.000}-{5:0.000}), saturation {6:0.000}; grade was ({7:0.000}, {8:0.000})",
                                                     dress, it, lr.Count, r, lr[0], lr[lr.Count - 1], q, g.x, g.y));
                        g.x = Mathf.Clamp(g.x * Mathf.Pow(1f / Mathf.Max(0.2f, r), 2.2f), 0.03f, 6f);
                        g.y = Mathf.Clamp(g.y / Mathf.Max(0.2f, q), 0.3f, 3f);
                        FarForest3.Grade[d] = g;
                        FarForest3.PushDress(d);
                        // (fix 12-07) kept for the rest of the run through FarForest3.Init too (the variants re-init)
                        System.Environment.SetEnvironmentVariable("PSX_FF3_GRADE" + d, string.Format(Ci, "{0},{1},{2},{3}", g.x, g.y, g.z, g.w));
                        log.AppendLine(string.Format(Ci, "  CALIB {0} pass {1}: grade now ({2:0.000}, {3:0.000}, {4:0.00}, {5:0.00})", dress, it, g.x, g.y, g.z, g.w));
                        Flush();
                    }
                }
            }
            finally { H = h0; }
        }

        /// <summary>A mask pixel's key: 1 far land (magenta), 2 far card (cyan), 0 anything else.</summary>
        static int Key(Color32 p) => p.r > 200 && p.g < 60 && p.b > 200 ? 1 : p.r < 60 && p.g > 200 && p.b > 200 ? 2 : 0;

        /// <summary>(lure-far3) The crown sheets AS THE GAME READS THEM: each dress's imported texture (compressed,
        /// mipped) decoded through the GPU at its full size and at a quarter, for the tile checks.</summary>
        static void Sheets(string venue)
        {
            foreach (var dress in new[] { "Winter", "Spring", "Summer", "Fall", "Snow" })
            {
                string path = "Assets/StoreAssets/Gen/FarForest3/" + venue + "_FarCrowns_" + dress + ".png";
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex == null) { log.AppendLine("  sheet missing: " + path); continue; }
                foreach (int size in new[] { tex.width, tex.width / 4 })
                {
                    var rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    rt.Create();
                    Graphics.Blit(tex, rt);
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    var t = new Texture2D(size, size, TextureFormat.RGB24, false);
                    t.ReadPixels(new Rect(0, 0, size, size), 0, 0); t.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(outDir, $"sheet_{venue}_{dress}_{size}.png"), t.EncodeToPNG());
                    Object.DestroyImmediate(t); rt.Release(); Object.DestroyImmediate(rt);
                }
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                log.AppendLine($"  sheet {dress}: {tex.width} x {tex.height} {tex.format}, mips {tex.mipmapCount}, filter {tex.filterMode}, aniso {tex.anisoLevel}, wrap {tex.wrapMode}" +
                               (imp != null ? $", sRGB {imp.sRGBTexture}" : ""));
            }
        }

        /// <summary>COST, AMPLIFIED (lure-far3 12-07; NightR1Shots' clone method). At each station, the chase frame at
        /// the frame size: every Horizon-layer renderer in view (the far land, the treeline) cloned M - 1 times in
        /// place (the same matrix: identical depth, LEqual, so each of its pixels is shaded M times), then OLD | NEW |
        /// OLD triples, each a block of 6 frames drained by a 1-px read; NEW - mean(OLD) / M = the far land's own
        /// GPU difference a frame. Then the same triples with no clones (the whole frame, unamplified).</summary>
        static void PerfClone(Scene s, float[] stations)
        {
            int w = Mathf.RoundToInt(H * Aspect) & ~1;
            int horizon = LayerMask.NameToLayer(StageCulling.HorizonLayerName);
            const int M = 8;
            int K = int.Parse(Env("FF_PERF_K", "12"), Ci);
            // (fix 12-07) the pair timed: "old,new" (row OFF | ON) or "base,old" (the base's shader | the row OFF: D9)
            var pair = Env("FF_PERF_PAIR", "old,new").Split(',');
            string pa = pair[0].Trim(), pb = pair.Length > 1 ? pair[1].Trim() : "new";
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            bool async0 = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            SunShadows.HoldSky = true;
            try
            {
                foreach (var m in stations)
                {
                    Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                    Mode("new");
                    Condition(s, "fall", "afternoon", eye);
                    s.cam.transform.SetPositionAndRotation(eye, rot);
                    if (s.sc != null) s.sc.Configure(s.cam);
                    s.cam.fieldOfView = vfov;
                    s.cam.projectionMatrix = ChaseCamera.ShiftedProjection(vfov, (float)w / H, s.cam.nearClipPlane, s.cam.farClipPlane, shift);
                    SunShadows.RenderFor(s.cam);
                    var rt = new RenderTexture(w, H, 32, RenderTextureFormat.ARGB32); rt.Create();
                    void Drain() { var p = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = p; }
                    double Frame(string mode)
                    {
                        Mode(mode);
                        var req = new RenderPipeline.StandardRequest { destination = rt };
                        if (s.forest != null) s.forest.DrawNow(s.cam);
                        RenderPipeline.SubmitRenderRequest(s.cam, req);
                        Drain();
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        for (int k = 0; k < 6; k++) { if (s.forest != null) s.forest.DrawNow(s.cam); RenderPipeline.SubmitRenderRequest(s.cam, req); }
                        Drain();
                        return sw.Elapsed.TotalMilliseconds / 6;
                    }
                    string Triples(string tag, int amp)
                    {
                        var diffs = new List<double>(); double so = 0, sn = 0;
                        Frame(pa); Frame(pb);
                        for (int k = 0; k < K; k++)
                        {
                            double a = Frame(pa), b = Frame(pb), c = Frame(pa);
                            diffs.Add(b - 0.5 * (a + c)); so += 0.5 * (a + c); sn += b;
                        }
                        Mode("old");
                        diffs.Sort();
                        double mean = 0; foreach (var d in diffs) mean += d; mean /= diffs.Count;
                        double sd = 0; foreach (var d in diffs) sd += (d - mean) * (d - mean); sd = System.Math.Sqrt(sd / System.Math.Max(1, diffs.Count - 1));
                        double se = sd / System.Math.Sqrt(diffs.Count);
                        return string.Format(Ci, "{0}: {11} {1:0.000} ms, {12} {2:0.000} ms a frame; {12} - {11} median {3:+0.000;-0.000} mean {4:+0.000;-0.000} se {5:0.000} ms; PER FRAME (/ {6}): median {7:+0.0000;-0.0000} mean {8:+0.0000;-0.0000} se {9:0.0000} ms ({10} triples)",
                                             tag, so / K, sn / K, diffs[diffs.Count / 2], mean, se, amp, diffs[diffs.Count / 2] / amp, mean / amp, se / amp, K, pa.ToUpper(), pb.ToUpper());
                    }
                    log.AppendLine($"  PERF3 {s.id} {m:0} m ({w}x{H}, fall afternoon, sky map held): " + Triples("whole frame, no clones", 1));
                    Flush();
                    // (fix 12-07) the row on while the clones are made, so the treeline's renderers are cloned too (each clone
                    // then follows the row: Mode)
                    Mode("new");
                    var planes = GeometryUtility.CalculateFrustumPlanes(s.cam);
                    var clones = new List<GameObject>();
                    int nr = 0;
                    foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                    {
                        if (r.gameObject.layer != horizon || !r.enabled || !r.gameObject.activeInHierarchy || r.gameObject.name == "FF3CostClone" || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) continue;
                        nr++;
                        for (int k = 1; k < M; k++)
                        {
                            var go = new GameObject("FF3CostClone") { hideFlags = HideFlags.DontSave };
                            go.layer = r.gameObject.layer;
                            go.transform.SetParent(r.transform, false);
                            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                            var r2 = go.AddComponent<MeshRenderer>();
                            r2.sharedMaterials = r.sharedMaterials;
                            r2.renderingLayerMask = r.renderingLayerMask;
                            r2.shadowCastingMode = ShadowCastingMode.Off;
                            r2.receiveShadows = r.receiveShadows;
                            if (r.gameObject.name.StartsWith("Treeline_")) lineClones.Add(r2);
                            clones.Add(go);
                        }
                    }
                    try
                    {
                        log.AppendLine($"  PERF3 {s.id} {m:0} m: {nr} Horizon-layer renderers in view x{M} ({lineClones.Count / (M - 1)} of them treeline, drawn only with the row on): " + Triples("far land amplified", M));
                    }
                    finally { foreach (var go in clones) if (go != null) Object.DestroyImmediate(go); lineClones.Clear(); }
                    rt.Release(); Object.DestroyImmediate(rt);
                    s.cam.ResetProjectionMatrix();
                    Flush();
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async0;
                SunShadows.HoldSky = false;
                Object.DestroyImmediate(one);
            }
        }

        /// <summary>COST (fix 12-06). (1) GPU-bound: the far land alone (the Horizon layer, where NEW's work is) at
        /// twice the frame on each axis, D draws per sample with one 1-px read at its end, OLD and NEW alternated
        /// 4 times; the apron (the restored wide grid's land) on and off the same way. (2) The whole frame at the
        /// frame size, ABAB x 4. Each sample's ms is logged so the spread is seen.</summary>
        static void Perf(Scene s, float[] stations)
        {
            int w = Mathf.RoundToInt(H * Aspect) & ~1;
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            int horizon = LayerMask.NameToLayer(StageCulling.HorizonLayerName);
            var aprons = new List<GameObject>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
                if (r.gameObject.layer == horizon && r.gameObject.name.StartsWith("Apron") && r.gameObject.activeInHierarchy && r.enabled) aprons.Add(r.gameObject);
            foreach (var m in stations)
            {
                Pose(s, m, out var eye, out var rot, out var vfov, out var shift);
                Mode("new");
                Condition(s, "fall", "afternoon", eye);
                s.cam.transform.SetPositionAndRotation(eye, rot);
                s.cam.fieldOfView = vfov;
                int mask0 = s.cam.cullingMask;
                double Sample(RenderTexture rt, int draws, bool forest)
                {
                    var req = new RenderPipeline.StandardRequest { destination = rt };
                    // warm, then the timed run (one read at its end waits for the GPU)
                    for (int k = 0; k < 2; k++) { if (forest && s.forest != null) s.forest.DrawNow(s.cam); RenderPipeline.SubmitRenderRequest(s.cam, req); }
                    var p0 = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = p0;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int k = 0; k < draws; k++) { if (forest && s.forest != null) s.forest.DrawNow(s.cam); RenderPipeline.SubmitRenderRequest(s.cam, req); }
                    var p1 = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = p1;
                    return sw.Elapsed.TotalMilliseconds / draws;
                }
                // (1) the far land alone, 2x on each axis
                var big = new RenderTexture(w * 2, H * 2, 32, RenderTextureFormat.ARGB32); big.Create();
                s.cam.cullingMask = 1 << horizon;
                s.cam.projectionMatrix = ChaseCamera.ShiftedProjection(vfov, (float)w / H, s.cam.nearClipPlane, s.cam.farClipPlane, shift);
                var sb = new StringBuilder();
                double so = 0, sn = 0;
                for (int k = 0; k < 4; k++)
                {
                    Mode("old"); double o = Sample(big, 20, false);
                    Mode("new"); double nn = Sample(big, 20, false);
                    so += o; sn += nn; sb.Append($" {o:0.000}|{nn:0.000}");
                }
                log.AppendLine($"  PERF-GPU {s.id} {m:0} m: far land alone at {w * 2}x{H * 2}, ms a draw OLD|NEW x4:{sb}  mean NEW-OLD {(sn - so) / 4:0.000} ms (x 0.25 = at {w}x{H}: {(sn - so) / 16:0.000} ms)");
                sb.Clear(); double sOn = 0, sOff = 0;
                Mode("new");
                for (int k = 0; k < 4; k++)
                {
                    double on = Sample(big, 20, false);
                    foreach (var g in aprons) g.SetActive(false);
                    double off = Sample(big, 20, false);
                    foreach (var g in aprons) g.SetActive(true);
                    sOn += on; sOff += off; sb.Append($" {on:0.000}|{off:0.000}");
                }
                log.AppendLine($"  PERF-APRON {s.id} {m:0} m: far land at {w * 2}x{H * 2} with | without the apron ({aprons.Count} chunks) x4:{sb}  mean apron {(sOn - sOff) / 4:0.000} ms (x 0.25: {(sOn - sOff) / 16:0.000} ms)");
                big.Release(); Object.DestroyImmediate(big);
                s.cam.cullingMask = mask0;
                // (2) the whole frame
                var rtf = new RenderTexture(w, H, 32, RenderTextureFormat.ARGB32); rtf.Create();
                sb.Clear(); so = 0; sn = 0;
                for (int k = 0; k < 4; k++)
                {
                    Mode("old"); double o = Sample(rtf, 12, true);
                    Mode("new"); double nn = Sample(rtf, 12, true);
                    so += o; sn += nn; sb.Append($" {o:0.00}|{nn:0.00}");
                }
                log.AppendLine($"  PERF-FRAME {s.id} {m:0} m: whole frame {w}x{H}, editor ms a frame OLD|NEW x4:{sb}  mean NEW-OLD {(sn - so) / 4:0.00} ms");
                rtf.Release(); Object.DestroyImmediate(rtf);
                s.cam.ResetProjectionMatrix();
                Flush();
            }
            Object.DestroyImmediate(one);
        }
    }
}
