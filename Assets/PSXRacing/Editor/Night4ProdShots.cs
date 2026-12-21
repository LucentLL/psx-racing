using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// NIGHT 4 TO PRODUCTION (round 3, 12-07; the Afterdark study's step 2): the EDIT-MODE proof. Charlotte opened as
    /// the PC build has it (run with PSX_PROFILE=PC, PSX_HD=1), night, the player's car on the road, every frame through
    /// PSXScreenshotTool.ShotAs (PSX/Blit, the film grade). No play mode, no sound. The parts (PSX_N4P_PARTS):
    ///   load     - at each place, what the city's load now does (StreetLights.N4PrepareNow): every field lamp's view and
    ///              every PSXLit material's mean, ms; then NIGHT 4 switched on with every view known (round 3) against
    ///              switched on with none known (PC68's hitch), ms; the splat's GPU ms with and without the penumbra
    ///   shots    - the place's chase pose, night clear and night rain, modes old (NIGHT 4 off) | n5 (NIGHT 4 as night5
    ///              left it: no penumbra, the per-texel facade and atlas reads) | new (this round)
    ///   leak     - PerfTour's leak probes in edit mode: a lamp's light behind a building and a wall (the lamp soloed),
    ///              the car's beams past a Jersey and a wall (and the airborne car, 0.45 m up), the patch's frame luma
    ///              (the PNG; the python reads the box at the logged pixel) and the light term read back
    ///   approach - a road patch under a lamp from 1 km to 30 m, and the road ahead of an oncoming car, old and new
    ///   cost     - the frame's GPU+CPU ms, old against new interleaved, at the shot size and twice it each way
    ///   rock     - a stage's rock face against the car's beams (PSX_N4P_STAGE, default ChimneyRock)
    ///   -executeMethod PSXRacing.EditorTools.Night4ProdShots.Run
    ///   PSX_N4P_PLACES = id~E~edge~s~fx~fz;...   PSX_N4P_MODES = old,n5,new   PSX_N4P_WEATHERS = clear,rain
    ///   PSX_N4P_LEAK = name~lat~lon~kind[~RoadNameHas];...   PSX_N4P_APPROACH = name~E~edge~s~fx~fz[~car]
    /// Output: Screenshots/night4prod/*.png and night4prod_log.txt (PATCH lines: file, pixel x y from the top-left).
    /// </summary>
    public static class Night4ProdShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static StringBuilder log;
        static string logPath;
        static int W = 3832, H = 2054;

        static void Flush()
        {
            try { if (logPath != null) File.WriteAllText(logPath, log.ToString()); } catch (System.Exception) { }
        }
        static float F(string s) => float.Parse(s, Ci);
        static string V(Vector3 p) => string.Format(Ci, "({0:0.0} {1:0.00} {2:0.0})", p.x, p.y, p.z);
        static string Env(string k, string d) => System.Environment.GetEnvironmentVariable(k) ?? d;

        static void SetMode(string m)
        {
            // old: NIGHT 4 off; n5: on as night5 left it (its paint cap, no penumbra, per-texel facade and atlas reads, the
            // airborne fan); new: this round's
            StreetLights.Night4 = m != "old";
            StreetLights.N4Penumbra = m == "new" || m == "pen";
            StreetLights.N4CellMeans = m == "new" || m == "cells";
            StreetLights.N4FanGround = m == "new" || m == "fan";
            StreetLights.N4TouchNow();
        }

        static Camera cam; static Light sun; static GameObject player; static CarController car; static CarLights cl;
        static CityWorld world; static CityMap map; static ChaseCamera chase;

        public static void Run()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "night4prod");
            Directory.CreateDirectory(dir);
            log = new StringBuilder("NIGHT4PROD " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            logPath = Path.Combine(dir, "night4prod_log.txt");
            int code = 0;
            bool n40 = StreetLights.Night4, pen0 = StreetLights.N4Penumbra, cel0 = StreetLights.N4CellMeans, fan0 = StreetLights.N4FanGround;
            bool async0 = CarLights.OccAsync;
            try
            {
                var parts = new HashSet<string>(Env("PSX_N4P_PARTS", "load,shots,leak,approach,cost").Split(','));
                H = int.Parse(Env("PSX_N4P_H", "2054"), Ci); W = int.Parse(Env("PSX_N4P_W", "3832"), Ci);
                log.Append($"profile PC {PlatformProfile.PC} HD want {TextureHD.Want} parts {string.Join(",", parts)} preload {StreetLights.N4Preload} tight {StreetLights.N4Tight} paintkeep {StreetLights.N4PaintKeep}\n");
                if (parts.Contains("rock") && parts.Count == 1) { Rock(dir); log.Append("NIGHT4PROD OK\n"); }
                else RunCity(dir, parts);
            }
            catch (System.Exception ex) { log.Append("NIGHT4PROD FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                StreetLights.Night4 = n40; StreetLights.N4Penumbra = pen0; StreetLights.N4CellMeans = cel0; StreetLights.N4FanGround = fan0;
                StreetLights.N4SoloAt = new Vector3(float.NaN, 0f, 0f);
                CarLights.OccAsync = async0; CarLights.ToolOccSnap = false; CarLights.ToolPoolOnly = false; StreetLights.N4ToolEdit = false;
                PSXScreenshotTool.HeightOverride = 0; PSXScreenshotTool.AspectOverride = 0f;
                WetReflections.PreviewSet(null, -1);
                Rain2Driver.PreviewClear();
                File.WriteAllText(logPath, log.ToString());
                Debug.Log("[Night4Prod]\n" + log);
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void RunCity(string dir, HashSet<string> parts)
        {
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out cam, out player)) throw new System.Exception("Charlotte did not open");
                Setup();
                string places = Env("PSX_N4P_PLACES", "square~E~6258~101.1~0.76~0.65;elizB~E~687~46.2~0.75~-0.66;wtradeB~E~6691~20.0~0.97~-0.25;myers~E~4563~230.7~-0.41~-0.91");
                string[] modes = Env("PSX_N4P_MODES", "old,n5,new").Split(',');
                string[] weathers = Env("PSX_N4P_WEATHERS", "clear,rain").Split(',');
                bool first = true;
                foreach (var spec in places.Split(';'))
                {
                    if (!parts.Contains("shots") && !parts.Contains("load") && !parts.Contains("cost") && !parts.Contains("cost3")) break;
                    var f = spec.Trim().Split('~');
                    if (f.Length < 6) continue;
                    string id = f[0];
                    if (!Place(f, out var pos, out var rot, out var t3)) { log.Append(id + ": no place\n"); continue; }
                    var pose = ChasePose(pos, rot, t3);
                    Night(false);
                    StreetLights.Push(pose.eye, pose.r * Vector3.forward);
                    // THE LOAD: what CityWorld's first look does now (every lamp standing, every material's means)
                    SetMode("old");
                    if (parts.Contains("load") && first) Try("load", () => Load(id, pos, pose));
                    else log.Append("  prepare: " + StreetLights.N4PrepareNow(true, true) + "\n");
                    first = false;
                    if (parts.Contains("shots")) Try("shots " + id, () => Shots(id, pose, modes, weathers));
                    if (parts.Contains("cost") && id == Env("PSX_N4P_COSTAT", "square")) Try("cost", () => Cost(pose));
                    if (parts.Contains("cost3") && id == Env("PSX_N4P_COSTAT", "square"))
                        foreach (var wx in weathers) Try("cost3 " + wx, () => Cost3(pose, wx));
                    Flush();
                    world.DropAll();
                }
                if (parts.Contains("leak")) Try("leak", Leak);
                if (parts.Contains("approach")) Try("approach", Approach);
                if (parts.Contains("approach2")) Try("approach2", Approach2);
                if (parts.Contains("rock")) Try("rock", () => Rock(dir));
                log.Append(fails == 0 ? "NIGHT4PROD OK\n" : "NIGHT4PROD PARTS FAILED " + fails + "\n");
            }
        }

        static int fails;
        /// <summary>One part; a failure is logged and the next part runs.</summary>
        static void Try(string what, System.Action a)
        {
            try { a(); }
            catch (System.Exception ex) { fails++; log.Append("PART " + what + " FAILED " + ex + "\n"); Debug.LogException(ex); SetMode("old"); }
            Flush();
        }

        static void Setup()
        {
            Size(H);
            TexturePrefs.Enhanced = true;
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
            world = Object.FindAnyObjectByType<CityWorld>();
            map = CityMap.Get();
            if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
            // CityWorld.Active as play has it (its OnEnable does not run in edit mode): NIGHT 4's sky and means follow it
            typeof(CityWorld).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(world, null);
            sun = NightLookShots.FindSun();
            car = player.GetComponent<CarController>();
            cl = player.GetComponentInChildren<CarLights>(true);
            if (cl != null && cl.car == null) cl.car = car;
            chase = cam.GetComponent<ChaseCamera>() ?? Object.FindAnyObjectByType<ChaseCamera>();
            // the car's fan cast and collected on each push, its reaches whole (no frames pass in edit mode)
            CarLights.OccAsync = false; CarLights.ToolOccSnap = true;
            // (fix round) NIGHT 4's views and means found in edit mode as play finds them - only while it is on (a switch
            // measures the materials then, as the game's does)
            StreetLights.N4ToolEdit = true;
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 1500f);
            log.Append($"CityWorld.Active {(CityWorld.Active != null)} car lights {(cl != null)} far {cam.farClipPlane:0}\n");
        }

        static void Size(int h)
        {
            PSXScreenshotTool.HeightOverride = h;
            PSXScreenshotTool.AspectOverride = W / (float)H;
        }

        static bool Place(string[] f, out Vector3 pos, out Quaternion rot, out Vector3 t3)
        {
            pos = default; rot = Quaternion.identity; t3 = Vector3.forward;
            int en = int.Parse(f[2], Ci);
            if (en < 0 || en >= map.edges.Length) return false;
            var ed = map.edges[en];
            float s0 = F(f[3]);
            var q = ed.PointAt(s0); var tt = ed.TangentAt(s0);
            var toward = q + new Vector2(F(f[4]), F(f[5])) * 20f;
            if (Vector2.Dot(tt, toward - q) < 0f) tt = -tt;
            t3 = new Vector3(tt.x, 0f, tt.y).normalized;
            var right = Vector3.Cross(Vector3.up, t3).normalized;
            pos = new Vector3(q.x, ed.YAt(s0), q.y) + right * Mathf.Clamp(ed.width * 0.25f, 1.6f, 5.5f);
            world.EnsureRing(pos, 1);
            if (Physics.Raycast(pos + Vector3.up * 2.5f, Vector3.down, out var hit, 8f)) pos = hit.point;
            pos += Vector3.up * 0.45f;
            rot = Quaternion.LookRotation(t3);
            if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);
            log.Append(string.Format(Ci, "{0}\tedge e{1} '{2}' s {3:0.0}\tcar {4} fwd ({5:0.00}, {6:0.00})\n", f[0], en, ed.name, s0, V(pos), t3.x, t3.z));
            return true;
        }

        static (Vector3 eye, Quaternion r, float fov) ChasePose(Vector3 pos, Quaternion rot, Vector3 t3)
        {
            try
            {
                System.Enum.TryParse("Chase", true, out ChaseCamera.View view);
                ChaseCamera.SteadyPose(view, W / (float)H, 0f, chase != null ? chase.speedFullMps : 50f, player.transform,
                                       ChaseCamera.FrameOf(player), ChaseCamera.LiveDials(), out Vector3 cp, out Quaternion cr, out float vf, out _);
                return (cp, cr, vf);
            }
            catch (System.Exception ex)
            {
                log.Append("chase pose fallback: " + ex.Message + "\n");
                Vector3 eye0 = pos - t3 * 6.5f + Vector3.up * 2.3f;
                return (eye0, Quaternion.LookRotation(pos + Vector3.up * 0.8f + t3 * 12f - eye0), cam.fieldOfView);
            }
        }

        /// <summary>Night, clear or rain, the city's lamps lit, the car's lamps on.</summary>
        static void Night(bool rain)
        {
            int hour = TimeOfDay.Night;
            RaceHandoff.CalendarDay = 320;
            RaceHandoff.WeatherOverride = (int)(rain ? Weather.Rain : Weather.Clear);
            TimeOfDay.Apply(hour, sun);
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
            foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(true);
            WetReflections.PreviewSet(rain ? cam : null, rain ? 1 : 0);
            if (rain) Rain2Driver.Preview(cam, 1f, 1f); else Rain2Driver.PreviewClear();
        }

        static void PushAll(Vector3 eye, Quaternion r)
        {
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            // twice: a switch re-gathers and splats on the first, the car's fan is cast and collected on each
            StreetLights.Push(eye, r * Vector3.forward);
            CarLights.PushGlobals();
            StreetLights.Push(eye, r * Vector3.forward);
            CarLights.PushGlobals();
        }

        static void Shot(string name, Vector3 eye, Quaternion r, float fov)
        {
            float f0 = cam.fieldOfView;
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(eye, r);
            PushAll(eye, r);
            PSXScreenshotTool.ShotAs(cam, "night4prod/" + name, eye, r);
            cam.fieldOfView = f0;
        }

        /// <summary>The patch's pixel in the PNG (x right, y down from the top), or (-1, -1) off the frame.</summary>
        static Vector2 Pixel(Vector3 eye, Quaternion r, float fov, Vector3 p)
        {
            float f0 = cam.fieldOfView;
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(eye, r);
            cam.aspect = W / (float)H;
            var sp = cam.WorldToViewportPoint(p);
            cam.fieldOfView = f0;
            cam.ResetAspect();
            int h = PSXScreenshotTool.HeightOverride, w = Mathf.RoundToInt(h * (W / (float)H)) & ~1;
            if (sp.z <= 0f || sp.x < 0.01f || sp.x > 0.99f || sp.y < 0.01f || sp.y > 0.99f) return new Vector2(-1f, -1f);
            return new Vector2(sp.x * w, (1f - sp.y) * h);
        }

        static void Patch(string file, Vector3 eye, Quaternion r, float fov, Vector3 p, string extra)
        {
            var px = Pixel(eye, r, fov, p);
            log.Append(string.Format(Ci, "PATCH\t{0}\t{1:0}\t{2:0}\t{3}\n", file, px.x, px.y, extra));
        }

        // ------------------------------------------------------------------
        //  THE LOAD AND THE SWITCH
        // ------------------------------------------------------------------
        static void Load(string id, Vector3 pos, (Vector3 eye, Quaternion r, float fov) pose)
        {
            // (1) the load with NIGHT 4 ON (fix round: only then; OFF finds nothing): the spawn ring's lamps and every
            // material, at once
            StreetLights.N4ForgetViews();
            log.Append("  LOAD ring 1, NIGHT 4 on at the load (the spawn's 3 x 3 tiles, as CityWorld.Start stands them): " + StreetLights.N4PrepareNow(true, true) + "\n");
            // (2) a bigger ring (5 x 5): the per-lamp cost, for the PC's whole ring
            world.EnsureRing(pos, 2);
            Night(false);
            StreetLights.Push(pose.eye, pose.r * Vector3.forward);
            StreetLights.N4ForgetViews();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string r2 = StreetLights.N4PrepareNow(true, false);
            log.Append(string.Format(Ci, "  LOAD ring 2 (5 x 5 tiles): {0} | per lamp {1:0.000} ms\n", r2, sw.Elapsed.TotalMilliseconds / Mathf.Max(1, StreetLights.N4SyncLamps)));
            // (3) THE SWITCH mid-drive, as the LAB row does it: (a) PC68's - NIGHT 4 on with no view known (every lamp
            // found in that frame); (b) round 3's - every view known from the load: the frame re-gathers and splats only
            for (int rep = 0; rep < 3; rep++)
            {
                SetMode("old"); PushAll(pose.eye, pose.r);
                StreetLights.N4ForgetViews();
                SetMode("new");
                sw.Restart();
                StreetLights.Push(pose.eye, pose.r * Vector3.forward);   // (N4ToolEdit on: the views found in this push, as play's switch does)
                Drain();
                double tOld = sw.Elapsed.TotalMilliseconds; int found = StreetLights.N4SyncLamps;
                SetMode("old"); PushAll(pose.eye, pose.r);
                SetMode("new");
                sw.Restart();
                StreetLights.Push(pose.eye, pose.r * Vector3.forward);
                Drain();
                double tNew = sw.Elapsed.TotalMilliseconds;
                log.Append(string.Format(Ci, "  SWITCH ON rep {0}: the row OFF at the load, first flip (no view known: PC68's, still the case) {1:0.0} ms ({2} lamps found in the frame) | a flip with the views known (ON at the load, or on before in this city) {3:0.0} ms ({4} unknown)\n",
                                         rep, tOld, found, tNew, StreetLights.N4Unknown()));
            }
            // (4) the splat's GPU time, penumbra off and on (paid only when a lamp changes: a tile in or out)
            SetMode("new");
            PushAll(pose.eye, pose.r);
            foreach (var pm in new[] { "n5pen", "pen", "n5pen", "pen" })
            {
                StreetLights.N4Penumbra = pm == "pen";
                StreetLights.N4ToolResplat(); Drain();
                sw.Restart();
                for (int i = 0; i < 20; i++) StreetLights.N4ToolResplat();
                Drain();
                log.Append(string.Format(Ci, "  SPLAT {0}: {1:0.00} ms a splat (20 splats + a drain; {2} lamps)\n", pm == "pen" ? "penumbra" : "no penumbra", sw.Elapsed.TotalMilliseconds / 20.0, StreetLights.N3Lamps));
            }
            SetMode("old");
            world.DropAll();
            world.EnsureRing(pos, 1);
            Night(false);
            StreetLights.Push(pose.eye, pose.r * Vector3.forward);
            log.Append("  prepare again (ring 1): " + StreetLights.N4PrepareNow(true, true) + "\n");
            Flush();
        }

        static Texture2D drainTex;
        static RenderTexture drainRT;
        static void Drain()
        {
            if (drainTex == null) { drainTex = new Texture2D(1, 1, TextureFormat.RGBA32, false); drainRT = new RenderTexture(4, 4, 0); drainRT.Create(); }
            Graphics.Blit(Texture2D.blackTexture, drainRT);
            var prev = RenderTexture.active;
            RenderTexture.active = drainRT;
            drainTex.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            drainTex.Apply();
            RenderTexture.active = prev;
        }

        // ------------------------------------------------------------------
        //  THE PLACES' PICTURES
        // ------------------------------------------------------------------
        static void Shots(string id, (Vector3 eye, Quaternion r, float fov) p, string[] modes, string[] weathers)
        {
            Size(H);
            foreach (var wn in weathers)
            {
                bool rain = wn.Contains("rain");
                cam.transform.SetPositionAndRotation(p.eye, p.r);   // (the rain's ground preview is set for this camera)
                Night(rain);
                foreach (var m in modes)
                {
                    SetMode(m);
                    Shot($"{id}_{wn}_{m}", p.eye, p.r, p.fov);
                    log.Append(string.Format(Ci, "    {0}_{1}_{2}: field lamps {3} wet {4:0.00} night {5:0.00} _PSXNight4 {6}\n", id, wn, m, StreetLights.N3Lamps,
                                             Shader.GetGlobalFloat("_PSXWetness"), Shader.GetGlobalFloat("_PSXNight"), Shader.GetGlobalVector("_PSXNight4")));
                }
            }
            SetMode("old");
            Rain2Driver.PreviewClear();
            WetReflections.PreviewSet(null, 0);
        }

        // ------------------------------------------------------------------
        //  THE COST: old against new, interleaved blocks of renders, drained
        // ------------------------------------------------------------------
        static void Cost((Vector3 eye, Quaternion r, float fov) p)
        {
            Night(false);
            float f0 = cam.fieldOfView;
            cam.fieldOfView = p.fov;
            cam.transform.SetPositionAndRotation(p.eye, p.r);
            SunShadows.HoldSky = true;
            foreach (int scale in new[] { 1, 2 })
            {
                int tw = W * scale, th = H * scale;
                var rt = new RenderTexture(tw, th, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
                rt.Create();
                var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                void Submit()
                {
                    CarLights.PushGlobals();
                    StreetLights.Push(cam.transform.position, cam.transform.forward);
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                }
                void DrainRT()
                {
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                    one.Apply();
                    RenderTexture.active = prev;
                }
                double Block(string m, int n)
                {
                    SetMode(m);
                    PushAll(p.eye, p.r);
                    Submit(); DrainRT();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < n; i++) Submit();
                    DrainRT();
                    return sw.Elapsed.TotalMilliseconds / n;
                }
                const int K = 15, N = 8;
                var dOld = new List<double>(); var dNew = new List<double>(); var diffs = new List<double>();
                for (int k = 0; k < K; k++)
                {
                    double a = Block("old", N), b = Block("new", N), c = Block("old", N);
                    dOld.Add(0.5 * (a + c)); dNew.Add(b); diffs.Add(b - 0.5 * (a + c));
                }
                dOld.Sort(); dNew.Sort(); diffs.Sort();
                double mean = 0, sd = 0; foreach (var d in diffs) mean += d; mean /= diffs.Count;
                foreach (var d in diffs) sd += (d - mean) * (d - mean); sd = System.Math.Sqrt(sd / (diffs.Count - 1));
                log.Append(string.Format(Ci, "  COST night clear {0}x{1}: OLD median {2:0.000} ms, NEW median {3:0.000} ms, diff median {4:+0.000;-0.000} ms (mean {5:+0.000;-0.000}, sd {6:0.000}, se {7:0.000}; {8} x {9} renders, EDITOR, GPU drained)\n",
                                         tw, th, dOld[K / 2], dNew[K / 2], diffs[K / 2], mean, sd, sd / System.Math.Sqrt(K), K, N));
                Object.DestroyImmediate(one);
                rt.Release(); Object.DestroyImmediate(rt);
                Flush();
            }
            SunShadows.HoldSky = false;
            cam.fieldOfView = f0;
            SetMode("old");
        }

        // ------------------------------------------------------------------
        //  THE GPU'S SHARE BY CLONES (round 1's method, NightR1Shots.TimeRowsV3): every PSX/Lit renderer in view
        //  drawn M times in place (identical depth, LEqual: each pixel it shows shaded M times), frames of old and
        //  new interleaved, drained; the difference / M is NIGHT 4's pixel cost a frame. The car's fan is cast on
        //  the job threads as in play (not waited for in each render).
        // ------------------------------------------------------------------
        static void Cost3((Vector3 eye, Quaternion r, float fov) p, string wx)
        {
            const int M = 8, K = 16;
            Night(wx == "rain");
            float f0 = cam.fieldOfView;
            cam.fieldOfView = p.fov;
            cam.transform.SetPositionAndRotation(p.eye, p.r);
            cam.aspect = W / (float)H;
            CarLights.ToolOccSnap = false; CarLights.OccAsync = true;
            var lit = Shader.Find("PSX/Lit");
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            var clones = new List<GameObject>();
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            void DrainRT()
            {
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                one.Apply();
                RenderTexture.active = prev;
            }
            string modeNow = "";
            double Frame(string m)
            {
                if (m != modeNow) { SetMode(m); modeNow = m; PushAll(p.eye, p.r); }
                CarLights.PushGlobals();
                StreetLights.Push(cam.transform.position, cam.transform.forward);
                RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                DrainRT();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 6; i++)
                {
                    CarLights.PushGlobals();
                    StreetLights.Push(cam.transform.position, cam.transform.forward);
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                }
                DrainRT();
                return sw.Elapsed.TotalMilliseconds / 6;
            }
            SunShadows.HoldSky = true;
            bool async0 = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                double plain = 0; for (int i = 0; i < 3; i++) plain += Frame("old"); plain /= 3;
                int nr = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy || r.gameObject.name == "N4CostClone" || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                    bool any = false;
                    foreach (var mt in r.sharedMaterials) if (mt != null && mt.shader == lit) { any = true; break; }
                    var mf = r.GetComponent<MeshFilter>();
                    if (!any || mf == null || mf.sharedMesh == null) continue;
                    nr++;
                    MaterialPropertyBlock pb = null;
                    if (r.HasPropertyBlock()) { pb = new MaterialPropertyBlock(); r.GetPropertyBlock(pb); }
                    for (int k = 1; k < M; k++)
                    {
                        var go = new GameObject("N4CostClone") { hideFlags = HideFlags.DontSave };
                        go.layer = r.gameObject.layer;
                        go.transform.SetParent(r.transform, false);
                        go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                        var r2 = go.AddComponent<MeshRenderer>();
                        r2.sharedMaterials = r.sharedMaterials;
                        r2.renderingLayerMask = r.renderingLayerMask;
                        RendererBits.Copy(r, r2);
                        r2.shadowCastingMode = ShadowCastingMode.Off;
                        r2.receiveShadows = r.receiveShadows;
                        if (pb != null) r2.SetPropertyBlock(pb);
                        clones.Add(go);
                    }
                }
                double amped = 0; for (int i = 0; i < 3; i++) amped += Frame("old"); amped /= 3;
                log.Append(string.Format(Ci, "  COST3 night {0} {1}x{2}: {3} PSX/Lit renderers in view, {4} clones (x{5}); OLD frame {6:0.000} ms plain, {7:0.000} ms cloned\n",
                                         wx, W, H, nr, clones.Count, M, plain, amped));
                Flush();
                var dOld = new List<double>(); var dNew = new List<double>(); var diffs = new List<double>();
                Frame("old"); Frame("new");
                for (int k = 0; k < K; k++)
                {
                    double a = Frame("old"), b = Frame("new"), c = Frame("old");
                    dOld.Add(0.5 * (a + c)); dNew.Add(b); diffs.Add(b - 0.5 * (a + c));
                }
                dOld.Sort(); dNew.Sort(); diffs.Sort();
                double sd = 0, mean = 0; foreach (var d in diffs) mean += d; mean /= diffs.Count;
                foreach (var d in diffs) sd += (d - mean) * (d - mean); sd = System.Math.Sqrt(sd / (diffs.Count - 1));
                double se = sd / System.Math.Sqrt(K);
                log.Append(string.Format(Ci, "  COST3 night {0}: OLD frame median {1:0.000} ms, NEW {2:0.000} ms, diff median {3:+0.000;-0.000} ms (mean {4:+0.000;-0.000}, se {5:0.000}); PER FRAME (/ {6}): median {7:+0.0000;-0.0000} ms, mean {8:+0.0000;-0.0000}, se {9:0.0000} ({10} triples, EDITOR)\n",
                                         wx, dOld[K / 2], dNew[K / 2], diffs[K / 2], mean, se, M, diffs[K / 2] / M, mean / M, se / M, K));
                Flush();
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async0;
                foreach (var go in clones) if (go != null) Object.DestroyImmediate(go);
                SunShadows.HoldSky = false;
                Object.DestroyImmediate(one);
                rt.Release(); Object.DestroyImmediate(rt);
                cam.fieldOfView = f0; cam.ResetAspect();
                CarLights.ToolOccSnap = true; CarLights.OccAsync = false;
                SetMode("old");
            }
        }

        // ------------------------------------------------------------------
        //  THE LEAK PROBES (PerfTour.Night4.cs's, in edit mode)
        // ------------------------------------------------------------------
        static readonly List<Vector3> heads = new List<Vector3>();

        static string BlockerKind(RaycastHit h)
        {
            if (h.collider == null) return "-";
            string n = h.collider.name;
            if (n.StartsWith("Buildings")) return "building";
            if (n.StartsWith("Barriers") || n.StartsWith("Guardrail")) return "wall";
            if (n.StartsWith("Structure")) return "deck";
            if (n.StartsWith("Roads") && h.normal.y < -0.3f) return "deck";
            return "other:" + n;
        }
        static bool KindMatches(string want, string got)
        {
            if (want == "any" || want == "rock") return got != "-";
            if (want == "barrier") return got == "wall";
            return got == want;
        }
        static bool FirstSolid(Vector3 a, Vector3 b, out RaycastHit hit)
        {
            hit = default;
            var d = b - a; float len = d.magnitude;
            if (len < 0.05f) return false;
            var hits = Physics.RaycastAll(a, d / len, len, StreetLights.N4Mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; bool any = false;
            foreach (var h in hits)
            {
                if (h.distance >= best || h.collider == null) continue;
                var bb = h.collider.bounds;
                if (Mathf.Max(bb.size.x, bb.size.z) < StreetLights.N4ThinM) continue;
                best = h.distance; hit = h; any = true;
            }
            return any;
        }
        static bool GroundAt(Vector3 p, float fromY, out RaycastHit g)
            => Physics.Raycast(new Vector3(p.x, fromY, p.z), Vector3.down, out g, 40f, StreetLights.N4Mask, QueryTriggerInteraction.Ignore) && g.normal.y > 0.8f;
        static Vector3 Ground(Vector3 p)
            => Physics.Raycast(new Vector3(p.x, p.y + 60f, p.z), Vector3.down, out var g, 200f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? g.point : p;
        static Vector3 EyeFor(Vector3 p, Vector3 src)
        {
            var away = new Vector3(p.x - src.x, 0f, p.z - src.z);
            if (away.sqrMagnitude < 1e-4f) away = Vector3.forward;
            away.Normalize();
            foreach (float turn in new[] { 0f, 50f, -50f, 100f, -100f, 150f, -150f })
            {
                var dir = Quaternion.Euler(0f, turn, 0f) * away;
                var eye = p + dir * 6f + Vector3.up * 4.5f;
                if (!Physics.Linecast(eye, p + Vector3.up * 0.1f, StreetLights.N4Mask, QueryTriggerInteraction.Ignore)) return eye;
            }
            return p + Vector3.up * 8f + away * 0.5f;
        }

        static void Leak()
        {
            Size(1027);
            string specs = Env("PSX_N4P_LEAK", "bld~35.2272~-80.8431~lamp-building;lwall~35.2272~-80.8431~lamp-wall;med~35.2330~-80.8565~car-barrier~I-77;cwall~35.2290~-80.8600~car-wall~I-77");
            foreach (var spec in specs.Split(';'))
            {
                var f = spec.Split('~');
                if (f.Length < 4) continue;
                // name~lat~lon~kind[~road] or name~W~x~z~kind[~road] (world plan metres)
                Vector2 at2;
                if (f[1] == "W") { at2 = new Vector2(F(f[2]), F(f[3])); f = new[] { f[0], "0", "0" }.Concat(f.Skip(4)).ToArray(); }
                else at2 = CityRefSpots.LL(double.Parse(f[1], Ci), double.Parse(f[2], Ci));
                var c0 = Ground(new Vector3(at2.x, 200f, at2.y));
                world.EnsureRing(c0, 1);
                c0 = Ground(new Vector3(at2.x, 200f, at2.y));
                Night(false);
                StreetLights.Push(c0 + Vector3.up * 30f, Vector3.forward);
                log.Append("  leak prepare: " + StreetLights.N4PrepareNow(true, true) + "\n");
                string kind = f[3];
                try
                {
                    if (kind.StartsWith("lamp-")) LeakLamp(f[0], kind.Substring(5), c0);
                    else if (kind.StartsWith("car-")) LeakCar(f[0], kind.Substring(4), c0, f.Length > 4 ? f[4] : "", null);
                }
                catch (System.Exception ex) { log.Append("LEAK " + f[0] + " FAILED " + ex.Message + "\n"); }
                Flush();
                world.DropAll();
            }
            Size(H);
        }

        static void LeakLamp(string name, string want, Vector3 c0)
        {
            // (fix round) "<kind>-far": a patch 18-40 m from the lamp (the bearings' wedges are widest there); "<kind>-at":
            // only the lamp standing at the anchor (a W anchor at its head: the same probe again)
            float rMin = 4f, rMax = 30f; bool atOnly = false;
            if (want.EndsWith("-at")) { want = want.Substring(0, want.Length - 3); atOnly = true; }
            if (want.EndsWith("-far")) { want = want.Substring(0, want.Length - 4); rMin = 18f; rMax = 40f; }
            StreetLights.FieldLampsNear(c0, 220f, heads);
            float bestScore = 0f; Vector3 bestHead = default, bestP = default; string bestB = "";
            int unknown = 0;
            foreach (var head in heads)
            {
                if (atOnly && new Vector2(head.x - c0.x, head.z - c0.z).magnitude > 4f) continue;
                // (fix round) a lamp whose view is not found (waiting for the tiles round it: in play it is not splatted
                // at all; in edit mode it is splatted unblocked) is no probe of NIGHT 4
                if (!StreetLights.N4ViewToward(StreetLights.N4NearestSlot(head, 0.5f), head + Vector3.forward, out _, out _)) { unknown++; continue; }
                if (!Physics.Raycast(head + Vector3.down * 0.3f, Vector3.down, out var gh, 40f, StreetLights.N4Mask, QueryTriggerInteraction.Ignore)) continue;
                float gy = gh.point.y;
                for (int b = 0; b < 48; b++)
                {
                    float a = (b + 0.25f) / 48f * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    for (float r = rMin; r <= rMax; r += 1.5f)
                    {
                        var q = head + dir * r;
                        if (!GroundAt(q, head.y - 0.5f, out var g) || Mathf.Abs(g.point.y - gy) > 2.5f) continue;
                        var p = g.point;
                        if (!FirstSolid(head + Vector3.down * 0.15f, p + Vector3.up * 0.05f, out var hit)) continue;
                        string bk = BlockerKind(hit);
                        if (!KindMatches(want, bk)) continue;
                        if (new Vector2(p.x - hit.point.x, p.z - hit.point.z).magnitude < 3f) continue;
                        bool edge = false;
                        foreach (float side in new[] { -4f, 4f })
                        {
                            var q2 = head + Quaternion.Euler(0f, side, 0f) * (p - head);
                            if (!GroundAt(q2, head.y - 0.5f, out var g2) || !FirstSolid(head + Vector3.down * 0.15f, g2.point + Vector3.up * 0.05f, out _)) { edge = true; break; }
                        }
                        if (edge) continue;
                        float w = 2.4f * Mathf.Pow(Mathf.Max(0f, 1f - r * r / 324f), 2f) + 0.2f * Mathf.Pow(Mathf.Max(0f, 1f - r * r / 1600f), 2f);
                        if (w > bestScore) { bestScore = w; bestHead = head; bestP = p; bestB = bk + "@" + new Vector2(hit.point.x - head.x, hit.point.z - head.z).magnitude.ToString("0.0", Ci) + "m"; }
                    }
                }
            }
            if (bestScore <= 0f) { log.Append("LEAK " + name + ": no lamp-" + want + " spot within 220 m (" + unknown + " lamps with no view skipped)\n"); return; }
            var eye = EyeFor(bestP, bestHead);
            var rot = Quaternion.LookRotation((bestP - eye).normalized, Vector3.up);
            Vector3 offLamp = new Vector3(bestHead.x + 1e6f, 0f, 0f);
            StreetLights.FieldLampsNear(bestHead, 900f, heads);
            foreach (var hh in heads) if ((hh - bestHead).sqrMagnitude > 300f * 300f) { offLamp = hh; break; }
            string where = "head " + V(bestHead) + " patch " + V(bestP) + " plan " + new Vector2(bestP.x - bestHead.x, bestP.z - bestHead.z).magnitude.ToString("0.0", Ci) + " m blocker " + bestB;
            if (StreetLights.N4ViewToward(StreetLights.N4NearestSlot(bestHead, 0.5f), bestP, out _, out var vw))
                where += string.Format(Ci, " | its view toward the patch: shadowed {0:0.0}-{1:0.0} m, {2:0.0}-{3:0.0} m ({4} lamps with no view skipped)", vw.x, vw.y, vw.z, vw.w, unknown);
            log.Append("LEAK " + name + " lamp-" + want + ": " + where + "\n");
            foreach (var vr in new (string v, string mode, bool solo)[] { ("n3_on", "old", true), ("n3_off", "old", false), ("n5_on", "n5", true), ("n5_off", "n5", false), ("n4_on", "new", true), ("n4_off", "new", false) })
            {
                SetMode(vr.mode);
                StreetLights.N4SoloAt = vr.solo ? bestHead : offLamp;
                StreetLights.N4SoloM = 0.6f;
                StreetLights.N4Touch();
                string file = "leak_" + name + "_" + vr.v;
                Shot(file, eye, rot, 60f);
                float light = StreetLights.N3LightAt(bestP);
                Patch(file, eye, rot, 60f, bestP, "light " + light.ToString("0.0000", Ci));
            }
            StreetLights.N4SoloAt = new Vector3(float.NaN, 0f, 0f);
            SetMode("old");
        }

        static void LeakCar(string name, string want, Vector3 c0, string roadHas, TrackPath path)
        {
            var spots = new List<(Vector3 pos, Vector3 fwd)>();
            if (path != null)
            {
                for (int i = 4; i < path.Count - 4; i += 3)
                {
                    var t = path.GetTangent(i); t.y = 0f; if (t.sqrMagnitude < 1e-4f) continue;
                    spots.Add((path.GetPoint(i), t.normalized));
                }
            }
            else
            {
                foreach (var e in map.edges)
                {
                    if (e.link || e.bridge || e.tunnel) continue;
                    if (!string.IsNullOrEmpty(roadHas) && (e.name == null || e.name.IndexOf(roadHas, System.StringComparison.OrdinalIgnoreCase) < 0)) continue;
                    for (float s = 0f; s < e.length; s += 4f)
                    {
                        var q = e.PointAt(s);
                        if ((new Vector2(q.x - c0.x, q.y - c0.z)).sqrMagnitude > 250f * 250f) continue;
                        var tt = e.TangentAt(s); var t3 = new Vector3(tt.x, 0f, tt.y).normalized;
                        var right = Vector3.Cross(Vector3.up, t3).normalized;
                        var basep = new Vector3(q.x, e.YAt(s), q.y);
                        float lane = Mathf.Clamp(e.width * 0.25f, 1.6f, 5.5f);
                        spots.Add((basep + right * lane, t3));
                        if (e.oneway) spots.Add((basep - right * lane, t3));
                        else spots.Add((basep - right * lane, -t3));
                    }
                }
            }
            float bestScore = 0f; Vector3 bPos = default, bFwd = default, bP = default; string bB = "";
            foreach (var sp in spots)
            {
                if (!GroundAt(sp.pos, sp.pos.y + 3f, out var cg)) continue;
                var pos = cg.point;
                var lamp = pos + Vector3.up * 0.65f + sp.fwd * 2f;
                for (float deg = -34f; deg <= 34f; deg += 4f)
                {
                    var dir = Quaternion.Euler(0f, deg, 0f) * sp.fwd;
                    for (float r = 8f; r <= 38f; r += 3f)
                    {
                        if (!GroundAt(lamp + dir * r, pos.y + 4f, out var g) || Mathf.Abs(g.point.y - pos.y) > 1.2f) continue;
                        var p = g.point;
                        if (!FirstSolid(lamp, p + Vector3.up * 0.05f, out var hit)) continue;
                        if (hit.normal.y > 0.8f) continue;
                        string bk = path != null ? (hit.collider != null ? "rock:" + hit.collider.name : "-") : BlockerKind(hit);
                        if (!KindMatches(want, path != null ? "x" : bk)) continue;
                        if (new Vector2(p.x - hit.point.x, p.z - hit.point.z).magnitude < 3f) continue;
                        var lampFlat = new Vector3(p.x, lamp.y, p.z);
                        if (!FirstSolid(lamp, lampFlat, out var hh2) || Vector3.Dot(hh2.normal, Vector3.up) > 0.8f) continue;
                        bool edgeC = false;
                        foreach (float side in new[] { -5f, 5f })
                        {
                            var d2 = Quaternion.Euler(0f, side, 0f) * (lampFlat - lamp);
                            if (!FirstSolid(lamp, lamp + d2, out var hs) || Vector3.Dot(hs.normal, Vector3.up) > 0.8f) { edgeC = true; break; }
                        }
                        if (edgeC) continue;
                        float spread = 1f - Mathf.Clamp01((Mathf.Abs(deg) - 8f) / 26f);
                        float att = Mathf.Clamp01((r - 3f) / 7f) * (1f - Mathf.Clamp01((r - 30f) / 45f));
                        float w = spread * att;
                        if (w > bestScore) { bestScore = w; bPos = pos; bFwd = sp.fwd; bP = p; bB = bk + "@" + Vector3.Distance(lamp, hit.point).ToString("0.0", Ci) + "m"; }
                    }
                }
            }
            if (bestScore <= 0f) { log.Append("LEAK " + name + ": no car-" + want + " spot\n"); return; }
            var rot = Quaternion.LookRotation(bFwd, Vector3.up);
            var srcAt = bPos + bFwd * 2f;
            var eye = EyeFor(bP, srcAt);
            var er = Quaternion.LookRotation((bP - eye).normalized, Vector3.up);
            string where = "car " + V(bPos) + " patch " + V(bP) + " " + Vector3.Distance(srcAt, bP).ToString("0.0", Ci) + " m blocker " + bB;
            log.Append("LEAK " + name + " car-" + want + ": " + where + "\n");
            // on its wheels (seated: 0.45 m as a tool stands it is the AIRBORNE case below)
            var seated = Ground(bPos) + Vector3.up * 0.02f;
            var variants = new (string v, string mode, bool on, bool pool, bool air)[]
            {
                ("n3_on", "old", true, false, false), ("n3_off", "old", false, false, false),
                ("n5_on", "n5", true, false, false), ("n4_on", "new", true, false, false), ("n4_off", "new", false, false, false),
                ("n4_pool", "new", true, true, false),
                ("n5_air", "n5", true, false, true), ("n4_air", "new", true, false, true), ("n4_airoff", "new", false, false, true),
            };
            foreach (var vr in variants)
            {
                SetMode(vr.mode);
                CarLights.ToolPoolOnly = vr.pool;
                // (fix round, D5) PSX_N4P_AIRUP: how high the airborne car stands (0.47: night5's fan stayed under a Jersey's top)
                var at = vr.air ? Ground(bPos) + Vector3.up * F(Env("PSX_N4P_AIRUP", "0.47")) : seated;
                if (car != null) car.TeleportTo(at, rot); else player.transform.SetPositionAndRotation(at, rot);
                foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(vr.on);
                string file = "leak_" + name + "_" + vr.v;
                Shot(file, eye, er, 60f);
                string det = cl != null ? "reach " + cl.OccReachToward(bP).ToString("0.0", Ci) + " patchD " + cl.OccPatchDist(bP).ToString("0.0", Ci) + " pool " + CarLights.PoolAt(bP).ToString("0.0000", Ci) + " " + cl.ToolFanProbe(bP) : "";
                Patch(file, eye, er, 60f, bP, det);
            }
            CarLights.ToolPoolOnly = false;
            foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(true);
            SetMode("old");
        }

        // ------------------------------------------------------------------
        //  THE APPROACH: a road patch under a lamp, and ahead of an oncoming car
        // ------------------------------------------------------------------
        static readonly float[] Dists = { 1000f, 700f, 500f, 350f, 250f, 180f, 120f, 80f, 50f, 30f };

        static void Approach()
        {
            Size(1027);
            string spec = Env("PSX_N4P_APPROACH", "wtradeB~E~6691~20.0~0.97~-0.25");
            var f = spec.Split('~');
            if (!Place(f, out var pos, out var rot, out var t3)) { log.Append("APPROACH: no place\n"); return; }
            Night(false);
            StreetLights.Push(pos + Vector3.up * 3f, t3);
            log.Append("  approach prepare: " + StreetLights.N4PrepareNow(true, true) + "\n");
            // (a) the lamp: the field lamp nearest the car's spot; the patch, the road under it toward the road's middle
            if (StreetLights.NearestFieldLamp(pos, 60f, out var head))
            {
                var patch = Ground(new Vector3(head.x, pos.y, head.z) + (pos - new Vector3(head.x, pos.y, head.z)) * 0.5f);
                // the camera comes along the road from behind the car (the way it faces, reversed), 3 m up
                foreach (var m in new[] { "old", "new" })
                {
                    SetMode(m);
                    foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(false);
                    foreach (float d in Dists)
                    {
                        var eye = patch - t3 * d + Vector3.up * 3f;
                        eye.y = Mathf.Max(eye.y, Ground(eye).y + 3f);
                        var r = Quaternion.LookRotation((patch - eye).normalized, Vector3.up);
                        string file = $"ap_lamp_{m}_{d:0000}";
                        Shot(file, eye, r, 40f);
                        Patch(file, eye, r, 40f, patch, "d " + d.ToString("0", Ci) + " light " + StreetLights.N3LightAt(patch).ToString("0.0000", Ci));
                    }
                }
                log.Append("APPROACH lamp head " + V(head) + " patch " + V(patch) + "\n");
            }
            else log.Append("APPROACH: no field lamp within 60 m\n");
            // (b) the oncoming car: the player's car facing the camera's line, lamps on; the patch 15 m ahead of it
            {
                var crot = Quaternion.LookRotation(-t3);
                var cpos = pos + t3 * 40f;
                cpos = Ground(cpos) + Vector3.up * 0.02f;
                if (car != null) car.TeleportTo(cpos, crot); else player.transform.SetPositionAndRotation(cpos, crot);
                var patch = Ground(cpos - t3 * 15f);
                foreach (var m in new[] { "old", "new" })
                {
                    SetMode(m);
                    foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(true);
                    foreach (float d in Dists)
                    {
                        var eye = patch - t3 * d + Vector3.up * 3f;
                        eye.y = Mathf.Max(eye.y, Ground(eye).y + 3f);
                        var r = Quaternion.LookRotation((patch - eye).normalized, Vector3.up);
                        string file = $"ap_car_{m}_{d:0000}";
                        Shot(file, eye, r, 40f);
                        Patch(file, eye, r, 40f, patch, "d " + d.ToString("0", Ci) + " pool " + CarLights.PoolAt(patch).ToString("0.0000", Ci) + " headlights " + CarLights.PushedCount);
                    }
                }
                log.Append("APPROACH car " + V(cpos) + " patch " + V(patch) + "\n");
            }
            SetMode("old");
            world.DropAll();
            Size(H);
        }

        // ------------------------------------------------------------------
        //  THE APPROACH ALONG THE ROAD (PerfTour.Approach's path: PerfTour.FollowRoad, every metre, the camera on
        //  the lane toward the target, 3 m up): spec name~x~z~towardX~towardZ~RoadNameHas (world plan metres).
        //  The patch: the road under the field lamp nearest the route's first 60 m; the oncoming car: the
        //  player's car in the far lane at the patch's station, facing the camera, the patch 15 m before it.
        // ------------------------------------------------------------------
        static void Approach2()
        {
            Size(1027);
            foreach (var spec in Env("PSX_N4P_AP2", "tryon~-2334.0~4713.8~-2790~4324~Tryon").Split(';'))
            {
                var f = spec.Split('~');
                if (f.Length < 6) continue;
                var from = new Vector2(F(f[1]), F(f[2])); var toward = new Vector2(F(f[3]), F(f[4]));
                var route = PerfTour.FollowRoad(map, f[0], from, toward, f[5], 1400f);
                if (route == null) { log.Append("APPROACH2 " + f[0] + ": no road\n"); continue; }
                var cline = new List<Vector3>(); var tn = new List<Vector3>(); var hw = new List<float>();
                for (int k = 0; k < route.edges.Length; k++)
                {
                    var e = map.edges[route.edges[k]]; bool fw = route.dirs[k] > 0;
                    for (float s = 0f; s < e.length; s += 1f)
                    {
                        float a = fw ? s : e.length - s;
                        var q = e.PointAt(a); var tt = e.TangentAt(a); if (!fw) tt = -tt;
                        cline.Add(new Vector3(q.x, e.YAt(a), q.y)); tn.Add(new Vector3(tt.x, 0f, tt.y).normalized); hw.Add(e.width * 0.5f);
                    }
                }
                if (cline.Count < 100) { log.Append("APPROACH2 " + f[0] + ": road too short\n"); continue; }
                // the station nearest the asked point, the ring round it
                int i0 = 0; { float bd = float.MaxValue; for (int k = 0; k < cline.Count; k++) { float dd = new Vector2(cline[k].x - from.x, cline[k].z - from.y).sqrMagnitude; if (dd < bd) { bd = dd; i0 = k; } } }
                world.EnsureRing(cline[i0], 1);
                Night(false);
                StreetLights.Push(cline[i0] + Vector3.up * 3f, -tn[i0]);
                log.Append("  approach2 prepare: " + StreetLights.N4PrepareNow(true, true) + "\n");
                bool hasHead = false; Vector3 head = default;
                for (int k = i0; !hasHead && k < Mathf.Min(cline.Count, i0 + 120); k += 3) hasHead = StreetLights.NearestFieldLamp(cline[k], 25f, out head);
                if (!hasHead) { log.Append("APPROACH2 " + f[0] + ": no field lamp on the first 120 m\n"); continue; }
                int iP = i0; { float bd = float.MaxValue; for (int k = i0; k < Mathf.Min(cline.Count, i0 + 200); k++) { float dd = new Vector2(cline[k].x - head.x, cline[k].z - head.z).sqrMagnitude; if (dd < bd) { bd = dd; iP = k; } } }
                Vector3 cP = cline[iP];
                Vector3 right0 = Vector3.Cross(Vector3.up, -tn[iP]).normalized;
                float laneOff = Mathf.Clamp(hw[iP] * 0.5f, 1.6f, 5.5f);
                Vector3 side = new Vector3(head.x - cP.x, 0f, head.z - cP.z);
                float sd = Mathf.Min(side.magnitude, Mathf.Max(1f, hw[iP] - 1.5f));
                var patch = Ground(cP + (side.sqrMagnitude > 1e-4f ? side.normalized : right0) * sd);
                int maxD = cline.Count - 1 - iP;
                log.Append(string.Format(Ci, "APPROACH2 {0}: route {1} m, lamp head {2}, patch {3}, camera line to {4} m\n", f[0], cline.Count, V(head), V(patch), maxD));
                Vector3 Eye(float d)
                {
                    int i = Mathf.Clamp(iP + Mathf.RoundToInt(d), 0, cline.Count - 1);
                    var r = Vector3.Cross(Vector3.up, -tn[i]).normalized;
                    return cline[i] + r * laneOff + Vector3.up * 3f;
                }
                // (a) the lamp's patch, the car's lamps off
                foreach (var m in new[] { "old", "new" })
                {
                    SetMode(m);
                    if (car != null) car.TeleportTo(Ground(cline[Mathf.Max(0, iP - 40)]) + Vector3.up * 0.02f, Quaternion.LookRotation(-tn[iP]));   // (behind the patch, lamps off)
                    foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(false);
                    foreach (float d in Dists)
                    {
                        if (d > maxD) continue;
                        var eye = Eye(d);
                        var r = Quaternion.LookRotation((patch - eye).normalized, Vector3.up);
                        string file = $"ap2_{f[0]}_lamp_{m}_{d:0000}";
                        Shot(file, eye, r, 40f);
                        Patch(file, eye, r, 40f, patch, "d " + d.ToString("0", Ci) + " light " + StreetLights.N3LightAt(patch).ToString("0.0000", Ci));
                    }
                }
                // (b) the oncoming car: far lane at the patch's station, facing the camera, lamps on; its patch 15 m on
                {
                    Vector3 opp = Ground(cP - right0 * laneOff) + Vector3.up * 0.02f;
                    if (car != null) car.TeleportTo(opp, Quaternion.LookRotation(tn[iP])); else player.transform.SetPositionAndRotation(opp, Quaternion.LookRotation(tn[iP]));
                    var cpatch = Ground(opp + tn[iP] * 15f);
                    foreach (var m in new[] { "old", "new" })
                    {
                        SetMode(m);
                        foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(true);
                        foreach (float d in Dists)
                        {
                            if (d > maxD) continue;
                            var eye = Eye(d + 15f);
                            var r = Quaternion.LookRotation((cpatch - eye).normalized, Vector3.up);
                            string file = $"ap2_{f[0]}_car_{m}_{d:0000}";
                            Shot(file, eye, r, 40f);
                            Patch(file, eye, r, 40f, cpatch, "d " + d.ToString("0", Ci) + " reach " + this0Reach(cpatch) + " pool " + CarLights.PoolAt(cpatch).ToString("0.0000", Ci) + " headlights " + CarLights.PushedCount);
                        }
                    }
                    log.Append("APPROACH2 " + f[0] + " car " + V(opp) + " patch " + V(cpatch) + "\n");
                }
                SetMode("old");
                Flush();
                world.DropAll();
            }
            Size(H);
        }
        static string this0Reach(Vector3 p) => cl != null ? cl.OccReachToward(p).ToString("0.0", Ci) + "/" + cl.OccPatchDist(p).ToString("0.0", Ci) : "-";

        // ------------------------------------------------------------------
        //  THE ROCK FACE: a stage, night, the car's beams against its rock
        // ------------------------------------------------------------------
        static void Rock(string dir)
        {
            string id = Env("PSX_N4P_STAGE", "GillespieGap");
            int idx = TrackCatalog.IndexOf(id);
            var def = idx >= 0 ? TrackCatalog.At(idx) : null;
            if (def == null || !PSXScreenshotTool.Open(def, out cam, out player)) { log.Append("ROCK: " + id + " did not open\n"); return; }
            Size(1027);
            TexturePrefs.Enhanced = true;
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
            sun = NightLookShots.FindSun();
            car = player.GetComponent<CarController>();
            cl = player.GetComponentInChildren<CarLights>(true);
            if (cl != null && cl.car == null) cl.car = car;
            CarLights.OccAsync = false; CarLights.ToolOccSnap = true;
            var path = Object.FindFirstObjectByType<TrackPath>(FindObjectsInactive.Include);
            if (path == null) { log.Append("ROCK: no TrackPath\n"); return; }
            map = null; world = null;
            Night(false);
            LeakCar("rock_" + id, "rock", path.GetPoint(0), "", path);
            Size(H);
        }
    }
}
