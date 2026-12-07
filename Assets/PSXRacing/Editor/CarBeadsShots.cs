using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// RAIN BEADS ON THE PAINT (carbeads 12-07): EDIT MODE frames (no play mode, no sound) of the LAB row
    /// "carbeads", OLD | NEW, at the owner's 3832 x 2054:
    ///   road:   Charlotte, W Trade St (the paint benches' spot), the player's car moved so a street lamp stands
    ///           just off its line ahead (ReflectionMapCheck NIGHTPAINT's rule); night in rain, noon in rain, noon
    ///           after the rain (the film only), noon dry (must not change); the chase pose ChaseCamera computes;
    ///           at night also the same eye pulled back x2 and x4 (the same at every distance);
    ///   studio: the car viewers' showroom stage (CarViewer.AttachStudio), the car wet as it comes home.
    /// Per car a colour: a TEST repaint of the shell's paint texels (PaintReflShots.Repaint). Per frame also the
    /// raw masks (_PSXPaintDebug 2 the normal, 20 the paint, 21 the beads). "compile": PSX/CarPaint on D3D11,
    /// GLES3, Vulkan with and without the HD keyword, and its D3D fragment instruction count against the shader
    /// before this round (Hidden/PSXCarPaintCBOld, written by the job when present). "time": the GPU cost of
    /// the paint, OLD | NEW, by drawing the car's paint renderers many times into a 3832 x 2054 target.
    /// Env: CB_PARTS compile,road,studio,time  CB_CARS key:colour,...
    /// Writes Screenshots/carbeads/*.png + carbeads.txt.
    /// </summary>
    public static class CarBeadsShots
    {
        static string outDir;
        static readonly StringBuilder log = new StringBuilder();
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static void Line(string s) { log.AppendLine(s); Debug.Log("[CarBeads] " + s); }

        static List<(string key, string colour)> Cars =>
            Env("CB_CARS", "coupe_03:black,rx7_fd_93:white,civic_eg:red,gtr_99:blue,civic_eg:yellow,gtr_99:silver").Split(',')
                .Select(s => s.Trim().Split(':')).Where(a => a.Length == 2).Select(a => (a[0], a[1])).ToList();

        public static void All()
        {
            log.Clear();
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "carbeads");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir)) File.Delete(f);
            System.Environment.SetEnvironmentVariable("PSX_PROFILE", "PC");
            bool was = CarBeads.On;
            var t0 = System.DateTime.Now;
            int keepW = CarDotsShots.W, keepH = CarDotsShots.H;
            CarDotsShots.W = 3832; CarDotsShots.H = 2054;
            string parts = Env("CB_PARTS", "compile,road,studio");
            try
            {
                Rain2.PushGlass2();
                TireSpray.PushCarDrops2();
                RainLook.Push();
                PaintRefl.Push();
                Line($"HD wanted {CarHD.Want}; paintrefl {PaintRefl.On}; cardrops2 {TireSpray.CarDrops2}; rain2 {Rain2.On} carglass {Rain2.CarGlass}");
                foreach (var p in parts.Split(','))
                {
                    try
                    {
                        if (p.Trim() == "compile") Compile();
                        else if (p.Trim() == "road") Road(parts.Contains("time"), parts.Contains("jitter"));
                        else if (p.Trim() == "studio") Studio();
                    }
                    catch (System.Exception e) { Line("EXCEPTION " + p + " " + e); Debug.LogException(e); }
                }
            }
            finally
            {
                CarBeads.On = was;
                CarDotsShots.W = keepW; CarDotsShots.H = keepH;
                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                Shader.SetGlobalVector(PaintGloss.CarDropsId, Vector4.zero);
                Shader.SetGlobalFloat(PaintGloss.CarWetId, 0f);
                Line($"CARBEADS DONE in {(System.DateTime.Now - t0).TotalSeconds:0} s");
                File.WriteAllText(Path.Combine(outDir, "carbeads.txt"), log.ToString());
            }
        }

        // ---- shader: compiles everywhere, and its size ----------------------------------------------------------
        static void Compile()
        {
            foreach (var name in new[] { "PSX/CarPaint", "Hidden/PSXCarPaintCBOld" })
            {
                var sh = Shader.Find(name);
                if (sh == null) { Line("compile: no shader " + name); continue; }
                foreach (var m in ShaderUtil.GetShaderMessages(sh))
                    Line($"compile {name} editor message {m.severity}: {m.message} (line {m.line})");
                var data = ShaderUtil.GetShaderData(sh);
                var sub = data.GetSubshader(0);
                var pass = sub.GetPass(0);
                foreach (var kw in new[] { new string[0], new[] { "PSX_CAR_HD" } })
                    foreach (var plat in new[] { ShaderCompilerPlatform.D3D, ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                    {
                        if (name.StartsWith("Hidden") && plat != ShaderCompilerPlatform.D3D) continue;
                        var target = plat == ShaderCompilerPlatform.D3D ? BuildTarget.StandaloneWindows64 : BuildTarget.Android;
                        var info = pass.CompileVariant(ShaderType.Fragment, kw, plat, target);
                        int errs = 0;
                        var sb = new StringBuilder();
                        foreach (var msg in info.Messages)
                        {
                            if (msg.severity == ShaderCompilerMessageSeverity.Error) errs++;
                            if (sb.Length < 600) sb.Append(" | ").Append(msg.severity).Append(": ").Append(msg.message).Append(" (line ").Append(msg.line).Append(')');
                        }
                        string count = plat == ShaderCompilerPlatform.D3D ? " instructions " + DxbcCount(info.ShaderData) : "";
                        Line($"compile {name} [{string.Join(" ", kw)}] {plat} fragment: {(info.Success ? "OK" : "FAILED")}, {errs} error(s), {info.ShaderData?.Length ?? 0} bytes{count}{sb}");
                    }
            }
        }

        /// <summary>The D3D bytecode's instruction count: the STAT chunk's first number, else the SHEX/SHDR
        /// opcodes that are not declarations.</summary>
        static string DxbcCount(byte[] b)
        {
            if (b == null) return "n/a";
            int at = -1;
            for (int i = 0; i + 4 <= b.Length; i++)
                if (b[i] == 'D' && b[i + 1] == 'X' && b[i + 2] == 'B' && b[i + 3] == 'C') { at = i; break; }
            if (at < 0) return "no DXBC";
            int chunks = System.BitConverter.ToInt32(b, at + 28);
            string stat = null; int shexOps = -1;
            for (int c = 0; c < chunks; c++)
            {
                int off = at + System.BitConverter.ToInt32(b, at + 32 + 4 * c);
                string fourcc = Encoding.ASCII.GetString(b, off, 4);
                int size = System.BitConverter.ToInt32(b, off + 4);
                int data = off + 8;
                if (fourcc == "STAT") stat = System.BitConverter.ToInt32(b, data).ToString();
                if (fourcc == "SHEX" || fourcc == "SHDR")
                {
                    int lenDw = System.BitConverter.ToInt32(b, data + 4);
                    int p = 2, ops = 0;
                    while (p < lenDw)
                    {
                        uint tok = System.BitConverter.ToUInt32(b, data + 4 * p);
                        int op = (int)(tok & 0x7FF);
                        int len = op == 35 ? System.BitConverter.ToInt32(b, data + 4 * (p + 1)) : (int)((tok >> 24) & 0x7F);
                        if (len <= 0) break;
                        bool dcl = (op >= 88 && op <= 106) || (op >= 143 && op <= 173) || op == 35;
                        if (!dcl) ops++;
                        p += len;
                    }
                    shexOps = ops;
                }
            }
            return (stat != null ? "STAT " + stat : "no STAT") + ", SHEX ops " + shexOps;
        }

        // ---- the road ---------------------------------------------------------------------------------------
        static void Road(bool time, bool jitter)
        {
            var def = System.Array.Find(TrackCatalog.All, d => d.id == "Charlotte");
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Line("road: Charlotte did not open"); return; }
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.enabled = false;
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None)) cv.PreviewShow(false);
            SunGlareFx.PreviewSet(null, 0f, 0f, true);
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                if (cc.gameObject != player) cc.gameObject.SetActive(false);
            var car = player.transform;
            var map = PSXRacing.City.CityMap.Get();
            PSXRacingBuilder.EnsureCityTextures();
            if (map == null || !TradeSpot(map, out var pos, out var rot, out var world)) { Line("road: no spot"); return; }
            var output = cam.GetComponent<PSXCameraOutput>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            var body = player.GetComponentInChildren<CarBody>(true);
            var keepPixels = PSXQuality.Current;
            int oldWeather = RaceHandoff.WeatherOverride;
            const int W = 3832, H = 2054;
            // (name, hour, weather, rain falling, film, lamp spot)
            var conds = new (string name, int hour, Weather weather, float rain, float film, bool lamp)[]
            {
                ("night", TimeOfDay.Night, Weather.Rain, 1f, 1f, true),
                ("day", TimeOfDay.Noon, Weather.Rain, 1f, 1f, false),
                ("after", TimeOfDay.Noon, Weather.Clear, 0f, 0.7f, false),
                ("dry", TimeOfDay.Noon, Weather.Clear, 0f, 0f, false),
            };
            Vector3 lampSpot = pos;
            bool timed = false;
            try
            {
                PSXQuality.Current = PSXPixels.HD;
                int ci = 0;
                foreach (var (key, colour) in Cars)
                {
                    var cdef = CarModelLibrary.Load(key);
                    if (cdef == null || body == null || !PaintReflShots.Colours.ContainsKey(colour)) { Line($"road: {key}:{colour} missing"); continue; }
                    body.Apply(cdef, 0);
                    PSXTexDecode.StampTree(player);
                    CarMatMask.Apply(cdef);
                    var bm = body.bodyFilter != null ? body.bodyFilter.GetComponent<Renderer>()?.sharedMaterial : null;
                    Line($"road: {key} {colour} mask {(bm != null ? bm.GetFloat(CarMatMask.OnId) : -1)} HD {(bm != null ? CarHD.Diag(bm) : "none")}");
                    PaintReflShots.Remember(player.GetComponentsInChildren<Renderer>(true));
                    PaintReflShots.Repaint(key, PaintReflShots.Colours[colour]);
                    Parked(car);
                    foreach (var cd in conds)
                    {
                        // after the rain and dry: the first car only (the film's beads; nothing may change dry)
                        if ((cd.name == "after" || cd.name == "dry") && ci > 0 && colour != "white") continue;
                        RaceHandoff.WeatherOverride = (int)cd.weather;
                        Seasons.Invalidate();
                        TimeOfDay.Apply(cd.hour, sun);
                        Seasons.Invalidate();
                        TimeOfDay.Apply(cd.hour, sun);
                        NightGlow.PreviewAll(TimeOfDay.At(cd.hour).lightsOn);
                        if (globals != null) globals.Apply();
                        SetWater(cd.rain, cd.film);
                        Vector3 p = pos;
                        Vector3 fwd = rot * Vector3.forward;
                        if (cd.lamp) { if (ci == 0) lampSpot = LampSpot(pos, fwd); p = lampSpot; }
                        if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var g0, 60f)) p.y = g0.point.y;
                        car.SetPositionAndRotation(p, rot);
                        world.EnsureRing(p, 2);
                        Physics.SyncTransforms();
                        var lights = player.GetComponent<CarLights>();
                        if (lights != null) lights.PreviewBuild(TimeOfDay.At(cd.hour).lightsOn);
                        var frame = ChaseCamera.FrameOf(player);
                        ChaseCamera.SteadyPose(ChaseCamera.View.Chase, W / (float)H, 0f, ChaseCamera.DefaultSpeedFullMps, car, frame,
                                               ChaseCamera.LiveDials(), out var eye, out var look, out var fov, out var shift);
                        // THE SAME AT EVERY DISTANCE: the same eye drawn at a half and a quarter of the size - every
                        // pixel's footprint on the car two and four times wider, as the car two and four times further
                        // off (and nothing in the way: a pulled-back eye stood in a tree)
                        float[] dists = cd.name == "night" && ci < 2 ? new[] { 1f, 2f, 4f } : new[] { 1f };
                        foreach (float k in dists)
                        {
                            Vector3 e = eye;
                            CarDotsShots.W = Mathf.RoundToInt(W / k); CarDotsShots.H = Mathf.RoundToInt(H / k);
                            cam.transform.SetPositionAndRotation(e, look);
                            cam.fieldOfView = fov;
                            cam.ResetProjectionMatrix();
                            cam.aspect = W / (float)H;
                            if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(fov, W / (float)H, cam.nearClipPlane, cam.farClipPlane, shift);
                            world.RefreshSkyline(cam);
                            if (globals != null)
                            {
                                Vector3 toSun = sun != null ? -sun.transform.forward : Vector3.up;
                                globals.adapt = ExposureAdapt.SteadyFor(e, car, toSun, globals.night, null, def, globals.dayFill);
                                globals.Apply();
                            }
                            SetWater(cd.rain, cd.film);
                            CarLights.PushGlobals();
                            SunShadows.RenderFor(cam);
                            CarReflections.CaptureNow(car, cam);
                            PaintGloss.WriteAll(car, 1f);
                            string stem = $"road_{cd.name}_{key}_{colour}" + (k > 1f ? $"_x{k:0}" : "");
                            Shoot(cam, output, stem, k == 1f);
                            Line($"  {stem}: eye {e} fov {fov:0.0} exposure {(globals != null ? globals.exposure : 1f):0.00} adapt {(globals != null ? globals.adapt : 1f):0.00} night {(globals != null ? globals.night : 0f):0.00} env {Shader.GetGlobalFloat("_PSXEnvOn"):0} lamps {Shader.GetGlobalFloat("_PSXLampCount"):0} drops {Shader.GetGlobalVector(PaintGloss.CarDropsId)} wet {Shader.GetGlobalFloat(PaintGloss.CarWetId):0.00}");
                            if (time && !timed && cd.name == "night" && k == 1f) { timed = true; TimePaint(cam, car); }
                        }
                        CarDotsShots.W = W; CarDotsShots.H = H;
                    }
                    if (jitter && (colour == "black" || colour == "white"))
                        Jitter(cam, output, car, player, globals, sun, def, world, key, colour, lampSpot, rot);
                    PaintReflShots.Restore();
                    ci++;
                }
            }
            finally
            {
                RaceHandoff.WeatherOverride = oldWeather;
                PSXQuality.Current = keepPixels;
                cam.ResetProjectionMatrix();
                CarReflections.Off();
            }
        }

        static void SetWater(float rain, float film)
        {
            Shader.SetGlobalFloat(PaintGloss.CarWetId, film);
            Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(rain, 0f, rain > 0f && Rain2.On && Rain2.CarGlass ? 1f : 0f, 0f));
        }

        /// <summary>OLD and NEW through the PC picture, and the raw masks once.</summary>
        static void Shoot(Camera cam, PSXCameraOutput output, string stem, bool masks)
        {
            foreach (bool nu in new[] { false, true })
            {
                CarBeads.On = nu;
                Save(CarDotsShots.Render(cam, output, true), stem + (nu ? "_NEW" : "_OLD"));
            }
            if (!masks) return;
            CarBeads.On = true;
            foreach (int d in new[] { 2, 20, 21 })
            {
                Shader.SetGlobalFloat("_PSXPaintDebug", d);
                Save(CarDotsShots.Render(cam, output, false), $"{stem}_d{d}");
            }
            Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
        }

        static void Parked(Transform root)
        {
            var block = new MaterialPropertyBlock();
            var rends = new List<Renderer>();
            PaintGloss.Collect(root, rends);
            foreach (var r in rends)
            {
                Vector3 a = r.transform.InverseTransformDirection(-root.forward);
                r.GetPropertyBlock(block);
                block.SetVector(PaintGloss.CarWindId, new Vector4(a.x, a.y, a.z, 0f));
                block.SetVector(PaintGloss.CarRunId, new Vector4(0f, 0f, CarLights.BlowRateLo, 0f));
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>NIGHTPAINT's rule: the street lamp nearest the car's line 0-80 m ahead, the car slid so it
        /// stands 14 m ahead and at most 2.5 m to the side.</summary>
        static Vector3 LampSpot(Vector3 pos, Vector3 fwd)
        {
            StreetLights.Push(pos + Vector3.up * 2f, fwd);
            int n = Mathf.RoundToInt(Shader.GetGlobalFloat("_PSXLampCount"));
            var lp = Shader.GetGlobalVectorArray("_PSXLampPos");
            var lc = Shader.GetGlobalVectorArray("_PSXLampColor");
            float bestD = float.MaxValue, bestAlong = 0f; Vector3 lamp = Vector3.zero;
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            for (int i = 0; lp != null && lc != null && i < n && i < lp.Length; i++)
            {
                if (lc[i].w > 0.5f) continue;
                Vector3 lv = (Vector3)lp[i] - pos;
                float along = Vector3.Dot(lv, fwd), lat = Mathf.Abs(Vector3.Dot(lv, side));
                if (along < 0f || along > 80f || lat >= bestD) continue;
                bestD = lat; bestAlong = along; lamp = lp[i];
            }
            Vector3 p = pos;
            if (bestD < 40f)
            {
                float signedLat = Vector3.Dot(lamp - pos, side);
                float lateral = Mathf.Sign(signedLat) * Mathf.Clamp(Mathf.Abs(signedLat) - 2.5f, 0f, 3.5f);
                p = pos + fwd * (bestAlong - 14f) + side * lateral;
            }
            Line($"road: lamp table {n}, the lamp nearest the line {bestD:0.0} m aside, {lamp.y - pos.y:0.0} m up; car to {p}");
            return p;
        }

        static bool TradeSpot(PSXRacing.City.CityMap map, out Vector3 pos, out Quaternion rot, out PSXRacing.City.CityWorld world)
        {
            pos = Vector3.zero; rot = Quaternion.identity; world = null;
            float best = float.MaxValue; int bei = -1; float bs = 0f;
            for (int ei = 0; ei < map.edges.Length; ei++)
            {
                var e = map.edges[ei];
                if (e.link || e.name == null || !e.name.Contains("Trade") || !(e.name.StartsWith("West") || e.name.StartsWith("W "))) continue;
                for (float s = 0f; s <= e.length; s += 4f)
                {
                    float d = Mathf.Abs(Vector2.Distance(e.PointAt(s), map.uptown) - 200f);
                    if (d < best) { best = d; bei = ei; bs = s; }
                }
            }
            if (bei < 0) return false;
            var be = map.edges[bei];
            Vector2 p2 = be.PointAt(bs), t2 = be.TangentAt(bs).normalized;
            if (Vector2.Dot(t2, map.uptown - p2) < 0f) t2 = -t2;
            Vector2 right = new Vector2(t2.y, -t2.x);
            p2 += right * Mathf.Max(1.8f, be.width * 0.25f);
            pos = new Vector3(p2.x, be.YAt(bs), p2.y);
            rot = Quaternion.LookRotation(new Vector3(t2.x, 0f, t2.y), Vector3.up);
            world = Object.FindAnyObjectByType<PSXRacing.City.CityWorld>();
            if (world == null) world = new GameObject("~carbeadsWorld").AddComponent<PSXRacing.City.CityWorld>();
            world.EnsureRing(pos, 2);
            Physics.SyncTransforms();
            if (Physics.Raycast(pos + Vector3.up * 30f, Vector3.down, out var gh, 60f)) pos.y = gh.point.y;
            Line($"road: spot {be.name} e{bei} s {bs:0} {pos} heading {rot.eulerAngles.y:0}, tiles {world.LiveTiles}");
            return true;
        }

        // ---- the GPU cost: the car's paint drawn many times, OLD | NEW --------------------------------------------
        /// <summary>The GPU cost, OLD | NEW: a second camera like the chase one that draws ONLY the car (its renderers
        /// on an unused layer for the test), 3832 x 2054, each render waited for (a 1-pixel read-back), rounds
        /// alternating; at the chase pose and close over the roof (sky-facing paint filling the frame). The camera's
        /// CPU cost is in both; the difference is the paint's.</summary>
        static void TimePaint(Camera cam, Transform car)
        {
            const int L = 31;
            var rends = car.GetComponentsInChildren<Renderer>(true);
            var keepLayers = rends.Select(r => r.gameObject.layer).ToArray();
            var go = new GameObject("CB_TimeCam");
            var tc = go.AddComponent<Camera>();
            tc.CopyFrom(cam);
            tc.enabled = false;
            tc.targetTexture = null;
            tc.cullingMask = 1 << L;
            tc.clearFlags = CameraClearFlags.SolidColor;
            tc.backgroundColor = Color.black;
            var rt = new RenderTexture(3832, 2054, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            int reps = int.Parse(Env("CB_REPS", "12"));
            var req = new RenderPipeline.StandardRequest { destination = rt };
            System.Action once = () =>
            {
                if (RenderPipeline.SupportsRenderRequest(tc, req)) RenderPipeline.SubmitRenderRequest(tc, req);
                else { tc.targetTexture = rt; tc.Render(); tc.targetTexture = null; }
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);   // waits for the GPU
                RenderTexture.active = prev;
            };
            System.Func<int, int> count = channel =>
            {
                once();
                var all = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                all.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
                RenderTexture.active = prev;
                int n = 0;
                foreach (var c in all.GetPixels32()) if ((channel == 0 ? c.r : c.b) > 128) n++;
                Object.DestroyImmediate(all);
                return n;
            };
            try
            {
                foreach (var r in rends) r.gameObject.layer = L;
                foreach (var pose in new[] { "chase", "roof" })
                {
                    if (pose == "roof")
                    {
                        // over the roof, looking down the car from behind it: the roof, the boot lid and the bonnet fill the frame
                        tc.transform.SetPositionAndRotation(car.position + Vector3.up * 3.4f - car.forward * 0.6f,
                            Quaternion.LookRotation(car.position + Vector3.up * 1.0f + car.forward * 0.4f - (car.position + Vector3.up * 3.4f - car.forward * 0.6f), car.forward));
                        tc.ResetProjectionMatrix();
                        tc.fieldOfView = 55f;
                    }
                    Shader.SetGlobalFloat("_PSXPaintDebug", 12f);
                    int px = count(0);
                    CarBeads.On = true;
                    Shader.SetGlobalFloat("_PSXPaintDebug", 21f);
                    int topPx = count(2);
                    Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                    System.Func<double> run = () =>
                    {
                        once();
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        for (int k = 0; k < reps; k++) once();
                        sw.Stop();
                        return sw.Elapsed.TotalMilliseconds / reps;
                    };
                    var olds = new List<double>(); var news = new List<double>();
                    for (int round = 0; round < 6; round++)
                        foreach (bool nu in new[] { false, true })
                        {
                            CarBeads.On = nu;
                            (nu ? news : olds).Add(run());
                        }
                    olds.Sort(); news.Sort();
                    double mo = olds[olds.Count / 2], mn = news[news.Count / 2];
                    Line($"TIME {pose}: a camera drawing only the car, 3832 x 2054, {reps} renders a sample, each waited for; the car {px} px ({px / 7.871e6 * 100:0.0}% of the frame), its sky-facing paint {topPx} px, night rain at the lamp ({Shader.GetGlobalFloat("_PSXLampCount"):0} lamps):"
                         + $" OLD {mo:0.000} ms a render (all {string.Join(" ", olds.Select(v => v.ToString("0.000")))}),"
                         + $" NEW {mn:0.000} (all {string.Join(" ", news.Select(v => v.ToString("0.000")))}); NEW - OLD {mn - mo:+0.000;-0.000} ms,"
                         + $" {(mn - mo) / System.Math.Max(topPx, 1) * 1e6:+0.000;-0.000} ms per million sky-facing paint px");
                }
            }
            finally
            {
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].gameObject.layer = keepLayers[i];
                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                Object.DestroyImmediate(go);
                rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(one);
            }
        }

        // ---- the garage viewer ------------------------------------------------------------------------------
        static void Studio()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvasGo = new GameObject("CB_Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var panelGo = new GameObject("CB_Panel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);
            var panel = (RectTransform)panelGo.transform;
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            // his screen (3832 x 2054): the viewer sizes its texture from the panel and the game caps it at 1920 wide
            // (CarViewer.Studio MaxStudioW), drawn at 2x supersample on PC - so this is what he sees, stretched to the panel
            panel.sizeDelta = new Vector2(3832f, 2054f);
            var host = new GameObject("CB_Viewer");
            var viewer = host.AddComponent<CarViewer>();
            float yaw = float.Parse(Env("CB_YAW", "215"), System.Globalization.CultureInfo.InvariantCulture);
            foreach (var (key, colour) in Cars)
            {
                var def = CarModelLibrary.Load(key);
                if (def == null || !PaintReflShots.Colours.ContainsKey(colour)) { Line($"studio: {key}:{colour} missing"); continue; }
                viewer.Show(def, 0);
                viewer.AttachStudio(panel);
                viewer.ResetStudioAngle();
                viewer.TurnBy(yaw - viewer.Yaw);
                viewer.Tick(0f, 0f);
                var rig = GameObject.Find("CarViewerRig");
                if (rig == null) { Line("studio: no rig"); continue; }
                PaintGloss.WriteAll(rig.transform, 1f);
                Parked(rig.transform);
                PaintReflShots.Remember(rig.GetComponentsInChildren<Renderer>(true));
                PaintReflShots.Repaint(key, PaintReflShots.Colours[colour]);
                // wet: the beads and the film with no new drops landing (_PSXCarDrops.w -1), as an owned car comes home
                Shader.SetGlobalFloat(PaintGloss.CarWetId, 1f);
                Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(1f, 0f, Rain2.On && Rain2.CarGlass ? 1f : 0f, -1f));
                System.Func<Texture2D> shoot = () => { viewer.RenderNow(); return CarDotsShots.Read(viewer.StudioTexture); };
                foreach (bool nu in new[] { false, true })
                {
                    CarBeads.On = nu;
                    Save(shoot(), $"studio_{key}_{colour}_{(nu ? "NEW" : "OLD")}");
                }
                CarBeads.On = true;
                foreach (int d in new[] { 2, 20, 21 })
                {
                    Shader.SetGlobalFloat("_PSXPaintDebug", d);
                    Save(shoot(), $"studio_{key}_{colour}_d{d}");
                }
                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                // dry in the viewer: nothing may change
                Shader.SetGlobalFloat(PaintGloss.CarWetId, 0f);
                Shader.SetGlobalVector(PaintGloss.CarDropsId, Vector4.zero);
                if (key == Cars[0].key)
                    foreach (bool nu in new[] { false, true })
                    {
                        CarBeads.On = nu;
                        Save(shoot(), $"studio_dry_{key}_{colour}_{(nu ? "NEW" : "OLD")}");
                    }
                PaintReflShots.Restore();
                Line($"studio: {key} {colour} texture {viewer.StudioTexture.width} x {viewer.StudioTexture.height} (panel 3832 x 2054, the game's cap), supersampled x2 on PC");
            }
            Object.DestroyImmediate(host);
        }

        // ---- steady under motion: the same frame with the eye moved by fractions of a pixel -----------------------
        /// <summary>SHIMMER: night at the lamp AFTER the rain (the film's beads: static, no clock in them, and the old
        /// block draws none), the chase pose, the eye's sampling grid moved by eight sub-pixel offsets (a projection
        /// shift: the scene does not move, the pixels do - what a moving car or eye does to sub-pixel sparks), at the
        /// full size and at a half and a quarter (the footprint of a car about 2x and 4x as far: ~10 and ~20 m).
        /// Modes: OLD, V1 (the first round's sampling: one cell, round kernel) and NEW. Crops round the car, the same
        /// rect for the eight; the top-paint mask (debug 21) once a size.</summary>
        static void Jitter(Camera cam, PSXCameraOutput output, Transform car, GameObject player, PSXGlobals globals, Light sun,
                           TrackCatalog.TrackDef def, PSXRacing.City.CityWorld world, string key, string colour, Vector3 lampSpot, Quaternion rot)
        {
            const int W = 3832, H = 2054;
            RaceHandoff.WeatherOverride = (int)Weather.Clear;
            Seasons.Invalidate();
            TimeOfDay.Apply(TimeOfDay.Night, sun);
            Seasons.Invalidate();
            TimeOfDay.Apply(TimeOfDay.Night, sun);
            NightGlow.PreviewAll(TimeOfDay.At(TimeOfDay.Night).lightsOn);
            Vector3 p = lampSpot;
            if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var g0, 60f)) p.y = g0.point.y;
            car.SetPositionAndRotation(p, rot);
            world.EnsureRing(p, 2);
            Physics.SyncTransforms();
            var lights = player.GetComponent<CarLights>();
            if (lights != null) lights.PreviewBuild(TimeOfDay.At(TimeOfDay.Night).lightsOn);
            var frame = ChaseCamera.FrameOf(player);
            ChaseCamera.SteadyPose(ChaseCamera.View.Chase, W / (float)H, 0f, ChaseCamera.DefaultSpeedFullMps, car, frame,
                                   ChaseCamera.LiveDials(), out var eye, out var look, out var fov, out var shift);
            var rends = car.GetComponentsInChildren<Renderer>(false);
            Bounds bb = rends.Length > 0 ? rends[0].bounds : new Bounds(car.position, Vector3.one * 5f);
            foreach (var r in rends) bb.Encapsulate(r.bounds);
            foreach (float k in new[] { 1f, 2f, 4f })
            {
                int w = Mathf.RoundToInt(W / k), h = Mathf.RoundToInt(H / k);
                CarDotsShots.W = w; CarDotsShots.H = h;
                cam.transform.SetPositionAndRotation(eye, look);
                cam.fieldOfView = fov;
                cam.ResetProjectionMatrix();
                cam.aspect = W / (float)H;
                Matrix4x4 P0 = Mathf.Abs(shift) > 1e-5f ? ChaseCamera.ShiftedProjection(fov, W / (float)H, cam.nearClipPlane, cam.farClipPlane, shift) : cam.projectionMatrix;
                cam.projectionMatrix = P0;
                world.RefreshSkyline(cam);
                if (globals != null)
                {
                    Vector3 toSun = sun != null ? -sun.transform.forward : Vector3.up;
                    globals.adapt = ExposureAdapt.SteadyFor(eye, car, toSun, globals.night, null, def, globals.dayFill);
                    globals.Apply();
                }
                SetWater(0f, 1f);
                CarLights.PushGlobals();
                SunShadows.RenderFor(cam);
                CarReflections.CaptureNow(car, cam);
                PaintGloss.WriteAll(car, 1f);
                // the car's rect on the frame, padded (the same for the eight offsets)
                float x0 = 1f, y0 = 1f, x1 = 0f, y1 = 0f;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = bb.center + Vector3.Scale(bb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    Vector3 v = cam.WorldToViewportPoint(corner);
                    if (v.z <= 0f) continue;
                    x0 = Mathf.Min(x0, v.x); y0 = Mathf.Min(y0, v.y); x1 = Mathf.Max(x1, v.x); y1 = Mathf.Max(y1, v.y);
                }
                var rect = new RectInt(Mathf.Clamp(Mathf.FloorToInt(x0 * w) - 8, 0, w - 2), Mathf.Clamp(Mathf.FloorToInt(y0 * h) - 8, 0, h - 2), 0, 0);
                rect.width = Mathf.Clamp(Mathf.CeilToInt(x1 * w) + 8 - rect.x, 2, w - rect.x);
                rect.height = Mathf.Clamp(Mathf.CeilToInt(y1 * h) + 8 - rect.y, 2, h - rect.y);
                string stem = $"jit_{key}_{colour}_x{k:0}";
                Line($"  {stem}: crop {rect.x},{rect.y} {rect.width} x {rect.height} of {w} x {h}, eye {eye}, wet {Shader.GetGlobalFloat(PaintGloss.CarWetId):0.00} drops {Shader.GetGlobalVector(PaintGloss.CarDropsId)} lamps {Shader.GetGlobalFloat("_PSXLampCount"):0}");
                foreach (string mode in new[] { "OLD", "V1", "NEW" })
                    for (int j = 0; j < 8; j++)
                    {
                        float jx = j / 8f, jy = ((j * 5) % 8) / 8f;
                        var P = P0;
                        P.m02 += -2f * jx / w;
                        P.m12 += -2f * jy / h;
                        cam.projectionMatrix = P;
                        CarBeads.On = mode != "OLD";
                        if (mode == "V1") Shader.SetGlobalVector("_PSXCarBeads", new Vector4(1f, 1f, 0f, 0f));
                        var t = CarDotsShots.Render(cam, output, true);
                        CarBeads.Push();
                        SaveCrop(t, rect, $"{stem}_{mode}_j{j}");
                        if (mode == "NEW" && j == 0)
                        {
                            Shader.SetGlobalFloat("_PSXPaintDebug", 21f);
                            SaveCrop(CarDotsShots.Render(cam, output, false), rect, $"{stem}_d21");
                            Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                        }
                    }
                cam.projectionMatrix = P0;
            }
            CarDotsShots.W = W; CarDotsShots.H = H;
            cam.ResetProjectionMatrix();
        }

        static void SaveCrop(Texture2D t, RectInt r, string name)
        {
            var c = new Texture2D(r.width, r.height, TextureFormat.RGBA32, false);
            c.SetPixels(t.GetPixels(r.x, r.y, r.width, r.height));
            c.Apply(false);
            Object.DestroyImmediate(t);
            Save(c, name);
        }

        static void Save(Texture2D t, string name)
        {
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }
    }
}
