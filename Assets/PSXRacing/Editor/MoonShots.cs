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
                    // a low new moon for the driver's eye: 27 Oct 1999 23:15, 22 degrees up in the east
                    string drvDate = Env("PSX_MOON_DRIVE_DATE", "1999-10-27");
                    MoonSky.On = true; SetDate(drvDate);
                    Apply(night, sun);
                    Vector3 newDir = MoonSky.Last.moonDir;
                    Debug.Log("[Moon] " + venue + " drive date: " + MoonSky.Describe(MoonSky.Last));

                    Vector3 eye = player.transform.position + Vector3.up * 1.25f;
                    Vector3 chase = player.transform.position - player.transform.forward * 6.5f + Vector3.up * 2.2f;
                    foreach (bool on in new[] { false, true })
                    {
                        MoonSky.On = on; SetDate(on ? drvDate : null);
                        Apply(night, sun);
                        string m = on ? "new" : "old";
                        Shoot(cam, $"moon_{venue}_drv_tonew_{m}", eye, newDir);
                        Shoot(cam, $"moon_{venue}_drv_toold_{m}", eye, oldDir);
                        Shoot(cam, $"moon_{venue}_chase_tonew_{m}", chase, newDir);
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
