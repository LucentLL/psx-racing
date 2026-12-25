using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE GAUGES, OLD BESIDE NEW (GaugeLook, LAB "gauges"), as the game draws them: the cockpit through the driver's
    /// eye and the HUD over a stage's own picture. Every pair is one place, one hour, one car and one set of readings with the
    /// row flipped. Run with PSX_HD=1 (the PC tier's picture). PSX_GAUGE_JOBS picks from "cabin,hud,move,cost" (all).
    /// Writes Screenshots/gauges/*.png and PSXRacing_gauges.txt.
    /// </summary>
    public static class GaugeShots
    {
        static StringBuilder log;
        static string Root => Directory.GetParent(Application.dataPath).FullName;
        static string Out => Path.Combine(Root, "Screenshots", "gauges");
        static void L(string s) { log.AppendLine(s); Debug.Log("[Gauges] " + s); File.WriteAllText(Path.Combine(Root, "PSXRacing_gauges.txt"), log.ToString()); }

        public static void Capture()
        {
            log = new StringBuilder();
            Directory.CreateDirectory(Out);
            string jobs = System.Environment.GetEnvironmentVariable("PSX_GAUGE_JOBS");
            if (string.IsNullOrEmpty(jobs)) jobs = "cabin,hud,move,cost";
            L("GAUGE SHOTS " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " " + SystemInfo.graphicsDeviceName + " (EDITOR, outside play mode) " + jobs);
            if (!Turn()) { L("no turn on the card: nothing drawn"); return; }
            bool keepOn = GaugeLook.On, keepMph = SpeedUnits.Mph;
            var keepBulb = ClusterBulbs.Current;
            var keepView = ChaseCamera.Current;
            try
            {
                foreach (var j in jobs.Split(','))
                {
                    var w = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        if (j == "cabin") Cabin(false);
                        else if (j == "move") Cabin(true);
                        else if (j == "hud") Hud();
                        else if (j == "his")
                            foreach (var k in new[] { "gtr_99", "charger_70" }) { his = k; try { Cabin(false); Hud(); } finally { his = null; } }
                        else if (j == "cost") Cost();
                    }
                    catch (System.Exception e) { L(j + " FAILED: " + e); }
                    L(j + " took " + w.Elapsed.TotalSeconds.ToString("0") + " s");
                }
            }
            finally
            {
                GaugeLook.On = keepOn; SpeedUnits.Mph = keepMph; ClusterBulbs.Current = keepBulb;
                WarningLamps.ForceMask = -1; DriveSide.Override = null; GaugeLook.LaunchBand(0f, 0f, false);
                PSXScreenshotTool.AspectOverride = 0f; PSXScreenshotTool.HeightOverride = 0;
                ChaseCamera.PreviewView(keepView);
            }
            L("faces printed " + GaugeLook.Printed + " in " + GaugeLook.PrintedMs.ToString("0") + " ms");
            L("done");
        }

        /// <summary>The owner's own window (2572 x 1447), one body: cockpit and dials over the road, noon and night.</summary>
        static string his;
        const int HisW = 2572, HisH = 1447;

        /// <summary>Another body on the player's car, with the scales that go with it.</summary>
        static void Wear(string key, CarController car, CarBody body)
        {
            var shell = CarModelLibrary.Load(key);
            if (shell == null || shell.key != key) { L("no shell " + key); return; }
            body.Apply(shell, 0); Physics.SyncTransforms();
            if (key == "charger_70") { car.revLimitRPM = 5600f; car.redlineRPM = 5100f; car.topSpeedMps = 52f; }
        }

        /// <summary>PSX_SHOT_TURN = file|word|minutes: the editor stands compiled and draws nothing until the file's first line
        /// begins with "next: word" (one graphics card, several editors).</summary>
        static bool Turn()
        {
            string t = System.Environment.GetEnvironmentVariable("PSX_SHOT_TURN");
            if (string.IsNullOrEmpty(t)) return true;
            var p = t.Split('|');
            var end = System.DateTime.Now.AddMinutes(int.Parse(p[2]));
            L("waiting for the card: " + p[1]);
            while (System.DateTime.Now < end)
            {
                try
                {
                    using var r = new StreamReader(new FileStream(p[0], FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                    string first = (r.ReadLine() ?? "").Trim();
                    if (first.StartsWith("next: " + p[1])) { L("turn " + System.DateTime.Now.ToString("HH:mm:ss")); return true; }
                }
                catch (IOException) { }
                System.Threading.Thread.Sleep(2000);
            }
            return false;
        }

        static TrackCatalog.TrackDef Venue()
        {
            string only = System.Environment.GetEnvironmentVariable("PSX_SHOT_VENUE");
            if (string.IsNullOrEmpty(only)) only = "BlueRidge";
            foreach (var d in TrackCatalog.All) if (d.id == only) return d;
            return TrackCatalog.At(TrackCatalog.CheckVenue);
        }

        static void Read(CarController car, float rpm, float mph, int gear)
        {
            car.currentRPM = rpm; car.speedKmh = mph * 1.609344f; car.currentGear = gear;
        }

        // ------------------------------------------------------------------ the cockpit

        static void Cabin(bool moving)
        {
            if (!PSXScreenshotTool.Open(Venue(), out var cam, out var player)) { L("no scene"); return; }
            var t = player.transform;
            var car = player.GetComponent<CarController>();
            var box = player.GetComponent<BoxCollider>();
            var body = player.GetComponent<CarBody>();
            var cv = Object.FindFirstObjectByType<CockpitView>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            DriveSide.Override = false;
            CockpitInterior ci = null;
            int lastHour = -1;
            float limit = car.revLimitRPM, redline = car.redlineRPM, top = car.topSpeedMps;

            void Pose(int hour)
            {
                if (hour != lastHour && globals != null && globals.sun != null) { TimeOfDay.Apply(hour, globals.sun); globals.Apply(); lastHour = hour; }
                if (cv != null) cv.PreviewShow(true);
                if (ci == null) ci = player.GetComponentInChildren<CockpitInterior>(true);
                ci.Refit(); ci.Show(true, true); ci.HideShell(true); ci.SetSteer(0f, 34f);
                CockpitInterior.PreviewRain(0f, 0f, 37f);
                ci.Tick(0f, null);
            }
            void Eye(float aspect, out Vector3 pos, out Quaternion rot)
            {
                Vector3 e = ChaseCamera.MountOffset(ChaseCamera.View.Cockpit, box.center, box.size, body != null ? body.Def : null,
                                                    body != null ? body.LengthScale : 1f, body != null ? body.BodyLift : 0f, false);
                pos = t.TransformPoint(e);
                rot = t.rotation * Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit) + CockpitLook.DownFor(0f), 0f, 0f);
                cam.fieldOfView = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 58f, 0f, 1f, aspect);
                cam.nearClipPlane = CockpitInterior.NearClipFor(ci.Current.scale, 0f);
            }
            void Pair(string name, int hour, int w, int h)
            {
                float aspect = w / (float)h;
                PSXScreenshotTool.AspectOverride = aspect; PSXScreenshotTool.HeightOverride = h;
                foreach (bool nu in new[] { false, true })
                {
                    GaugeLook.On = nu;
                    Pose(hour);
                    Eye(aspect, out var pos, out var rot);
                    string file = "gauges/cabin_" + name + (nu ? "_NEW" : "_OLD");
                    PSXScreenshotTool.ShotAs(cam, file, pos, rot);
                    Crop(file, cam, pos, rot, ci, w, h);
                }
            }

            if (moving) { Moving(cam, t, ci, Pose, Eye); return; }
            if (his != null)
            {
                Wear(his, car, body);
                ClusterBulbs.Current = ClusterBulb.Amber;
                Read(car, 3100f, 41f, 3); Pair("his_" + his + "_day", TimeOfDay.Noon, HisW, HisH);
                Read(car, 4300f, 74f, 4); Pair("his_" + his + "_night", TimeOfDay.Night, HisW, HisH);
                return;
            }
            const int W = 3840, H = 2160;
            ClusterBulbs.Current = ClusterBulb.Amber;
            Read(car, 3100f, 41f, 3); Pair("day", TimeOfDay.Noon, W, H);
            Read(car, 4300f, 58f, 3); Pair("dusk", TimeOfDay.Dusk, W, H);
            Read(car, 5600f, 74f, 4); Pair("night_amber", TimeOfDay.Night, W, H);
            ClusterBulbs.Current = ClusterBulb.Green; Pair("night_green", TimeOfDay.Night, W, H);
            ClusterBulbs.Current = ClusterBulb.Orange;
            WarningLamps.ForceMask = (1 << (int)WarningLamps.Lamp.Temp) | (1 << (int)WarningLamps.Lamp.Brake) | (1 << (int)WarningLamps.Lamp.Fuel);
            Pair("night_orange_lamps", TimeOfDay.Night, W, H);
            ClusterBulbs.Current = ClusterBulb.Amber;
            WarningLamps.ForceMask = (1 << WarningLamps.Count) - 1; Pair("day_all_lamps", TimeOfDay.Noon, W, H);
            WarningLamps.ForceMask = -1;
            SpeedUnits.Mph = false; Pair("day_kmh", TimeOfDay.Noon, W, H); SpeedUnits.Mph = true;
            Read(car, 2400f, 33f, 2); Pair("day_720", TimeOfDay.Noon, 1280, 720);
            Pair("day_phone", TimeOfDay.Noon, 1998, 891);
            GaugeLook.LaunchBand(4200f, 5400f, true); Read(car, 4800f, 0f, 1);
            Pair("launch_mark", TimeOfDay.Noon, W, H); GaugeLook.LaunchBand(0f, 0f, false);
            // another car: a big low-revving engine in another body, so another scale on both dials
            var shell = CarModelLibrary.Load("charger_70");
            if (shell != null && shell.key == "charger_70") { body.Apply(shell, 0); Physics.SyncTransforms(); } else L("no charger_70 shell: the same body with other scales");
            car.revLimitRPM = 5600f; car.redlineRPM = 5100f; car.topSpeedMps = 52f;
            Read(car, 2600f, 55f, 3); Pair("second_car", TimeOfDay.Noon, W, H);
            car.revLimitRPM = limit; car.redlineRPM = redline; car.topSpeedMps = top;
        }

        /// <summary>The dials cut out of a picture at its own size, for a look at true size.</summary>
        static void Crop(string file, Camera cam, Vector3 pos, Quaternion rot, CockpitInterior ci, int w, int h)
        {
            cam.transform.GetPositionAndRotation(out var p0, out var r0);
            cam.transform.SetPositionAndRotation(pos, rot);
            float aspect0 = cam.aspect; cam.aspect = w / (float)h;
            Vector2 lo = Vector2.one * 9f, hi = Vector2.one * -9f;
            foreach (var g in CockpitInterior.L.gauges)
                for (int k = 0; k < 4; k++)
                {
                    var at = g.centre + new Vector3((k & 1) == 0 ? -g.radius : g.radius, k < 2 ? -g.radius : g.radius, 0f) * 1.1f;
                    Vector2 v = cam.WorldToViewportPoint(ci.Model.TransformPoint(at));
                    lo = Vector2.Min(lo, v); hi = Vector2.Max(hi, v);
                }
            cam.aspect = aspect0; cam.ResetAspect();
            cam.transform.SetPositionAndRotation(p0, r0);
            string path = Path.Combine(Root, "Screenshots", file + ".png");
            if (!File.Exists(path)) { L("missing " + path); return; }
            var tex = new Texture2D(2, 2);
            tex.LoadImage(File.ReadAllBytes(path));
            int x0 = Mathf.Clamp((int)(lo.x * tex.width), 0, tex.width - 2), x1 = Mathf.Clamp((int)(hi.x * tex.width), x0 + 1, tex.width);
            int y0 = Mathf.Clamp((int)(lo.y * tex.height), 0, tex.height - 2), y1 = Mathf.Clamp((int)(hi.y * tex.height), y0 + 1, tex.height);
            var c = new Texture2D(x1 - x0, y1 - y0, TextureFormat.RGB24, false);
            c.SetPixels(tex.GetPixels(x0, y0, x1 - x0, y1 - y0)); c.Apply();
            File.WriteAllBytes(Path.Combine(Root, "Screenshots", file + "_crop.png"), c.EncodeToPNG());
            L(file + " " + tex.width + "x" + tex.height + ", dials at " + x0 + "," + (tex.height - y1) + " size " + c.width + "x" + c.height + " tach 0-" + ci.Gauges.TachMax + " speed 0-" + ci.Gauges.SpeedMax);
            Object.DestroyImmediate(tex); Object.DestroyImmediate(c);
        }

        delegate void EyeOf(float aspect, out Vector3 pos, out Quaternion rot);

        /// <summary>Sixty miles an hour, sixty pictures a second: the car goes 0.447 m a picture and the driver's head moves
        /// a millimeter or two with it, which is what makes fine print crawl.</summary>
        static void Moving(Camera cam, Transform t, CockpitInterior _, System.Action<int> pose, EyeOf eye)
        {
            const int W = 1920, H = 1080, N = 24;
            PSXScreenshotTool.AspectOverride = W / (float)H; PSXScreenshotTool.HeightOverride = H;
            var car = t.GetComponent<CarController>();
            Vector3 p0 = t.position;
            foreach (bool nu in new[] { false, true })
            {
                GaugeLook.On = nu;
                for (int i = 0; i < N; i++)
                {
                    t.position = p0 + t.forward * (0.44704f * i);
                    Read(car, 3600f, 60f, 4);
                    pose(TimeOfDay.Noon);
                    eye(W / (float)H, out var pos, out var rot);
                    float a = i * 0.41f;
                    pos += t.up * (0.0016f * Mathf.Sin(a)) + t.right * (0.0009f * Mathf.Sin(a * 0.63f + 1f));
                    rot *= Quaternion.Euler(0.05f * Mathf.Sin(a * 0.8f), 0.03f * Mathf.Sin(a * 0.5f), 0f);
                    string file = "gauges/move_" + (nu ? "NEW" : "OLD") + "_" + i.ToString("00");
                    PSXScreenshotTool.ShotAs(cam, file, pos, rot);
                    Crop(file, cam, pos, rot, t.GetComponentInChildren<CockpitInterior>(true), W, H);
                    File.Delete(Path.Combine(Root, "Screenshots", file + ".png"));
                }
                t.position = p0;
            }
        }

        // ------------------------------------------------------------------ over the road

        static void Hud()
        {
            if (!PSXScreenshotTool.Open(Venue(), out var cam, out var player)) { L("no scene"); return; }
            var t = player.transform;
            var car = player.GetComponent<CarController>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include)) c.gameObject.SetActive(false);
            Vector3 eye = t.position - t.forward * 5.6f + Vector3.up * 1.9f;
            var look = Quaternion.LookRotation(t.position + Vector3.up * 0.8f + t.forward * 20f - eye);
            cam.fieldOfView = 58f;

            Texture2D World(string name, int hour, int w, int h)
            {
                if (globals != null && globals.sun != null) { TimeOfDay.Apply(hour, globals.sun); globals.Apply(); }
                PSXScreenshotTool.AspectOverride = w / (float)h; PSXScreenshotTool.HeightOverride = h;
                PSXScreenshotTool.ShotAs(cam, "gauges/world_" + name, eye, look);
                var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                tex.LoadImage(File.ReadAllBytes(Path.Combine(Out, "world_" + name + ".png")));
                return tex;
            }

            ClusterBulbs.Current = ClusterBulb.Amber;
            if (his != null)
            {
                Wear(his, car, player.GetComponent<CarBody>());
                var pic = World(his + "_day", TimeOfDay.Noon, HisW, HisH); Over("his_" + his + "_day", pic, car, HisW, HisH, false, 0, 3100f, 41f, 3); Object.DestroyImmediate(pic);
                pic = World(his + "_night", TimeOfDay.Night, HisW, HisH); Over("his_" + his + "_night", pic, car, HisW, HisH, false, 0, 4300f, 74f, 4); Object.DestroyImmediate(pic);
                return;
            }
            int some = (1 << (int)WarningLamps.Lamp.Temp) | (1 << (int)WarningLamps.Lamp.Brake) | (1 << (int)WarningLamps.Lamp.Fuel);
            var bg = World("day", TimeOfDay.Noon, 3840, 2160);
            Over("day", bg, car, 3840, 2160, false, 0, 3100f, 41f, 3);
            Over("day_all_lamps", bg, car, 3840, 2160, false, (1 << WarningLamps.Count) - 1, 5600f, 74f, 4);
            SpeedUnits.Mph = false; Over("day_kmh", bg, car, 3840, 2160, false, 0, 5600f, 119f, 4); SpeedUnits.Mph = true;
            GaugeLook.LaunchBand(4200f, 5400f, true); Over("launch_mark", bg, car, 3840, 2160, false, 1 << (int)WarningLamps.Lamp.Brake, 4800f, 0f, 1); GaugeLook.LaunchBand(0f, 0f, false);
            Object.DestroyImmediate(bg);
            bg = World("day_720", TimeOfDay.Noon, 1280, 720); Over("day_720", bg, car, 1280, 720, false, some, 3100f, 41f, 3); Object.DestroyImmediate(bg);
            bg = World("day_phone", TimeOfDay.Noon, 1998, 891); Over("day_phone", bg, car, 1998, 891, true, some, 3100f, 41f, 3); Over("day_phone_dark", bg, car, 1998, 891, true, 0, 3100f, 41f, 3); Object.DestroyImmediate(bg);
            bg = World("dusk", TimeOfDay.Dusk, 3840, 2160); Over("dusk", bg, car, 3840, 2160, false, 0, 4300f, 58f, 3); Object.DestroyImmediate(bg);
            bg = World("night", TimeOfDay.Night, 3840, 2160);
            Over("night_amber", bg, car, 3840, 2160, false, some, 5600f, 74f, 4);
            ClusterBulbs.Current = ClusterBulb.Green; Over("night_green", bg, car, 3840, 2160, false, 0, 5600f, 74f, 4);
            ClusterBulbs.Current = ClusterBulb.Orange; Over("night_orange", bg, car, 3840, 2160, false, 0, 5600f, 74f, 4);
            Object.DestroyImmediate(bg);
        }

        static void Over(string name, Texture2D bg, CarController car, int w, int h, bool touch, int mask, float rpm, float speed, int gear)
        {
            foreach (bool nu in new[] { false, true })
            {
                GaugeLook.On = nu;
                var made = Stage(bg, car, w, h, touch, out var cam, out var rt, out var cluster);
                cluster.PoseNeedles(rpm, speed);
                cluster.PoseSubGauges(0.46f, 0.62f);
                cluster.PosePanel(mask, gear);
                Canvas.ForceUpdateCanvases();
                cam.Render();
                var tex = Grab(rt, new RectInt(0, 0, w, h));
                File.WriteAllBytes(Path.Combine(Out, "hud_" + name + (nu ? "_NEW" : "_OLD") + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                // the cluster alone, at its own size
                var a = Px(cam, cluster.transform.Find("Tach")); var b = Px(cam, cluster.transform.Find("Speedo"));
                int pad = Mathf.RoundToInt(a.width * 0.12f);
                var r = new RectInt(Mathf.Max(0, (int)a.xMin - pad), Mathf.Max(0, (int)a.yMin - pad), 0, 0);
                r.width = Mathf.Min(w, (int)b.xMax + pad) - r.x; r.height = Mathf.Min(h, (int)a.yMax + pad * (touch ? 4 : 1)) - r.y;
                tex = Grab(rt, r);
                File.WriteAllBytes(Path.Combine(Out, "hud_" + name + (nu ? "_NEW" : "_OLD") + "_crop.png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                L("hud_" + name + (nu ? "_NEW " : "_OLD ") + w + "x" + h + " tach " + a.width.ToString("0.0") + " px at " + a.center.x.ToString("0.0") + "," + a.center.y.ToString("0.0") +
                  " speedo at " + b.center.x.ToString("0.0") + " scale " + cluster.GetComponentInParent<Canvas>().rootCanvas.scaleFactor.ToString("0.000"));
                foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
                rt.Release();
            }
        }

        static Rect Px(Camera cam, Transform t)
        {
            var c = new Vector3[4];
            ((RectTransform)t).GetWorldCorners(c);
            Vector2 a = cam.WorldToScreenPoint(c[0]), b = cam.WorldToScreenPoint(c[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        static Texture2D Grab(RenderTexture rt, RectInt r)
        {
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(r.width, r.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        /// <summary>The cluster on the canvas the game gives it, over a picture (or black), at a screen's size.</summary>
        static List<GameObject> Stage(Texture2D bg, CarController car, int w, int h, bool touch, out Camera cam, out RenderTexture rt, out GaugeCluster cluster)
        {
            var made = new List<GameObject>();
            var cgo = new GameObject("GaugeCam"); made.Add(cgo);
            cam = cgo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.orthographic = true; cam.cullingMask = 1 << 5;
            cam.transform.position = new Vector3(0f, 9000f, 0f);
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            float k = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(w / 1280f, 2f), Mathf.Log(h / 720f, 2f), 0.5f));
            Canvas Make(string n, float factor, float dist, int order)
            {
                var go = new GameObject(n) { layer = 5 }; made.Add(go);
                var c = go.AddComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = made[0].GetComponent<Camera>(); c.planeDistance = dist; c.sortingOrder = order;
                var s = go.AddComponent<CanvasScaler>();
                s.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; s.scaleFactor = factor;
                c.scaleFactor = factor;
                return c;
            }
            if (bg != null)
            {
                var b = Make("Picture", 1f, 20f, 0);
                var ri = new GameObject("Road") { layer = 5 }.AddComponent<RawImage>();
                ri.transform.SetParent(b.transform, false);
                ri.texture = bg;
                ri.rectTransform.anchorMin = Vector2.zero; ri.rectTransform.anchorMax = Vector2.one; ri.rectTransform.offsetMin = ri.rectTransform.offsetMax = Vector2.zero;
            }
            if (touch)
            {
                var host = new GameObject("TouchControls"); made.Add(host);
                var tc = host.AddComponent<TouchControls>();
                tc.forceShow = true;
                const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                typeof(TouchControls).GetMethod("Awake", Any)?.Invoke(tc, null);
                typeof(TouchControls).GetMethod("SetVisible", Any)?.Invoke(tc, new object[] { true });
                foreach (var c in host.GetComponentsInChildren<Canvas>(true))
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 8f;
                    var s = c.GetComponent<CanvasScaler>();
                    if (s != null) { s.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; s.scaleFactor = k; }
                    foreach (var tr in c.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = 5;
                }
            }
            var cc = Make("ClusterCanvas", k, 10f, 90);
            var cl = new GameObject("Cluster", typeof(RectTransform)) { layer = 5 };
            cl.transform.SetParent(cc.transform, false);
            var crt = (RectTransform)cl.transform;
            crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one; crt.offsetMin = crt.offsetMax = Vector2.zero;
            cluster = cl.AddComponent<GaugeCluster>();
            cluster.car = car;
            Canvas.ForceUpdateCanvases();
            cluster.Build();
            if (his != null)
            {
                // the LAB row switches while he drives: the same cluster there and back must look like a fresh one, with no piece left over
                int fresh = cl.GetComponentsInChildren<Transform>(true).Length;
                GaugeLook.On = !GaugeLook.On; cluster.Build(); GaugeLook.On = !GaugeLook.On; cluster.Build();
                L("live switch: " + fresh + " pieces fresh, " + cl.GetComponentsInChildren<Transform>(true).Length + " after switching there and back");
            }
            foreach (var tr in cl.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = 5;
            Canvas.ForceUpdateCanvases();
            return made;
        }

        // ------------------------------------------------------------------ the price

        /// <summary>What a frame of dials costs, old against new, by turns: only the dials in front of the camera, the needles
        /// moving, one pixel read back to wait for the card. Both sides carry the same empty frame, so the difference counts.</summary>
        static void Cost()
        {
            // sixteen of everything on the same spot: one set costs less than the measurement wanders from round to round
            const int W = 3840, H = 2160, N = 60, Rounds = 7, Copies = 16;
            // over the road
            if (!PSXScreenshotTool.Open(Venue(), out var world, out var player)) { L("no scene"); return; }
            var car = player.GetComponent<CarController>();
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include)) c.gameObject.SetActive(false);
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            var sum = new Dictionary<string, List<double>>();
            void Add(string k, double ms) { if (!sum.TryGetValue(k, out var l)) sum[k] = l = new List<double>(); l.Add(ms); }
            var one = new Texture2D(1, 1, TextureFormat.RGB24, false);
            double Time(Camera cam, RenderTexture rt, System.Action<int> step, out double cpu)
            {
                var all = new System.Diagnostics.Stopwatch(); var move = new System.Diagnostics.Stopwatch();
                for (int i = -20; i < N; i++)
                {
                    if (i == 0) { all.Restart(); move.Reset(); }
                    move.Start(); step(i + 20); move.Stop();
                    cam.Render();
                    RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = null;
                }
                cpu = move.Elapsed.TotalMilliseconds / N;
                return all.Elapsed.TotalMilliseconds / N;
            }
            for (int r = 0; r < Rounds; r++)
                for (int look = 0; look < 3; look++)
                {
                    GaugeLook.On = look == 1;
                    var made = Stage(null, car, W, H, false, out var cam, out var rt, out var cluster);
                    for (int c = 1; c < Copies; c++)
                    {
                        var twin = Object.Instantiate(cluster.gameObject, cluster.transform.parent);
                        Object.DestroyImmediate(twin.GetComponent<GaugeCluster>());
                        if (look == 2) twin.SetActive(false);
                    }
                    if (look == 2) cluster.gameObject.SetActive(false);
                    double ms = Time(cam, rt, i => { if (look == 2) return; cluster.PoseNeedles(1000f + i * 31f, i * 0.6f); Canvas.ForceUpdateCanvases(); }, out double cpu);
                    string k = look == 0 ? "OLD" : look == 1 ? "NEW" : "nothing";
                    Add("hud " + k + " whole frame", ms); Add("hud " + k + " needles and canvas, processor", cpu);
                    foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
                    rt.Release();
                }
            // the cockpit: the four discs alone, filling what they fill at the driver's eye
            var go = new GameObject("DialCam"); var dc = go.AddComponent<Camera>();
            dc.clearFlags = CameraClearFlags.SolidColor; dc.backgroundColor = Color.black; dc.cullingMask = 1 << 5; dc.transform.position = new Vector3(0f, 9000f, 0f); dc.fieldOfView = 34f; dc.nearClipPlane = 0.05f;
            var drt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); dc.targetTexture = drt;
            for (int r = 0; r < Rounds; r++)
                for (int look = 0; look < 3; look++)
                {
                    GaugeLook.On = look == 1;
                    var g = new CockpitGauges();
                    var quads = new List<GameObject>();
                    for (int i = 0; i < 4; i++)
                    {
                        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); quads.Add(q); q.layer = 5;
                        bool big = i < 2;
                        q.transform.position = dc.transform.position + new Vector3(i == 0 ? -0.075f : i == 1 ? 0.075f : i == 2 ? -0.17f : 0.17f, big ? 0f : -0.05f, 1.0f);
                        q.transform.localScale = Vector3.one * (big ? 0.126f : 0.063f);
                        if (look < 2) g.Add(i == 0 ? "tach" : i == 1 ? "speed" : i == 2 ? "temp" : "fuel", q.GetComponent<Renderer>(), false); else q.SetActive(false);
                    }
                    if (look < 2) g.Refresh(car);
                    for (int i = 0, n = quads.Count; i < n; i++) for (int c = 1; c < Copies; c++) quads.Add(Object.Instantiate(quads[i]));
                    double ms = Time(dc, drt, i => { if (look == 2) return; car.currentRPM = 1000f + i * 31f; car.speedKmh = i; g.Tick(0.016f, car, null, null, null, false); }, out double cpu);
                    string k = look == 0 ? "OLD" : look == 1 ? "NEW" : "nothing";
                    Add("cockpit " + k + " whole frame", ms); Add("cockpit " + k + " needles, processor", cpu);
                    g.Destroy();
                    foreach (var q in quads) Object.DestroyImmediate(q);
                }
            Object.DestroyImmediate(go); drt.Release();
            double Mid(string k) { var l = sum[k]; l.Sort(); return l[l.Count / 2]; }
            foreach (var at in new[] { "hud", "cockpit" })
            {
                double none = Mid(at + " nothing whole frame"), old = (Mid(at + " OLD whole frame") - none) / Copies, nu = (Mid(at + " NEW whole frame") - none) / Copies;
                L("COST OF ONE SET, " + at + ": OLD " + old.ToString("0.000") + " ms, NEW " + nu.ToString("0.000") + " ms, difference " + (nu - old).ToString("0.000") + " ms at 3840x2160");
                foreach (var k in new[] { "nothing", "OLD", "NEW" }) L("  rounds " + at + " " + k + ": " + string.Join(" ", sum[at + " " + k + " whole frame"].ConvertAll(v => v.ToString("0.00")).ToArray()));
            }
            foreach (var kv in sum) { kv.Value.Sort(); L("COST " + kv.Key + ": " + kv.Value[kv.Value.Count / 2].ToString("0.000") + " ms (3840x2160, middle of " + Rounds + " rounds)"); }
        }
    }
}
