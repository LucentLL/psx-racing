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
    /// THE FAR MOUNTAINS' PICTURES, OLD | NEW, IN ONE UNITY START (farhills 2026-12-21; owner 11-17: "I like the rockface
    /// and distant tree textures on distant mountains. This should be a template for distant mountains on other maps").
    /// Per stage: the scene built WITHOUT the template (PSX_FARMTN_TEMPLATE=0), shot; then with it, shot from the same eyes.
    /// Lake Lure's NEW scene is the OLD one patched (PSXRacingBuilder.PatchLidarStageForLab: the same scene a build with it
    /// makes, in minutes); FARHILLS_FULL=1 builds it instead. EDIT MODE: no play mode, no sound.
    ///
    ///   powershell -NoProfile -ExecutionPolicy Bypass -File tools\farhills-shots.ps1 -Sandbox &lt;project&gt;
    ///
    /// The eyes are the game's own chase camera (ChaseCamera.SteadyPose) behind a car standing in its lane, no car drawn, at
    /// his window's 3832 x 2054 with the PC tier on (PCLook). The six views a stage are the places from which the most real
    /// far cliff can be seen, by ray casting over the game's own heights with 14 m of trees on them (not by eye).
    ///   FARHILLS_STAGES  BlueRidge,LakeLure   FARHILLS_OUT  folder   FARHILLS_H  2054
    ///   FARHILLS_VIEWS   "Venue:m,dir;m,dir|Venue:..." other views     FARHILLS_BUILD 0 = the scenes stand already (NEW only)
    /// Writes old\*.jpg, new\*.jpg, key\*.png (orange = the template's rock), views.csv (where to cut the close-ups),
    /// build logs, farhills_log.txt. tools\farhills-shots.ps1 makes the labelled sheets from them.
    /// </summary>
    public static class FarHillsShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static readonly StringBuilder log = new StringBuilder();
        static readonly StringBuilder csv = new StringBuilder();
        static string outDir;
        static int W, H;
        static int faults;

        struct View { public float m; public int dir; public string what; public View(float m, int dir, string what) { this.m = m; this.dir = dir; this.what = what; } }

        // route metre, direction (+1 as raced), what should be seen (bearing off the road's heading, distance)
        static readonly Dictionary<string, View[]> Views = new Dictionary<string, View[]>
        {
            ["BlueRidge"] = new[] {
                new View(4208, -1, "crag 16 deg left, 875 m"), new View(3488, 1, "crag 26 deg left, 979 m"), new View(4688, -1, "crag 32 deg left, 1243 m"),
                new View(3128, 1, "crag 13 deg left, 1335 m"), new View(2768, 1, "crag 23 deg left, 1694 m"), new View(6728, -1, "crag 10 deg left, 1806 m") },
            ["LakeLure"] = new[] {
                new View(8048, -1, "cliff 16 deg left, 815 m"), new View(10448, -1, "cliff 28 deg right, 855 m"), new View(9368, -1, "cliff ahead, 1429 m"),
                new View(6368, 1, "cliff 6 deg right, 1101 m (toward Bat Cave)"), new View(1768, 1, "cliff 6 deg right, 3390 m (past the old 2.2 km hand-over)"), new View(4648, 1, "cliff ahead, 2478 m") },
            ["ChimneyRock"] = new[] {
                new View(248, -1, "cliff 39 deg right, 917 m"), new View(968, -1, "cliff ahead, 1385 m"), new View(3728, -1, "cliff 10 deg right, 1790 m"),
                new View(608, -1, "cliff 33 deg right, 1092 m"), new View(1328, -1, "cliff 20 deg right, 1326 m"), new View(2168, 1, "cliff 16 deg right, 749 m") },
            ["BeechGap"] = new[] { new View(6968, -1, "ledges 12 deg right, 909 m"), new View(5888, 1, "ledges ahead, 1307 m"), new View(10928, -1, "ledges ahead, 954 m") },
            ["MtMitchell"] = new[] { new View(1328, 1, "ledges 15 deg left, 582 m"), new View(848, 1, "ledges 6 deg right, 1021 m"), new View(368, 1, "ledges 25 deg left, 1356 m") },
            ["BlowingRock"] = new[] { new View(1088, 1, "ledges 9 deg left, 963 m"), new View(2288, -1, "ledges 11 deg left, 811 m") },
        };

        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static void Say(string s) { log.AppendLine(System.DateTime.Now.ToString("HH:mm:ss ") + s); Flush(); }
        static void Fault(string s) { faults++; Say("FAULT: " + s); }
        static void Flush() { try { File.WriteAllText(Path.Combine(outDir, "farhills_log.txt"), log.ToString()); File.WriteAllText(Path.Combine(outDir, "views.csv"), csv.ToString()); } catch { } }

        public static void Run()
        {
            outDir = Env("FARHILLS_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "farhills"));
            foreach (var d in new[] { "", "old", "new", "key" }) Directory.CreateDirectory(Path.Combine(outDir, d));
            H = int.Parse(Env("FARHILLS_H", "2054"), Ci); W = Mathf.RoundToInt(H * 3832f / 2054f) & ~1;
            log.Clear(); csv.Clear(); faults = 0;
            csv.AppendLine("view;what;rockpx;changedpx;x0;y0;x1;y1");
            Say($"FAR HILLS {System.DateTime.Now:yyyy-MM-dd}  frame {W} x {H}  PC content {Env("PSX_PC_CONTENT", "-")}  lab bundle {Env("PSX_LAB_BUNDLE", "-")}  commit {Env("PSX_COMMIT", "-")}");
            string envWas = System.Environment.GetEnvironmentVariable("PSX_FARMTN_TEMPLATE");
            bool? forceWas = LookChoices.FarMtnTemplateForce;
            float aspectWas = FarForestShots.Aspect; int hWas = FarForestShots.H;
            bool asyncWas = ShaderUtil.allowAsyncCompilation;
            FarForestShots.outDir = outDir; FarForestShots.Aspect = W / (float)H; FarForestShots.H = H;
            SkyModePrefs.ToolSky = 1;                       // the dynamic sky, as the owner's own player draws it
            ShaderUtil.allowAsyncCompilation = false;       // never a placeholder in a picture
            try
            {
                if (!ShaderOk("before the first build")) return;
                foreach (var raw in Env("FARHILLS_STAGES", "BlueRidge,LakeLure").Split(','))
                {
                    string id = raw.Trim(); if (id.Length == 0) continue;
                    var def = Def(id);
                    if (def == null) { Fault("no venue " + id); continue; }
                    try { Stage(def); }
                    catch (System.Exception e) { Fault(id + " THREW " + e); }
                }
                ShaderOk("after the last picture");
            }
            catch (System.Exception e) { Fault("THREW " + e); }
            finally
            {
                System.Environment.SetEnvironmentVariable("PSX_FARMTN_TEMPLATE", envWas);
                LookChoices.FarMtnTemplateForce = forceWas;
                FarForestShots.Aspect = aspectWas; FarForestShots.H = hWas;
                ShaderUtil.allowAsyncCompilation = asyncWas;
                Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                Seasons.Forced = null; SkyModePrefs.ToolSky = -1;
                Say(faults == 0 ? "DONE, no fault" : $"DONE, {faults} FAULTS (search this file for FAULT)");
                Debug.Log("[FarHillsShots] " + log);
                if (Application.isBatchMode) EditorApplication.Exit(faults == 0 ? 0 : 1);
            }
        }

        static bool ShaderOk(string when)
        {
            var lit = Shader.Find("PSX/Lit");
            bool bad = lit == null || !lit.isSupported || ShaderUtil.ShaderHasError(lit);
            if (lit != null)
                foreach (var m in ShaderUtil.GetShaderMessages(lit))
                    if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) { bad = true; Say($"  PSX/Lit error: {m.message} line {m.line} {m.platform}"); }
            if (bad) Fault("PSX/Lit does not compile, " + when); else Say("PSX/Lit has no error, " + when);
            if (lit != null && lit.FindPropertyIndex("_FarRock") < 0) { Fault("this project's PSX/Lit has no _FarRock: the shaders were not synced"); return false; }
            return !bad;
        }

        static TrackCatalog.TrackDef Def(string id)
        {
            foreach (var d in TrackCatalog.Scened) if (d.id == id) return d;
            foreach (var d in TrackCatalog.HeldBack) if (d.id == id) return d;
            return null;
        }

        static View[] ViewsOf(string id)
        {
            foreach (var part in Env("FARHILLS_VIEWS", "").Split('|'))
            {
                var kv = part.Split(':');
                if (kv.Length != 2 || kv[0].Trim() != id) continue;
                var l = new List<View>();
                foreach (var one in kv[1].Split(';')) { var p = one.Split(','); if (p.Length == 2) l.Add(new View(float.Parse(p[0], Ci), int.Parse(p[1], Ci), "")); }
                return l.ToArray();
            }
            return Views.TryGetValue(id, out var v) ? v : new View[0];
        }

        // ------------------------------------------------------------ a stage
        static readonly Dictionary<string, float[][]> runs = new Dictionary<string, float[][]>();   // the flicker runs' brightness, OLD kept for NEW

        static void Stage(TrackCatalog.TrackDef def)
        {
            var views = ViewsOf(def.id);
            Say($"=== {def.id}: {views.Length} views");
            bool build = Env("FARHILLS_BUILD", "1") == "1";
            if (build)
            {
                Build(def, false);
                Shoot(def, views, false);
                bool patched = false;
                if (def.id == "LakeLure" && Env("FARHILLS_FULL", "0") != "1")
                {
                    Switch(true);
                    var t0 = System.DateTime.Now;
                    string said = PSXRacingBuilder.PatchLidarStageForLab(def);
                    patched = said.Contains("saved True");
                    Say($"NEW {def.id}: the OLD scene patched in {(System.DateTime.Now - t0).TotalMinutes:0.0} min: {said}");
                }
                if (!patched) Build(def, true);
            }
            Shoot(def, views, true);
        }

        /// <summary>The scene builds and the pictures read the same switch: the environment (the builder) and the choice (the scene's root).</summary>
        static void Switch(bool on)
        {
            System.Environment.SetEnvironmentVariable("PSX_FARMTN_TEMPLATE", on ? "1" : "0");
            LookChoices.FarMtnTemplateForce = on;
        }

        static void Build(TrackCatalog.TrackDef def, bool isNew)
        {
            Switch(isNew);
            string tag = isNew ? "new" : "old";
            var t0 = System.DateTime.Now;
            PSXRacingBuilder.LabBundleReset();
            string path = PSXRacingBuilder.BuildOneForLab(def);
            Say($"{tag.ToUpper()} {def.id} built in {(System.DateTime.Now - t0).TotalMinutes:0.0} min -> {path}");
            string blog = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log.txt");
            if (!File.Exists(blog)) { Fault("no build log"); return; }
            File.Copy(blog, Path.Combine(outDir, $"build_{def.id}_{tag}.txt"), true);
            bool template = false;
            foreach (var line in File.ReadAllLines(blog))
            {
                if (line.Contains("ar mountain template") || line.Contains("granite") || line.Contains("Stage horizon") || line.Contains("far forest"))
                    Say("  | " + (line.Length > 420 ? line.Substring(0, 420) : line));
                if (line.Contains("ar mountain template: rock mask")) template = true;
                if (line.Contains("WARN") && (line.Contains("ar mountain template") || line.Contains("not extracted"))) Fault("the build says: " + line);
            }
            if (template != isNew) Fault($"{tag} build of {def.id}: the template is {(template ? "in" : "NOT in")} the build log");
        }

        // ------------------------------------------------------------ the pictures
        static void Shoot(TrackCatalog.TrackDef def, View[] views, bool isNew)
        {
            Switch(isNew);
            string tag = isNew ? "new" : "old";
            var s = FarForestShots.Open(def.id);
            if (s == null) { Fault("no scene " + def.id); return; }
            if (!PCLook.On(log)) Fault("not the PC picture (see the PCLook line above)");
            int roots = FarMtnSwitch.ApplyAll();
            Say($"{tag.ToUpper()} {def.id}: template roots in the scene {roots}, foliage look {(FoliageLook.Active ? "on" : "off")}, far trees' rock materials {RockMaterials()}");
            if (isNew && roots == 0) Fault("the NEW scene has no template root");
            for (int v = 0; v < views.Length; v++)
            {
                var view = views[v];
                Pose(s, view, 0f, out var eye, out var rot, out var vfov, out var shift);
                var looks = new List<(string dress, string hour)> { ("fall", "noon") };
                if (v < 2) { looks.Add(("summer", "noon")); looks.Add(("winter", "afternoon")); }
                foreach (var (dress, hour) in looks)
                {
                    Dress(s, dress, hour, eye);
                    string name = $"{def.id}_{v + 1}_{view.m:0}{(view.dir > 0 ? "f" : "b")}_{dress}_{hour}";
                    var t0 = System.DateTime.Now;
                    var tex = Frame(s, eye, rot, vfov, shift, W, H, false);
                    if (tex == null) { Fault("no picture " + name); continue; }
                    File.WriteAllBytes(Path.Combine(outDir, tag, name + ".jpg"), tex.EncodeToJPG(95));
                    if (isNew)
                    {
                        Dress(s, dress, hour, eye);
                        Shader.SetGlobalFloat("_PSXFF2Debug", 1f);
                        var key = Frame(s, eye, rot, vfov, shift, W, H, true);
                        Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                        if (key != null)
                        {
                            Compare(name, view.what, tex, key);
                            if (dress == "fall") File.WriteAllBytes(Path.Combine(outDir, "key", name + ".png"), key.EncodeToPNG());
                            Object.DestroyImmediate(key);
                        }
                    }
                    Object.DestroyImmediate(tex);
                    Say($"  {tag} {name} eye ({eye.x:0.0},{eye.y:0.0},{eye.z:0.0}) yaw {rot.eulerAngles.y:0.0} vfov {vfov:0.0} ({(System.DateTime.Now - t0).TotalSeconds:0.0} s)");
                }
                if (v < 2) Flicker(s, def.id + "_" + (v + 1), view, isNew);
            }
            if (isNew && views.Length > 0) Time(s, def.id, views[0]);
            Flush();
        }

        static string RockMaterials()
        {
            int painted = 0, laid = 0, masked = 0; var seen = new HashSet<Material>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                foreach (var m in r.sharedMaterials)
                    if (m != null && seen.Add(m) && m.HasProperty("_FarRock"))
                    {
                        float f = m.GetFloat("_FarRock");
                        if (f > 1.5f) laid++; else if (f > 0.5f) { painted++; if (m.GetTexture("_FarRockMask") != null) masked++; }
                    }
            return $"{painted} painted ({masked} with the baked mask), {laid} laid";
        }

        static void Dress(FarForestShots.Scene s, string dress, string hour, Vector3 eye)
        {
            FarForestShots.Condition(s, dress, hour, eye);
            FarMtnSwitch.ApplyAll();
            FarCrowns.Sync();
        }

        /// <summary>FarForestShots.Pose with a direction and a step along the road: the car in ITS lane of a two-way road, the
        /// chase camera behind it, and no car in the picture.</summary>
        static void Pose(FarForestShots.Scene s, View view, float on, out Vector3 eye, out Quaternion rot, out float vfov, out float shift)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(view.m / s.path.spacing), 2, s.path.Count - 3);
            Vector3 fwd = s.path.GetTangent(i) * view.dir; fwd.y = 0f; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            var pos = s.path.GetPoint(i) + fwd * on + right * 1.75f;
            if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var hit, 10f)) pos = hit.point;
            pos += Vector3.up * 0.45f;
            var crot = Quaternion.LookRotation(fwd);
            var car = s.player.GetComponent<CarController>();
            if (car != null) car.TeleportTo(pos, crot); else s.player.transform.SetPositionAndRotation(pos, crot);
            Physics.SyncTransforms();
            float aspect = W / (float)H;
            var chase = s.cam.GetComponent<ChaseCamera>() ?? Object.FindAnyObjectByType<ChaseCamera>();
            ChaseCamera.SteadyPose(ChaseCamera.View.Chase, aspect, 0f, chase != null ? chase.speedFullMps : 50f, s.player.transform,
                                   ChaseCamera.FrameOf(s.player), ChaseCamera.LiveDials(), out eye, out rot, out vfov, out shift);
            foreach (var r in s.player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        }

        static Texture2D Frame(FarForestShots.Scene s, Vector3 eye, Quaternion rot, float vfov, float shift, int w, int h, bool raw)
        {
            s.cam.transform.SetPositionAndRotation(eye, rot);
            if (s.sc != null) s.sc.Configure(s.cam);
            s.cam.fieldOfView = vfov;
            SunShadows.RenderFor(s.cam);
            PSXTexDecode.StampAll();
            StreetLights.Push(eye, rot * Vector3.forward);
            var proj = ChaseCamera.ShiftedProjection(vfov, w / (float)h, s.cam.nearClipPlane, s.cam.farClipPlane, shift);
            s.cam.projectionMatrix = proj;
            PCLook.Trees(s.cam);
            Texture2D tex;
            if (raw)
            {
                int ww = CarDotsShots.W, hh = CarDotsShots.H;
                CarDotsShots.W = w; CarDotsShots.H = h;
                try { tex = CarDotsShots.Render(s.cam, null, false); }
                finally { CarDotsShots.W = ww; CarDotsShots.H = hh; }
            }
            else tex = PCLook.Shot(s.cam, w, h);
            s.cam.ResetProjectionMatrix();
            return tex;
        }

        // ------------------------------------------------------------ the numbers
        static bool Orange(Color32 c) => c.r > 200 && c.g > 80 && c.g < 215 && c.b < 70;
        static bool Land(Color32 c) => c.r > 200 && c.b > 200 && c.g < 70;
        static float Luma(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>How many pixels of the NEW picture are the template's rock, how many differ from OLD, and the box to cut
        /// the close-up from (the middle 90 % of the rock, or of what changed when no rock is in sight).</summary>
        static void Compare(string name, string what, Texture2D now, Texture2D key)
        {
            var k = key.GetPixels32(); var n = now.GetPixels32();
            Color32[] o = null;
            string op = Path.Combine(outDir, "old", name + ".jpg");
            if (File.Exists(op)) { var t = new Texture2D(2, 2); if (t.LoadImage(File.ReadAllBytes(op)) && t.width == now.width && t.height == now.height) o = t.GetPixels32(); Object.DestroyImmediate(t); }
            var rx = new List<int>(); var ry = new List<int>(); var cx = new List<int>(); var cy = new List<int>();
            double lo = 0, ln = 0, near = 0; int nearN = 0;
            for (int i = 0; i < k.Length; i++)
            {
                int x = i % now.width, y = i / now.width;
                bool rock = Orange(k[i]);
                if (rock) { rx.Add(x); ry.Add(y); ln += Luma(n[i]); if (o != null) lo += Luma(o[i]); }
                else if (Land(k[i])) { near += Luma(n[i]); nearN++; }
                if (o != null && Mathf.Abs(Luma(n[i]) - Luma(o[i])) > 14f) { cx.Add(x); cy.Add(y); }
            }
            var (xs, ys) = rx.Count >= 200 ? (rx, ry) : (cx, cy);
            int x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            if (xs.Count > 0)
            {
                xs.Sort(); ys.Sort();
                x0 = xs[(int)(xs.Count * 0.05f)]; x1 = xs[(int)((xs.Count - 1) * 0.95f)];
                y0 = now.height - 1 - ys[(int)((ys.Count - 1) * 0.95f)]; y1 = now.height - 1 - ys[(int)(ys.Count * 0.05f)];   // from the top, as the sheets count
            }
            csv.AppendLine($"{name};{what};{rx.Count};{cx.Count};{x0};{y0};{x1};{y1}");
            Say($"    rock {rx.Count} px ({100f * rx.Count / k.Length:0.000} % of the picture), changed {cx.Count} px; mean brightness there OLD {(rx.Count > 0 ? lo / rx.Count : 0):0.0} NEW {(rx.Count > 0 ? ln / rx.Count : 0):0.0}, " +
                $"the forest land beside it {(nearN > 0 ? near / nearN : 0):0.0}");
            if (o == null) Fault("no OLD picture for " + name);
        }

        /// <summary>FLICKER: seven eyes half a metre apart along the road (1916 lines wide, fall noon). A pixel that sparkles
        /// jumps against the mean of the frame before and the frame after; the number is the mean of that jump (of 255) over
        /// the template's rock and over all far land, OLD and NEW on the same pixels.</summary>
        static void Flicker(FarForestShots.Scene s, string id, View view, bool isNew)
        {
            const int N = 7; const int w = 1916, h = 1027;
            var L = new float[N][]; bool[] rock = null, land = null;
            for (int k = 0; k < N; k++)
            {
                Pose(s, view, k * 0.5f, out var eye, out var rot, out var vfov, out var shift);
                Dress(s, "fall", "noon", eye);
                var t = Frame(s, eye, rot, vfov, shift, w, h, false);
                if (t == null) return;
                var p = t.GetPixels32(); L[k] = new float[p.Length];
                for (int i = 0; i < p.Length; i++) L[k][i] = Luma(p[i]);
                if (isNew && (k == 0 || k == N - 1)) File.WriteAllBytes(Path.Combine(outDir, "key", $"run_{id}_{k}.jpg"), t.EncodeToJPG(90));
                Object.DestroyImmediate(t);
                if (isNew && k == N / 2)
                {
                    Shader.SetGlobalFloat("_PSXFF2Debug", 1f);
                    var key = Frame(s, eye, rot, vfov, shift, w, h, true);
                    Shader.SetGlobalFloat("_PSXFF2Debug", 0f);
                    var q = key.GetPixels32(); rock = new bool[q.Length]; land = new bool[q.Length];
                    for (int i = 0; i < q.Length; i++) { rock[i] = Orange(q[i]); land[i] = Land(q[i]); }
                    Object.DestroyImmediate(key);
                }
            }
            if (!isNew) { runs[id] = L; return; }
            string Of(float[][] R, bool[] on)
            {
                if (R == null) return "-";
                double sum = 0; long n = 0, jumps = 0;
                for (int k = 1; k < N - 1; k++)
                    for (int i = 0; i < on.Length; i++)
                        if (on[i]) { float j = Mathf.Abs(R[k][i] - 0.5f * (R[k - 1][i] + R[k + 1][i])); sum += j; n++; if (j > 20f) jumps++; }
                return n == 0 ? "none" : $"{sum / n:0.00} (over 20: {100.0 * jumps / n:0.00} %)";
            }
            runs.TryGetValue(id, out var old);
            Say($"  FLICKER {id}, jump of 255 per half metre: on the rock's pixels OLD {Of(old, rock)} NEW {Of(L, rock)}; on the other far land OLD {Of(old, land)} NEW {Of(L, land)}");
            runs.Remove(id);
        }

        /// <summary>COST in the editor: the template's rock on and off in the NEW scene, 24 frames a side, twice over. The
        /// far trees the template leaves out are out on both sides, so this is what the rock itself costs, not the saving.</summary>
        static void Time(FarForestShots.Scene s, string id, View view)
        {
            Pose(s, view, 0f, out var eye, out var rot, out var vfov, out var shift);
            Dress(s, "fall", "noon", eye);
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var said = new List<string>();
            try
            {
                s.cam.transform.SetPositionAndRotation(eye, rot); s.cam.fieldOfView = vfov;
                s.cam.projectionMatrix = ChaseCamera.ShiftedProjection(vfov, W / (float)H, s.cam.nearClipPlane, s.cam.farClipPlane, shift);
                var req = new RenderPipeline.StandardRequest { destination = rt };
                foreach (bool on in new[] { true, false, true, false, true })      // (the first is the warm-up)
                {
                    LookChoices.FarMtnTemplateForce = on; FarMtnSwitch.ApplyAll();
                    var ms = new List<double>();
                    for (int k = 0; k < 24; k++)
                    {
                        PCLook.Trees(s.cam);
                        var t = System.Diagnostics.Stopwatch.StartNew();
                        RenderPipeline.SubmitRenderRequest(s.cam, req);
                        var was = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = was;
                        ms.Add(t.Elapsed.TotalMilliseconds);
                    }
                    ms.Sort(); said.Add($"{(on ? "on" : "off")} {ms[12]:0.00}");
                }
            }
            finally
            {
                s.cam.ResetProjectionMatrix();
                LookChoices.FarMtnTemplateForce = true; FarMtnSwitch.ApplyAll();
                rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(one);
            }
            Say($"  COST {id}, median ms a frame at {W} x {H} in the editor (the first is warm-up): {string.Join(", ", said)}");
        }
    }
}
