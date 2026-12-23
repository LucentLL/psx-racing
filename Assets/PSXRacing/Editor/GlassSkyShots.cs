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
    /// Env: GS_SCENES (LangstonBridge,BlueRidge), GS_SKIES hour:sky[:day] (NOON:clear,NOON:partly,SUNSET:partly,NOON:overcast,
    /// NIGHT:clear), GS_CARS, GS_VIEWS (chase,turn,front,side), GS_CURVES curve/rise. Writes Screenshots/glasssky/*.png.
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
            var log = new StringBuilder();
            CarDotsShots.W = 1280; CarDotsShots.H = 720;
            SkyModePrefs.Dynamic = true;
            Rain2.PushGlass2(); TireSpray.PushCarDrops2(); RainLook.Push();
            string[] cars = Env("GS_CARS", "charger_70,fullsize_police,roadster_99,gt_coupe_92").Split(',');
            string[] views = Env("GS_VIEWS", "chase,turn,front,side").Split(',');
            string[] curves = Env("GS_CURVES", "0.6/0.25,0.35/0.15,0.85/0.35").Split(',');
            log.AppendLine("cars " + string.Join(",", cars) + "\nviews " + string.Join(",", views) + "\ncurves OLD," + string.Join(",", curves) + "\nHD " + CarHD.Want);
            try
            {
                foreach (var scene in Env("GS_SCENES", "LangstonBridge,BlueRidge").Split(','))
                    try { Place(scene, dir, cars, views, curves, log); }
                    catch (System.Exception e) { log.AppendLine("FAIL " + scene + ": " + e); Debug.LogException(e); }
            }
            finally
            {
                GlassSky.On = false; CarReflections.Off(); Seasons.Forced = null; Seasons.Invalidate(); SkyModePrefs.Dynamic = false; VolumetricClouds.Override = null;
                File.WriteAllText(Path.Combine(dir, "glasssky.txt"), log.ToString());
                Debug.Log("[GlassSky]\n" + log);
            }
        }

        static void Place(string scene, string dir, string[] cars, string[] views, string[] curves, StringBuilder log)
        {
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

            foreach (var set in Env("GS_SKIES", "NOON:clear,NOON:partly,SUNSET:partly,NOON:overcast,NIGHT:clear").Split(','))
            {
                var p = set.Split(':');
                int h = System.Array.FindIndex(TimeOfDay.All, x => string.Equals(x.name, p[0], System.StringComparison.OrdinalIgnoreCase));
                if (h < 0) { log.AppendLine("no hour " + p[0]); continue; }
                RaceHandoff.WeatherOverride = -1;
                Seasons.Forced = null; Seasons.Invalidate();
                var w = Seasons.Now;
                w.fog = false; w.precip = PrecipKind.None; w.precipRate = 0f;
                w.sky = p[1] == "clear" ? SkyKind.Clear : p[1] == "overcast" ? SkyKind.Overcast : SkyKind.PartlyCloudy;
                if (p.Length > 2) w.day = int.Parse(p[2]);
                Seasons.Forced = w;
                VolumetricClouds.Override = true;
                if (sun != null) { TimeOfDay.Apply(h, sun); Seasons.Invalidate(); Seasons.Forced = w; TimeOfDay.Apply(h, sun); }
                if (g != null) g.Apply();
                DynamicSky.PrimeClouds(sp.position + Vector3.up * 3f);

                const int TW = 480, TH = 270;
                int cols = 1 + curves.Length, rows = cars.Length * views.Length, row = 0;
                var sheet = new Texture2D(TW * cols, TH * rows, TextureFormat.RGB24, false);
                bool pano = false;
                foreach (var key in cars)
                {
                    var def = CarModelLibrary.Load(key);
                    var shell = def != null ? CarShell.Spawn(sp, def, 0, out _, solid: false) : null;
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
                        CarReflections.CaptureNow(shell, cam);
                        if (!pano) { pano = true; Panorama(Path.Combine(dir, scene + "_" + p[0] + "_" + p[1] + "_mirrorworld.png")); }
                        for (int k = 0; k < cols; k++)
                        {
                            GlassSky.On = k > 0;
                            if (k > 0) { var cr = curves[k - 1].Split('/'); GlassSky.Curve = F(cr[0]); GlassSky.Rise = F(cr[1]); }
                            Tile(CarDotsShots.Render(cam, output, true), sheet, k * TW, (rows - 1 - row) * TH, TW, TH);
                        }
                        GlassSky.On = false;
                        row++;
                    }
                    Object.DestroyImmediate(shell.gameObject);
                }
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, scene + "_" + p[0] + "_" + p[1] + ".png"), sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
                log.AppendLine($"{scene} {set}: drawn, sky {w.sky} day {w.day}, clouds {VolumetricClouds.Active}, paint day {Shader.GetGlobalVector("_PSXPaintWorld").x:0.00}, env {Shader.GetGlobalFloat("_PSXEnvOn"):0}");
            }
            Object.DestroyImmediate(sp.gameObject);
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
