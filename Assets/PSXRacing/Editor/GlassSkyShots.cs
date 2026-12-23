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
    /// Env: GS_JOBS (glass,paint); per job, here for the glass (GP_ for the paint): GS_SCENES (a scene; scene@woods = the
    /// place on its road with crowns over about half the sky), GS_SKIES hour:sky[:day], GS_CARS key[:skin], GS_VIEWS
    /// (chase,turn,front,side), GS_COLS curve/rise or lit or sheet. Writes Screenshots/glasssky/*.png and the dots on the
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
            var log = new StringBuilder();
            CarDotsShots.W = 1280; CarDotsShots.H = 720;
            SkyModePrefs.Dynamic = true;
            Rain2.PushGlass2(); TireSpray.PushCarDrops2(); RainLook.Push();
            log.AppendLine("HD " + CarHD.Want);
            try
            {
                foreach (var job in Env("GS_JOBS", "glass,paint").Split(','))
                {
                    bool paint = job == "paint";
                    string k = paint ? "GP_" : "GS_";
                    string[] cars = Env(k + "CARS", paint ? "charger_70,roadster_99,roadster_na_popup,civic_eg,gtr_99,gt_coupe_92,fastback_96,gt_hardtop_73" : "charger_70,fullsize_police,roadster_99,gt_coupe_92").Split(',');
                    string[] views = Env(k + "VIEWS", paint ? "chase,turn" : "chase,turn,front,side").Split(',');
                    string[] cols = Env(k + "COLS", paint ? "lit,sheet" : "0.6/0.25,0.35/0.15,0.85/0.35").Split(',');
                    string[] skies = Env(k + "SKIES", paint ? "NOON:clear,NOON:partly" : "NOON:clear,NOON:partly,SUNSET:partly,NOON:overcast,NIGHT:clear").Split(',');
                    log.AppendLine(job + ": cars " + string.Join(",", cars) + " | views " + string.Join(",", views) + " | columns OLD," + string.Join(",", cols));
                    foreach (var scene in Env(k + "SCENES", paint ? "BlueRidge,BlueRidge@woods" : "BlueRidge,LangstonBridge").Split(','))
                        try { Place(job, scene, dir, cars, views, cols, skies, log); }
                        catch (System.Exception e) { log.AppendLine("FAIL " + scene + ": " + e); Debug.LogException(e); }
                }
            }
            finally
            {
                GlassSky.On = false; PaintEdge.On = false; CarReflections.Off(); Seasons.Forced = null; Seasons.Invalidate(); SkyModePrefs.Dynamic = false; VolumetricClouds.Override = null;
                File.WriteAllText(Path.Combine(dir, "glasssky.txt"), log.ToString());
                Debug.Log("[GlassSky]\n" + log);
            }
        }

        static void Place(string job, string place, string dir, string[] cars, string[] views, string[] curves, string[] skies, StringBuilder log)
        {
            string scene = place.Split('@')[0];
            bool woods = place.EndsWith("@woods"), paint = job == "paint";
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

            foreach (var set in skies)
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
                if (woods) { woods = false; Woods(sp, cam, log); DynamicSky.PrimeClouds(sp.position + Vector3.up * 3f); }

                int TW = paint ? 640 : 480, TH = paint ? 360 : 270;
                int cols = 1 + curves.Length, rows = cars.Length * views.Length, row = 0;
                var sheet = new Texture2D(TW * cols, TH * rows, TextureFormat.RGB24, false);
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
                            if (GlassSky.On) { var cr = col.Split('/'); GlassSky.Curve = F(cr[0]); GlassSky.Rise = F(cr[1]); }
                            var shot = CarDotsShots.Render(cam, output, true);
                            if (mask != null)
                            {
                                var d = CarDotsShots.Contrast(shot.GetPixels32(), mask, null, shot.width, shot.height, out int n, out _);
                                dots += $"  {(k > 0 ? col : "OLD")} rms {d.x:0.0000} dots {d.y:0.0} of 10000 ({n} px)";
                            }
                            Tile(shot, sheet, k * TW, (rows - 1 - row) * TH, TW, TH);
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
                log.AppendLine($"{job} {place} {set}: drawn, sky {w.sky} day {w.day}, clouds {VolumetricClouds.Active}, paint day {Shader.GetGlobalVector("_PSXPaintWorld").x:0.00}, env {Shader.GetGlobalFloat("_PSXEnvOn"):0}");
            }
            Object.DestroyImmediate(sp.gameObject);
        }

        /// <summary>To the place on the stage's road where the car's own mirror shows crowns over about half of the sky:
        /// 24 places along it, the share of the panorama's upper part that is darker than half its bright end.</summary>
        static void Woods(Transform sp, Camera cam, StringBuilder log)
        {
            var road = Object.FindFirstObjectByType<TrackPath>();
            if (road == null || road.Count < 50) { log.AppendLine("no road to look for woods"); return; }
            float best = 9f, share = 0f; Vector3 bp = sp.position; Quaternion br = sp.rotation; int bi = -1;
            for (int n = 0; n < 24; n++)
            {
                int i = 4 + n * (road.Count - 12) / 24;
                Vector3 a = road.GetPoint(i), f = road.GetPoint(i + 3) - a; f.y = 0f;
                if (f.sqrMagnitude < 1e-4f) continue;
                var at = a + Vector3.Cross(Vector3.up, f.normalized) * 1.8f;
                if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f)) at = hit.point;
                sp.SetPositionAndRotation(at, Quaternion.LookRotation(f));
                cam.transform.SetPositionAndRotation(at - f.normalized * 5.4f + Vector3.up * 2.15f, Quaternion.LookRotation(f));
                CarReflections.CaptureNow(sp, cam);
                var src = CarReflections.Panorama;
                if (src == null) return;
                var rt = RenderTexture.GetTemporary(256, 128, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(src, rt);
                var t = CarDotsShots.Read(rt);
                RenderTexture.ReleaseTemporary(rt);
                var px = t.GetPixels(0, 80, 256, 36);   // 22 to 73 degrees up
                Object.DestroyImmediate(t);
                var l = px.Select(q => q.grayscale).OrderBy(q => q).ToArray();
                float top = l[(int)(l.Length * 0.97f)], s = l.Count(q => q < top * 0.5f) / (float)l.Length;
                log.AppendLine($"  woods? place {n} (point {i}): bright end {top:0.00}, crowns {s:0.00}");
                if (top > 0.35f && Mathf.Abs(s - 0.5f) < best) { best = Mathf.Abs(s - 0.5f); share = s; bp = at; br = sp.rotation; bi = i; }
            }
            sp.SetPositionAndRotation(bp, br);
            log.AppendLine($"  woods: point {bi}, crowns over {share:0.00} of the sky band, at {bp}");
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
