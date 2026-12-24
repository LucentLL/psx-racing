using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DAY'S SKY IN THE GLASS (rearglass-1223): EDIT MODE frames of the LAB row "glasssky". Per place and sky one sheet,
    /// kept in memory until it is whole: a row a car and side (behind, the tail in a turn, the windscreen, the flank), a
    /// column a curve: OLD, then GS_CURVES. Beside it what a plain mirror would see: the car's own panorama.
    /// Then the PAINT the same way (LAB row "paintedge"): OLD, brightest channel of the lit paint, of the paint's colour.
    /// Env: GS_JOBS (glass, panes, late, mirror, paint); per job, here for the glass (GP_ for the paint): GS_SCENES (a scene; scene@woods = the
    /// place on its road with crowns over about half the sky; scene@half = where trees shade about half of the paint; UptownLoop@m3115 = that metre of the course, the city stood up round it), GS_SKIES hour:sky[:day] (sky "game" = the calendar day's own under Clear), GS_CARS key[:skin], GS_VIEWS
    /// (chase,turn,front,side), GS_COLS curve/rise/pivot or lit or sheet. Writes Screenshots/glasssky/*.png and the dots on the
    /// paint (CarDotsShots.Contrast) per column.
    /// Run with PSX_PROFILE=PC PSX_HD=1 PSX_CAR_HD=1.
    /// </summary>
    public static class GlassSkyShots
    {
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        public static void Run()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "glasssky");
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
            Debug.Log("[GlassSky] drawing");   // (the runner: the import is over)
            var log = new StringBuilder();
            CarDotsShots.W = 1280; CarDotsShots.H = 720;
            SkyModePrefs.Dynamic = true;
            Rain2.PushGlass2(); TireSpray.PushCarDrops2(); RainLook.Push();
            log.AppendLine("HD " + CarHD.Want);
            try
            {
                foreach (var job in Env("GS_JOBS", "glass,mirror,panes,late,paint").Split(','))
                {
                    if (job == "mirror") { DoorMirrorShots.Edge(); continue; }   // the door mirrors' edges, their own folder
                    bool paint = job == "paint";
                    bool side = job == "panes", late = job == "late";   // glass: the rear window at noon; panes: side windows and windscreen; late: evening, overcast
                    string k = paint ? "GP_" : side ? "GW_" : late ? "GL_" : "GS_";
                    string[] cars = Env(k + "CARS", paint ? "charger_70,roadster_99,roadster_na_popup,civic_eg,gtr_99,gt_coupe_92,fastback_96,gt_hardtop_73" : "charger_70,fullsize_police,roadster_99,roadster_na_popup,gtr_99,rotary_coupe_87").Split(',');
                    string[] views = Env(k + "VIEWS", side ? "side,front" : "chase,turn").Split(',');
                    string[] cols = Env(k + "COLS", paint ? "lit,sheet" : "0.3/0.1/0.3,0/0/0.4").Split(',');
                    string[] skies = Env(k + "SKIES", paint ? "NOON:clear,NOON:partly" : side ? "NOON:game:162" : late ? "SUNSET:partly:162,NOON:overcast:162" : "NOON:game:162,NOON:partly:162").Split(',');
                    log.AppendLine(job + ": cars " + string.Join(",", cars) + " | views " + string.Join(",", views) + " | columns OLD," + string.Join(",", cols));
                    foreach (var scene in Env(k + "SCENES", paint ? "BlueRidge,BlueRidge@woods,BlueRidge@half" : "UptownLoop@m3115").Split(','))
                        try { Place(job, scene, dir, cars, views, cols, skies, log); }
                        catch (System.Exception e) { log.AppendLine("FAIL " + scene + ": " + e); Debug.LogException(e); }
                }
            }
            finally
            {
                GlassSky.On = true; GlassSky.Curve = 0.3f; GlassSky.Rise = 0.1f; GlassSky.Pivot = 0.3f; PaintEdge.On = false; CarReflections.Off(); Seasons.Forced = null; Seasons.Invalidate(); SkyModePrefs.Dynamic = false; VolumetricClouds.Override = null; SunShadows.ForceOff = false;
                File.WriteAllText(Path.Combine(dir, "glasssky.txt"), log.ToString());
                Debug.Log("[GlassSky]\n" + log);
            }
        }

        static void Place(string job, string place, string dir, string[] cars, string[] views, string[] curves, string[] skies, StringBuilder log)
        {
            string scene = place.Split('@')[0];
            string seek = place.Contains("@") ? place.Split('@')[1] : "";
            bool shade = seek != "" && seek[0] != 'm', paint = job == "paint";
            City.CityWorld world = null;
            string path = "Assets/PSXRacing/Scenes/" + scene + ".unity";
            if (!File.Exists(path)) { log.AppendLine("no scene " + path); return; }
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            var cam = output != null ? output.GetComponent<Camera>() : Camera.main;
            if (cam == null) { log.AppendLine(scene + ": no camera"); return; }
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            var player = Object.FindFirstObjectByType<CarController>();
            Transform from = player != null ? player.transform : cam.transform;
            var sp = new GameObject("GS_Spot").transform;
            sp.SetPositionAndRotation(from.position, Quaternion.Euler(0f, from.eulerAngles.y, 0f));
            if (Physics.Raycast(sp.position + Vector3.up * 5f, Vector3.down, out var hit, 50f)) sp.position = hit.point;
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                foreach (var r in cc.GetComponentsInChildren<Renderer>()) r.enabled = false;
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000f;
            var g = Object.FindFirstObjectByType<PSXGlobals>();

            if (seek != "" && seek[0] == 'm') { world = Metre(F(seek.Substring(1)), sp, log); seek = ""; }
            int oldDay = RaceHandoff.CalendarDay;

            foreach (var set in skies)
            {
                var p = set.Split(':');
                int h = System.Array.FindIndex(TimeOfDay.All, x => string.Equals(x.name, p[0], System.StringComparison.OrdinalIgnoreCase));
                if (h < 0) { log.AppendLine("no hour " + p[0]); continue; }
                bool game = p[1] == "game";
                RaceHandoff.WeatherOverride = game ? (int)Weather.Clear : -1;
                RaceHandoff.CalendarDay = p.Length > 2 ? int.Parse(p[2]) : oldDay;
                Seasons.Forced = null; Seasons.Invalidate();
                var w = Seasons.Now;
                if (!game)
                {
                w.fog = false; w.precip = PrecipKind.None; w.precipRate = 0f;
                w.sky = p[1] == "clear" ? SkyKind.Clear : p[1] == "overcast" ? SkyKind.Overcast : SkyKind.PartlyCloudy;
                }
                if (p.Length > 2) w.day = int.Parse(p[2]);
                Seasons.Forced = w;
                VolumetricClouds.Override = true;
                if (sun != null) { TimeOfDay.Apply(h, sun); Seasons.Invalidate(); Seasons.Forced = w; TimeOfDay.Apply(h, sun); }
                if (g != null) g.Apply();
                DynamicSky.PrimeClouds(sp.position + Vector3.up * 3f);
                if (seek != "") { Seek(seek, sp, cam, output, log); seek = ""; DynamicSky.PrimeClouds(sp.position + Vector3.up * 3f); }

                int TW = paint ? 640 : 480, TH = paint ? 360 : 270;
                int cols = 1 + curves.Length, wide = cols + (shade ? 1 : 0), rows = cars.Length * views.Length, row = 0;
                var sheet = new Texture2D(TW * wide, TH * rows, TextureFormat.RGB24, false);
                bool pano = false;
                foreach (var key in cars)
                {
                    var ks = key.Split(':');
                    var def = CarModelLibrary.Load(ks[0]);
                    var shell = def != null ? CarShell.Spawn(sp, def, ks.Length > 1 ? int.Parse(ks[1]) : 0, out _, solid: false) : null;
                    if (shell == null) { log.AppendLine("no shell " + key); row += views.Length; continue; }
                    PSXTexDecode.StampTree(shell.gameObject);
                    CarMatMask.Apply(def);
                    PaintGloss.WriteAll(shell, 1f);
                    Vector3 c = sp.position, f = sp.forward;
                    foreach (var v in views)
                    {
                        float yaw = v == "turn" ? 38f : v == "front" ? 160f : v == "side" ? 100f : 0f;
                        float back = v == "chase" || v == "turn" ? 5.4f : 5.0f, up = v == "chase" || v == "turn" ? 2.15f : 1.5f;
                        var eye = c + Quaternion.Euler(0f, yaw, 0f) * (-f * back) + Vector3.up * up;
                        cam.fieldOfView = 34f;
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c + Vector3.up * 0.85f - eye));
                        StreetLights.Push(eye, cam.transform.forward);
                        if (g != null)
                        {
                            g.adapt = ExposureAdapt.SteadyFor(eye, shell, sun != null ? -sun.transform.forward : Vector3.up, g.night, null, System.Array.Find(TrackCatalog.All, d => d.id == scene), g.dayFill);
                            g.Apply();
                        }
                        if (world != null) { var ct = City.CityMeshTrees.EnsureFor(world); if (ct != null) { ct.Flush(); ct.Forest.DrawNow(cam); } PSXTexDecode.StampAll(); }
                        SunShadows.RenderFor(cam);
                        CarReflections.CaptureNow(shell, cam);
                        if (!pano) { pano = true; Panorama(Path.Combine(dir, job + "_" + place.Replace('@', '_') + "_" + p[0] + "_" + p[1] + "_mirrorworld.png")); }
                        Color32[] mask = null;
                        string dots = "";
                        if (paint)
                        {
                            Shader.SetGlobalFloat("_PSXPaintDebug", 12f);
                            var mt = CarDotsShots.Render(cam, output, false);
                            Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                            mask = mt.GetPixels32(); Object.DestroyImmediate(mt);
                        }
                        for (int k = 0; k < cols; k++)
                        {
                            string col = k > 0 ? curves[k - 1] : "";
                            PaintEdge.On = col == "lit" || col == "sheet"; PaintEdge.Sheet = col == "sheet" ? 1f : 0f;
                            GlassSky.On = k > 0 && !PaintEdge.On;
                            if (GlassSky.On) { var cr = col.Split('/'); GlassSky.Curve = F(cr[0]); GlassSky.Rise = F(cr[1]); GlassSky.Pivot = F(cr[2]); }
                            var shot = CarDotsShots.Render(cam, output, true);
                            if (mask != null)
                            {
                                var d = CarDotsShots.Contrast(shot.GetPixels32(), mask, null, shot.width, shot.height, out int n, out _);
                                dots += $"  {(k > 0 ? col : "OLD")} rms {d.x:0.0000} dots {d.y:0.0} of 10000 ({n} px)";
                            }
                            Tile(shot, sheet, k * TW, (rows - 1 - row) * TH, TW, TH);
                        }
                        if (shade)
                        {
                            Shader.SetGlobalFloat("_PSXPaintDebug", 1f);   // the last column: where the sun lies on the paint
                            Tile(CarDotsShots.Render(cam, output, false), sheet, cols * TW, (rows - 1 - row) * TH, TW, TH);
                            Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                            dots += $"  shaded {Shaded(cam, output):0.00}";
                        }
                        if (mask != null) log.AppendLine($"  {place} {set} {key} {v}:{dots}");
                        GlassSky.On = false; PaintEdge.On = false;
                        row++;
                    }
                    Object.DestroyImmediate(shell.gameObject);
                }
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, job + "_" + place.Replace('@', '_') + "_" + p[0] + "_" + p[1] + ".png"), sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
                File.WriteAllText(Path.Combine(dir, "glasssky.txt"), log.ToString());
                Debug.Log("[GlassSky] sheet " + job + " " + set);
                log.AppendLine($"{job} {place} {set}: drawn, sky {w.sky} day {w.day}, clouds {VolumetricClouds.Active}, paint day {Shader.GetGlobalVector("_PSXPaintWorld").x:0.00}, env {Shader.GetGlobalFloat("_PSXEnvOn"):0}");
            }
            RaceHandoff.CalendarDay = oldDay; RaceHandoff.WeatherOverride = -1;
            Object.DestroyImmediate(sp.gameObject);
        }

        /// <summary>That metre of the Uptown loop, off the city map's own route (a city race lays its line only in play).</summary>
        internal static bool RouteMetre(float m, out Vector3 at, out Vector3 fwd)
        {
            at = fwd = Vector3.zero;
            var map = City.CityMap.Get();
            var loop = TrackCatalog.At(TrackCatalog.IndexOf("UptownLoop"));
            var r = map != null && !string.IsNullOrEmpty(loop.cityRoute) ? map.RouteById(loop.cityRoute) : null;
            if (r == null || r.edges == null || r.dirs == null) return false;
            float whole = 0f, acc = 0f;
            foreach (int k in r.edges) whole += map.edges[k].length;
            float to = Mathf.Repeat(r.startM + m, Mathf.Max(1f, whole));
            for (int k = 0; k < r.edges.Length && k < r.dirs.Length; k++)
            {
                var e = map.edges[r.edges[k]];
                if (acc + e.length < to) { acc += e.length; continue; }
                bool on = r.dirs[k] > 0;
                float into = Mathf.Clamp(to - acc, 0f, e.length), s = on ? into : e.length - into;
                NightLookShots.Stand(e, s, out _, out var rot);
                Vector2 p = e.PointAt(s);
                fwd = rot * Vector3.forward * (on ? 1f : -1f); fwd.y = 0f; fwd.Normalize();
                at = new Vector3(p.x, e.YAt(s), p.y) + Vector3.Cross(Vector3.up, fwd) * (e.oneway ? 0f : e.width * 0.25f);
                return true;
            }
            return false;
        }

        /// <summary>To that metre of the course, on its line, the city's tiles round it.</summary>
        static City.CityWorld Metre(float m, Transform sp, StringBuilder log)
        {
            var road = Object.FindFirstObjectByType<TrackPath>();
            int i = 0; float d = 0f;
            Vector3 at, f;
            if (road != null && road.Count >= 50)
            {
                while (d < m && i < road.Count * 2) { d += Vector3.Distance(road.GetPoint(i), road.GetPoint(i + 1)); i++; }
                at = road.GetPoint(i); f = road.GetPoint(i + 3) - at; f.y = 0f;
            }
            else if (!RouteMetre(m, out at, out f)) { log.AppendLine("no course"); return null; }
            City.CityWorld world = null;
            try
            {
                world = Object.FindAnyObjectByType<City.CityWorld>();
                if (world == null) world = new GameObject("~glassWorld").AddComponent<City.CityWorld>();
                world.EnsureRing(at, 2);
                Physics.SyncTransforms();
            }
            catch (System.Exception e) { log.AppendLine("the city did not stand up (sky and course only): " + e.Message); }
            if (Physics.Raycast(at + Vector3.up * 4f, Vector3.down, out var hit, 12f)) at = hit.point;
            sp.SetPositionAndRotation(at, Quaternion.LookRotation(f));
            log.AppendLine($"metre {m}: point {i}, {at}, heading {sp.eulerAngles.y:0}, tiles {(world != null ? world.LiveTiles : 0)}");
            return world;
        }

        /// <summary>To a place on the stage's road, both lanes tried at 24 points: "woods" = where the car's own mirror shows
        /// crowns over about half of the sky (the share of the panorama's upper part darker than half its bright end),
        /// "half" = where the trees' shadow covers about half of the sunlit paint (<see cref="Shaded"/>).</summary>
        static void Seek(string what, Transform sp, Camera cam, PSXCameraOutput output, StringBuilder log)
        {
            var road = Object.FindFirstObjectByType<TrackPath>();
            if (road == null || road.Count < 50) { log.AppendLine("no road to look along"); return; }
            var def = CarModelLibrary.Load("fastback_96");
            var car = what == "half" && def != null ? CarShell.Spawn(sp, def, 0, out _, solid: false) : null;
            if (car != null) { PSXTexDecode.StampTree(car.gameObject); CarMatMask.Apply(def); }
            float best = 9f, share = 0f; Vector3 bp = sp.position; Quaternion br = sp.rotation; int bi = -1;
            var all = new StringBuilder();
            for (int n = 0; n < 48; n++)
            {
                int i = 4 + (n / 2) * (road.Count - 12) / 24;
                Vector3 a = road.GetPoint(i), f = road.GetPoint(i + 3) - a; f.y = 0f;
                if (f.sqrMagnitude < 1e-4f) continue;
                f.Normalize();
                var at = a + Vector3.Cross(Vector3.up, f) * (n % 2 == 0 ? 1.8f : -1.8f);
                if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f)) at = hit.point;
                sp.SetPositionAndRotation(at, Quaternion.LookRotation(f));
                var eye = at - f * 5.4f + Vector3.up * 2.15f;
                cam.fieldOfView = 34f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at + Vector3.up * 0.85f - eye));
                float v, off;
                if (car != null)
                {
                    v = Shaded(cam, output);
                    off = Mathf.Abs(v - 0.5f);
                }
                else
                {
                    CarReflections.CaptureNow(sp, cam);
                    var src = CarReflections.Panorama;
                    if (src == null) return;
                    var rt = RenderTexture.GetTemporary(256, 128, 0, RenderTextureFormat.ARGB32);
                    Graphics.Blit(src, rt);
                    var t = CarDotsShots.Read(rt);
                    RenderTexture.ReleaseTemporary(rt);
                    var l = t.GetPixels(0, 80, 256, 36).Select(q => q.grayscale).OrderBy(q => q).ToArray();   // 22 to 73 degrees up
                    Object.DestroyImmediate(t);
                    float top = l[(int)(l.Length * 0.97f)];
                    v = l.Count(q => q < top * 0.5f) / (float)l.Length;
                    off = top > 0.35f ? Mathf.Abs(v - 0.5f) : 9f;   // (a tunnel, a cut: no bright end)
                }
                all.Append($" {i}{(n % 2 == 0 ? "R" : "L")}:{v:0.00}");
                if (off < best) { best = off; share = v; bp = at; br = sp.rotation; bi = i; }
            }
            if (car != null) Object.DestroyImmediate(car.gameObject);
            sp.SetPositionAndRotation(bp, br);
            log.AppendLine($"  {what}: point {bi}, {share:0.00}, at {bp}; looked at{all}");
        }

        /// <summary>The share of the sunlit paint this view shows that something shades: the sun on the paint
        /// (_PSXPaintDebug 1) with the shadow maps against without.</summary>
        static float Shaded(Camera cam, PSXCameraOutput output)
        {
            Color32[] Shot(float debug)
            {
                Shader.SetGlobalFloat("_PSXPaintDebug", debug);
                var t = CarDotsShots.Render(cam, output, false);
                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                var px = t.GetPixels32();
                Object.DestroyImmediate(t);
                return px;
            }
            var m = Shot(12f);
            SunShadows.RenderFor(cam); var with = Shot(1f);
            SunShadows.ForceOff = true; SunShadows.RenderFor(cam); var free = Shot(1f);
            SunShadows.ForceOff = false; SunShadows.RenderFor(cam);
            double a = 0, b = 0;
            for (int i = 0; i < m.Length; i++) if (m[i].r > 200 && m[i].g > 200 && m[i].b > 200) { a += with[i].g; b += free[i].g; }
            return b > 0 ? 1f - (float)(a / b) : 0f;
        }

        /// <summary>The picture's middle two thirds, small, into the sheet.</summary>
        static void Tile(Texture2D t, Texture2D sheet, int x, int y, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            t.filterMode = FilterMode.Bilinear;
            Graphics.Blit(t, rt, new Vector2(0.75f, 0.75f), new Vector2(0.125f, 0.125f));
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            sheet.ReadPixels(new Rect(0, 0, w, h), x, y);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(t);
        }

        static void Panorama(string file)
        {
            var src = CarReflections.Panorama;
            if (src == null) return;
            var rt = RenderTexture.GetTemporary(1024, 512, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(src, rt);
            var t = CarDotsShots.Read(rt);
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(file, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }
    }
}
