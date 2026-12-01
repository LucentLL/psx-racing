using System.Collections.Generic;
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
    /// CAR FINISH 12-01: the owner's black HD coupe on PC90 - matte in the car viewer but shiny on the road, and in
    /// rain beads and gloss on the bumper but none on the bonnet, roof and lid. EDIT MODE only (no play mode, no
    /// sound): OLD | NEW frames of the two CarFinish rows.
    ///   road:   Neighborhood.unity, the car on the street, the chase view from behind (his pictures 5 and 7), its
    ///           own world panorama captured (CarReflections.CaptureNow, as the PC game draws it), per hour x state.
    ///   studio: the car viewers' showroom stage (CarViewer.AttachStudio, his picture 6): the side and the three-
    ///           quarter front, per state.
    /// States: clean (gloss 1, dry), dirty (gloss 0.15, dry), wet (gloss 1, rain on the body, the film).
    /// Env: CF_PLACES road,studio  CF_CARS key:skin,...  CF_HOURS Noon,Dusk,Night  CF_STATES clean,dirty,wet
    ///      CF_DEBUG 1 = the paint's debug views (7 k, 15 water) of the first car in rain at the first hour.
    /// Writes Screenshots/carfinish/&lt;place&gt;_&lt;car&gt;_&lt;hour|yaw&gt;_&lt;state&gt;_&lt;OLD|NEW&gt;.png + carfinish.txt.
    /// Batch: Unity -batchmode -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.CarFinishShots.Run -quit
    /// </summary>
    public static class CarFinishShots
    {
        static int W = 1600, H = 900;
        static string outDir;
        static readonly StringBuilder log = new StringBuilder();
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        public static void Run()
        {
            log.Clear();
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "carfinish");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir)) File.Delete(f);
            System.Environment.SetEnvironmentVariable("PSX_PROFILE", "PC");
            bool sWas = CarFinish.StudioLights, bWas = CarFinish.SkyBeads, dWas = CarFinish.DarkPaint;
            var t0 = System.DateTime.Now;
            int keepW = CarDotsShots.W, keepH = CarDotsShots.H;
            CarDotsShots.W = W; CarDotsShots.H = H;
            try
            {
                Rain2.PushGlass2();
                TireSpray.PushCarDrops2();
                RainLook.Push();
                foreach (var p in Env("CF_PLACES", "road,studio").Split(','))
                {
                    try
                    {
                        if (p.Trim() == "road") Road();
                        else if (p.Trim() == "studio") Studio();
                    }
                    catch (System.Exception e) { log.AppendLine("EXCEPTION " + p + " " + e); Debug.LogException(e); }
                }
            }
            finally
            {
                CarFinish.StudioLights = sWas; CarFinish.SkyBeads = bWas; CarFinish.DarkPaint = dWas;
                CarDotsShots.W = keepW; CarDotsShots.H = keepH;
                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                Shader.SetGlobalVector(PaintGloss.CarDropsId, Vector4.zero);
                Shader.SetGlobalFloat(PaintGloss.CarWetId, 0f);
                WeatherFx.PreviewClear();
                log.AppendLine($"CARFINISH DONE in {(System.DateTime.Now - t0).TotalSeconds:0} s");
                File.WriteAllText(Path.Combine(outDir, "carfinish.txt"), log.ToString());
            }
        }

        static void Variant(bool nu)
        {
            // CF_ROWS: which rows NEW means (studio,beads,darkpaint; default all three)
            var rows = Env("CF_ROWS", "studio,beads,darkpaint");
            CarFinish.StudioLights = nu && rows.Contains("studio");
            CarFinish.SkyBeads = nu && rows.Contains("beads");
            CarFinish.DarkPaint = nu && rows.Contains("darkpaint");
        }

        static IEnumerable<string> States => Env("CF_STATES", "clean,dirty,wet").Split(',').Select(s => s.Trim());

        static void SetWater(string state, Camera cam, bool world)
        {
            bool wet = state == "wet";
            Shader.SetGlobalFloat(PaintGloss.CarWetId, wet ? 1f : 0f);
            Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(wet ? 1f : 0f, 0f, wet && Rain2.On && Rain2.CarGlass ? 1f : 0f, 0f));
            if (!world) return;
            if (wet) WeatherFx.Preview(Weather.Rain, cam, 2.5f); else WeatherFx.PreviewClear();
        }

        static float GlossOf(string state) => state == "dirty" ? 0.15f : 1f;

        static void Parked(Transform root)
        {
            var block = new MaterialPropertyBlock();
            var rends = new List<Renderer>();
            PaintGloss.Collect(root, rends);
            foreach (var r in rends)
            {
                Vector3 a = r.transform.InverseTransformDirection(-root.forward);
                r.GetPropertyBlock(block);
                block.SetVector(PaintGloss.CarWindId, new Vector4(a.x, a.y, a.z, 0f));
                block.SetVector(PaintGloss.CarRunId, new Vector4(0f, 0f, CarLights.BlowRateLo, 0f));
                r.SetPropertyBlock(block);
            }
        }

        // ------------------------------------------------------------------
        static void Road()
        {
            string scenePath = "Assets/PSXRacing/Scenes/" + Env("CF_SCENE", "Neighborhood") + ".unity";
            if (!File.Exists(scenePath)) { log.AppendLine("no scene " + scenePath); return; }
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            var cam = output != null ? output.GetComponent<Camera>() : Camera.main;
            if (cam == null) cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.targetTexture == null);
            if (cam == null) { log.AppendLine("road: no camera"); return; }
            Light sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            var player = Object.FindFirstObjectByType<CarController>();
            var sp = new GameObject("CF_Spot").transform;
            Transform from = player != null ? player.transform : cam.transform;
            sp.SetPositionAndRotation(from.position, Quaternion.Euler(0f, from.eulerAngles.y, 0f));
            if (Env("CF_SPOT", "").Length > 0)
            {
                var a = Env("CF_SPOT", "").Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                sp.SetPositionAndRotation(new Vector3(a[0], a[1] + 5f, a[2]), Quaternion.Euler(0f, a[3], 0f));
            }
            if (float.TryParse(Env("CF_AHEAD", "14"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ahead))
                sp.position += sp.forward * ahead;
            if (Physics.Raycast(sp.position + Vector3.up * 5f, Vector3.down, out var hit, 50f)) sp.position = hit.point;
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                foreach (var r in cc.GetComponentsInChildren<Renderer>()) r.enabled = false;
            log.AppendLine($"road: scene {scenePath} camera {cam.name} spot {sp.position} yaw {sp.eulerAngles.y:0} hd {CarHD.Want}");
            cam.fieldOfView = 50f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000f;
            var g = Object.FindFirstObjectByType<PSXGlobals>();
            var hours = Env("CF_HOURS", "Noon,Dusk,Night").Split(',').Select(s => s.Trim()).ToList();
            bool first = true;
            foreach (var (key, skin) in CarDotsShots.ParseCars(Env("CF_CARS", "coupe_03:0")))
            {
                var def = CarModelLibrary.Load(key);
                if (def == null || skin >= def.SkinCount) { log.AppendLine($"  {key}:{skin} missing"); continue; }
                var shell = CarShell.Spawn(sp, def, skin, out _, solid: false);
                if (shell == null) { log.AppendLine($"  {key} spawn failed"); continue; }
                PSXTexDecode.StampTree(shell.gameObject);
                var body = shell.Find("Body")?.GetComponent<Renderer>();
                log.AppendLine($"  {key}:{skin} HD {(body != null ? CarHD.Diag(body.sharedMaterial) : "no body")}");
                Parked(shell);
                Vector3 c = sp.position, f = sp.forward;
                var eye = c - f * 5.4f + Vector3.up * 1.85f;
                var rot = Quaternion.LookRotation(c + f * 2.2f + Vector3.up * 0.45f - eye);
                foreach (var hour in hours)
                {
                    int hi = TimeOfDay.Noon;
                    for (int k = 0; k < TimeOfDay.All.Length; k++)
                        if (string.Equals(TimeOfDay.All[k].name, hour, System.StringComparison.OrdinalIgnoreCase)) hi = k;
                    foreach (var state in States)
                    {
                        RaceHandoff.WeatherOverride = (int)(state == "wet" ? Weather.Rain : Weather.Clear);
                        Seasons.Invalidate();
                        if (sun != null) { TimeOfDay.Apply(hi, sun); Seasons.Invalidate(); TimeOfDay.Apply(hi, sun); }
                        if (g != null) g.Apply();
                        SetWater(state, cam, true);
                        SetWater(state, cam, false);   // (the weather preview and the globals write their own: ours last)
                        PaintGloss.WriteAll(shell, GlossOf(state));
                        cam.transform.SetPositionAndRotation(eye, rot);
                        StreetLights.Push(eye, cam.transform.forward);
                        CarReflections.CaptureNow(shell, cam);
                        if (first && Env("CF_DEBUG", "0") == "1" && state == "wet")
                        {
                            foreach (bool nu in new[] { false, true })
                            {
                                Variant(nu);
                                foreach (int d in new[] { 2, 7, 15, 17, 18 })
                                {
                                    Shader.SetGlobalFloat("_PSXPaintDebug", d);
                                    Save(CarDotsShots.Render(cam, output, false), $"dbg{d}_road_{key}_{hour}_{state}_{(nu ? "NEW" : "OLD")}");
                                }
                                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                            }
                        }
                        foreach (bool nu in new[] { false, true })
                        {
                            Variant(nu);
                            Save(CarDotsShots.Render(cam, output, true), $"road_{key}_{hour}_{state}_{(nu ? "NEW" : "OLD")}");
                        }
                    }
                    first = false;
                }
                CarReflections.Off();
                Object.DestroyImmediate(shell.gameObject);
            }
        }

        // ------------------------------------------------------------------
        static void Studio()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvasGo = new GameObject("CF_Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var panelGo = new GameObject("CF_Panel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);
            var panel = (RectTransform)panelGo.transform;
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(1600f, 720f);
            var host = new GameObject("CF_Viewer");
            var viewer = host.AddComponent<CarViewer>();
            foreach (var (key, skin) in CarDotsShots.ParseCars(Env("CF_CARS", "coupe_03:0")))
            {
                var def = CarModelLibrary.Load(key);
                if (def == null || skin >= def.SkinCount) { log.AppendLine($"  studio {key}:{skin} missing"); continue; }
                viewer.Show(def, skin);
                viewer.AttachStudio(panel);
                viewer.ResetStudioAngle();
                var rig = GameObject.Find("CarViewerRig");
                if (rig != null) log.AppendLine($"  studio rig at {rig.transform.position}, camera {(viewer.GetComponentInChildren<Camera>(true) != null ? viewer.GetComponentInChildren<Camera>(true).transform.position.ToString() : "?")}");
                foreach (var cm in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include)) log.AppendLine($"   camera {cm.name} at {cm.transform.position} rt {(cm.targetTexture != null)}");
                foreach (var state in States)
                {
                    SetWater(state, null, false);
                    if (rig != null) { PaintGloss.WriteAll(rig.transform, GlossOf(state)); Parked(rig.transform); }
                    foreach (float yaw in Env("CF_YAWS", "215,270").Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)))
                    {
                        viewer.TurnBy(yaw - viewer.Yaw);
                        viewer.Tick(0f, 0f);
                        if (Env("CF_DEBUG", "0") == "1" && state != "dirty")
                            foreach (bool nu in new[] { false, true })
                            {
                                Variant(nu);
                                foreach (int d in Env("CF_DBGMODES", "2,6,16,17,18").Split(',').Select(int.Parse))
                                {
                                    Shader.SetGlobalFloat("_PSXPaintDebug", d);
                                    viewer.RenderNow();
                                    Save(CarDotsShots.Read(viewer.StudioTexture), $"dbg{d}_studio_{key}_y{yaw:0}_{state}_{(nu ? "NEW" : "OLD")}");
                                }
                                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                            }
                        foreach (bool nu in new[] { false, true })
                        {
                            Variant(nu);
                            viewer.RenderNow();
                            Save(CarDotsShots.Read(viewer.StudioTexture), $"studio_{key}_y{yaw:0}_{state}_{(nu ? "NEW" : "OLD")}");
                        }
                    }
                }
            }
            if (Env("CF_PANOTEST", "0") == "1")
            {
                // the mapping: a panorama bright only where its v is over 0.5 (the upper half), and one bright only round u 0.75
                foreach (var (nm, fn) in new (string, System.Func<int, int, float>)[] { ("upper", (x, y) => y >= 128 ? 1f : 0f), ("u075", (x, y) => Mathf.Abs(x - 384) < 40 ? 1f : 0f), ("heading", (x, y) => x / 511f), ("elev", (x, y) => y / 255f) })
                {
                    var tp = new Texture2D(512, 256, TextureFormat.RGBA32, true, true) { wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
                    var px = new Color[512 * 256];
                    for (int y = 0; y < 256; y++) for (int x = 0; x < 512; x++) { float v = fn(x, y); px[y * 512 + x] = nm == "heading" ? new Color(Mathf.Clamp01(1f - Mathf.Abs(v - 0.75f) * 4f), Mathf.Clamp01(1f - Mathf.Abs(v - 0.25f) * 4f), Mathf.Clamp01(1f - Mathf.Abs(v - 0.5f) * 4f), 1f) : new Color(v, v, v, 1f); }
                    tp.SetPixels(px); tp.Apply(true, false);
                    CarViewer.PanoOverride = tp;
                    Shader.SetGlobalFloat("_PSXPaintDebug", 16f);
                    viewer.RenderNow();
                    Save(CarDotsShots.Read(viewer.StudioTexture), "panotest_" + nm);
                    Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                    CarViewer.PanoOverride = null;
                }
            }
            Object.DestroyImmediate(host);
            log.AppendLine("studio: done");
        }

        static void Save(Texture2D t, string name)
        {
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }
    }
}
