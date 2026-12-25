using System;
using System.Collections;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (clouds-1224) THE CLOUDS OVER A WHILE, in the game: the same place, day and hour under the old clouds and under CLOUDS
    /// THAT STAND (VolumetricClouds.Calm), the owner's CLOUDS: REAL EDGES on, as he plays.
    ///   standing: the game's own chase camera, 0, 2, 10 and 60 s, and a pause (two pictures half a second apart, compared)
    ///   the car's paint: a close look at the bonnet, 0 and 6 s
    ///   driving: the camera along the road at PSX_WLCLOUD_SPEED m/s (45), 0, 0.5, 1 and 2 s
    /// PSX_WLSHOTS_STATES=clouds PSX_WLSHOTS_CITY=i77 PSX_WLSHOTS_HOUR=4 PSX_CLOUD_DAY=168 PSX_WLCLOUD_LOOKS=old,new
    /// (i77b: slide 8's stretch of 12-24, four kilometres on from i77, his slide 9: the minute, driving and the other hours and
    /// weathers there, one picture up the road each, with the night's moon and a wet road; the pause, the paint and "drift" at i77)
    /// </summary>
    public partial class WeatherLayerShotsRunner
    {
        IEnumerator Clouds(string place)
        {
            WeatherLayers.Separate = true;
            RaceHandoff.Picks = new WeatherPicks(2, 1, 0, 0, 0);   // summer, partly cloudy, dry
            bool calm0 = VolumetricClouds.Calm, soft0 = VolumetricClouds.Soft, fine0 = VolumetricClouds.FineEdges;
            Vector3 f = car.transform.forward; f.y = 0f; f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f), stood = car.transform.position;
            float speed = float.Parse(WeatherLayerShots.Env("PSX_WLCLOUD_SPEED", "45"), I);
            string list = WeatherLayerShots.Env("PSX_WLCLOUD_TUNE", "");
            if (list != "") { yield return CloudTune(place, f, list); VolumetricClouds.Calm = calm0; VolumetricClouds.Soft = soft0; VolumetricClouds.FineEdges = fine0; yield break; }
            if (place.EndsWith("i77b"))   // the pictures that matter most, before anything else
            {
                foreach (bool on in new[] { true, false })
                {
                    VolumetricClouds.Calm = VolumetricClouds.Soft = on; VolumetricClouds.FineEdges = true; rig.on = false; SameSky();
                    RaceHandoffApplier.RefreshWorld();
                    for (int k = 0; k < 60; k++) yield return null;
                    bool good = CloudState("first " + (on ? "new" : "old"));
                    yield return At(default, default, 0f, false, () => Shot(place + "_clouds_first_" + (on ? "new" : "old")), 0);
                    if (!good) { Say("  STOPPED: the sky does not read the clouds' own map"); yield break; }
                }
            }
            foreach (var raw in WeatherLayerShots.Env("PSX_WLCLOUD_LOOKS", "old,new").Split(','))
            {
                string look = raw.Trim(); bool slide8 = place.EndsWith("i77b");
                if (slide8 && look == "drift") continue;
                bool drives = !slide8 || look.EndsWith("drive");
                if (look == "tour") { if (slide8) yield return CloudTour(place, f, "sunset,overcast_noon,night"); RaceHandoff.Picks = new WeatherPicks(2, 1, 0, 0, 0); continue; }
                VolumetricClouds.Calm = !look.StartsWith("old"); VolumetricClouds.Soft = look.StartsWith("new"); VolumetricClouds.FineEdges = !look.EndsWith("plain");   // "drift": slow, under the old light
                rig.on = false; SameSky();
                RaceHandoffApplier.RefreshWorld();
                for (int k = 0; k < (slide8 ? 40 : 150); k++) yield return null;
                VolumetricClouds.CloudsFor(Seasons.Now, out var cov, out var slab, out var wind);
                Say($"  clouds {look}: calm {VolumetricClouds.Calm}, soft {VolumetricClouds.Soft}, edges {VolumetricClouds.FineEdges}, running {VolumetricClouds.Active}; cover {cov.x:0.00}, kind {cov.y:0.00}, base {slab.x:0} m, tallest {slab.y:0} m, wind {wind.magnitude:0.0} m/s; sky {Seasons.Now.sky}");
                string tag = place + "_clouds_" + look.Replace("drive", "");
                float driven = 0f, t0 = Time.time, cpu0 = (float)VolumetricClouds.TickMsTotal; int n0 = VolumetricClouds.TickCount;
                foreach (int s in slide8 ? drives ? new int[0] : new[] { 0, 2, 10, 60 } : new[] { 0, 10 })
                {
                    // (the clouds' own steps at 60 a second, without drawing the frames between: a minute was 1800 pictures of a city)
                    if (slide8) { float to = s - (Time.time - t0) - driven; int n = Mathf.RoundToInt(to * 60f); if (n > 0) { VolumetricClouds.Drive(Camera.main.transform.position, Vector3.zero, n, 1f / 60f); driven += n / 60f; } }
                    else while (Time.time - t0 < s - 0.01f) yield return null;
                    yield return At(default, default, 0f, false, () => Shot(tag + "_stand_" + s.ToString("00")), 0);
                }
                Say($"     the map's processor cost {(VolumetricClouds.TickMsTotal - cpu0) / Mathf.Max(1, VolumetricClouds.TickCount - n0):0.000} ms a frame");
                if (look == "drift") continue;
                if (!slide8) {
                // a pause
                Time.timeScale = 0f;
                for (int k = 0; k < 160; k++) yield return null;
                Color32[] a = null, b = null;
                yield return At(default, default, 0f, false, () => a = Pixels(), 0);
                for (int k = 0; k < 15; k++) yield return null;
                yield return At(default, default, 0f, false, () => b = Pixels(), 0);
                Say("     paused, half a second apart, the upper half of the picture: " + Differ(a, b, b.Length / 2, b.Length));
                Time.timeScale = 1f;
                // the paint
                Vector3 bonnet = car.transform.position + f * 1.2f + Vector3.up * 0.7f, eye = bonnet + f * 1.6f + r * 1.3f + Vector3.up * 0.9f;
                foreach (int s in new[] { 0, 6 })
                {
                    yield return At(eye, Quaternion.LookRotation(bonnet - eye), 45f, true, () => Shot(tag + "_paint_" + s), 10);
                    for (int k = 0; k < 170; k++) yield return null;
                }
                }
                if (!drives) continue;
                // on the road: the camera alone goes (the sky is what is looked at)
                float d0 = Time.time; Vector3 from = stood + Vector3.up * 1.6f; Quaternion up = Quaternion.LookRotation(f + Vector3.up * 0.22f);
                rig.rot = up; rig.fov = 62f; rig.on = true; int shot = 0; float[] when = { 3f, 3.5f, 4f, 5f };
                while (shot < when.Length)
                {
                    float t = Time.time - d0;
                    rig.pos = from + f * (speed * (t - 3f)) + Vector3.up * Mathf.Max(0f, t - 3f) * 2f;
                    if (t >= when[shot] - 0.01f) { int s = Mathf.RoundToInt((when[shot] - 3f) * 10f); late = () => Shot(tag + "_drive_" + s.ToString("00")); lateWait = 0; shot++; }
                    yield return null;
                }
                rig.on = false;
            }
            if (place.EndsWith("i77b")) yield return CloudTour(place, f, "wet_sunset,storm_noon,dawn,noon,overcast_sunset");
            VolumetricClouds.Calm = calm0; VolumetricClouds.Soft = soft0; VolumetricClouds.FineEdges = fine0;
        }

        /// <summary>Other hours and weathers, old beside new: up the road, and for the wet road from low over it.</summary>
        IEnumerator CloudTour(string place, Vector3 f, string ids)
        {
            int hour0 = RaceHandoff.TimeOfDayIndex;
            VolumetricClouds.FineEdges = true;
            foreach (var (id, hour, sky, road) in new[] { ("noon", TimeOfDay.Noon, 1, 0), ("overcast_noon", TimeOfDay.Noon, 2, 0), ("storm_noon", TimeOfDay.Noon, 3, 0), ("night", TimeOfDay.Night, 1, 0),
                         ("sunset", TimeOfDay.Sunset, 1, 0), ("wet_sunset", TimeOfDay.Sunset, 1, 2), ("dawn", TimeOfDay.Dawn, 1, 0), ("afternoon", TimeOfDay.Afternoon, 1, 0), ("overcast_sunset", TimeOfDay.Sunset, 2, 0) })
            {
                if (Array.IndexOf(ids.Split(','), id) < 0) continue;
                RaceHandoff.TimeOfDayIndex = hour;
                RaceHandoff.Picks = new WeatherPicks(2, sky, 0, road, road > 0 ? 1 : 0);
                foreach (bool on in new[] { false, true })
                {
                    VolumetricClouds.Calm = VolumetricClouds.Soft = on;
                    rig.on = false; RaceHandoffApplier.RefreshWorld();
                    for (int k = 0; k < 130; k++) yield return null;
                    PSXTexDecode.StampAll();
                    Vector3 eye = car.transform.position + f * 6f + Vector3.up * (road > 0 ? 0.9f : 1.6f);
                    Quaternion q = Quaternion.LookRotation(f + Vector3.up * (road > 0 ? -0.02f : 0.25f));

                    if (id == "night") { Vector3 m = Shader.GetGlobalVector("_PSXMoonDir"); Say($"     the moon {m}"); if (m.y > 0.05f) q = Quaternion.LookRotation(m + Vector3.down * 0.15f); }
                    yield return At(eye, q, 62f, true, () => Shot(place + "_clouds_tour_" + id + (on ? "_new" : "_old")), 20);
                }
                Say($"     tour {id}: {Seasons.FiveLine(Seasons.Now, Seasons.Current)}, sky {Seasons.Now.sky}, clouds running {VolumetricClouds.Active}");
            }
            RaceHandoff.TimeOfDayIndex = hour0; rig.on = false;
        }

        /// <summary>
        /// PSX_WLCLOUD_TUNE=file: one picture for each line "name hour sky Field=1.0 ..." (fields of VolumetricClouds; calm, soft, white; s=10 for a
        /// second picture ten seconds on). Lines added while it runs are taken too, until one says END: a city is loaded once.
        /// </summary>
        IEnumerator CloudTune(string place, Vector3 f, string file)
        {
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            var was = new System.Collections.Generic.Dictionary<string, float>(); int done = 0; string last = "";
            var push = typeof(VolumetricClouds).GetMethod("PushCalm", F);
            // (the sky's small picture that the wet road, the sea and the glass of the houses read is drawn every 3 s: drawn here before each picture)
            var mirror = typeof(DynamicSky).GetMethod("RenderPanorama", F);
            VolumetricClouds.FineEdges = true;
            while (true)
            {
                string[] lines; try { lines = System.IO.File.ReadAllLines(file); } catch (Exception) { lines = new string[0]; }
                if (done >= lines.Length) { yield return new WaitForSecondsRealtime(0.5f); continue; }
                string line = lines[done++].Trim(); if (line == "" || line[0] == '#') continue;
                if (line == "END") yield break;
                var w = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int only = w[0].IndexOf(':'); if (only >= 0) { if (!place.StartsWith(w[0].Substring(0, only))) continue; w[0] = w[0].Substring(only + 1); }   // ("LakeLure:name": a line for that place alone)
                foreach (var k in was) typeof(VolumetricClouds).GetField(k.Key, F).SetValue(null, k.Value);
                bool calm = true, soft = true, white = false, paint = false, low = false, cost = false, film = false; int amb = 0, road = 0, settle = 0; float speed = -1f, ahead = 0f, each = 0f; Look(null, 0f); int later = 0, lines0 = 0, hour = int.Parse(w[1], I), sky = int.Parse(w[2], I);
                for (int i = 3; i < w.Length; i++)
                {
                    var kv = w[i].Split('='); float v = float.Parse(kv[1], I);
                    if (kv[0] == "calm") calm = v > 0f; else if (kv[0] == "soft") soft = v > 0f; else if (kv[0] == "white") white = v > 0f; else if (kv[0] == "amb") amb = (int)v; else if (kv[0] == "road") road = (int)v; else if (kv[0] == "low") low = v > 0f; else if (kv[0] == "cost") { cost = v > 0f; lines0 = (int)v; } else if (kv[0] == "film") film = v > 0f; else if (Look(kv[0], v)) { } else if (kv[0] == "wait") settle = (int)v; else if (kv[0] == "s") later = (int)v; else if (kv[0] == "v") speed = v; else if (kv[0] == "for") ahead = v; else if (kv[0] == "each") each = v; else if (kv[0] == "paint") paint = v > 0f;
                    else { var field = typeof(VolumetricClouds).GetField(kv[0], F); if (field == null) { Say("  no field " + kv[0]); continue; } if (!was.ContainsKey(kv[0])) was[kv[0]] = (float)field.GetValue(null); field.SetValue(null, v); }
                }
                VolumetricClouds.Calm = !calm; VolumetricClouds.Calm = calm; VolumetricClouds.Soft = soft; VolumetricClouds.White = white; push.Invoke(null, null); SameSky(); LookSky();   // (off and on: a fresh map)
                string state = $"{hour} {sky} {amb} {road} {date}";
                if (state != last)
                {
                    RaceHandoff.TimeOfDayIndex = hour; RaceHandoff.Picks = new WeatherPicks(2, sky, amb, road, road > 0 ? 1 : 0); if (date > 0) RaceHandoff.CalendarDay = date; rig.on = false; last = state;
                    string first0 = Environment.GetEnvironmentVariable("PSX_SHOWER_FIRST");
                    if (amb > 0)   // (a shower over the car, as in the states' pictures)
                    {
                        Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", "-70"); RaceHandoff.ShowerSeed = 1224;
                        rig.pos = car.transform.position + Vector3.up; rig.rot = car.transform.rotation; rig.fov = 62f; rig.on = true; yield return null; yield return null;
                    }
                    RaceHandoffApplier.RefreshWorld(); yield return null; yield return null; Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", first0);
                    for (int k = 0; k < (amb > 0 ? 130 : 40); k++) yield return null;
                    PSXTexDecode.StampAll(); rig.on = false; SameSky(); LookSky();
                    if (amb > 0) Say($"  {w[0]}: {Seasons.FiveLine(Seasons.Now, Seasons.Current)}{Shower()}");
                }
                if (glowCost > 0) { yield return GlowCost(w[0], glowCost); continue; }
                if (aim > 0 || head >= 0f) { yield return LookAt(place + "_tune_" + w[0], f); mirror.Invoke(null, null); Say("  look " + line); continue; }
                if (cost && lines0 > 1) { yield return CloudCostPair(w[0], f, lines0, white); continue; }
                if (cost) { yield return CloudCost(w[0], f); continue; }
                if (paint)   // the sky in the car's paint, and ten seconds on
                {
                    foreach (var c in car.GetComponentsInChildren<Renderer>(true)) c.forceRenderingOff = false;
                    Vector3 r = Vector3.Cross(Vector3.up, f), bonnet = car.transform.position + f * 1.2f + Vector3.up * 0.7f, close = bonnet + f * 1.6f + r * 1.3f + Vector3.up * 0.9f;
                    for (int k = 0; k < 90; k++) yield return null;      // (the time runs: the paint's six views round the car stand while it is held, CarReflections, and with them its sky)
                    foreach (int s in new[] { 0, 10 })
                    {
                        rig.pos = close; rig.rot = Quaternion.LookRotation(bonnet - close); rig.fov = 45f; rig.on = true; yield return null;
                        VolumetricClouds.Drive(close, Vector3.zero, s == 0 ? 240 : 600, 1f / 60f); mirror.Invoke(null, null);
                        for (int k = 0; k < 24; k++) yield return null;
                        late = () => Shot(place + "_paint_" + w[0] + "_" + s); lateWait = 0; for (int k = 0; k < 2; k++) yield return null;
                    }
                    rig.on = false; Say("  paint " + line); continue;
                }
                if (speed >= 0f) { yield return CloudSeries(place + "_run_" + w[0], f, calm, speed, ahead, each, film); Say("  run " + line); continue; }
                for (int k = 0; k < 90 + settle; k++) yield return null;
                mirror.Invoke(null, null);
                Vector3 eye = car.transform.position + f * 6f + Vector3.up * 1.6f; Quaternion q = Quaternion.LookRotation(f + Vector3.up * 0.25f);
                if (low) { eye += Vector3.down * 0.7f; q = Quaternion.LookRotation(f + Vector3.down * 0.02f); }   // (the sky and the road's mirror of it)
                yield return At(eye, q, 62f, true, () => Shot(place + "_tune_" + w[0]), 6);
                if (later > 0) { VolumetricClouds.Drive(eye, Vector3.zero, later * 60, 1f / 60f); yield return At(eye, q, 62f, true, () => Shot(place + "_tune_" + w[0] + "_later"), 6); }
                Say("  tune " + line);
            }
        }

        /// <summary>
        /// What the clouds cost here: 240 frames of the map back to back, and the whole picture at 1920 x 1080, 40 times, the card drained
        /// before and after (wall ms: an upper bound); the middle one of five. Compare lines of one run only.
        /// </summary>
        IEnumerator CloudCost(string name, Vector3 f)
        {
            Vector3 eye = car.transform.position + f * 6f + Vector3.up * 1.6f; rig.pos = eye; rig.rot = Quaternion.LookRotation(f + Vector3.up * 0.25f); rig.fov = 62f; rig.on = true;
            for (int k = 0; k < 30; k++) yield return null;
            var rt = new RenderTexture(1920, 1080, 32, RenderTextureFormat.ARGB32); rt.Create(); var one = new Texture2D(1, 1, TextureFormat.RGB24, false); var cam = Camera.main;
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            void Drain() { var old = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = old; }
            var map = new float[5]; var cpu = new float[5]; var all = new float[5];
            for (int n = 0; n < 5; n++)
            {
                Vector2 b = VolumetricClouds.Benchmark(eye, 240); map[n] = b.x; cpu[n] = b.y; yield return null;
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); Drain();
                var sw = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 40; k++) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                Drain(); all[n] = (float)sw.Elapsed.TotalMilliseconds / 40f; yield return null;
            }
            Array.Sort(map); Array.Sort(cpu); Array.Sort(all); Destroy(one); rt.Release(); rig.on = false;
            Say($"  COST {name}: calm {VolumetricClouds.Calm}, white {VolumetricClouds.White}: the map {map[2]:0.000} ms a frame (least {map[0]:0.000}), its processor share {cpu[2]:0.000}; the whole picture {all[2]:0.00} ms (least {all[0]:0.00})");
        }

        /// <summary>One frame of the film: the middle half of the picture, as a JPG (a PNG takes ten times as long to pack).</summary>
        void FilmShot(string name)
        {
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H; CarDotsShots.W = 1920; CarDotsShots.H = 1080; CarDotsShots.BeforeRender = LightLookShots.QueueForest;
            var tex = CarDotsShots.Render(Camera.main, FindAnyObjectByType<PSXCameraOutput>(), true); CarDotsShots.W = w0; CarDotsShots.H = h0; CarDotsShots.BeforeRender = null;
            if (tex == null) { Say("  no picture " + name); return; }
            var half = new Texture2D(960, 1080, TextureFormat.RGB24, false); half.SetPixels(tex.GetPixels(480, 0, 960, 1080)); half.Apply(false);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(shots, "wl_" + name + ".jpg"), half.EncodeToJPG(97)); Destroy(tex); Destroy(half);
        }

        /// <summary>
        /// OLD and the calm look by turns, eleven rounds in one go (cost=LINES: a picture so many lines high; the owner's 3D view has 1447), so
        /// that a neighbour's work on the card falls on both: the map's ms a frame and the picture's, the middle one of each and of the differences.
        /// </summary>
        IEnumerator CloudCostPair(string name, Vector3 f, int lines, bool white)
        {
            const int N = 11; Vector3 eye = car.transform.position + f * 6f + Vector3.up * 1.6f; rig.pos = eye; rig.rot = Quaternion.LookRotation(f + Vector3.up * 0.25f); rig.fov = 62f; rig.on = true;
            for (int k = 0; k < 30; k++) yield return null;
            var rt = new RenderTexture(Mathf.RoundToInt(lines * 16f / 9f), lines, 32, RenderTextureFormat.ARGB32); rt.Create(); var one = new Texture2D(1, 1, TextureFormat.RGB24, false); var cam = Camera.main;
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            void Drain() { var old = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = old; }
            var map = new[] { new float[N], new float[N] }; var all = new[] { new float[N], new float[N] }; var dm = new float[N]; var da = new float[N];
            for (int n = 0; n < N; n++)
            {
                for (int h = 0; h < 2; h++)
                {
                    int look = (n & 1) == 0 ? h : 1 - h;
                    VolumetricClouds.Calm = look == 1; VolumetricClouds.White = look == 1 && white; SameSky(); eye = VolumetricClouds.Drive(eye, Vector3.zero, 60, 1f / 60f);
                    for (int k = 0; k < 4; k++) yield return null;
                    map[look][n] = VolumetricClouds.Benchmark(eye, 240).x; yield return null;
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); Drain();
                    var sw = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 40; k++) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                    Drain(); all[look][n] = (float)sw.Elapsed.TotalMilliseconds / 40f; yield return null;
                }
                dm[n] = map[1][n] - map[0][n]; da[n] = all[1][n] - all[0][n];
            }
            float Mid(float[] a) { var b = (float[])a.Clone(); Array.Sort(b); return b[N / 2]; }
            var da2 = (float[])da.Clone(); Array.Sort(da2);
            Say($"  COST BY TURNS {name}: {rt.width}x{rt.height}, white {white}, {N} rounds: the map OLD {Mid(map[0]):0.000} | NEW {Mid(map[1]):0.000} ms a frame (difference {Mid(dm):+0.000;-0.000}); " +
                $"the picture OLD {Mid(all[0]):0.00} | NEW {Mid(all[1]):0.00} ms (difference {Mid(da):+0.00;-0.00}, the middle half of the rounds {da2[N / 4]:+0.00;-0.00} to {da2[N - 1 - N / 4]:+0.00;-0.00})");
            Destroy(one); rt.Release(); rig.on = false;
        }

        /// <summary>
        /// The sky at speed (v=MPS for=SECONDS each=SECONDS in the list; each 0: at 0, 0.5, 2 and 10 s): the clouds' own steps, sixty a
        /// second, four seconds of them before the first picture, the eye going up the road; the picture's clock stands meanwhile.
        /// Old and new have the same clouds over the same place at 0 s.
        /// </summary>
        IEnumerator CloudSeries(string tag, Vector3 f, bool calm, float speed, float seconds, float each, bool film)
        {
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            void Put(string n, object v) => typeof(VolumetricClouds).GetField(n, F).SetValue(null, v);
            T Get<T>(string n) => (T)typeof(VolumetricClouds).GetField(n, F).GetValue(null);
            var times = new System.Collections.Generic.List<float>();
            if (each > 0f) for (int k = 0; k * each <= seconds + 0.001f; k++) times.Add(k * each); else times.AddRange(new[] { 0f, 0.5f, 2f, 10f });
            Vector3 go = f * speed + Vector3.up * (speed > 0f ? 1.5f : 0f), eye = car.transform.position + f * 6f + Vector3.up * (speed > 0f ? 4f : 1.6f); Quaternion q = Quaternion.LookRotation(f + Vector3.up * 0.25f);
            Time.timeScale = 0f; rig.pos = eye; rig.rot = q; rig.fov = 62f; rig.on = true;
            for (int k = 0; k < 40; k++) yield return null;
            Vector2 w0 = new Vector2(4000f, 2500f), wv = Get<Vector2>("windVel"); float four = 4f, slide = calm ? Get<float>("CalmSlide") : 1f, up = calm ? Get<float>("CalmRise") : 0.7f;
            Vector2 at = w0 - wv * (four * (calm ? Get<float>("CalmWind") : 1f)), s0 = w0 - wv * (four * slide);
            if (calm) at += new Vector2(go.x, go.z) * (four * (1f - Get<float>("CalmPass")));
            Put("wind", at); Put("rise", -four * up); Put("body", new Vector3(s0.x * 0.06f, -four * up, s0.y * 0.06f)); Put("bits", new Vector3(s0.x * 0.12f, -four * up * 1.6f, s0.y * 0.12f));
            Put("carry", Vector2.zero); Put("anchor", Vector2.zero); Put("pass", -1f); Put("reset", true);
            eye = VolumetricClouds.Drive(eye - go * four, go, 240, 1f / 60f); float t = 0f;
            foreach (float to in times)
            {
                int n = Mathf.RoundToInt((to - t) * 60f); if (n > 0) eye = VolumetricClouds.Drive(eye, go, n, 1f / 60f); t = to;
                rig.pos = eye; string name = tag + "_" + to.ToString("00.0", I);
                for (int k = 0; k < 2; k++) yield return null;
                if (film) late = () => FilmShot(name.Substring(0, name.LastIndexOf('_')) + "_f" + Mathf.RoundToInt(to / each).ToString("0000")); else late = () => Shot(name);
                lateWait = 0;
                for (int k = 0; k < 2; k++) yield return null;
            }
            rig.on = false; Time.timeScale = 1f; VolumetricClouds.Calm = !calm;   // (the next one begins afresh)
        }

        /// <summary>Old and new under the same field of clouds: the wind's way so far is put to one place.</summary>
        static void SameSky()
        {
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            typeof(VolumetricClouds).GetField("wind", F)?.SetValue(null, new Vector2(4000f, 2500f));
            typeof(VolumetricClouds).GetField("rise", F)?.SetValue(null, 0f);
            typeof(VolumetricClouds).GetField("body", F)?.SetValue(null, new Vector3(240f, 0f, 150f)); typeof(VolumetricClouds).GetField("bits", F)?.SetValue(null, new Vector3(480f, 0f, 300f));
        }

        /// <summary>What the sky really reads: the finished map by name, each target's least and most, the clock, the values.
        /// False: it is not the clouds' own map, and no picture is worth taking.</summary>
        bool CloudState(string when)
        {
            var bind = typeof(VolumetricClouds).GetMethod("Bind", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            if (bind != null)
            {
                var go = (Action)Delegate.CreateDelegate(typeof(Action), bind); go();
                var sw = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 10000; k++) go();
                Say($"  the inputs said again: {sw.Elapsed.TotalMilliseconds / 10.0:0.00} microseconds a step");
            }
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            object Get(string n) => typeof(VolumetricClouds).GetField(n, F)?.GetValue(null);
            var g = Shader.GetGlobalTexture("_PSXVolMap"); var a = Get("mapA") as RenderTexture; var b = Get("mapB") as RenderTexture;
            bool ours = g != null && (g == a || g == b);
            Say($"  CLOUD STATE {when}: the sky reads {(g == null ? "NOTHING" : g.name + " " + g.width + "x" + g.height)}{(ours ? "" : " (NOT THE CLOUDS' OWN MAP)")}, on {Shader.GetGlobalFloat("_PSXVolOn")}, active {VolumetricClouds.Active}, paused {VolumetricClouds.Paused}, " +
                $"standing {PictureClock.Standing}, ticks {VolumetricClouds.TickCount}, since reset {Get("sinceReset")}, frame {Time.frameCount}, async {UnityEditor.ShaderUtil.allowAsyncCompilation}, compiling {UnityEditor.ShaderUtil.anythingCompiling}");
            float widest = 0f;
            foreach (var n in new[] { "mapA", "mapB", "compact", "range" })
            {
                var m = Get(n) as RenderTexture; if (m == null) { Say("     " + n + ": none"); continue; }
                var t = new Texture2D(m.width, m.height, TextureFormat.RGBAFloat, false, true); var old = RenderTexture.active; RenderTexture.active = m;
                t.ReadPixels(new Rect(0, 0, m.width, m.height), 0, 0); RenderTexture.active = old;
                Vector4 lo = Vector4.one * 1e9f, hi = -lo; foreach (var v in t.GetPixelData<Vector4>(0)) { lo = Vector4.Min(lo, v); hi = Vector4.Max(hi, v); }
                DestroyImmediate(t); if (n == "mapA" || n == "mapB") widest = Mathf.Max(widest, hi.w - lo.w);
                Say($"     {n}: made {m.IsCreated()}, {lo.ToString("0.###")} to {hi.ToString("0.###")}");
            }
            var s = new System.Text.StringBuilder("    ");
            foreach (var n in new[] { "_PSXVolCov", "_PSXVolSlab", "_PSXVolLightDir", "_PSXVolEye", "_PSXVolCalm", "_PSXVolLook", "_PSXVolForm", "_PSXVolThin", "_PSXVolSoft", "_PSXVolHere", "_PSXVolFine", "_PSXVolDrift", "_PSXVolCells" })
                s.Append(' ').Append(n.Substring(7)).Append(Shader.GetGlobalVector(n).ToString("0.####"));
            Say(s.ToString());
            return ours && widest > 0.05f;
        }

        static Color32[] Pixels()
        {
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H; CarDotsShots.W = 960; CarDotsShots.H = 540;
            CarDotsShots.BeforeRender = LightLookShots.QueueForest;
            var tex = CarDotsShots.Render(Camera.main, FindAnyObjectByType<PSXCameraOutput>(), true);
            CarDotsShots.W = w0; CarDotsShots.H = h0; CarDotsShots.BeforeRender = null;
            var px = tex.GetPixels32(); Destroy(tex); return px;
        }

        static string Differ(Color32[] a, Color32[] b, int from, int to)
        {
            long s = 0; int over = 0, most = 0;
            for (int i = from; i < to; i++) { int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)); s += d; if (d > 2) over++; if (d > most) most = d; }
            return $"mean {(double)s / (to - from):0.000} levels, over 2 levels {100.0 * over / (to - from):0.00} %, most {most}";
        }
    }
}
