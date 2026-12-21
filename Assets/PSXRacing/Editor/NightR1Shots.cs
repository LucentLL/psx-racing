using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CHARLOTTE NIGHT, ROUND 1 (12-07; NightR1.cs): the EDIT-MODE proof of the three rows. Charlotte opened as the PC
    /// build has it (run with PSX_PROFILE=PC, PSX_HD=1), night, dry (Clear) and wet (Rain: RAIN 2's ground preview and
    /// the world in the water on), the player's car stood on the road as BridgeShadeShots stands it, the game's chase
    /// pose (and for a sign the driver's eye), each frame through PSXScreenshotTool.ShotAs (PSX/Blit, the film grade) at
    /// the owner's 3832 x 2054. No play mode, no sound, no rain particles (the A/B pairs must differ by the row alone).
    ///
    ///   -executeMethod PSXRacing.EditorTools.NightR1Shots.Run
    ///   PSX_N1_PLACES = id~X~x~z~towardX~towardZ;id~SIGN~Guide|Gantry~seedX~seedZ~backM;id~NAME~road name~frac;...
    ///   PSX_N1_MODES = old,wso,retro,glint,new   PSX_N1_WEATHERS = clear,rain   PSX_N1_H = 2054   PSX_N1_W = 3832
    ///   PSX_N1_TIME = id (a place's chase pose): the cost per row, OLD and each row interleaved (render + drain)
    ///   PSX_N1_COMPILE = 1: PSX/Lit's variants compiled for D3D11 and GLES3 (errors, DXBC instruction counts);
    ///   a shader "PSX/LitR1Old" in the project (the job copies mountain-nm's) is counted beside it.
    /// Output: Screenshots/nightr1/&lt;id&gt;_&lt;pose&gt;_&lt;weather&gt;_&lt;mode&gt;.png and nightr1_log.txt.
    /// </summary>
    public static class NightR1Shots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static StringBuilder log;
        static readonly bool WsoFullDefault = NightR1.WetSOFull;

        static void SetMode(string m)
        {
            // "wso": the mirror's occlusion as shipped; "wsofull" / "wsolean": with every point blending its cell /
            // only a point under cover blending (NightR1.WetSOFull), the same row otherwise; "def": the three rows
            // at their shipped defaults (NightR1.Def*), what a player gets without touching the LAB
            NightR1.WetSOFull = m == "wsofull" || (m != "wsolean" && WsoFullDefault);
            bool def = m == "def";
            NightR1.WetSpecOcc = m == "new" || m.StartsWith("wso") || (def && NightR1.DefWetSpecOcc);
            NightR1.RetroReflect = m == "new" || m == "retro" || (def && NightR1.DefRetroReflect);
            NightR1.LampGlints = m == "new" || m == "glint" || (def && NightR1.DefLampGlints);
            NightR1.Push();
        }

        public static void Run()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "nightr1");
            Directory.CreateDirectory(dir);
            log = new StringBuilder("NIGHTR1 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            logPath = Path.Combine(dir, "nightr1_log.txt");
            int code = 0;
            bool w0 = NightR1.WetSpecOcc, r0 = NightR1.RetroReflect, g0 = NightR1.LampGlints;
            try
            {
                // (fix round) PSX_N1_TOUCHMAPS=1: the sky map a phone with its touch controls up has (60 m, 384)
                SunShadows.ToolsTouchMaps = System.Environment.GetEnvironmentVariable("PSX_N1_TOUCHMAPS") == "1";
                log.Append($"profile PC {PlatformProfile.PC} PCShadows {PlatformProfile.PCShadows} HD want {TextureHD.Want} sun shadows (OPTIONS) {SunShadowPrefs.Enabled} touch maps {SunShadows.ToolsTouchMaps} " +
                           $"REFLECTIONS pref {ReflectionPrefs.On} defaults wso {NightR1.DefWetSpecOcc} retro {NightR1.DefRetroReflect} glint {NightR1.DefLampGlints}\n");
                if (System.Environment.GetEnvironmentVariable("PSX_N1_COMPILE") == "1") CompileCheck();
                if (System.Environment.GetEnvironmentVariable("PSX_N1_COMPILEONLY") == "1") { log.Append("NIGHTR1 OK (compile only)\n"); return; }
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                int h = int.Parse(System.Environment.GetEnvironmentVariable("PSX_N1_H") ?? "2054", Ci);
                int wpx = int.Parse(System.Environment.GetEnvironmentVariable("PSX_N1_W") ?? "3832", Ci);
                PSXScreenshotTool.HeightOverride = h;
                PSXScreenshotTool.AspectOverride = wpx / (float)h;
                TexturePrefs.Enhanced = true;
                foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                var sun = NightLookShots.FindSun();
                var car = player.GetComponent<CarController>();
                var chase = cam.GetComponent<ChaseCamera>() ?? Object.FindAnyObjectByType<ChaseCamera>();
                log.Append($"chase {(chase != null ? chase.name : "none")} target {(chase != null && chase.target != null ? chase.target.name : "none")} player {player.name}\n");
                string[] modes = (System.Environment.GetEnvironmentVariable("PSX_N1_MODES") ?? "old,wso,retro,glint,new").Split(',');
                string[] weathers = (System.Environment.GetEnvironmentVariable("PSX_N1_WEATHERS") ?? "clear,rain").Split(',');
                string timeId = System.Environment.GetEnvironmentVariable("PSX_N1_TIME") ?? "";
                string places = System.Environment.GetEnvironmentVariable("PSX_N1_PLACES") ??
                    "wtrade~X~-3479.0~5708.3~-3430.5~5695.3";

                foreach (var spec in places.Split(';'))
                {
                    var f = spec.Trim().Split('~');
                    if (f.Length < 4) continue;
                    string id = f[0];
                    Vector2 at, toward;
                    string why = "";
                    int signEdge = -1, forcedEdge = -1;
                    float forcedS = 0f;
                    if (f[1] == "X")
                    {
                        at = new Vector2(F(f[2]), F(f[3])); toward = new Vector2(F(f[4]), F(f[5]));
                        // an optional 7th field: the car moved that far along its heading (negative: back)
                        if (f.Length > 6) { var hd = (toward - at).normalized; at += hd * F(f[6]); toward += hd * F(f[6]); why = "shifted " + f[6] + " m"; }
                    }
                    else if (f[1] == "E")
                    {
                        // (fix round) id~E~edge~s~fx~fz[~eye]: a logged pose again exactly - that edge at that station,
                        // heading the way (fx, fz) points; "eye" adds the driver's-eye pose a SIGN place has
                        int en = int.Parse(f[2], Ci);
                        if (en < 0 || en >= map.edges.Length) { log.Append(id + ": no edge " + f[2] + "\n"); continue; }
                        var ee = map.edges[en];
                        at = ee.PointAt(F(f[3]));
                        toward = at + new Vector2(F(f[4]), F(f[5])) * 20f;
                        forcedEdge = en; forcedS = F(f[3]);
                        why = "logged pose e" + f[2] + " s " + f[3];
                    }
                    else if (f[1] == "NAME")
                    {
                        // the longest edge of that name, at frac of it, heading along it
                        CityMap.Edge best = null; foreach (var e in map.edges) if (e.name == f[2] && (best == null || e.length > best.length)) best = e;
                        if (best == null) { log.Append(id + ": no road named " + f[2] + "\n"); continue; }
                        float s = best.length * F(f[3]);
                        at = best.PointAt(s); toward = best.PointAt(Mathf.Min(s + 20f, best.length));
                        why = $"road '{f[2]}' {best.length:0} m at {F(f[3]):0.00}";
                    }
                    else if (f[1] == "SIGN")
                    {
                        // the nearest face of that kind to the seed (live tiles round it), the car backM in front of it
                        Vector2 seed = new Vector2(F(f[3]), F(f[4]));
                        float back = F(f[5]);
                        world.EnsureRing(new Vector3(seed.x, 0f, seed.y), 1);
                        var kind = f[2] == "Gantry" ? CitySigns.Kind.Gantry : f[2] == "Bridge" ? CitySigns.Kind.Bridge : CitySigns.Kind.Guide;
                        bool found = false; float bd = float.MaxValue; CitySigns.Face bf = default;
                        foreach (var st in world.LiveSigns)
                            for (int fi = 0; fi < st.faces.Count; fi++)
                            {
                                var fc = st.faces[fi];
                                if (fc.kind != kind) continue;
                                float d = Vector2.Distance(new Vector2(fc.centre.x, fc.centre.z), seed);
                                if (d >= bd) continue;
                                bd = d; bf = fc; found = true; signEdge = -1;
                                // the road the sign is for: the car goes on IT (a freeway sign over a street below)
                                foreach (var sg in st.signs)
                                    if (fi >= sg.firstFace && fi < sg.firstFace + sg.faces) { signEdge = sg.edge; break; }
                            }
                        if (!found) { log.Append(id + ": no " + kind + " face near the seed\n"); continue; }
                        Vector2 c2 = new Vector2(bf.centre.x, bf.centre.z);
                        Vector2 toV = new Vector2(bf.viewer.x, bf.viewer.z) - c2;
                        toV = toV.sqrMagnitude > 1e-4f ? toV.normalized : new Vector2(bf.normal.x, bf.normal.z).normalized;
                        at = c2 + toV * back; toward = c2;
                        why = string.Format(Ci, "{0} face ({1:0.0}, {2:0.0}, {3:0.0}) {4:0.0} x {5:0.0} m, {6:0} m from the seed", kind, bf.centre.x, bf.centre.y, bf.centre.z, bf.w, bf.h, bd);
                    }
                    else { at = CityRefSpots.LL(double.Parse(f[1], Ci), double.Parse(f[2], Ci)); toward = CityRefSpots.LL(double.Parse(f[3], Ci), double.Parse(f[4], Ci)); }
                    int ei; float s0;
                    if (forcedEdge >= 0) { ei = forcedEdge; s0 = forcedS; }
                    else if (signEdge >= 0 && signEdge < map.edges.Length)
                    {
                        // the station of the sign's own road nearest the wanted point
                        ei = signEdge; var se = map.edges[ei]; s0 = 0f; float bestD = float.MaxValue;
                        for (float ss = 0f; ss <= se.length; ss += 1f) { float dd = (se.PointAt(ss) - at).sqrMagnitude; if (dd < bestD) { bestD = dd; s0 = ss; } }
                        why += string.Format(Ci, " on its own road e{0} ({1:0.0} m off the wanted point)", ei, Mathf.Sqrt(bestD));
                    }
                    else if (!map.NearestRoadPoint(at, 300f, false, out ei, out s0, out _)) { log.Append(id + ": no road\n"); continue; }
                    var ed = map.edges[ei];
                    var q = ed.PointAt(s0); var tt = ed.TangentAt(s0);
                    if (Vector2.Dot(tt, toward - q) < 0f) tt = -tt;
                    var t3 = new Vector3(tt.x, 0f, tt.y).normalized;
                    var right = Vector3.Cross(Vector3.up, t3).normalized;
                    var pos = new Vector3(q.x, ed.YAt(s0), q.y) + right * Mathf.Clamp(ed.width * 0.25f, 1.6f, 5.5f);
                    world.EnsureRing(pos, 1);
                    if (Physics.Raycast(pos + Vector3.up * 2.5f, Vector3.down, out var hit, 8f)) pos = hit.point;
                    pos += Vector3.up * 0.45f;
                    var rot = Quaternion.LookRotation(t3);
                    if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);

                    var poses = new List<(string name, Vector3 eye, Quaternion r, float fov)>();
                    float baseFov = cam.fieldOfView;
                    try
                    {
                        System.Enum.TryParse("Chase", true, out ChaseCamera.View view);
                        ChaseCamera.SteadyPose(view, wpx / (float)h, 0f, chase != null ? chase.speedFullMps : 50f, player.transform,
                                               ChaseCamera.FrameOf(player), ChaseCamera.LiveDials(), out Vector3 cp, out Quaternion cr, out float vf, out _);
                        poses.Add(("chase", cp, cr, vf));
                    }
                    catch (System.Exception ex)
                    {
                        log.Append("chase pose fallback: " + ex.Message + "\n");
                        Vector3 eye0 = pos - t3 * 6.5f + Vector3.up * 2.3f;
                        poses.Add(("chase", eye0, Quaternion.LookRotation(pos + Vector3.up * 0.8f + t3 * 12f - eye0), baseFov));
                    }
                    if (f[1] == "SIGN" || (f[1] == "E" && f.Length > 6 && f[6] == "eye"))
                    {
                        // a driver's eye, just in front of the car (no bonnet in the frame; the lamps 0.55 m under
                        // it and 0.6 m behind): BridgeShadeShots' eye pose
                        Vector3 de = pos + t3 * 2.6f + Vector3.up * 0.75f;
                        poses.Add(("eye", de, Quaternion.LookRotation(t3 * 40f + Vector3.up * 0.4f), baseFov));
                    }
                    log.Append(string.Format(Ci, "{0}\tedge e{1} '{2}' s {3:0.0}\tcar ({4:0.0}, {5:0.00}, {6:0.0}) fwd ({7:0.00}, {8:0.00}) {9}\n",
                                             id, ei, ed.name, s0, pos.x, pos.y, pos.z, t3.x, t3.z, why));
                    ShootAll(cam, sun, id, poses, weathers, modes, System.Array.IndexOf(timeId.Split(','), id) >= 0, wpx, h);
                    // (fix round) the night map in motion at this place: PSX_N1_DRIVE = ids
                    if (System.Array.IndexOf((System.Environment.GetEnvironmentVariable("PSX_N1_DRIVE") ?? "").Split(','), id) >= 0)
                    {
                        try { Drive(cam, sun, id, poses[0], t3, car, player, pos, rot); }
                        catch (System.Exception ex) { log.Append("DRIVE " + id + " FAILED " + ex + "\n"); }
                    }
                    Flush();
                    world.DropAll();
                }
                log.Append("NIGHTR1 OK\n");
            }
            catch (System.Exception ex) { log.Append("NIGHTR1 FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                NightR1.WetSpecOcc = w0; NightR1.RetroReflect = r0; NightR1.LampGlints = g0; NightR1.WetSOFull = WsoFullDefault; NightR1.Push();
                PSXScreenshotTool.HeightOverride = 0;
                PSXScreenshotTool.AspectOverride = 0f;
                WetReflections.PreviewSet(null, -1);
                Rain2Driver.PreviewClear();
                File.WriteAllText(Path.Combine(dir, "nightr1_log.txt"), log.ToString());
                Debug.Log("[NightR1]\n" + log);
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static float F(string s) => float.Parse(s, Ci);

        // (fix round) the log to disk as it grows: a crash (f1: the D3D12 editor's device lost) keeps what came before
        static string logPath;
        static void Flush()
        {
            try { if (logPath != null) File.WriteAllText(logPath, log.ToString()); } catch (System.Exception) { }
        }

        static void ShootAll(Camera cam, Light sun, string id, List<(string name, Vector3 eye, Quaternion r, float fov)> poses,
                             string[] weathers, string[] modes, bool timeIt, int w, int h)
        {
            float baseFov = cam.fieldOfView;
            foreach (var wn in weathers)
            {
                // clear / rain: night; rainnossr: night in rain with the world in the water OFF (REFLECTIONS off, a
                // phone: the sky mirror is the only reflection); noonrain: noon in rain (the sky map's own hour)
                bool rain = wn.Contains("rain");
                bool noon = wn.StartsWith("noon");
                bool ssr = rain && !wn.EndsWith("nossr");
                int hour = noon ? TimeOfDay.Noon : TimeOfDay.Night;
                RaceHandoff.CalendarDay = 320;
                RaceHandoff.WeatherOverride = (int)(rain ? Weather.Rain : Weather.Clear);
                TimeOfDay.Apply(hour, sun);
                var globals = Object.FindAnyObjectByType<PSXGlobals>();
                if (globals != null) globals.Apply();
                NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
                foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(TimeOfDay.At(hour).lightsOn || rain);
                WetReflections.PreviewSet(ssr ? cam : null, ssr ? 1 : 0);
                log.Append(string.Format(Ci, "  {0}: wet {1:0.00} night {2:0.00} sky map {3:0.00} wetMapWanted {4}\n", wn,
                                         Shader.GetGlobalFloat("_PSXWetness"), Shader.GetGlobalFloat("_PSXNight"), SunShadows.SkyStrength, SunShadows.WetMapWanted));
                foreach (var p in poses)
                {
                    cam.fieldOfView = p.fov;
                    cam.transform.SetPositionAndRotation(p.eye, p.r);
                    if (rain) Rain2Driver.Preview(cam, 1f, 1f); else Rain2Driver.PreviewClear();
                    foreach (var m in modes)
                    {
                        if (!rain && m.StartsWith("wso")) continue;   // the wet mirror's row changes nothing on a dry road
                        if (rain && m == "glint") continue;  // nor the facades' glints the rain (a facade is never wet)
                        if ((noon || !ssr) && rain && m != "old" && !m.StartsWith("wso")) continue;   // the two extra rain cases: the mirror's row only
                        SetMode(m);
                        if (globals != null) globals.Apply();
                        CarLights.PushGlobals();
                        StreetLights.Push(p.eye, p.r * Vector3.forward);
                        int wetDrawn = SunShadows.WetMapDrawn;
                        PSXScreenshotTool.ShotAs(cam, $"nightr1/{id}_{p.name}_{wn}_{m}", p.eye, p.r);
                        var own = CarLights.RetroOwnSlots;
                        log.Append(string.Format(Ci, "    {0}_{1}_{2}_{3}: headlights {4} own slots {5},{6} lamps {7} glint table {11} wet maps drawn +{8} _PSXWetSOMap {9} _PSXSkyParams.x {10:0.00}\n",
                                                 id, p.name, wn, m, CarLights.PushedCount, own.x, own.y, StreetLights.PushedCount,
                                                 SunShadows.WetMapDrawn - wetDrawn, Shader.GetGlobalFloat("_PSXWetSOMap"), Shader.GetGlobalVector("_PSXSkyParams").x, StreetLights.GlintPushed));
                    }
                    if (timeIt && p.name == "chase" && !noon) TimeRows(cam, rain, ssr, w, h);
                }
                cam.fieldOfView = baseFov;
            }
        }

        // ------------------------------------------------------------------
        //  THE COST: each row against OLD, the same frame, interleaved blocks
        //  of renders with the GPU drained after each block; at the owner's
        //  size and at twice it each way (GPU-bound: the per-pixel cost x4).
        // ------------------------------------------------------------------
        static void TimeRows(Camera cam, bool rain, bool ssr, int w, int h)
        {
            // v3 alone (PSX_N1_COSTV3=1 without v2): the clones' GPU rows only
            if (System.Environment.GetEnvironmentVariable("PSX_N1_COSTV3") == "1" && System.Environment.GetEnvironmentVariable("PSX_N1_COSTV2") != "1")
            {
                TimeRowsV3(cam, rain, ssr, w, h);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("PSX_N1_COSTV2") == "1")
            {
                TimeRowsV2(cam, rain, ssr, w, h);
                if (System.Environment.GetEnvironmentVariable("PSX_N1_COSTV3") == "1") TimeRowsV3(cam, rain, ssr, w, h);
                return;
            }
            string[] rows = !rain ? new[] { "retro", "glint", "new" } : ssr ? new[] { "wsolean", "wsofull", "retro", "new" } : new[] { "wsolean", "wsofull" };
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            // THE NIGHT MAP'S CPU (wetspecocc): one sky-map redraw for the mirror (edit mode redraws on every call:
            // the scan of the scene's renderers and the casters' draw), against the same call with the row off
            if (rain)
            {
                foreach (var m in new[] { "old", "wso", "old", "wso" })
                {
                    SetMode(m);
                    if (globals != null) globals.Apply();
                    SunShadows.RenderFor(cam);
                    var sw0 = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 10; i++) SunShadows.RenderFor(cam);
                    sw0.Stop();
                    log.Append(string.Format(Ci, "    NIGHT MAP CPU {0} {1}: SunShadows.RenderFor {2:0.000} ms a call (10 calls; sky casters drawn {3})\n",
                                             ssr ? "rain" : "rain-nossr", m, sw0.Elapsed.TotalMilliseconds / 10.0, SunShadows.SkyDrawnLast));
                }
            }
            // the frames below hold the sky map as drawn (as play does between redraws)
            SunShadows.HoldSky = true;
            foreach (int scale in new[] { 1, 2 })
            {
                int tw = w * scale, th = h * scale;
                var rt = new RenderTexture(tw, th, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
                rt.Create();
                var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                void Submit()
                {
                    CarLights.PushGlobals();
                    StreetLights.Push(cam.transform.position, cam.transform.forward);
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                }
                void Drain()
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
                    if (globals != null) globals.Apply();   // the night map follows the row (PSXGlobals: WetMapWanted)
                    Submit(); Drain();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < n; i++) Submit();
                    Drain();
                    sw.Stop();
                    return sw.Elapsed.TotalMilliseconds / n;
                }
                foreach (var row in rows)
                {
                    const int K = 15, N = 8;
                    var dOld = new List<double>(); var dNew = new List<double>(); var diffs = new List<double>();
                    for (int k = 0; k < K; k++)
                    {
                        double a = Block("old", N), b = Block(row, N), c = Block("old", N);
                        dOld.Add(0.5 * (a + c)); dNew.Add(b); diffs.Add(b - 0.5 * (a + c));
                    }
                    dOld.Sort(); dNew.Sort(); diffs.Sort();
                    double sd = 0, mean = 0; foreach (var d in diffs) mean += d; mean /= diffs.Count;
                    foreach (var d in diffs) sd += (d - mean) * (d - mean); sd = System.Math.Sqrt(sd / (diffs.Count - 1));
                    log.Append(string.Format(Ci, "    COST {0} {1} {2}x{3}: OLD median {4:0.000} ms, {5} median {6:0.000} ms, diff median {7:+0.000;-0.000} ms (mean {8:+0.000;-0.000}, sd {9:0.000}, se {10:0.000}, {11} x {12} renders)\n",
                                             rain ? (ssr ? "rain" : "rain-nossr") : "dry", row, tw, th, dOld[K / 2], row, dNew[K / 2], diffs[K / 2], mean, sd, sd / System.Math.Sqrt(K), K, N));
                }
                Object.DestroyImmediate(one);
                rt.Release(); Object.DestroyImmediate(rt);
            }
            SunShadows.HoldSky = false;
            SetMode("old");
            if (globals != null) globals.Apply();
        }

        // ------------------------------------------------------------------
        //  THE NIGHT MAP IN MOTION (fix round; PSX_N1_DRIVE = ids): the car and
        //  the chase camera moved along the road in 3 m steps up to the place's
        //  pose, the wet mirror's row on, night rain (PSX_N1_DRIVEWX, default
        //  rainnossr: a phone's). At each step three frames: HELD - the map as
        //  play holds it, drawn where the camera was at the last redraw (play
        //  redraws once the camera has gone SkyRedrawM since); FRESH - the map
        //  drawn right here; FRESH2 - again (the rain rings' own frame-to-frame
        //  noise). |HELD - FRESH| beyond |FRESH2 - FRESH| is what a redraw
        //  changes on screen when it comes: the pop, if any.
        // ------------------------------------------------------------------
        static void Drive(Camera cam, Light sun, string id, (string name, Vector3 eye, Quaternion r, float fov) p, Vector3 t3,
                          CarController car, GameObject player, Vector3 carPos, Quaternion carRot)
        {
            string wn = System.Environment.GetEnvironmentVariable("PSX_N1_DRIVEWX") ?? "rainnossr";
            bool ssr = !wn.EndsWith("nossr");
            RaceHandoff.CalendarDay = 320;
            RaceHandoff.WeatherOverride = (int)Weather.Rain;
            TimeOfDay.Apply(TimeOfDay.Night, sun);
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            NightGlow.PreviewAll(TimeOfDay.At(TimeOfDay.Night).lightsOn);
            foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(true);
            WetReflections.PreviewSet(ssr ? cam : null, ssr ? 1 : 0);
            float baseFov = cam.fieldOfView;
            cam.fieldOfView = p.fov;
            SetMode("wso");
            if (globals != null) globals.Apply();
            void Put(float d)
            {
                var e = p.eye + t3 * d;
                if (car != null) car.TeleportTo(carPos + t3 * d, carRot); else player.transform.SetPositionAndRotation(carPos + t3 * d, carRot);
                cam.transform.SetPositionAndRotation(e, p.r);
                Rain2Driver.Preview(cam, 1f, 1f);
                CarLights.PushGlobals();
                StreetLights.Push(e, p.r * Vector3.forward);
            }
            float anchor = float.NegativeInfinity;
            try
            {
                for (int i = 0; i <= 10; i++)
                {
                    float d = -30f + 3f * i;
                    if (float.IsNegativeInfinity(anchor) || d - anchor > SunShadows.SkyRedrawM) anchor = d;
                    // the map as play holds it: drawn where the camera stood at the last redraw
                    Put(anchor);
                    SunShadows.HoldSky = false;
                    SunShadows.RenderFor(cam);
                    SunShadows.HoldSky = true;
                    Put(d);
                    var e = p.eye + t3 * d;
                    string tag = $"nightr1/drive_{id}_{wn}_{(int)Mathf.Round(-d):00}";
                    int drawn = SunShadows.WetMapDrawn;
                    PSXScreenshotTool.ShotAs(cam, tag + "_held", e, p.r);
                    int heldDraws = SunShadows.WetMapDrawn - drawn;
                    SunShadows.HoldSky = false;
                    PSXScreenshotTool.ShotAs(cam, tag + "_fresh", e, p.r);
                    PSXScreenshotTool.ShotAs(cam, tag + "_fresh2", e, p.r);
                    log.Append(string.Format(Ci, "    DRIVE {0} {1} d {2:+0;-0;0} m: map drawn at d {3:+0;-0;0} m ({4:0.0} m behind), redraws during the held frame {5}, half extent {6:0} m, wet map drawn {7}\n",
                                             id, wn, d, anchor, d - anchor, heldDraws, SunShadows.HalfExtent, SunShadows.WetMapDrawn));
                }
            }
            finally
            {
                SunShadows.HoldSky = false;
                Put(0f);
                cam.fieldOfView = baseFov;
                SetMode("old");
                if (globals != null) globals.Apply();
            }
        }

        // ------------------------------------------------------------------
        //  THE COST, FIX ROUND (12-07; PSX_N1_COSTV2=1). The frame-level timing
        //  above cannot resolve a tenth of a millisecond (its block-to-block
        //  noise is ~0.5-0.8 ms), so:
        //  (1) THE GPU'S SHARE, AMPLIFIED. One frame at the pose (the camera's
        //      own globals; the night map drawn as the row wants it), then the
        //      PSX/Lit draws in view - every MeshRenderer in the frustum with a
        //      PSX/Lit material, its own material, pass 0, and in rain with
        //      REFLECTIONS on the "PSXWetSSR" pass 1 of the wet ones - laid once
        //      into a target at the owner's size with the camera's matrices (the
        //      depth they leave), then drawn M times more and drained: each later
        //      draw shades what the frame shows and early-Z drops the rest, so a
        //      block is M frames' worth of PSX/Lit's pixel work and nothing else.
        //      The row against all-off, interleaved (OLD, row, OLD); the
        //      difference / M is the row's GPU time per frame.
        //  (2) THE NIGHT MAP: M redraws (the casters' scan and draw) and a drain,
        //      the row on against off: the redraw's CPU + GPU, as play pays it
        //      once per SkyRedrawM driven.
        //  (3) THE FRAME, as above, WITHOUT holding the sky map: every render
        //      of the row redraws the night map (the worst case; play redraws
        //      once per 10 m), the shipped defaults ("def") against OLD.
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        //  THE GPU'S SHARE, AMPLIFIED BY CLONES (v3; PSX_N1_COSTV3=1). v2's
        //  own redraws drew no pixel (f3: its probe read 0 % drawn), so its GPU
        //  rows are void. Here the camera's own render does the work: every
        //  MeshRenderer in view with a PSX/Lit material is cloned M - 1 times
        //  in place (its mesh, materials, property block, rendering layers, a
        //  child at identity: the same matrix; no shadows), so the pipeline
        //  draws each M times - identical depth passes LEqual, so every pixel
        //  of theirs the frame shows is shaded M times (and the wet ones' SSR
        //  pass M times), everything else once. Frames timed as above (render
        //  6, drain), the sky map held (its redraw is (2) and (3) of v2); the
        //  row against OLD interleaved; the row's GPU time per frame is the
        //  difference / M. The clones go when the rows are timed.
        // ------------------------------------------------------------------
        static void TimeRowsV3(Camera cam, bool rain, bool ssr, int w, int h)
        {
            string[] rows = !rain ? new[] { "retro", "glint", "new" } : ssr ? new[] { "def", "new" } : new[] { "def" };
            string wx = rain ? (ssr ? "rain" : "rain-nossr") : "dry";
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var lit = Shader.Find("PSX/Lit");
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            const int M = 8;
            var clones = new List<GameObject>();
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            void Drain()
            {
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                one.Apply();
                RenderTexture.active = prev;
            }
            double cpuSum = 0; int cpuN = 0;
            // (PSX_N1_COSTMNM=1) row "mnm": mountain-nm's own PSX/Lit (the job's copy "PSX/LitR1Old") on every
            // PSX/Lit renderer in view (copies of their materials, set on the scene's renderers, never on an asset)
            // against this branch's with every row off: what the new code costs while it is switched off
            // row "cpy" (the control, f5's two places disagreed in sign): the same copies left on THIS branch's
            // PSX/Lit - a swap's own effect on the draw order and batching; mnm - cpy is the shader's alone
            var swapR = new List<(MeshRenderer r, Material[] cur, Material[] old, Material[] same)>();
            var oldCopies = new Dictionary<Material, Material>();
            var sameCopies = new Dictionary<Material, Material>();
            int onSet = 0;
            void Use(int set)
            {
                if (set == onSet) return;
                foreach (var s in swapR) if (s.r != null) s.r.sharedMaterials = set == 1 ? s.old : set == 2 ? s.same : s.cur;
                onSet = set;
            }
            void UseOld(bool on) => Use(on ? 1 : 0);
            double Frame(string m)
            {
                Use(m == "mnm" ? 1 : m == "cpy" ? 2 : 0);
                SetMode(m);
                if (globals != null) globals.Apply();
                CarLights.PushGlobals();
                StreetLights.Push(cam.transform.position, cam.transform.forward);
                RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                Drain();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 6; i++)
                {
                    CarLights.PushGlobals();
                    StreetLights.Push(cam.transform.position, cam.transform.forward);
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                }
                double cpu = sw.Elapsed.TotalMilliseconds;
                Drain();
                sw.Stop();
                if (m == "old") { cpuSum += cpu / 6; cpuN++; }
                return sw.Elapsed.TotalMilliseconds / 6;
            }
            void Stats(string row, int K, int amp)
            {
                var dOld = new List<double>(); var dNew = new List<double>(); var diffs = new List<double>();
                Frame("old"); Frame(row);   // warm
                for (int k = 0; k < K; k++)
                {
                    double a = Frame("old"), b = Frame(row), c = Frame("old");
                    dOld.Add(0.5 * (a + c)); dNew.Add(b); diffs.Add(b - 0.5 * (a + c));
                }
                dOld.Sort(); dNew.Sort(); diffs.Sort();
                double sd = 0, mean = 0; foreach (var d in diffs) mean += d; mean /= diffs.Count;
                foreach (var d in diffs) sd += (d - mean) * (d - mean); sd = System.Math.Sqrt(sd / (diffs.Count - 1));
                double se = sd / System.Math.Sqrt(K);
                log.Append(string.Format(Ci, "    COST3 {0} {1} x{2}: OLD frame median {3:0.000} ms, {1} {4:0.000} ms, diff median {5:+0.000;-0.000} ms (mean {6:+0.000;-0.000}, se {7:0.000}); PER FRAME (/ {2}): median {8:+0.0000;-0.0000} ms, mean {9:+0.0000;-0.0000}, se {10:0.0000} ({11} triples); OLD CPU submit {12:0.00} ms a frame\n",
                                         wx, row, amp, dOld[K / 2], dNew[K / 2], diffs[K / 2], mean, se, diffs[K / 2] / amp, mean / amp, se / amp, K, cpuN > 0 ? cpuSum / cpuN : 0.0));
                cpuSum = 0; cpuN = 0;
                Flush();
            }
            SunShadows.HoldSky = true;
            bool async0 = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;   // no placeholder shader in a timed frame
            try
            {
                // the frame without clones first (the amplification's check: the clones must cost M - 1 times
                // PSX/Lit's pixel work), then with them
                double plain = 0; for (int i = 0; i < 3; i++) plain += Frame("old"); plain /= 3;
                int nr = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy || r.gameObject.name == "NightR1CostClone" || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                    bool any = false;
                    foreach (var mt in r.sharedMaterials) if (mt != null && mt.shader == lit) { any = true; break; }
                    var mf = r.GetComponent<MeshFilter>();
                    if (!any || mf == null || mf.sharedMesh == null) continue;
                    nr++;
                    MaterialPropertyBlock pb = null;
                    if (r.HasPropertyBlock()) { pb = new MaterialPropertyBlock(); r.GetPropertyBlock(pb); }
                    for (int k = 1; k < M; k++)
                    {
                        var go = new GameObject("NightR1CostClone") { hideFlags = HideFlags.DontSave };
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
                log.Append(string.Format(Ci, "    COST3 {0}: {1} PSX/Lit renderers in view, {2} clones (x{3}); OLD frame {4:0.000} ms plain, {5:0.000} ms cloned (+{6:0.000} ms: (M - 1) x PSX/Lit's work in view)\n",
                                         wx, nr, clones.Count, M, plain, amped, amped - plain));
                Flush();
                if (System.Environment.GetEnvironmentVariable("PSX_N1_COSTMNM") == "1")
                {
                    var r1old = Shader.Find("PSX/LitR1Old");
                    if (r1old == null) { log.Append("    COST3 mnm: PSX/LitR1Old is not in the project\n"); rows = new string[0]; }
                    else
                    {
                        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                        {
                            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                            var cur = r.sharedMaterials;
                            bool any = false;
                            foreach (var mt in cur) if (mt != null && mt.shader == lit) { any = true; break; }
                            if (!any) continue;
                            var old = new Material[cur.Length];
                            var same = new Material[cur.Length];
                            for (int s = 0; s < cur.Length; s++)
                            {
                                var mt = cur[s];
                                if (mt == null || mt.shader != lit) { old[s] = mt; same[s] = mt; continue; }
                                if (!oldCopies.TryGetValue(mt, out var cp)) { cp = new Material(mt) { name = mt.name + " (R1Old)", hideFlags = HideFlags.DontSave }; cp.shader = r1old; oldCopies[mt] = cp; }
                                if (!sameCopies.TryGetValue(mt, out var cs)) { cs = new Material(mt) { name = mt.name + " (copy)", hideFlags = HideFlags.DontSave }; sameCopies[mt] = cs; }
                                old[s] = cp; same[s] = cs;
                            }
                            swapR.Add((r, cur, old, same));
                        }
                        log.Append(string.Format(Ci, "    COST3 mnm: {0} renderers, {1} material copies on PSX/LitR1Old (+ as many on PSX/Lit: row cpy)\n", swapR.Count, oldCopies.Count));
                        rows = new[] { "mnm", "cpy" };
                    }
                }
                foreach (var row in rows) Stats(row, 16, M);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async0;
                UseOld(false);
                foreach (var cp in oldCopies.Values) if (cp != null) Object.DestroyImmediate(cp);
                foreach (var cp in sameCopies.Values) if (cp != null) Object.DestroyImmediate(cp);
                foreach (var go in clones) if (go != null) Object.DestroyImmediate(go);
                SunShadows.HoldSky = false;
                Object.DestroyImmediate(one);
                rt.Release(); Object.DestroyImmediate(rt);
                SetMode("old");
                if (globals != null) globals.Apply();
            }
        }

        static void TimeRowsV2(Camera cam, bool rain, bool ssr, int w, int h)
        {
            // (v3 on) v2's own-redraw GPU rows drew nothing (f3): skipped, its map and frame rows kept
            bool skipGpu = System.Environment.GetEnvironmentVariable("PSX_N1_COSTV3") == "1";
            string[] rows = !rain ? new[] { "def", "retro", "glint", "new" } : ssr ? new[] { "def", "wso", "retro", "new" } : new[] { "def", "wso" };
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            string wx = rain ? (ssr ? "rain" : "rain-nossr") : "dry";
            var lit = Shader.Find("PSX/Lit");
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            var items = new List<(Renderer r, Material m, int sub, int pass)>();
            int n0 = 0, n1 = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                var mats = r.sharedMaterials;
                for (int s = 0; s < mats.Length; s++)
                {
                    var mt = mats[s];
                    if (mt == null || mt.shader != lit) continue;
                    items.Add((r, mt, s, 0)); n0++;
                    if (ssr && mt.HasProperty("_Wet") && mt.GetFloat("_Wet") > 0f && (r.renderingLayerMask & WetReflections.WetRenderingLayer) != 0) { items.Add((r, mt, s, 1)); n1++; }
                }
            }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            void Drain()
            {
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                one.Apply();
                RenderTexture.active = prev;
            }
            var proj = Matrix4x4.Perspective(cam.fieldOfView, w / (float)h, cam.nearClipPlane, cam.farClipPlane);
            var view = cam.worldToCameraMatrix;
            // M passes, each its own command buffer and drained (one buffer of M passes ran the D3D12 editor out of
            // descriptor heap memory: f1, "CreateDescriptorHeap failed (8007000e)")
            const int M = 8;
            var lay = new CommandBuffer { name = "NightR1 cost lay" };
            lay.SetRenderTarget(rt);
            lay.ClearRenderTarget(true, true, Color.black);
            lay.SetViewProjectionMatrices(view, proj);
            foreach (var it in items) if (it.pass == 0) lay.DrawRenderer(it.r, it.m, it.sub, 0);
            var again = new CommandBuffer { name = "NightR1 cost redraw" };
            again.SetRenderTarget(rt);
            again.SetViewProjectionMatrices(view, proj);
            foreach (var it in items) if (it.pass == 0) again.DrawRenderer(it.r, it.m, it.sub, 0);
            var againSsr = new CommandBuffer { name = "NightR1 cost redraw SSR" };
            againSsr.SetRenderTarget(rt);
            againSsr.SetViewProjectionMatrices(view, proj);
            foreach (var it in items) if (it.pass == 1) againSsr.DrawRenderer(it.r, it.m, it.sub, 1);
            bool withSsr = false;
            log.Append(string.Format(Ci, "    COST2 {0}: {1} PSX/Lit draws in view (pass 0) + {2} wet (pass 1), {3}x{4}, M {5}\n", wx, n0, n1, w, h, M));
            Flush();

            void Prep(string m)
            {
                SetMode(m);
                if (globals != null) globals.Apply();
                CarLights.PushGlobals();
                StreetLights.Push(cam.transform.position, cam.transform.forward);
                // one frame at the pose: the camera's own globals, the night map drawn (or not) as the row wants
                RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                Graphics.ExecuteCommandBuffer(lay);
                Drain();
            }
            double subMs = 0, allMs = 0; int subN = 0;
            double Gpu(string m)
            {
                Prep(m);
                double sub = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int k = 0; k < M; k++)
                {
                    double t0 = sw.Elapsed.TotalMilliseconds;
                    Graphics.ExecuteCommandBuffer(again);
                    if (withSsr) Graphics.ExecuteCommandBuffer(againSsr);
                    sub += sw.Elapsed.TotalMilliseconds - t0;
                    Drain();
                }
                sw.Stop();
                if (m == "old" && !withSsr) { subMs += sub; allMs += sw.Elapsed.TotalMilliseconds; subN++; }
                return sw.Elapsed.TotalMilliseconds / M;
            }
            if (!skipGpu)
            {
                // the target holds the frame's PSX/Lit pixels (not a culled or empty draw): the mean of its lower half
                Prep("old");
                var probe = new Texture2D(w, h / 2, TextureFormat.RGBA32, false);
                var prev = RenderTexture.active; RenderTexture.active = rt; probe.ReadPixels(new Rect(0, 0, w, h / 2), 0, 0); probe.Apply(); RenderTexture.active = prev;
                var px = probe.GetPixels32(); double sum = 0; int lit0 = 0;
                foreach (var c in px) { int s = c.r + c.g + c.b; sum += s; if (s > 6) lit0++; }
                log.Append(string.Format(Ci, "    COST2 {0}: the laid target's lower half mean {1:0.0}/765, {2:0.0} % of its pixels drawn\n", wx, sum / px.Length, 100.0 * lit0 / px.Length));
                Object.DestroyImmediate(probe);
                Flush();
            }
            double MapBlock(string m)
            {
                SetMode(m);
                if (globals != null) globals.Apply();
                SunShadows.RenderFor(cam);
                Drain();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < M; i++) SunShadows.RenderFor(cam);
                Drain();
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds / M;
            }
            void Stats(string what, string row, System.Func<string, double> f, int K)
            {
                var dOld = new List<double>(); var dNew = new List<double>(); var diffs = new List<double>();
                f("old"); f(row);   // warm
                for (int k = 0; k < K; k++)
                {
                    double a = f("old"), b = f(row), c = f("old");
                    dOld.Add(0.5 * (a + c)); dNew.Add(b); diffs.Add(b - 0.5 * (a + c));
                }
                dOld.Sort(); dNew.Sort(); diffs.Sort();
                double sd = 0, mean = 0; foreach (var d in diffs) mean += d; mean /= diffs.Count;
                foreach (var d in diffs) sd += (d - mean) * (d - mean); sd = System.Math.Sqrt(sd / (diffs.Count - 1));
                log.Append(string.Format(Ci, "    COST2 {0} {1} {2}: OLD median {3:0.0000} ms, {2} median {4:0.0000} ms, diff median {5:+0.0000;-0.0000} ms (mean {6:+0.0000;-0.0000}, sd {7:0.0000}, se {8:0.0000}, {9} interleaved triples)\n",
                                         what, wx, row, dOld[K / 2], dNew[K / 2], diffs[K / 2], mean, sd, sd / System.Math.Sqrt(K), K));
                Flush();
            }
            SunShadows.HoldSky = false;
            try
            {
                // (1) the GPU's share of each row, per frame
                if (!skipGpu) foreach (var row in rows) Stats("GPU", row, Gpu, 24);
                // GPU-bound? the CPU's submit of a block against the block's whole time (drained)
                if (subN > 0) log.Append(string.Format(Ci, "    COST2 GPU {0}: OLD block of {1} redraws: CPU submit {2:0.00} ms, whole (drained) {3:0.00} ms\n", wx, M, subMs / subN, allMs / subN));
                // (2) the night map's redraw (CPU + GPU, drained): the row on against off
                if (rain) Stats("MAP", "wso", MapBlock, 12);
                // (3) the frame, the night map redrawn by every render of the row (worst case)
                var rt2 = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
                rt2.Create();
                double Frame(string m)
                {
                    SetMode(m);
                    if (globals != null) globals.Apply();
                    CarLights.PushGlobals();
                    StreetLights.Push(cam.transform.position, cam.transform.forward);
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt2 });
                    var prev = RenderTexture.active; RenderTexture.active = rt2; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 8; i++)
                    {
                        CarLights.PushGlobals();
                        StreetLights.Push(cam.transform.position, cam.transform.forward);
                        RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt2 });
                    }
                    prev = RenderTexture.active; RenderTexture.active = rt2; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev;
                    sw.Stop();
                    return sw.Elapsed.TotalMilliseconds / 8;
                }
                Stats("FRAME(redraw every frame)", "def", Frame, 15);
                rt2.Release(); Object.DestroyImmediate(rt2);
                // (4) last (the riskiest draw: pass 1 outside its feature's own setup reads the SSR targets the last
                // frame left): the GPU's share with the wet ones' "PSXWetSSR" pass drawn too
                if (ssr && n1 > 0 && !skipGpu)
                {
                    withSsr = true;
                    Stats("GPU+SSRPASS", "wso", Gpu, 16);
                    withSsr = false;
                }
            }
            finally
            {
                SunShadows.HoldSky = false;
                withSsr = false;
                lay.Release(); again.Release(); againSsr.Release();
                Object.DestroyImmediate(one);
                rt.Release(); Object.DestroyImmediate(rt);
                SetMode("old");
                if (globals != null) globals.Apply();
            }
        }

        // ------------------------------------------------------------------
        //  THE COMPILE CHECK: PSX/Lit's variants for D3D11 and GLES3 (the web
        //  and phone profiles' API), errors and DXBC instruction counts
        // ------------------------------------------------------------------
        static void CompileCheck()
        {
            var sets = new[] { new string[0], new[] { "PSX_HD" }, new[] { "PSX_FACADE" }, new[] { "PSX_FACADE", "PSX_HD" }, new[] { "PSX_SKYVIS" } };
            foreach (var name in new[] { "PSX/Lit", "PSX/LitR1Old", "PSX/LitR1NoWso", "PSX/LitR1NoRetro", "PSX/LitR1NoGlint" })
            {
                var sh = Shader.Find(name);
                if (sh == null) { log.Append($"COMPILE {name}: not in the project\n"); continue; }
                var sd = ShaderUtil.GetShaderData(sh);
                var sub = sd.GetSubshader(0);
                for (int pi = 0; pi < sub.PassCount; pi++)
                {
                    var pass = sub.GetPass(pi);
                    foreach (var kw in sets)
                    {
                        if (pi == 1 && kw.Length > 0 && kw[0] != "PSX_SKYVIS") continue;
                        foreach (var plat in new[] { ShaderCompilerPlatform.D3D, ShaderCompilerPlatform.GLES3x })
                        {
                            if (plat == ShaderCompilerPlatform.GLES3x && name != "PSX/Lit") continue;
                            var bt = plat == ShaderCompilerPlatform.D3D ? BuildTarget.StandaloneWindows64 : BuildTarget.Android;
                            var sb = new StringBuilder();
                            foreach (var st in new[] { ShaderType.Vertex, ShaderType.Fragment })
                            {
                                var info = pass.CompileVariant(st, kw, plat, bt, true);
                                int errs = 0;
                                if (info.Messages != null) foreach (var msg in info.Messages) if (msg.severity == ShaderCompilerMessageSeverity.Error) { errs++; if (errs <= 3) sb.Append($" [{msg.message} {msg.file}:{msg.line}]"); }
                                sb.Append($" {st} {(info.Success ? "ok" : "FAIL")} errors {errs}");
                                if (plat == ShaderCompilerPlatform.D3D && info.ShaderData != null) sb.Append(" " + DxbcStats(info.ShaderData));
                            }
                            log.Append($"COMPILE {name} pass {pi} [{string.Join("+", kw)}] {plat}:{sb}\n");
                        }
                    }
                }
            }
        }

        /// <summary>The DXBC STAT chunk: instructions, temp registers, dynamic flow control.</summary>
        static string DxbcStats(byte[] b)
        {
            for (int i = 0; i + 32 < b.Length; i++)
            {
                if (b[i] != 'D' || b[i + 1] != 'X' || b[i + 2] != 'B' || b[i + 3] != 'C') continue;
                int n = System.BitConverter.ToInt32(b, i + 28);
                for (int c = 0; c < n && i + 32 + 4 * c + 4 <= b.Length; c++)
                {
                    int off = i + System.BitConverter.ToInt32(b, i + 32 + 4 * c);
                    if (off + 8 > b.Length) break;
                    string cc = Encoding.ASCII.GetString(b, off, 4);
                    int d = off + 8;
                    if (cc == "STAT")
                        return $"instr {System.BitConverter.ToInt32(b, d)} temps {System.BitConverter.ToInt32(b, d + 4)} dynflow {System.BitConverter.ToInt32(b, d + 32)}";
                    if (cc != "SHEX" && cc != "SHDR") continue;
                    // no STAT (Unity strips it): count the program's own tokens - every opcode but the
                    // declarations (88..106) and custom data (53), the instruction count fxc prints
                    int len = System.BitConverter.ToInt32(b, d + 4), pos = 2, ins = 0, dcl = 0;
                    while (pos < len && d + pos * 4 + 4 <= b.Length)
                    {
                        uint tok = System.BitConverter.ToUInt32(b, d + pos * 4);
                        int op = (int)(tok & 0x7FF);
                        int l = op == 53 ? System.BitConverter.ToInt32(b, d + (pos + 1) * 4) : (int)((tok >> 24) & 0x7F);
                        if (l <= 0) break;
                        if (op == 53 || (op >= 88 && op <= 106)) dcl++; else ins++;
                        pos += l;
                    }
                    return $"instr {ins} (dcl {dcl}, {cc})";
                }
                return "no STAT/SHEX";
            }
            return "no DXBC";
        }
    }
}
