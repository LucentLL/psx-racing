using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// RAIN-1214's frames, table and cost (RainRule.cs; the owner's two PC122 rain faults). Edit mode, Charlotte,
    /// the spot Rain2Shots uses. ONE process shoots OLD and NEW (the rule is a live global): for light, medium and
    /// heavy rain (precipRate 0.50 / 0.72 / 1.00), day and night, the cockpit and the chase view, standing and at
    /// 100 km/h; a strip of cockpit frames across two wipes in light rain; and, with PSX_R14_TIMING=1, the cost of
    /// NEW over OLD at the owner's size, pairs interleaved and drained. Frames in PSX_R14_OUT.
    /// The car itself stands: the glass, the wipers, the lens and the air over the body are posed as at that speed
    /// (the tools' own preview entries), so nothing here is a frame of a played game.
    /// </summary>
    public static class Rain1214Shots
    {
        static StringBuilder log;
        static string outDir;
        static int W, H;
        static readonly (string name, float rate)[] Levels = { ("light", 0.50f), ("medium", 0.72f), ("heavy", 1.00f) };
        const float Kmh100 = 27.78f;

        static string Env(string n, string d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : v; }
        static int EnvInt(string n, int d) => int.TryParse(System.Environment.GetEnvironmentVariable(n), out int v) ? v : d;
        static void Line(string s) { log.AppendLine(s); Debug.Log("[Rain1214] " + s); }

        public static void Run()
        {
            log = new StringBuilder();
            outDir = Env("PSX_R14_OUT", Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "rain1214"));
            Directory.CreateDirectory(outDir);
            W = EnvInt("PSX_R14_W", 1920); H = EnvInt("PSX_R14_H", 1080);
            Line($"RAIN1214 SHOTS {System.DateTime.Now:yyyy-MM-dd HH:mm}  Rain2.On {Rain2.On} tier {Rain2.CurrentTier} RainRule.On {RainRule.On} {W}x{H}");
            Table();
            int keepWeather = RaceHandoff.WeatherOverride;
            var keepView = ChaseCamera.Current;
            bool keepRule = RainRule.On;
            bool ok = false;
            try { ok = Capture(); }
            catch (System.Exception e) { Line("THREW " + e); }
            finally
            {
                RainRule.On = keepRule;
                LensFx.PreviewSet(null, 0f, 0f, 0f, 0f);
                Rain2Driver.PreviewClear();
                WeatherFx.PreviewClear();
                CockpitInterior.PreviewRain(0f, 0f, 0f);
                CockpitInterior.PreviewWipers(false, 0f, 0f, -1f);
                WetReflections.PreviewSet(null, -1);
                Shader.SetGlobalVector(PaintGloss.CarDropsId, Vector4.zero);
                Shader.SetGlobalFloat(PaintGloss.CarWetId, 0f);
                RaceHandoff.WeatherOverride = keepWeather;
                ChaseCamera.PreviewView(keepView);
                Line(ok ? "RAIN1214 SHOTS OK" : "RAIN1214 SHOTS FAILED");
                File.WriteAllText(Path.Combine(outDir, "r14_log.txt"), log.ToString());
            }
        }

        /// <summary>How the water on the windscreen is set, old and new, printed.</summary>
        static void Table()
        {
            Line("THE WINDSCREEN'S WATER. OLD: beads = _CabinRain (LensRain, 0..1 in 3 s, the same for every rain) x fill^2, fill = seconds since the blade / refill; film, bank, runs always on.");
            Line("rate  rainNow | OLD wipers stroke/period  refill  fill^2 before the next wipe | NEW level  wipers stroke/period  refill  beads  film  runs  bank  beads before the next wipe (standing / 100 km/h)");
            bool keep = RainRule.On;
            foreach (float rate in new[] { 0.45f, 0.50f, 0.60f, 0.72f, 0.85f, 0.90f, 1.00f })
            {
                float rn = Mathf.Lerp(0.55f, 1f, rate);
                RainRule.On = false;
                CockpitInterior.WiperTiming(rn, out float so, out float po);
                float fo = CockpitInterior.WiperFill(Mathf.Max(rn, 0.55f), 0f);
                float old = Mathf.Clamp01(po / fo); old *= old;
                RainRule.On = true;
                CockpitInterior.WiperTiming(rn, out float sn, out float pn);
                Line($"{rate:0.00}  {rn:0.000}  | {so:0.00}/{po:0.00} s  {fo:0.0} s  {old:0.00} | {RainRule.Level(rate),-6} {sn:0.00}/{pn:0.00} s  {RainRule.RefillSeconds(rate, 0f):0.0} s  " +
                     $"{RainRule.Beads(rate):0.00}  {RainRule.Film(rate):0.00}  {RainRule.Runs(rate):0.00}  {RainRule.Bank(rate):0.00}  {RainRule.BeforeWipe(rate, 0f):0.00} / {RainRule.BeforeWipe(rate, 1f):0.00}");
            }
            RainRule.On = keep;
        }

        // ---- the scene's state for one frame -------------------------------------------------------
        static Camera cam;
        static GameObject player;
        static CarController car;
        static readonly List<Renderer> paint = new List<Renderer>();
        static MaterialPropertyBlock block;

        static void SetRule(bool newLook, float rate, float level)
        {
            RainRule.On = newLook;
            float rn = Mathf.Lerp(0.55f, 1f, rate);
            Rain2.Push(rn, level);
            Shader.SetGlobalFloat(PaintGloss.CarWetId, Mathf.Max(0.6f, rate));
            // as CarLights pushes it from the live rain
            Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(newLook ? RainRule.BodyBeads(rate) : 1f, 0f, Rain2.On && Rain2.CarGlass ? 1f : 0f, 0f));
        }

        static void Air(float mps)
        {
            float wind = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CarLights.WindNoneMps, CarLights.WindFullMps, mps));
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var r in paint)
            {
                if (r == null) continue;
                Vector3 a = r.transform.InverseTransformDirection(-player.transform.forward);
                r.GetPropertyBlock(block);
                block.SetVector(PaintGloss.CarWindId, new Vector4(a.x, a.y, a.z, wind));
                block.SetVector(PaintGloss.CarRunId, new Vector4(3.7f, 0f, Mathf.Lerp(CarLights.BlowRateLo, CarLights.BlowRateHi, wind), 0f));
                r.SetPropertyBlock(block);
            }
        }

        static bool Capture()
        {
            var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
            if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out cam, out player)) { Line("no Charlotte scene"); return false; }
            var world = Object.FindAnyObjectByType<CityWorld>();
            var map = CityMap.Get();
            if (world == null || map == null) { Line("no CityWorld / city data"); return false; }
            var sun = NightLookShots.FindSun();
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            car = player.GetComponent<CarController>();
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include)) c.enabled = false;
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            RaceHandoff.WeatherOverride = (int)Weather.Rain;

            var loop = TrackCatalog.At(TrackCatalog.IndexOf("UptownLoop"));
            string routeId = loop.id == "UptownLoop" && !string.IsNullOrEmpty(loop.cityRoute) ? loop.cityRoute : "uptown";
            Vector2 start = NightLookShots.RouteStart(map, routeId, map.uptown);
            var cands = NightLookShots.Candidates(map, start, e => !e.link && !e.bridge && !e.tunnel && !e.oneway && (e.cls == 2 || e.cls == 3), 4000f);
            if (cands.Count == 0) { Line("no arterial"); return false; }
            (CityMap.Edge e, float s) spot = cands[0];
            foreach (var c in cands)
            {
                Vector2 p2 = c.e.PointAt(c.s);
                var at = new Vector3(p2.x, c.e.YAt(c.s), p2.y);
                world.EnsureRing(at, 0);
                float grade = Mathf.Abs(c.e.YAt(Mathf.Min(c.e.length, c.s + 10f)) - c.e.YAt(Mathf.Max(0f, c.s - 10f))) / 20f;
                if (StreetLights.CountWithin(at, 60f, StreetLights.Kind.Street) > 0 && grade < 0.02f) { spot = c; break; }
            }
            NightLookShots.Stand(spot.e, spot.s, out Vector3 pos, out Quaternion rot);
            world.EnsureRing(pos, 2);
            if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);
            WetReflections.TagAll();
            Physics.SyncTransforms();
            PaintGloss.Collect(player.transform, paint);
            Line($"spot '{spot.e.name}' at ({pos.x:0}, {pos.z:0}); paint renderers {paint.Count}; body '{(player.GetComponent<CarBody>() != null && player.GetComponent<CarBody>().Def != null ? player.GetComponent<CarBody>().Def.key : "?")}'");

            float keepFov = cam.fieldOfView, keepNear = cam.nearClipPlane;
            int night = TimeOfDay.Night, day = TimeOfDay.Afternoon;
            var frame = ChaseCamera.FrameOf(player);
            var dials = ChaseCamera.LiveDials();
            string only = Env("PSX_R14_ONLY", "");   // "strip", "timing", "chase", "cockpit": that part only

            foreach (int hour in new[] { day, night })
            {
                string hn = hour == night ? "night" : "day";
                Hour(hour, sun, globals);
                float water = Shader.GetGlobalFloat("_PSXWetWater");
                foreach (var (ln, rate) in Levels)
                {
                    float level = Rain2.LevelFor(true, rate, water);
                    foreach (var (sn, mps) in new[] { ("stand", 0f), ("100", Kmh100) })
                    {
                        if (only == "" || only == "chase")
                            foreach (bool nw in new[] { false, true })
                            {
                                SetRule(nw, rate, level);
                                Air(mps);
                                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, mps, 40f, player.transform, frame, dials, out var eye, out var crot, out var fov, out _);
                                cam.fieldOfView = fov; cam.nearClipPlane = keepNear;
                                LensFx.PreviewSet(cam, 1f, LensFx.DirtFor(globals != null ? globals.night : 0f, 1f), Mathf.Clamp01(mps * 3.6f / LensFx.FlowKmh), 41.3f);
                                Take($"chase_{sn}_{hn}_{ln}_{(nw ? "new" : "old")}", eye, crot, level, mps, W, H);
                                LensFx.PreviewSet(null, 0f, 0f, 0f, 0f);
                            }
                        if (only == "" || only == "cockpit")
                            foreach (bool nw in new[] { false, true })
                            {
                                SetRule(nw, rate, level);
                                float rn = Mathf.Lerp(0.55f, 1f, rate);
                                CockpitInterior.WiperTiming(rn, out float stroke, out float period);
                                // standing: the wipers parked, the screen as the rain leaves it; moving: the blade a third up
                                Cockpit($"cockpit_{sn}_{hn}_{ln}_{(nw ? "new" : "old")}", mps, mps < 1f ? -1f : stroke * 0.30f, rn, level, W, H);
                            }
                    }
                }
            }

            // the strip: light rain, 100 km/h, twelve frames across two wiper cycles, by day and at night
            if (only == "" || only == "strip")
                foreach (int hour in new[] { day, night })
                {
                    string hn = hour == night ? "night" : "day";
                    Hour(hour, sun, globals);
                    float rate = Levels[0].rate, level = Rain2.LevelFor(true, rate, Shader.GetGlobalFloat("_PSXWetWater")), rn = Mathf.Lerp(0.55f, 1f, rate);
                    foreach (bool nw in new[] { false, true })
                    {
                        SetRule(nw, rate, level);
                        CockpitInterior.WiperTiming(rn, out float stroke, out float period);
                        Line($"strip {hn} {(nw ? "new" : "old")}: stroke {stroke:0.00} s, period {period:0.00} s, a frame every {period / 6f:0.00} s");
                        for (int i = 0; i < 12; i++)
                        {
                            float into = (i % 6) * period / 6f + 0.02f;
                            Cockpit($"strip_{hn}_{(nw ? "new" : "old")}_{i:00}", Kmh100, into, rn, level, 960, 540);
                        }
                    }
                }

            if (Env("PSX_R14_TIMING", "0") == "1" && (only == "" || only == "timing"))
            {
                Hour(night, sun, globals);
                Timing(frame, dials, keepNear);
            }
            cam.fieldOfView = keepFov; cam.nearClipPlane = keepNear;
            return true;
        }

        static void Hour(int hour, Light sun, PSXGlobals globals)
        {
            TimeOfDay.Apply(hour, sun);
            if (globals != null) globals.Apply();
            var h = TimeOfDay.At(hour);
            NightGlow.PreviewAll(h.lightsOn);
            bool lit = h.lightsOn || Seasons.LightsOn(Seasons.CurrentWeather);
            foreach (var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) l.PreviewBuild(lit);
        }

        static void Take(string name, Vector3 eye, Quaternion rot, float level, float camSpeed, int w, int h)
        {
            cam.transform.SetPositionAndRotation(eye, rot);
            WeatherFx.Preview(Weather.Rain, cam, 2.5f);
            Rain2Driver.Preview(cam, Rain2.RainNow, level, camSpeed);
            CarLights.PushGlobals();
            var tex = Shoot(cam, w, h);
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Line($"  {name}.png  _PSXRainRule {Shader.GetGlobalVector("_PSXRainRule")} _PSXCarDrops {Shader.GetGlobalVector(PaintGloss.CarDropsId)} _CabinWipe {Shader.GetGlobalVector("_CabinWipe")} _CabinWipe2 {Shader.GetGlobalVector("_CabinWipe2")}");
        }

        static CockpitInterior Cabin(float mps, float into, float rain, out Vector3 pos, out Quaternion rot)
        {
            var t = player.transform;
            var box = player.GetComponent<BoxCollider>();
            var body = player.GetComponent<CarBody>();
            Vector3 c = box != null ? box.center : new Vector3(0f, 0.72f, 0.05f);
            Vector3 s = box != null ? box.size : new Vector3(1.72f, 1.0f, 4.1f);
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            var cv = Object.FindFirstObjectByType<CockpitView>();
            if (car != null) { car.currentRPM = 900f + mps * 90f; car.speedKmh = mps * 3.6f; }
            if (cv != null) cv.PreviewShow(true);
            var ci = player.GetComponentInChildren<CockpitInterior>(true);
            pos = Vector3.zero; rot = Quaternion.identity;
            if (ci == null) return null;
            ci.Refit();
            ci.Show(true, true);
            ci.HideShell(true);
            ci.SetSteer(0f, car != null ? car.maxSteerLowSpeedDeg : 34f);
            ci.Tick(0f, null);
            CockpitInterior.PreviewRain(1f, mps, 37f);
            CockpitInterior.PreviewWipers(true, rain, mps, into);
            ci.PoseWipers();
            Vector3 eye = ChaseCamera.MountOffset(ChaseCamera.View.Cockpit, c, s, body != null ? body.Def : null,
                                                  body != null ? body.LengthScale : 1f, body != null ? body.BodyLift : 0f, false);
            pos = t.TransformPoint(eye);
            rot = t.rotation * Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit) + CockpitLook.DownFor(0f), 0f, 0f);
            cam.fieldOfView = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 58f, 0f, 1f, 16f / 9f);
            cam.nearClipPlane = CockpitInterior.NearClipFor(ci.Current.scale, 0f);
            return ci;
        }

        static void CabinOff(CockpitInterior ci)
        {
            ci.HideShell(false);
            ci.Show(false, false);
            var cv = Object.FindFirstObjectByType<CockpitView>();
            if (cv != null) cv.PreviewShow(false);
            if (car != null) car.speedKmh = 0f;
            DriveSide.Override = null;
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
        }

        static void Cockpit(string name, float mps, float into, float rain, float level, int w, int h)
        {
            DriveSide.Override = false;
            var ci = Cabin(mps, into, rain, out Vector3 pos, out Quaternion rot);
            if (ci == null) { Line("  no CockpitInterior on the player: " + name + " skipped"); return; }
            cam.transform.SetPositionAndRotation(pos, rot);
            ci.PreviewDoorMirrors(cam);
            ci.HideShell(true);
            Take(name, pos, rot, level, mps, w, h);
            CabinOff(ci);
        }

        // ---- rendering (Rain2Shots') ---------------------------------------------------------------
        static void Submit(Camera cam, RenderTexture rt)
        {
            var request = new RenderPipeline.StandardRequest { destination = rt };
            StreetLights.Push(cam.transform.position, cam.transform.forward);
            PSXTexDecode.StampAll();
            RenderPipeline.SubmitRenderRequest(cam, request);
        }

        static Texture2D Shoot(Camera cam, int w, int h)
        {
            WetReflections.PreviewSet(cam, 1);
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            Submit(cam, rt);
            var shown = PSXScreenshotTool.Dithered(rt);
            var prev = RenderTexture.active;
            RenderTexture.active = shown;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            if (shown != rt) { shown.Release(); Object.DestroyImmediate(shown); }
            rt.Release();
            Object.DestroyImmediate(rt);
            return tex;
        }

        static void Drain(RenderTexture rt, Texture2D one)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            one.Apply();
            RenderTexture.active = prev;
        }

        static double Median(List<double> v)
        {
            v.Sort();
            return v.Count == 0 ? 0.0 : (v.Count & 1) == 1 ? v[v.Count / 2] : 0.5 * (v[v.Count / 2 - 1] + v[v.Count / 2]);
        }

        /// <summary>NEW over OLD: n pairs, A-B / B-A alternating, every render drained; medians of each side, the
        /// median of the paired differences and its quartiles (Rain2Shots.Alternate's method).</summary>
        static void Row(string what, int w, int h, int n, System.Action<bool> set)
        {
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            WetReflections.PreviewSet(cam, 1);
            for (int i = 0; i < 8; i++) { set((i & 1) == 1); Submit(cam, rt); Drain(rt, one); }
            var offs = new List<double>(); var ons = new List<double>(); var diffs = new List<double>();
            var sw = new System.Diagnostics.Stopwatch();
            double Once(bool on)
            {
                set(on);
                sw.Restart();
                Submit(cam, rt);
                Drain(rt, one);
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds;
            }
            for (int i = 0; i < n; i++)
            {
                double a, b;
                if ((i & 1) == 0) { a = Once(false); b = Once(true); }
                else { b = Once(true); a = Once(false); }
                offs.Add(a); ons.Add(b); diffs.Add(b - a);
            }
            Object.DestroyImmediate(one);
            rt.Release();
            Object.DestroyImmediate(rt);
            diffs.Sort();
            double Q(double f) => diffs[Mathf.Clamp((int)System.Math.Round(f * (diffs.Count - 1)), 0, diffs.Count - 1)];
            double off = Median(offs), on2 = Median(ons), cost = Median(diffs);
            Line($"  {what}: OLD {off:0.00}  NEW {on2:0.00}  NEW - OLD {cost:+0.00;-0.00} ms = {(off > 0 ? 100.0 * cost / off : 0):+0.0;-0.0} % (paired median; quartiles {Q(0.25):+0.00;-0.00} .. {Q(0.75):+0.00;-0.00})");
        }

        static void Timing(ChaseCamera.CarFrame frame, ChaseCamera.HudDials dials, float keepNear)
        {
            int tw = EnvInt("PSX_R14_TW", 3832), th = EnvInt("PSX_R14_TH", 2054), n = EnvInt("PSX_R14_TN", 60);
            Line($"TIMING at {tw}x{th}, night, {n} pairs a row (OLD-NEW / NEW-OLD alternating), every render drained, ms a render in the editor. GPU {SystemInfo.graphicsDeviceName}");
            float water = Shader.GetGlobalFloat("_PSXWetWater");
            foreach (var (ln, rate) in new[] { Levels[2], Levels[0] })
            {
                float level = Rain2.LevelFor(true, rate, water), rn = Mathf.Lerp(0.55f, 1f, rate);
                // the chase view at 100 km/h, the lens on
                SetRule(true, rate, level);
                Air(Kmh100);
                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, Kmh100, 40f, player.transform, frame, dials, out var eye, out var crot, out var fov, out _);
                cam.fieldOfView = fov; cam.nearClipPlane = keepNear;
                cam.transform.SetPositionAndRotation(eye, crot);
                WeatherFx.Preview(Weather.Rain, cam, 2.5f);
                Rain2Driver.Preview(cam, rn, level, Kmh100);
                CarLights.PushGlobals();
                LensFx.PreviewSet(cam, 1f, LensFx.DirtFor(1f, 1f), Mathf.Clamp01(Kmh100 * 3.6f / LensFx.FlowKmh), 41.3f);
                Row($"chase 100 km/h {ln}, NULL (OLD both sides: the floor)", tw, th, n, on => SetRule(false, rate, level));
                Row($"chase 100 km/h {ln}", tw, th, n, on => SetRule(on, rate, level));
                LensFx.PreviewSet(null, 0f, 0f, 0f, 0f);
                foreach (var (sn, mps) in new[] { ("100 km/h", Kmh100), ("standing", 0f) })
                {
                    DriveSide.Override = false;
                    SetRule(true, rate, level);
                    var ci = Cabin(mps, mps < 1f ? -1f : 0.4f, rn, out Vector3 pos, out Quaternion rot);
                    if (ci == null) { Line("  no cabin"); break; }
                    cam.transform.SetPositionAndRotation(pos, rot);
                    WeatherFx.Preview(Weather.Rain, cam, 2.5f);
                    Rain2Driver.Preview(cam, rn, level, mps);
                    CarLights.PushGlobals();
                    Row($"cockpit {sn} {ln}", tw, th, n, on =>
                    {
                        SetRule(on, rate, level);
                        CockpitInterior.WiperTiming(rn, out float st, out _);
                        CockpitInterior.PreviewWipers(true, rn, mps, mps < 1f ? -1f : st * 0.30f);
                    });
                    CabinOff(ci);
                }
            }
        }
    }
}
