using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// SNOW ON THE CARS (snowcar-1222): EDIT MODE frames of the LAB row "carsnow", OLD | NEW, at the owner's 3832 x 2054
    /// through the PC picture (PCLook), on his stage of slide 2 (Blue Ridge, a snowfall in January): the chase view, the
    /// bonnet view and the seat; a car that stood outside, one that stands with its engine on, 50 and 130 km/h; day and
    /// night; dark, light and his own Charger's paint. The car itself stands still: its snow, the air over it and the
    /// wipers are posed as at that speed, so nothing here is a frame of a played game.
    /// "compile": PSX/CarPaint and PSX/CabinGlass on D3D11, GLES3 and Vulkan with and without the HD keyword, with the
    /// D3D instruction count. "time": the GPU cost of the paint OLD | NEW in snow, a camera drawing only the car.
    /// Env: CS_PARTS compile,stage,time  CS_CARS key:colour,...  CS_CONDS names  CS_STAGE BlueRidge:0.05  CS_OUT folder
    /// </summary>
    public static class CarSnowShots
    {
        static string outDir;
        static readonly StringBuilder log = new StringBuilder();
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static void Line(string s) { log.AppendLine(s); Debug.Log("[CarSnowShots] " + s); }

        public static void All()
        {
            log.Clear();
            outDir = Env("CS_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "carsnow"));
            Directory.CreateDirectory(outDir);
            System.Environment.SetEnvironmentVariable("PSX_PROFILE", "PC");
            bool was = CarSnow.On;
            var t0 = System.DateTime.Now;
            int keepW = CarDotsShots.W, keepH = CarDotsShots.H;
            CarDotsShots.W = 3832; CarDotsShots.H = 2054;
            string parts = Env("CS_PARTS", "compile,stage,time");
            try
            {
                Rain2.PushGlass2(); TireSpray.PushCarDrops2(); RainLook.Push(); PaintRefl.Push();
                if (parts.Contains("compile")) Safe("compile", Compile);
                if (parts.Contains("stage") || parts.Contains("time")) Safe("stage", () => Stage(parts.Contains("stage"), parts.Contains("time")));
            }
            finally
            {
                CarSnow.On = was;
                CarDotsShots.W = keepW; CarDotsShots.H = keepH;
                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                Shader.SetGlobalVector(PaintGloss.CarDropsId, Vector4.zero);
                CockpitInterior.PreviewSnow(0f, 0f, 0f, false);
                CockpitInterior.PreviewWipers(false, 0f, 0f, -1f);
                CockpitInterior.PreviewRain(0f, 0f, 0f);
                WeatherFx.PreviewClear();
                Line($"CARSNOW DONE in {(System.DateTime.Now - t0).TotalSeconds:0} s");
                File.WriteAllText(Path.Combine(outDir, "carsnow.txt"), log.ToString());
            }
        }

        static void Safe(string what, System.Action a)
        {
            try { a(); } catch (System.Exception e) { Line("EXCEPTION " + what + " " + e); Debug.LogException(e); }
        }

        // ---- shader: compiles everywhere, and its size -----------------------------------------------------------
        static void Compile()
        {
            foreach (var name in new[] { "PSX/CarPaint", "PSX/CabinGlass" })
            {
                var sh = Shader.Find(name);
                if (sh == null) { Line("compile: no shader " + name); continue; }
                foreach (var m in ShaderUtil.GetShaderMessages(sh)) Line($"compile {name} editor {m.severity}: {m.message} (line {m.line})");
                var pass = ShaderUtil.GetShaderData(sh).GetSubshader(0).GetPass(0);
                foreach (var kw in name == "PSX/CarPaint" ? new[] { new string[0], new[] { "PSX_CAR_HD" } } : new[] { new string[0] })
                    foreach (var plat in new[] { ShaderCompilerPlatform.D3D, ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                    {
                        var info = pass.CompileVariant(ShaderType.Fragment, kw, plat, plat == ShaderCompilerPlatform.D3D ? BuildTarget.StandaloneWindows64 : BuildTarget.Android);
                        int errs = 0; var sb = new StringBuilder();
                        foreach (var msg in info.Messages)
                        {
                            if (msg.severity == ShaderCompilerMessageSeverity.Error) errs++;
                            if (sb.Length < 700) sb.Append(" | ").Append(msg.severity).Append(": ").Append(msg.message).Append(" (").Append(Path.GetFileName(msg.file)).Append(' ').Append(msg.line).Append(')');
                        }
                        string tex = info.TextureBindings != null ? info.TextureBindings.Length + " textures" : "";
                        Line($"compile {name} [{string.Join(" ", kw)}] {plat}: {(info.Success ? "OK" : "FAILED")}, {errs} error(s), {tex}, {info.ShaderData?.Length ?? 0} bytes"
                             + (plat == ShaderCompilerPlatform.D3D ? ", " + Ops(info.ShaderData) + " instructions" : "") + sb);
                    }
            }
        }

        /// <summary>The D3D bytecode's instructions without its declarations.</summary>
        static int Ops(byte[] b)
        {
            if (b == null) return -1;
            int at = -1;
            for (int i = 0; i + 4 <= b.Length; i++) if (b[i] == 'D' && b[i + 1] == 'X' && b[i + 2] == 'B' && b[i + 3] == 'C') { at = i; break; }
            if (at < 0) return -1;
            int chunks = System.BitConverter.ToInt32(b, at + 28);
            for (int c = 0; c < chunks; c++)
            {
                int off = at + System.BitConverter.ToInt32(b, at + 32 + 4 * c);
                string cc = Encoding.ASCII.GetString(b, off, 4);
                if (cc != "SHEX" && cc != "SHDR") continue;
                int data = off + 8, len = System.BitConverter.ToInt32(b, data + 4), p = 2, ops = 0;
                while (p < len)
                {
                    int op = (int)(System.BitConverter.ToUInt32(b, data + 4 * p) & 0x7FF);
                    int n = op == 35 ? System.BitConverter.ToInt32(b, data + 4 * (p + 1)) : (int)((System.BitConverter.ToUInt32(b, data + 4 * p) >> 24) & 0x7F);
                    if (n <= 0) break;
                    if (!(op >= 88 && op <= 106 || op >= 143 && op <= 173 || op == 35)) ops++;
                    p += n;
                }
                return ops;
            }
            return -1;
        }

        // ---- the stage --------------------------------------------------------------------------------------------
        struct Cond { public string name; public float kmh, level, heat; public bool wipers; public int hour; public string views; }
        static readonly List<Renderer> paint = new List<Renderer>();
        static MaterialPropertyBlock block;

        static List<Cond> Conds()
        {
            int d = TimeOfDay.Noon, n = TimeOfDay.Night, k = TimeOfDay.Dusk;
            // the settled levels are the state's own: five minutes outside 0.85; idling a while 0.62; the balance at speed
            var all = new List<Cond>
            {
                new Cond { name = "parked_day", level = 0.85f, heat = 0f, hour = d, views = "chase" },
                new Cond { name = "stand_day", level = 0.55f, heat = 0.9f, wipers = true, hour = d, views = "chase,hood,cockpit" },
                new Cond { name = "50_day", kmh = 50f, level = CarSnow.Keep50, heat = 1f, wipers = true, hour = d, views = "chase,hood,cockpit" },
                new Cond { name = "130_day", kmh = 130f, level = CarSnow.Keep130, heat = 1f, wipers = true, hour = d, views = "chase,hood,cockpit" },
                new Cond { name = "50_dusk", kmh = 50f, level = CarSnow.Keep50, heat = 1f, wipers = true, hour = k, views = "chase" },
                new Cond { name = "stand_night", level = 0.55f, heat = 0.9f, wipers = true, hour = n, views = "chase,cockpit" },
                new Cond { name = "130_night", kmh = 130f, level = CarSnow.Keep130, heat = 1f, wipers = true, hour = n, views = "chase,cockpit" },
            };
            string only = Env("CS_CONDS", "");
            return only == "" ? all : all.Where(c => only.Split(',').Contains(c.name)).ToList();
        }

        static void Stage(bool shots, bool time)
        {
            var spec = Env("CS_STAGE", "BlueRidge:0.045").Split(':');
            var def = System.Array.Find(TrackCatalog.All, x => x.id == spec[0]);
            float share = spec.Length > 1 ? float.Parse(spec[1], System.Globalization.CultureInfo.InvariantCulture) : 0.045f;
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Line("no scene " + spec[0]); return; }
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.enabled = false;
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None)) cv.PreviewShow(false);
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None)) if (cc.gameObject != player) cc.gameObject.SetActive(false);
            var path = Object.FindFirstObjectByType<TrackPath>();
            int i = Mathf.Clamp(Mathf.RoundToInt(share * path.Count), 2, path.Count - 12);
            Vector3 p0 = path.GetPoint(i), fwd = path.GetPoint(i + 4) - p0; fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized, pos = p0 + right * 1.8f;
            if (Physics.Raycast(pos + Vector3.up * 8f, Vector3.down, out var hit, 30f)) pos.y = hit.point.y;
            Vector3 along = fwd;
            if (Physics.Raycast(pos + fwd * 3f + Vector3.up * 8f, Vector3.down, out var hit2, 30f)) along = (hit2.point - pos).normalized;
            Quaternion rot = Quaternion.LookRotation(along, Vector3.up);
            Line($"{spec[0]} at path {i}/{path.Count} {pos}");
            PCLook.On(log);

            var car = player.GetComponent<CarController>();
            var body = player.GetComponentInChildren<CarBody>(true);
            var lights = player.GetComponent<CarLights>();
            var output = cam.GetComponent<PSXCameraOutput>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            int oldDay = RaceHandoff.CalendarDay, oldOverride = RaceHandoff.WeatherOverride;
            bool oldDyn = SkyModePrefs.Dynamic;
            var keepPixels = PSXQuality.Current;
            try
            {
                PSXQuality.Current = PSXPixels.HD;
                SnowHD.Live = true;
                Seasons.VenueOverride = spec[0];
                int day = LifeRules.DayNumber(new System.DateTime(2001, 1, 22));
                RaceHandoff.CalendarDay = day; RaceHandoff.WeatherOverride = -1;
                Seasons.Forced = null; Seasons.Invalidate();
                var w = Seasons.BenchWeather(Weather.Snow, Seasons.At(day, TimeOfDay.Noon, spec[0]));
                Seasons.Forced = w;
                Line($"weather: {w.precip} rate {w.precipRate:0.00}, air {w.airC:0.0} C, snow {w.snowDepthCm:0} cm, sky {w.sky}");
                var sd = Object.FindAnyObjectByType<SeasonDress>();
                if (sd != null)
                {
                    typeof(SeasonDress).GetMethod("Register", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(sd, null);
                    sd.Apply(Seasons.CurrentDress);
                }
                PCLook.On(log);
                float fall = CarSnow.FallOf(w.precipRate);
                bool timed = false;
                foreach (var (key, colour) in Env("CS_CARS", "charger_70:own,coupe_03:black,rx7_fd_93:white").Split(',').Select(s => s.Split(':')).Select(a => (a[0].Trim(), a[1].Trim())))
                {
                    var cdef = CarModelLibrary.Load(key);
                    if (cdef == null || body == null) { Line("no car " + key); continue; }
                    body.Apply(cdef, 0);
                    PSXTexDecode.StampTree(player);
                    CarMatMask.Apply(cdef);
                    if (colour != "own" && PaintReflShots.Colours.ContainsKey(colour))
                    {
                        PaintReflShots.Remember(player.GetComponentsInChildren<Renderer>(true));
                        PaintReflShots.Repaint(key, PaintReflShots.Colours[colour]);
                    }
                    if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);
                    Physics.SyncTransforms();
                    PaintGloss.Collect(player.transform, paint);
                    Line($"{key} {colour}: paint renderers {paint.Count}, windscreen {CarSnow.ShellOf(cdef, Vector3.one, "F")}");
                    var frame = ChaseCamera.FrameOf(player);
                    var box = player.GetComponent<BoxCollider>();
                    int hourNow = -1;
                    foreach (var c in Conds())
                    {
                        if (colour != "own" && c.name != "parked_day" && c.name != "50_day" && c.name != "stand_night" && Env("CS_CONDS", "") == "") continue;
                        float mps = c.kmh / 3.6f;
                        if (hourNow != c.hour)
                        {
                            hourNow = c.hour;
                            TimeOfDay.Apply(c.hour, sun);
                            NightGlow.PreviewAll(TimeOfDay.At(c.hour).lightsOn);
                            if (globals != null) globals.Apply();
                        }
                        if (lights != null) lights.PreviewBuild(true);
                        Air(player.transform, mps);
                        PaintGloss.WriteAll(player.transform, 1f);
                        foreach (var view in c.views.Split(','))
                        {
                            if (colour != "own" && view != "chase") continue;
                            CockpitInterior ci = null;
                            cam.ResetProjectionMatrix();
                            Vector3 eye; Quaternion look; float fov, shift = 0f, near = 0.3f;
                            if (view == "chase")
                            {
                                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 3832f / 2054f, mps, ChaseCamera.DefaultSpeedFullMps, player.transform, frame, ChaseCamera.LiveDials(),
                                                       out eye, out look, out fov, out shift);
                            }
                            else if (view == "hood")
                            {
                                ChaseCamera.PreviewView(ChaseCamera.View.Hood);
                                Vector3 m = ChaseCamera.MountOffset(ChaseCamera.View.Hood, box.center, box.size, body.Def, body.LengthScale, body.BodyLift, false);
                                eye = player.transform.TransformPoint(m);
                                look = player.transform.rotation * Quaternion.Euler(ChaseCamera.HoodFor(box.center, box.size, body.Def, body.LengthScale, body.BodyLift).pitch, 0f, 0f);
                                fov = ChaseCamera.FOVFor(ChaseCamera.View.Hood, 58f, mps, ChaseCamera.DefaultSpeedFullMps, 3832f / 2054f);
                                near = 0.05f;
                            }
                            else
                            {
                                ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
                                DriveSide.Override = false;
                                if (car != null) { car.currentRPM = 900f + mps * 90f; car.speedKmh = c.kmh; }
                                Object.FindFirstObjectByType<CockpitView>()?.PreviewShow(true);
                                ci = player.GetComponentInChildren<CockpitInterior>(true);
                                if (ci == null) { Line("no cockpit"); continue; }
                                ci.Refit(); ci.Show(true, true); ci.HideShell(true);
                                ci.SetSteer(0f, 34f); ci.Tick(0f, null);
                                CockpitInterior.PreviewRain(0f, mps, 37f);
                                CockpitInterior.WiperTiming(0.55f, out float stroke, out float period);
                                CockpitInterior.PreviewWipers(true, 0.55f, mps, mps < 1f ? period - 0.05f : stroke * 0.30f);
                                ci.PoseWipers();
                                eye = player.transform.TransformPoint(ChaseCamera.MountOffset(ChaseCamera.View.Cockpit, box.center, box.size, body.Def, body.LengthScale, body.BodyLift, false));
                                look = player.transform.rotation * Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit) + CockpitLook.DownFor(0f), 0f, 0f);
                                fov = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 58f, 0f, 1f, 3832f / 2054f);
                                near = CockpitInterior.NearClipFor(ci.Current.scale, 0f);
                            }
                            cam.transform.SetPositionAndRotation(eye, look);
                            cam.fieldOfView = fov; cam.nearClipPlane = near; cam.aspect = 3832f / 2054f;
                            if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(fov, cam.aspect, cam.nearClipPlane, cam.farClipPlane, shift);
                            if (globals != null)
                            {
                                Vector3 toSun = sun != null ? -sun.transform.forward : Vector3.up;
                                globals.adapt = ExposureAdapt.SteadyFor(eye, player.transform, toSun, globals.night, null, def, globals.dayFill);
                                globals.Apply();
                            }
                            WeatherFx.Preview(Weather.Snow, cam, 2.5f);
                            CarLights.PushGlobals();
                            SunShadows.RenderFor(cam);
                            CarReflections.CaptureNow(player.transform, cam);
                            foreach (bool nu in new[] { false, true })
                            {
                                if (!shots) break;
                                Snow(nu, fall, c, lights);
                                PCLook.Trees(cam);
                                var tex = PCLook.Shot(cam, 3832, 2054);
                                File.WriteAllBytes(Path.Combine(outDir, $"{key}_{colour}_{c.name}_{view}_{(nu ? "NEW" : "OLD")}.png"), tex.EncodeToPNG());
                                Object.DestroyImmediate(tex);
                            }
                            if (shots) Line($"  {key}_{colour}_{c.name}_{view}: eye {eye} fov {fov:0.0} light {Shader.GetGlobalVector("_PSXLightColor")} ambient {Shader.GetGlobalVector("_PSXSkyAmbient")}");
                            if (view == "chase" && time && !timed && c.name == "50_day") { timed = true; Time(cam, player.transform, fall, c, lights); }
                            if (ci != null)
                            {
                                ci.HideShell(false); ci.Show(false, false);
                                Object.FindFirstObjectByType<CockpitView>()?.PreviewShow(false);
                                DriveSide.Override = null;
                                CockpitInterior.PreviewWipers(false, 0f, 0f, -1f);
                                if (car != null) car.speedKmh = 0f;
                            }
                        }
                    }
                    if (colour != "own") PaintReflShots.Restore();
                }
                if (shots && Env("CS_LIGHT", "1") == "1") Light(cam, player.transform, sun, globals, def, fall, lights);
            }
            finally
            {
                Seasons.Forced = null;
                RaceHandoff.CalendarDay = oldDay; RaceHandoff.WeatherOverride = oldOverride;
                Seasons.VenueOverride = null; Seasons.Invalidate();
                SkyModePrefs.Dynamic = oldDyn;
                PSXQuality.Current = keepPixels;
                cam.ResetProjectionMatrix();
                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                CarReflections.Off();
            }
        }

        /// <summary>The snowfall's light, OLD | NEW (LAB row "snowsun"), by the hour, from the chase view turned to the bank.</summary>
        static void Light(Camera cam, Transform car, UnityEngine.Light sun, PSXGlobals globals, TrackCatalog.TrackDef def, float fall, CarLights lights)
        {
            bool keep = TimeOfDay.SnowSunGrey;
            try
            {
                var frame = ChaseCamera.FrameOf(car.gameObject);
                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                foreach (int hour in new[] { TimeOfDay.Morning, TimeOfDay.Noon, TimeOfDay.Afternoon, TimeOfDay.Dusk })
                    foreach (bool nu in new[] { false, true })
                    {
                        TimeOfDay.SnowSunGrey = nu;
                        TimeOfDay.Apply(hour, sun);
                        NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
                        ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 3832f / 2054f, 0f, ChaseCamera.DefaultSpeedFullMps, car, frame, ChaseCamera.LiveDials(),
                                               out var eye, out var look, out var fov, out _);
                        cam.ResetProjectionMatrix();
                        cam.transform.SetPositionAndRotation(eye, look);
                        cam.fieldOfView = fov; cam.nearClipPlane = 0.3f; cam.aspect = 3832f / 2054f;
                        if (globals != null)
                        {
                            globals.adapt = ExposureAdapt.SteadyFor(eye, car, sun != null ? -sun.transform.forward : Vector3.up, globals.night, null, def, globals.dayFill);
                            globals.Apply();
                        }
                        WeatherFx.Preview(Weather.Snow, cam, 2.5f);
                        CarLights.PushGlobals();
                        SunShadows.RenderFor(cam);
                        Snow(true, fall, new Cond { level = 0.4f, heat = 0.9f, wipers = true }, lights);
                        PCLook.Trees(cam);
                        var tex = PCLook.Shot(cam, 1916, 1027);
                        string name = $"light_{TimeOfDay.At(hour).name}_{(nu ? "NEW" : "OLD")}";
                        File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
                        Object.DestroyImmediate(tex);
                        Line($"  {name}: sun {(sun != null ? sun.color * sun.intensity : Color.black)} light {Shader.GetGlobalVector("_PSXLightColor")} ambient {Shader.GetGlobalVector("_PSXSkyAmbient")}");
                    }
            }
            finally { TimeOfDay.SnowSunGrey = keep; }
        }

        /// <summary>The snow of one side of the pair. OLD is the shader before (its one global at full, as 40 s after the
        /// start line), NEW the car's own state.</summary>
        static void Snow(bool nu, float fall, Cond c, CarLights lights)
        {
            CarSnow.On = nu;
            CarSnow.Push(nu ? fall : 0f);
            Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(0f, 1f, Rain2.On && Rain2.CarGlass ? 1f : 0f, 0f));
            if (lights != null) lights.PreviewSnow(c.level, c.heat, c.wipers);
            CockpitInterior.PreviewSnow(fall, c.level, c.heat, nu);
        }

        static void Air(Transform root, float mps)
        {
            float wind = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CarLights.WindNoneMps, CarLights.WindFullMps, mps));
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var r in paint)
            {
                if (r == null) continue;
                Vector3 a = r.transform.InverseTransformDirection(-root.forward);
                r.GetPropertyBlock(block);
                block.SetVector(PaintGloss.CarWindId, new Vector4(a.x, a.y, a.z, wind));
                block.SetVector(PaintGloss.CarRunId, new Vector4(3.7f, 0f, Mathf.Lerp(CarLights.BlowRateLo, CarLights.BlowRateHi, wind), 0f));
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>The GPU cost: a camera that draws ONLY the car, 3832 x 2054, each render waited for; at the chase
        /// pose, close over the roof, and at the size of a rival 20 m ahead. OLD, NEW and no snow at all, in turns.</summary>
        static void Time(Camera cam, Transform car, float fall, Cond c, CarLights lights)
        {
            const int Layer = 31;
            var rends = car.GetComponentsInChildren<Renderer>(true);
            var keep = rends.Select(r => r.gameObject.layer).ToArray();
            var go = new GameObject("CS_TimeCam");
            var tc = go.AddComponent<Camera>();
            tc.CopyFrom(cam);
            tc.enabled = false; tc.targetTexture = null; tc.cullingMask = 1 << Layer;
            tc.clearFlags = CameraClearFlags.SolidColor; tc.backgroundColor = Color.black;
            var rt = new RenderTexture(3832, 2054, 24, RenderTextureFormat.ARGB32); rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var req = new RenderPipeline.StandardRequest { destination = rt };
            System.Action once = () =>
            {
                RenderPipeline.SubmitRenderRequest(tc, req);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                RenderTexture.active = prev;
            };
            try
            {
                foreach (var r in rends) r.gameObject.layer = Layer;
                foreach (var pose in new[] { "chase", "roof", "rival" })
                {
                    tc.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
                    if (pose == "roof")
                    {
                        Vector3 e = car.position + Vector3.up * 3.4f - car.forward * 0.6f;
                        tc.transform.SetPositionAndRotation(e, Quaternion.LookRotation(car.position + Vector3.up + car.forward * 0.4f - e, car.forward));
                        tc.ResetProjectionMatrix(); tc.fieldOfView = 55f;
                    }
                    else if (pose == "rival")
                    {
                        Vector3 e = car.position + Vector3.up * 1.8f - car.forward * 20f;
                        tc.transform.SetPositionAndRotation(e, Quaternion.LookRotation(car.position + Vector3.up * 0.7f - e));
                        tc.ResetProjectionMatrix(); tc.fieldOfView = 58f;
                    }
                    var ms = new[] { new List<double>(), new List<double>(), new List<double>() };
                    for (int round = 0; round < 10; round++)
                        for (int k = 0; k < 3; k++)
                        {
                            Snow(k == 1, fall, c, lights);
                            if (k == 2) Shader.SetGlobalVector(PaintGloss.CarDropsId, Vector4.zero);
                            once();
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            for (int n = 0; n < 24; n++) once();
                            ms[k].Add(sw.Elapsed.TotalMilliseconds / 24.0);
                        }
                    foreach (var m in ms) m.Sort();
                    Line($"TIME {pose}: the car alone at 3832 x 2054 on {SystemInfo.graphicsDeviceName}, median of 10 x 24 renders: no snow {ms[2][5]:0.000} ms, OLD {ms[0][5]:0.000}, NEW {ms[1][5]:0.000}; "
                         + $"NEW - OLD {ms[1][5] - ms[0][5]:+0.000;-0.000}, NEW - none {ms[1][5] - ms[2][5]:+0.000;-0.000} (quickest {ms[2][0]:0.000} / {ms[0][0]:0.000} / {ms[1][0]:0.000})");
                }
            }
            finally
            {
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].gameObject.layer = keep[i];
                Object.DestroyImmediate(go);
                rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(one);
            }
        }
    }
}
