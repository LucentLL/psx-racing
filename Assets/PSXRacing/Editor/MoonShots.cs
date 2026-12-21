using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE MOON's pictures (moon-1221, MoonSky.cs): per venue, a clear NIGHT in the player's sky mode, OLD
    /// (the plain disc: MoonSky.On false) and NEW from the same eye - toward the new moon and toward where
    /// the old one hung - and, NEW only, close-ups through a 5-degree lens: eight phases on real 1999
    /// dates (each at the hour that night the moon stands highest), low vs high, closest vs farthest.
    /// Screenshots\moon_*.png; the sheet is laid out from them by the caller.
    ///
    ///   tools\moon-shots.ps1 [-Venues "LakeLure,Charlotte"] [-Dynamic]
    /// </summary>
    public static class MoonShots
    {
        public static void Capture()
        {
            string[] venues = Env("PSX_MOON_VENUES", "LakeLure,Charlotte").Split(',');
            bool dyn = Env("PSX_MOON_SKY", "photo") == "dynamic";
            SkyModePrefs.ToolSky = dyn ? 1 : 0;
            int oldWeather = RaceHandoff.WeatherOverride;
            RaceHandoff.WeatherOverride = -1;
            bool first = true;
            CompileCheck();
            try
            {
                foreach (string venue in venues)
                {
                    var def = System.Array.Find(TrackCatalog.All, d => d.id == venue);
                    if (def == null) { Debug.LogError("[Moon] no venue " + venue); continue; }
                    if (!PSXScreenshotTool.Open(def, out var cam, out var player)) continue;
                    var sun = GameObject.Find("Sun")?.GetComponent<Light>();
                    Seasons.Forced = null; Seasons.Invalidate();
                    var w = Seasons.Now;
                    w.fog = false; w.sky = SkyKind.Clear; w.precip = PrecipKind.None; w.precipRate = 0f;
                    Seasons.Forced = w;
                    int night = TimeOfDay.Night;

                    // the old moon's direction: the hour's light as the old code aimed it
                    MoonSky.On = false; SetDate(null);
                    Apply(night, sun);
                    Vector3 oldDir = sun != null ? -sun.transform.forward : Vector3.up;
                    Vector3 eye = player.transform.position + Vector3.up * 1.25f;
                    Vector3 chase = player.transform.position - player.transform.forward * 6.5f + Vector3.up * 2.2f;

                    // MOON-2's nights: a full moon high, a low amber moon, a crescent, a moonless night. Each
                    // NEW, then OLD from the same eyes (the old moon is the same every night); a moon that is
                    // down is looked for where the old one hung (where the photograph's painted-out disc was)
                    var nights = new[] {
                        ("fullhigh", "1999-12-22T23:15"), ("lowamber", AtAlt("1999-10-28", 5f)),
                        ("crescent", Highest("1999-11-12")), ("moonless", "1999-11-08T23:15") };
                    foreach (var (tag, date) in nights)
                    {
                        MoonSky.On = true; SetDate(date);
                        Apply(night, sun);
                        bool up = MoonSky.Last.altDeg > 0.5;
                        Vector3 look = up ? MoonSky.Last.moonDir : oldDir;
                        Debug.Log($"[Moon] {venue} {tag}: {MoonSky.Describe(MoonSky.Last)}  light x{(sun != null ? sun.intensity : 0f):0.000}");
                        foreach (bool on in new[] { true, false })
                        {
                            MoonSky.On = on; SetDate(on ? date : null);
                            Apply(night, sun);
                            string m = on ? "new" : "old";
                            Shoot(cam, $"moon_{venue}_{tag}_drv_{m}", eye, look);
                            Shoot(cam, $"moon_{venue}_{tag}_chase_{m}", chase, look);
                            if (tag == "fullhigh" || tag == "crescent" || tag == "lowamber")
                            {
                                PSXScreenshotTool.HeightOverride = 1080;
                                try { Shoot(cam, $"moon_{venue}_{tag}_drv1080_{m}", eye, look); }
                                finally { PSXScreenshotTool.HeightOverride = 0; }
                            }
                            if (on && up) Shoot(cam, $"moon_{venue}_{tag}_toold_new", eye, oldDir);
                        }
                    }
                    if (!first) continue;
                    first = false;
                    // the close-ups (the sky only: aimed up past the land), NEW
                    MoonSky.On = true;
                    float fov = cam.fieldOfView;
                    cam.fieldOfView = 5f;
                    try
                    {
                        string[] phases = { "1999-11-08", "1999-11-11", "1999-11-16", "1999-11-19", "1999-11-23", "1999-11-27", "1999-12-01", "1999-12-04" };
                        for (int i = 0; i < phases.Length; i++)
                            CloseUp(cam, sun, night, eye, $"moon_phase{i}", Highest(phases[i]));
                        CloseUp(cam, sun, night, eye, "moon_low", AtAlt("1999-12-22", 4f));
                        CloseUp(cam, sun, night, eye, "moon_high", Highest("1999-12-22"));
                        CloseUp(cam, sun, night, eye, "moon_closest", Highest("1999-12-22"));
                        CloseUp(cam, sun, night, eye, "moon_farthest", Highest("1999-10-13"));
                        // FRAME COST, rough: the same full-moon view drawn 120 times each way, wall clock with a
                        // readback per frame (the disc is ~180 px tall through this lens: the most it costs)
                        SetDate(Highest("1999-11-23"));
                        foreach (bool on in new[] { false, true, false, true })
                        {
                            MoonSky.On = on; Apply(night, sun);
                            cam.transform.rotation = Quaternion.LookRotation(MoonSky.Last.moonDir, Vector3.up);
                            Debug.Log($"[Moon] frame cost, moon {(on ? "NEW" : "OLD")}: {Bench(cam, eye, 120):0.000} ms/frame wall");
                        }
                        MoonSky.On = true;
                    }
                    finally { cam.fieldOfView = fov; }
                }
            }
            finally
            {
                SetDate(null);
                MoonSky.On = System.Environment.GetEnvironmentVariable("PSX_MOON2") == "1";
                Seasons.Forced = null; Seasons.Invalidate();
                RaceHandoff.WeatherOverride = oldWeather;
                SkyModePrefs.ToolSky = -1;
            }
            Debug.Log("[Moon] Screenshots written to Screenshots\\moon_*");
        }

        /// <summary>PSX/Sky and the dynamic sky's panorama shader compiled for the PC (D3D11) and the Android
        /// tier (GLES 3, Vulkan), every pass, vertex and fragment.</summary>
        static void CompileCheck()
        {
            int bad = 0;
            foreach (string name in new[] { "PSX/Sky", "Hidden/PSX/SkyEquirect" })
            {
                var sh = Shader.Find(name);
                if (sh == null) { Debug.LogError("[Moon] compile " + name + ": NOT FOUND"); bad++; continue; }
                var data = UnityEditor.ShaderUtil.GetShaderData(sh);
                for (int s = 0; s < data.SubshaderCount; s++)
                {
                    var sub = data.GetSubshader(s);
                    for (int p = 0; p < sub.PassCount; p++)
                        foreach (var (plat, target) in new[] {
                            (UnityEditor.Rendering.ShaderCompilerPlatform.D3D, UnityEditor.BuildTarget.StandaloneWindows64),
                            (UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x, UnityEditor.BuildTarget.Android),
                            (UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan, UnityEditor.BuildTarget.Android) })
                            foreach (var st in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                            {
                                var info = sub.GetPass(p).CompileVariant(st, new string[0], plat, target);
                                string msgs = "";
                                foreach (var m in info.Messages)
                                    if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) msgs += " | " + m.message + " (line " + m.line + ")";
                                if (!info.Success) bad++;
                                Debug.Log($"[Moon] compile {name} pass {p} {plat} {st}: {(info.Success ? "OK" : "FAILED")}{msgs}");
                            }
                }
            }
            Debug.Log("[Moon] compile check: " + (bad == 0 ? "ALL OK (PC D3D11, Android GLES3 + Vulkan)" : bad + " FAILURE(S)"));
        }

        static void Apply(int hour, Light sun)
        {
            TimeOfDay.Apply(hour, sun);
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
        }

        static double Bench(Camera cam, Vector3 eye, int n)
        {
            var rt = new RenderTexture(852, 480, 24, RenderTextureFormat.ARGB32);
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var prev = cam.targetTexture;
            cam.transform.position = eye;
            cam.targetTexture = rt;
            try
            {
                for (int i = 0; i < 5; i++) cam.Render();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < n; i++)
                {
                    cam.Render();
                    RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(false);
                }
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds / n;
            }
            finally
            {
                RenderTexture.active = null; cam.targetTexture = prev;
                Object.DestroyImmediate(rt); Object.DestroyImmediate(one);
            }
        }

        static void SetDate(string d) => System.Environment.SetEnvironmentVariable("PSX_MOON_DATE", d);

        static void Shoot(Camera cam, string name, Vector3 eye, Vector3 toward)
        {
            Vector3 flat = new Vector3(toward.x, 0f, toward.z);
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
            // the moon a third of the way down from the frame's top where it can be; the road in the frame
            float el = Mathf.Asin(Mathf.Clamp(toward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float pitch = Mathf.Clamp(el - 8f, 0f, 30f);
            var rot = Quaternion.LookRotation(flat.normalized) * Quaternion.Euler(-pitch, 0f, 0f);
            PSXScreenshotTool.ShotAs(cam, name, eye, rot);
        }

        static void CloseUp(Camera cam, Light sun, int night, Vector3 eye, string name, string date)
        {
            SetDate(date);
            Apply(night, sun);
            var s = MoonSky.Last;
            Debug.Log("[Moon] " + name + ": " + MoonSky.Describe(s));
            PSXScreenshotTool.ShotAs(cam, name, eye, Quaternion.LookRotation(s.moonDir, Vector3.up));
        }

        /// <summary>The local time that night (18:00 to 06:00) the moon stands highest; for a new moon,
        /// that day's highest.</summary>
        static string Highest(string date)
        {
            var d0 = System.DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture);
            System.DateTime best = d0.AddHours(23.25); double bestAlt = -99;
            for (int m = 0; m < 24 * 60; m += 10)
            {
                var t = d0.AddHours(6).AddMinutes(m);
                var s = MoonSky.Compute(MoonSky.ToUtc(t), 35.23, -80.84);
                bool nightTime = s.sunAltDeg < -12.0;
                double score = s.altDeg + (nightTime ? 100.0 : 0.0);
                if (score > bestAlt) { bestAlt = score; best = t; }
            }
            return best.ToString("yyyy-MM-ddTHH:mm");
        }

        /// <summary>The evening time the moon first reaches an altitude (rising).</summary>
        static string AtAlt(string date, float alt)
        {
            var d0 = System.DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture);
            for (int m = 12 * 60; m < 36 * 60; m += 2)
            {
                var t = d0.AddMinutes(m);
                if (MoonSky.Compute(MoonSky.ToUtc(t), 35.23, -80.84).altDeg >= alt) return t.ToString("yyyy-MM-ddTHH:mm");
            }
            return date;
        }

        static string Env(string key, string fallback)
        {
            string v = System.Environment.GetEnvironmentVariable(key);
            return string.IsNullOrEmpty(v) ? fallback : v;
        }
    }
}
