using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE MOON's pictures (moon-1221, MoonSky.cs), from where a player sees it: the game's own chase rig and
    /// the driver's eye on a road that heads at the moon, the car's lamps on it, the city's tiles and street
    /// lamps built round it. For every case the road is SEARCHED for a place whose chase frame has the moon in
    /// open sky (drawn twice, with and without the disc, and the pixels counted), so a frame without a moon in
    /// it is a finding about the venue, not about where a tool happened to stand.
    ///
    /// Per venue: OLD at the best place for the old disc (always the same bearing), then per night NEW at the
    /// best place for that night's moon and OLD from the same eye (what the night's light does to the road);
    /// a crescent at dusk, sunset and dawn; the computed sky; the disc at three sizes; the photograph with its
    /// painted moon gone. Close-ups through a 7-degree lens: eight phases, low, high, closest, farthest. And in
    /// the same run the shaders compiled for the PC and the Android tier, and the sky's cost OLD against NEW.
    /// Screenshots\moon_*.png and the [Moon] lines of the log; tools\moon-sheets.py lays them out.
    ///
    ///   tools\moon-shots.ps1 [-Venues "LakeLure,Charlotte"] [-Quick]
    /// </summary>
    public static class MoonShots
    {
        struct Case { public string tag; public int hour; public string date; }
        static Camera cam;
        static GameObject car;
        static Light sun;
        static FarForestShots.Scene stage;      // a mountain stage as the PC build draws it (mesh forest, far land), or null
        static string dress = "";

        public static void Capture()
        {
            string[] venues = Env("PSX_MOON_VENUES", "LakeLure,Charlotte").Split(',');
            bool quick = Env("PSX_MOON_QUICK", "0") == "1";
            SkyModePrefs.ToolSky = 0;
            int oldWeather = RaceHandoff.WeatherOverride;
            RaceHandoff.WeatherOverride = -1;
            bool first = true;
            // THE PC LOOK (FLEET56 "PC LOOK"): PSX_PROFILE=PC, PSX_HD=1, PSX_PC_CONTENT=1 in the environment; the HD
            // sets imported here if this sandbox has none
            if (TextureHD.Want && Resources.Load<TextureHDMap>(TextureHDMap.ResourcePath) == null)
            {
                string err = TextureHDTool.Import(out int sets);
                TextureHD.ResetMap();
                Debug.Log("[Moon] HD sets imported: " + sets + (err != null ? " ERROR " + err : ""));
            }
            Debug.Log($"[Moon] tier: profile PC {PlatformProfile.PC}, HD wanted {TextureHD.Want}, target {UnityEditor.EditorUserBuildSettings.activeBuildTarget}, {SystemInfo.graphicsDeviceName}");
            if (!quick) CompileCheck();
            try
            {
                foreach (string venue in venues)
                {
                    try
                    {
                        var def = System.Array.Find(TrackCatalog.All, d => d.id == venue);
                        if (def == null) { Debug.LogError("[Moon] no venue " + venue); continue; }
                        stage = null; dress = "";
                        if (venue == "Charlotte") { if (!PSXScreenshotTool.Open(def, out cam, out car)) continue; }
                        else
                        {
                            stage = FarForestShots.Open(venue);
                            if (stage == null) { Debug.LogError("[Moon] stage did not open: " + venue); continue; }
                            cam = stage.cam; car = stage.player;
                        }
                        sun = NightLookShots.FindSun();
                        foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include)) c.enabled = false;
                        CarReflections.Off();
                        Seasons.Forced = null; Seasons.Invalidate();
                        var w = Seasons.Now;
                        w.fog = false; w.sky = SkyKind.Clear; w.precip = PrecipKind.None; w.precipRate = 0f;
                        Seasons.Forced = w;
                        Dress("fall");
                        Debug.Log($"[Moon] {venue}: weather {Seasons.CurrentWeather}, city {(Object.FindAnyObjectByType<CityWorld>() != null)}, mesh forest {(stage != null && stage.forest != null)}, far plane {cam.farClipPlane:0} m");
                        Venue(venue, quick);
                        if (first && !quick) { first = false; CloseUps(); }
                    }
                    catch (System.Exception e) { Debug.LogError("[Moon] " + venue + " threw " + e); }
                }
            }
            finally
            {
                SetDate(null);
                MoonSky.On = System.Environment.GetEnvironmentVariable("PSX_MOON2") != "0";
                Seasons.Forced = null; Seasons.Invalidate();
                RaceHandoff.WeatherOverride = oldWeather;
                SkyModePrefs.ToolSky = -1;
            }
            Debug.Log("[Moon] Screenshots written to Screenshots\\moon_*");
        }

        /// <summary>THE SHORT ONE (moon-1222): Lake Lure's road at the metres and nights the shipped exe was photographed at
        /// (MOON2_SPOTS, metres), as the owner plays it - the computed sky, the PC tier, the display's own picture (PCLook) -
        /// so a change to the disc is judged against PC136's frames from the same eye. A sky of clouds behind it on request
        /// (MOON2_SKY=partly). MOON2_OUT = where the PNGs go.</summary>
        public static void Look2()
        {
            string dir = Env("MOON2_OUT", System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Screenshots"));
            System.IO.Directory.CreateDirectory(dir);
            int oldWeather = RaceHandoff.WeatherOverride;
            CompileCheck();
            try
            {
                stage = FarForestShots.Open("LakeLure");
                if (stage == null) { Debug.LogError("[Moon] Lake Lure did not open"); return; }
                cam = stage.cam; car = stage.player; dress = ""; sun = stage.sun;
                SkyModePrefs.ToolSky = 1; MoonSky.On = true;
                Dress("fall");
                PCLook.On();
                if (Env("MOON2_SKY", "clear") == "partly") { var wx = Seasons.Now; wx.sky = SkyKind.PartlyCloudy; Seasons.Forced = wx; }
                int night = TimeOfDay.Night;
                // name, hour, date (with a T: that minute), degrees across (0 = the game's rule)
                var cases = new List<(string tag, int hour, string date, float across)>
                {
                    ("old", night, null, 0f),
                    // one moon at one place, five sizes: 23 November, 98 %, 51 degrees up
                    ("size088", night, "1999-11-23", 0.88f), ("size150", night, "1999-11-23", 1.5f), ("size180", night, "1999-11-23", 1.8f), ("size420", night, "1999-11-23", 4.2f),
                    // the year's extremes on this road, by the rule and at PC136's size
                    ("high_big_new", night, "1999-11-23", 0f), ("high_big_136", night, "1999-11-23", 3.31f), ("high_small_new", night, "1999-04-01", 0f), ("high_small_136", night, "1999-04-01", 2.59f),
                    ("low_big_new", night, "1999-10-23T05:15", 0f), ("low_big_136", night, "1999-10-23T05:15", 3.81f), ("low_small_new", night, "1999-05-29T05:15", 0f), ("low_small_136", night, "1999-05-29T05:15", 3.15f),
                    // the phases, the photograph's sky, and by day
                    ("d1119_87", night, "1999-11-19", 0f), ("d1115_half", night, "1999-11-15", 0f), ("d1107_none", night, "1999-11-07", 0f), ("photo_d1023", night, "1999-10-23", 0f),
                    ("dusk_d1212", TimeOfDay.Dusk, "1999-12-12", 0f), ("morning_d0801", TimeOfDay.Morning, "1999-08-01", 0f), ("noon_d1201", TimeOfDay.Noon, "1999-12-01", 0f),
                };
                string only = Env("MOON2_CASES", "");
                float rule = MoonSky.BaseRadiusDeg;
                int w = 3832, h = 2054;   // his window
                foreach (string at in Env("MOON2_SPOTS", "1576").Split(','))
                {
                    int i = Mathf.Clamp(Mathf.RoundToInt(float.Parse(at, System.Globalization.CultureInfo.InvariantCulture) / Mathf.Max(0.5f, stage.path.spacing)), 2, stage.path.Count - 40);
                    Vector3 t = stage.path.GetTangent(i), fwd = new Vector3(t.x, 0f, t.z).normalized;
                    Place(stage.path.GetPoint(i), fwd);
                    foreach (var c in cases)
                    {
                        if (only.Length > 0 && !("," + only + ",").Contains("," + c.tag + ",")) continue;
                        SkyModePrefs.ToolSky = c.tag.StartsWith("photo") ? 0 : 1;
                        MoonSky.On = c.tag != "old"; MoonSky.BaseRadiusDeg = rule; SetDate(c.date); Apply(c.hour);
                        if (c.across > 0f)
                        {
                            MoonSky.BaseRadiusDeg = rule * c.across / (2f * MoonSky.ShownRadiusDeg(MoonSky.Last));
                            Apply(c.hour);
                        }
                        float across = 2f * MoonSky.ShownRadiusDeg(MoonSky.Last);
                        bool lit = TimeOfDay.At(c.hour).lightsOn;
                        foreach (var l in car.GetComponentsInChildren<CarLights>(true)) l.PreviewBuild(lit, false);
                        Chase(out Vector3 eye, out Quaternion look, out float fov);
                        cam.transform.SetPositionAndRotation(eye, look); cam.fieldOfView = fov; cam.aspect = w / (float)h; cam.ResetProjectionMatrix();
                        DynamicSky.PrimeClouds(eye);
                        if (stage.sc != null) stage.sc.Configure(cam);
                        CarLights.PushGlobals(); StreetLights.Push(eye, look * Vector3.forward);
                        WetReflections.PreviewSet(cam, 1); SunShadows.RenderFor(cam);
                        PCLook.Trees(cam);
                        // where it stands in the picture, so that the crops are cut from numbers and not by eye
                        Vector3 v = cam.WorldToViewportPoint(eye + MoonSky.Last.shownDir * 1000f);
                        var pic = Shown(w, h);
                        string file = System.IO.Path.Combine(dir, $"moon2_{at}_{c.tag}.png");
                        System.IO.File.WriteAllBytes(file, pic.EncodeToPNG());
                        Object.DestroyImmediate(pic);
                        Debug.Log($"[Moon] LOOK2 {file}: {(c.tag == "old" ? "the old disc" : $"{across:0.00} deg across at pixel {v.x * w:0},{(1f - v.y) * h:0} (ahead {v.z > 0f}); " + MoonSky.Describe(MoonSky.Last))}, fov {fov:0.0}, clouds {Seasons.Now.sky}");
                    }
                    MoonSky.BaseRadiusDeg = rule;
                }
            }
            catch (System.Exception e) { Debug.LogError("[Moon] LOOK2 threw " + e); }
            finally
            {
                SetDate(null); Seasons.Forced = null; Seasons.Invalidate(); RaceHandoff.WeatherOverride = oldWeather; SkyModePrefs.ToolSky = -1;
            }
            Debug.Log("[Moon] LOOK2 DONE");
        }

        /// <summary>The display's own picture as <see cref="PCLook.Shot"/> makes it, but with the film grade OFF: the owner
        /// plays with it off, and the shipped exe's frames these are laid beside were taken so.</summary>
        static Texture2D Shown(int w, int h)
        {
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear }; rt.Create();
            var dst = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32); dst.Create();
            CarDotsShots.PlayerAO.Set(true);
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                for (int k = 0; k < 2; k++) RenderPipeline.SubmitRenderRequest(cam, req);
                var mat = output != null && output.display != null ? new Material(output.display.material) { hideFlags = HideFlags.HideAndDontSave } : null;
                if (mat == null) Debug.LogWarning("[Moon] no display material: the bare render");
                else
                {
                    mat.SetFloat("_ColorDepth", 8f); mat.SetFloat("_DitherStrength", 1f); mat.SetFloat("_Fxaa", 1f); mat.SetFloat("_Grade", 0f);
                    var glow = Halation.Wanted(mat) ? Halation.BuildNow(rt) : null;
                    Halation.Apply(mat, glow);
                    Graphics.Blit(rt, dst, mat);
                    Halation.Release(ref glow);
                    Object.DestroyImmediate(mat);
                }
                RenderTexture.active = output != null && output.display != null ? dst : rt;
                var t = new Texture2D(w, h, TextureFormat.RGB24, false);
                t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
                return t;
            }
            finally
            {
                CarDotsShots.PlayerAO.Restore();
                RenderTexture.active = null;
                rt.Release(); dst.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(dst);
            }
        }

        static void Venue(string venue, bool quick)
        {
            int night = TimeOfDay.Night;
            bool city = Object.FindAnyObjectByType<CityWorld>() != null;

            // OLD at its best: the place whose road heads at the old disc
            MoonSky.On = false; SetDate(null); Apply(night);
            Vector3 light = sun != null ? -sun.transform.forward : Vector3.up;
            Vector3 oldFlat = new Vector3(light.x, 0f, light.z).normalized;
            Vector3 oldDir = (oldFlat * Mathf.Cos(10.4f * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(10.4f * Mathf.Deg2Rad)).normalized;
            Vector3 oRoad = default, oFwd = default;
            bool haveOld = Spot(venue + " OLD", oldDir, city, out oRoad, out oFwd, out float oSeen);
            if (haveOld)
            {
                MoonSky.On = false; SetDate(null); Apply(night);
                Pair($"moon_{venue}_oldbest", "old", oRoad, oFwd, night, 1080, true, oldDir);
                // the same eye with the painted moon gone and no new one up: is the photograph clean there?
                MoonSky.On = true; SetDate("1999-11-08"); Apply(night);
                Pair($"moon_{venue}_oldbest", "moonless", oRoad, oFwd, night, 1080, true, oldDir);
            }

            var cases = new List<Case>
            {
                new Case { tag = "default", hour = night, date = "1999-10-21" },     // what a quick race shows
                new Case { tag = "lowamber", hour = night, date = "1999-10-28" },    // a big low waning moon
            };
            if (!city || !quick)
            {
                cases.Add(new Case { tag = "wintfull", hour = night, date = "1999-12-22" });     // the highest, nearest full moon
                cases.Add(new Case { tag = "half", hour = night, date = "1999-11-15" });         // a half moon setting
                cases.Add(new Case { tag = "duskcres", hour = TimeOfDay.Dusk, date = "1999-12-12" });
                cases.Add(new Case { tag = "sunsetcres", hour = TimeOfDay.Sunset, date = "1999-11-11" });
                cases.Add(new Case { tag = "dawncres", hour = TimeOfDay.Dawn, date = "1999-12-04" });
            }
            if (city) cases.RemoveAll(c => c.tag == "half" || c.tag == "sunsetcres" || c.tag == "dawncres");
            foreach (var c in cases)
            {
                Dress(c.date.CompareTo("1999-12-01") >= 0 ? "winter" : "fall");
                MoonSky.On = true; SetDate(c.date); Apply(c.hour);
                var s = MoonSky.Last;
                Debug.Log($"[Moon] {venue} {c.tag} {TimeOfDay.At(c.hour).name}: {MoonSky.Describe(s)}  light x{(sun != null ? sun.intensity : 0f):0.0000}");
                if (s.altDeg <= 0.0) { Debug.Log($"[Moon] {venue} {c.tag}: the moon is down"); continue; }
                if (!Spot($"{venue} {c.tag}", s.shownDir, city, out Vector3 road, out Vector3 fwd, out float seen)) continue;
                MoonSky.On = true; SetDate(c.date); Apply(c.hour);
                Pair($"moon_{venue}_{c.tag}", "new", road, fwd, c.hour, 1080, true, s.shownDir);
                if (c.tag == "default" || c.tag == "lowamber") Pair($"moon_{venue}_{c.tag}480", "new", road, fwd, c.hour, 480, false, s.shownDir);
                // the same eye, OLD: the light on the road and the car, not the disc (it hangs elsewhere)
                MoonSky.On = false; SetDate(null); Apply(c.hour);
                Pair($"moon_{venue}_{c.tag}", "old", road, fwd, c.hour, 1080, c.hour == night, s.shownDir);
                MoonSky.On = true; SetDate(c.date);
                if (c.tag == "default" || c.tag == "lowamber")
                {
                    // the disc at three sizes, from the same eye
                    float keep = MoonSky.BaseRadiusDeg;
                    foreach (float r in new[] { 0.26f, 0.60f })
                    {
                        MoonSky.BaseRadiusDeg = r; Apply(c.hour);
                        Pair($"moon_{venue}_{c.tag}_r{Mathf.RoundToInt(r * 100f)}", "new", road, fwd, c.hour, 1080, false, s.shownDir);
                    }
                    MoonSky.BaseRadiusDeg = keep;
                    // a new-moon night from the same eye: is the road still drivable on its headlights?
                    SetDate("1999-11-08"); Apply(c.hour);
                    Pair($"moon_{venue}_{c.tag}", "moonless", road, fwd, c.hour, 1080, c.tag == "default", s.shownDir);
                    // the computed sky, both moons
                    SkyModePrefs.ToolSky = 1;
                    try
                    {
                        SetDate(c.date); Apply(c.hour); DynamicSky.PrimeClouds(cam.transform.position);
                        Pair($"moon_{venue}_{c.tag}_dyn", "new", road, fwd, c.hour, 1080, false, s.shownDir);
                        if (c.tag == "default" && haveOld)
                        {
                            MoonSky.On = false; SetDate(null); Apply(c.hour); DynamicSky.PrimeClouds(oRoad);
                            Pair($"moon_{venue}_oldbest_dyn", "old", oRoad, oFwd, c.hour, 1080, false, oldDir);
                        }
                    }
                    finally { SkyModePrefs.ToolSky = 0; MoonSky.On = true; }
                }
            }
        }

        /// <summary>The stage's season (its trees), clear weather. The city keeps its own.</summary>
        static void Dress(string d)
        {
            if (stage == null || d == dress) return;
            dress = d;
            FarForestShots.Condition(stage, d, "night", cam.transform.position);
            FoliageLook.Dressed(); FoliageLook.On = false; FoliageLook.On = true; FarCrowns.Sync();
        }

        /// <summary>What the PC build draws from this eye that no scene object carries: the far plane and the mesh forest.</summary>
        static void DrawStage()
        {
            if (stage == null) return;
            if (stage.sc != null) stage.sc.Configure(cam);
            if (stage.forest != null) stage.forest.DrawNow(cam);
        }

        // ---- a place on the road that looks at the moon ---------------------------------------

        /// <summary>The place whose chase frame has the disc in open sky: roads within 22 degrees of its bearing,
        /// nearest heading first, each drawn small with the disc and without.</summary>
        static bool Spot(string what, Vector3 moon, bool city, out Vector3 road, out Vector3 fwd, out float seen)
        {
            road = Vector3.zero; fwd = Vector3.forward; seen = 0f;
            var list = city ? CityPlaces(moon) : StagePlaces(moon);
            if (list.Count == 0) { Debug.LogWarning("[Moon] " + what + ": no road heads that way"); return false; }
            var world = city ? Object.FindAnyObjectByType<CityWorld>() : null;
            int tried = 0;
            foreach (var p in list)
            {
                if (world != null) { if (tried >= 5) break; world.EnsureRing(p.road, 1); }
                tried++;
                Place(p.road, p.fwd);
                float v = Seen(moon);
                if (v > seen + 0.02f) { seen = v; road = p.road; fwd = p.fwd; }
                if (seen > 0.97f) break;
            }
            if (world != null && seen > 0f) world.EnsureRing(road, 2);
            Debug.Log($"[Moon] {what}: place {road} heading {Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg:0} for a moon at bearing {Mathf.Atan2(moon.x, moon.z) * Mathf.Rad2Deg:0}, " +
                      $"{seen * 100f:0}% of the disc in open sky ({tried} of {list.Count} places tried)");
            return seen > 0.05f;
        }

        struct Place_ { public Vector3 road, fwd; public float score; }

        static List<Place_> StagePlaces(Vector3 moon)
        {
            var list = new List<Place_>();
            var path = Object.FindAnyObjectByType<TrackPath>();
            if (path == null) return list;
            Vector3 to = new Vector3(moon.x, 0f, moon.z).normalized;
            int step = Mathf.Max(1, Mathf.RoundToInt(16f / Mathf.Max(0.5f, path.spacing)));
            for (int i = 8; i < path.Count - 8; i += step)
                foreach (int way in new[] { 1, -1 })
                {
                    Vector3 t = path.GetTangent(i) * way;
                    Vector3 f = new Vector3(t.x, 0f, t.z).normalized;
                    float off = Vector3.Angle(f, to);
                    if (off > 22f) continue;
                    Vector3 right = Vector3.Cross(Vector3.up, f).normalized;
                    list.Add(new Place_ { road = path.GetPoint(i) + right * (path.roadWidth * 0.25f), fwd = t.normalized, score = off });
                }
            list.Sort((a, b) => a.score.CompareTo(b.score));
            if (list.Count > 160) list.RemoveRange(160, list.Count - 160);
            return list;
        }

        /// <summary>City places: a through street heading at the moon with the towers of uptown beside it.</summary>
        static List<Place_> CityPlaces(Vector3 moon)
        {
            var list = new List<Place_>();
            var map = CityMap.Get();
            if (map == null) return list;
            Vector3 to = new Vector3(moon.x, 0f, moon.z).normalized;
            foreach (var e in map.edges)
            {
                if (e == null || e.pts == null || e.pts.Length < 2 || e.length < 90f || e.link || e.bridge || e.tunnel || e.cls < 1) continue;
                if (Vector2.Distance(e.pts[0], map.uptown) > 1800f + e.length) continue;
                for (float s = 35f; s <= e.length - 35f; s += 30f)
                {
                    if (e.ElevatedAt(s)) continue;
                    Vector2 p = e.PointAt(s), d = map.uptown - p;
                    float dist = d.magnitude;
                    if (dist < 330f || dist > 1500f) continue;
                    Vector2 t = e.TangentAt(s);
                    foreach (int way in new[] { 1, -1 })
                    {
                        if (way < 0 && e.oneway) continue;
                        Vector3 f = new Vector3(t.x, 0f, t.y) * way;
                        float off = Vector3.Angle(f, to);
                        if (off > 20f) continue;
                        float towers = Vector3.Angle(new Vector3(d.x, 0f, d.y), to);
                        Vector3 right = Vector3.Cross(Vector3.up, f).normalized;
                        float lateral = e.oneway ? 0f : e.width * 0.25f;
                        list.Add(new Place_
                        {
                            road = new Vector3(p.x, e.YAt(s), p.y) + right * lateral, fwd = f.normalized,
                            score = off + Mathf.Abs(towers - 18f) * 0.6f + Mathf.Abs(dist - 700f) * 0.02f - Mathf.Min(e.width, 20f)
                        });
                    }
                }
            }
            list.Sort((a, b) => a.score.CompareTo(b.score));
            // places apart from each other, so five tries are five places
            var keep = new List<Place_>();
            foreach (var p in list)
            {
                bool near = false;
                foreach (var q in keep) if ((q.road - p.road).sqrMagnitude < 150f * 150f) { near = true; break; }
                if (!near) keep.Add(p);
                if (keep.Count >= 12) break;
            }
            return keep;
        }

        static void Place(Vector3 road, Vector3 fwd)
        {
            var rot = Quaternion.LookRotation(fwd, Vector3.up);
            var pos = road + Vector3.up * 0.35f;
            var cc = car.GetComponent<CarController>();
            if (cc != null) cc.TeleportTo(pos, rot); else car.transform.SetPositionAndRotation(pos, rot);
            Physics.SyncTransforms();
        }

        static void Chase(out Vector3 eye, out Quaternion look, out float fov)
        {
            ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, car.transform,
                                   ChaseCamera.FrameOf(car), default, out eye, out look, out fov, out _);
        }

        static RenderTexture probe;

        /// <summary>The share of the disc a chase frame shows: the frame drawn with it and without, against the
        /// disc's whole size on that frame.</summary>
        static float Seen(Vector3 moon)
        {
            if (probe == null) { probe = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point }; probe.Create(); }
            Chase(out Vector3 eye, out Quaternion look, out float fov);
            cam.transform.SetPositionAndRotation(eye, look);
            cam.fieldOfView = fov; cam.aspect = 16f / 9f; cam.ResetProjectionMatrix();
            Vector4 m2 = Shader.GetGlobalVector("_PSXMoon2"), mp = Shader.GetGlobalVector("_PSXMoonPos"), ms = Shader.GetGlobalVector("_PSXMoonSun"),
                    mn = Shader.GetGlobalVector("_PSXMoonNorth"), mc = Shader.GetGlobalVector("_PSXMoonCol");
            float rad = 1.6f * Mathf.Deg2Rad;
            try
            {
                Shader.SetGlobalVector("_PSXMoon2", new Vector4(1f, Mathf.Cos(rad), 0f, rad));
                Shader.SetGlobalVector("_PSXMoonSun", new Vector4(-moon.x, -moon.y, -moon.z, 1f));   // full
                Shader.SetGlobalVector("_PSXMoonNorth", new Vector4(0f, 1f, 0f, 0f));                // no glow
                Shader.SetGlobalVector("_PSXMoonCol", new Vector4(1f, 1f, 1f, 0f));
                Shader.SetGlobalVector("_PSXMoonPos", new Vector4(moon.x, moon.y, moon.z, 1f));
                DrawStage();
                var a = Read(cam, probe);
                Shader.SetGlobalVector("_PSXMoonPos", new Vector4(moon.x, moon.y, moon.z, 0f));
                DrawStage();
                var b = Read(cam, probe);
                int n = 0;
                for (int k = 0; k < a.Length; k++)
                    if (Mathf.Abs(a[k].r - b[k].r) + Mathf.Abs(a[k].g - b[k].g) + Mathf.Abs(a[k].b - b[k].b) > 60) n++;
                float px = 2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / probe.height;
                return Mathf.Clamp01(n / (Mathf.PI * (rad / px) * (rad / px)));
            }
            finally
            {
                Shader.SetGlobalVector("_PSXMoon2", m2); Shader.SetGlobalVector("_PSXMoonPos", mp); Shader.SetGlobalVector("_PSXMoonSun", ms);
                Shader.SetGlobalVector("_PSXMoonNorth", mn); Shader.SetGlobalVector("_PSXMoonCol", mc);
            }
        }

        static Color32[] Read(Camera c, RenderTexture rt)
        {
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(c, request)) RenderPipeline.SubmitRenderRequest(c, request);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply();
            RenderTexture.active = prev;
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        // ---- the frames -----------------------------------------------------------------------

        static void Apply(int hour)
        {
            TimeOfDay.Apply(hour, sun);
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
        }

        /// <summary>The chase frame (the game's rig at rest) and, if asked, the driver's eye with the car's body
        /// hidden, its lamps lit: 1.15 m over the road, 0.35 m left of the lane's middle, a glance of up to 25
        /// degrees toward the moon.</summary>
        static void Pair(string name, string state, Vector3 road, Vector3 fwd, int hour, int lines, bool driver, Vector3 moon)
        {
            Place(road, fwd);
            bool lit = TimeOfDay.At(hour).lightsOn;
            foreach (var l in car.GetComponentsInChildren<CarLights>(true)) l.PreviewBuild(lit, false);
            Chase(out Vector3 eye, out Quaternion look, out float fov);
            Shot($"{name}_chase_{state}", eye, look, fov, lines, hour);
            if (!driver) return;
            Vector3 f = new Vector3(fwd.x, 0f, fwd.z).normalized, right = Vector3.Cross(Vector3.up, f).normalized;
            float yaw = Mathf.Clamp(Vector3.SignedAngle(f, new Vector3(moon.x, 0f, moon.z), Vector3.up), -25f, 25f);
            var rs = car.GetComponentsInChildren<Renderer>(true);
            var was = new bool[rs.Length];
            for (int k = 0; k < rs.Length; k++) { was[k] = rs[k].forceRenderingOff; rs[k].forceRenderingOff = true; }
            Shot($"{name}_driver_{state}", road + Vector3.up * 1.15f - right * 0.35f,
                 Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * fwd) * Quaternion.Euler(-3f, 0f, 0f), 60f, lines, hour);
            for (int k = 0; k < rs.Length; k++) rs[k].forceRenderingOff = was[k];
        }

        static void Shot(string name, Vector3 eye, Quaternion look, float fov, int lines, int hour)
        {
            cam.transform.SetPositionAndRotation(eye, look);
            cam.fieldOfView = fov; cam.aspect = 16f / 9f; cam.ResetProjectionMatrix();
            DrawStage();
            CarLights.PushGlobals();
            StreetLights.Push(eye, look * Vector3.forward);
            WetReflections.PreviewSet(cam, 1);
            SunShadows.RenderFor(cam);
            PSXScreenshotTool.HeightOverride = lines;
            try { PSXScreenshotTool.ShotAs(cam, name, eye, look); }
            finally { PSXScreenshotTool.HeightOverride = 0; }
            // where the moon is on the frame, for the sheet's crops
            Vector3 d = MoonSky.On ? MoonSky.Last.shownDir : Vector3.zero;
            string at = "";
            if (d != Vector3.zero)
            {
                cam.transform.SetPositionAndRotation(eye, look); cam.aspect = 16f / 9f;
                Vector3 vp = cam.WorldToViewportPoint(eye + d * 100f);
                at = $" moon at {vp.x:0.0000} {1f - vp.y:0.0000} {(vp.z > 0f ? "front" : "behind")} radius {MoonSky.ShownRadiusDeg(MoonSky.Last) / fov:0.0000} of the height";
            }
            Debug.Log($"[Moon] FRAME {name}.png {lines} lines, eye {eye}, pitch {Mathf.DeltaAngle(0f, look.eulerAngles.x):0.0}, fov {fov:0}, lamps {CarLights.PushedCount}, street {StreetLights.PushedCount}, HD materials {TextureHD.Applied}{at}");
            cam.ResetAspect();
        }

        static void CloseUps()
        {
            int night = TimeOfDay.Night;
            SkyModePrefs.ToolSky = 0;
            MoonSky.On = true;
            string[] phases = { "1999-11-08", "1999-11-11", "1999-11-16", "1999-11-19", "1999-11-23", "1999-11-27", "1999-12-01", "1999-12-04" };
            for (int i = 0; i < phases.Length; i++) CloseUp($"moon_phase{i}", Highest(phases[i]), night);
            CloseUp("moon_low", AtAlt("1999-12-22", 4f), night);
            CloseUp("moon_high", Highest("1999-12-22"), night);
            CloseUp("moon_closest", Highest("1999-12-22"), night);
            CloseUp("moon_farthest", Highest("1999-10-13"), night);
            // FRAME COST: the same sky, the disc in frame, drawn 200 times each way at 1080 lines with a
            // readback per frame, alternating so a busy machine hits both alike
            SetDate("1999-10-21T23:15");
            Vector3 eye = cam.transform.position;
            for (int round = 0; round < 3; round++)
                foreach (bool on in new[] { false, true })
                {
                    MoonSky.On = true; Apply(night);
                    Vector3 d = MoonSky.Last.shownDir;
                    MoonSky.On = on; Apply(night);
                    cam.fieldOfView = 58f;
                    cam.transform.rotation = Quaternion.LookRotation(d, Vector3.up);
                    Debug.Log($"[Moon] frame cost, moon {(on ? "NEW" : "OLD")}: {Bench(eye, 200):0.000} ms/frame wall at 1920x1080, moon and sky in frame");
                }
            MoonSky.On = true;
        }

        static void CloseUp(string name, string date, int night)
        {
            SetDate(date);
            Apply(night);
            var s = MoonSky.Last;
            Debug.Log("[Moon] " + name + ": " + MoonSky.Describe(s));
            // from 300 m over the land, so no hill stands before a low moon
            Vector3 eye = car.transform.position + Vector3.up * 300f;
            cam.transform.position = eye;
            cam.fieldOfView = 7f;
            PSXScreenshotTool.HeightOverride = 720;
            try { PSXScreenshotTool.ShotAs(cam, name, eye, Quaternion.LookRotation(s.shownDir, Vector3.up)); }
            finally { PSXScreenshotTool.HeightOverride = 0; }
        }

        static double Bench(Vector3 eye, int n)
        {
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            cam.transform.position = eye;
            var request = new RenderPipeline.StandardRequest { destination = rt };
            try
            {
                for (int i = 0; i < 8; i++) RenderPipeline.SubmitRenderRequest(cam, request);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < n; i++)
                {
                    RenderPipeline.SubmitRenderRequest(cam, request);
                    RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(false);
                }
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds / n;
            }
            finally
            {
                RenderTexture.active = null;
                rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(one);
            }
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

        static void SetDate(string d) => System.Environment.SetEnvironmentVariable("PSX_MOON_DATE", d);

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
