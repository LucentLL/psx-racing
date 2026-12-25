using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PSXRacing.Props;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND PCMODEL-1215: the computer on the owner's modelled PC. In edit
    /// mode, on the assets and the stage themselves:
    ///  - the prefab is in Resources with its display, its controls, its two poses, a readable glass mesh
    ///    (a pointer's place on the glass in a built game) and a real shader in every material slot;
    ///  - the LAB row is there, a NOW row, with the platform's default;
    ///  - the stage builds, puts a canvas on the CRT as a 1280 x 960 feed, frames the whole picture at
    ///    1920 x 1080, maps a point of the picture to the window and back, and on leaving gives the
    ///    canvas and the scene's light back as they were.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Only this (writes PSXRacing_selftest_pcmodel.txt).</summary>
        public static void RunPcModel()
        {
            log = new System.Text.StringBuilder();
            failures = 0;
            Guard(nameof(TestPcModel), TestPcModel);
            Line(failures == 0 ? "PCMODEL SELF-TEST OK" : "PCMODEL SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_pcmodel.txt"), log.ToString());
        }

        static void TestPcModel()
        {
            Line("PCMODEL: the computer on the modelled PC (Resources/Devices/RetroPC, DeviceStage, LAB pcmodel)");
            var prefab = PSXTexDecode.LoadPrefab(RetroPcDevice.ResourcePath);
            Check(prefab != null, "the PC's prefab is in Resources (" + RetroPcDevice.ResourcePath + ")");
            if (prefab == null) return;
            var disp = prefab.GetComponent<RetroPcDisplay>();
            var ctl = prefab.GetComponent<RetroPcControls>();
            Check(disp != null && disp.glass != null && disp.surface != null && disp.powered != null && disp.sleeping != null,
                  "its display: the glass, the glass's collider, the lit and the sleeping material");
            Check(ctl != null && ctl.keys != null && ctl.keys.Length == 61 && ctl.caps != null && ctl.caps.Length == 61,
                  "its controls: 61 keys, each with its collider", ctl != null && ctl.keys != null ? ctl.keys.Length : -1);
            if (disp == null || disp.surface == null) return;
            Check(disp.surface.sharedMesh != null && disp.surface.sharedMesh.isReadable,
                  "the glass's mesh can be read (a built game needs it to place a pointer on the picture)");
            Check(prefab.transform.Find("DeskView") != null && prefab.transform.Find("MenuView") != null, "the two camera poses: DeskView, MenuView");
            int slots = 0, bad = 0, tris = 0;
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    slots++;
                    if (m == null || m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader") bad++;
                }
            foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh != null) tris += f.sharedMesh.triangles.Length / 3;
            foreach (var sk in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (sk.sharedMesh != null) tris += sk.sharedMesh.triangles.Length / 3;
            Check(slots > 0 && bad == 0, "every material slot of the model has a shader this machine supports", slots + " slots, " + bad + " bad");
            Check(tris > 8000 && tris < 13000, "the model is the delivered one (about 10,000 triangles)", tris);
            Check(Shader.Find("PSXRacing/Props/Retro PC Display") != null && Shader.Find("PSXRacing/Props/Indicator") != null,
                  "the delivery's two shaders are in the project");

            var row = LabSwitches.Find("pcmodel");
            if (row == null) { LabSwitches.Boot(true); row = LabSwitches.Find("pcmodel"); }
            Check(row != null && row.Present && row.when == LabWhen.Now && row.name == "COMPUTER: ON THE MODEL" && row.Default == PcModel.DefaultOn,
                  "LAB pcmodel: COMPUTER: ON THE MODEL, a NOW row, NEW by default off a handheld",
                  row != null ? row.name + " / " + row.when + " / default " + row.StateWord(row.Default) : "missing");

            var host = new GameObject("PcModelSelfTest");
            DeviceStage stage = null;
            RenderTexture rt = null;
            var ambientWas = RenderSettings.ambientMode;
            var sunWas = RenderSettings.sun;
            var reflWas = RenderSettings.defaultReflectionMode;
            bool deskWas = PcWindows.On;   // (the delivery's own 4:3 picture is what this measures; the desk's is DeskPlayCheck's)
            PcWindows.On = false;
            try
            {
                stage = DeviceStage.Build(host.transform, "pc");
                Check(stage != null && stage.Device != null && stage.Camera != null, "the stage builds round the device");
                if (stage == null) return;
                var canvasGo = new GameObject("TestCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvasGo.transform.SetParent(host.transform, false);
                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
                stage.Camera.targetTexture = rt;
                stage.Enter(canvas, 720f, false, "<  HOUSE", null);
                var feed = stage.Device.FeedCamera;
                Check(stage.Up && stage.Device.Connected && canvas.renderMode == RenderMode.ScreenSpaceCamera && feed != null &&
                      feed.targetTexture != null && feed.targetTexture.width == 1280 && feed.targetTexture.height == 960,
                      "connected: the canvas is the CRT's feed, 1280 x 960");
                Check(Mathf.Abs(canvas.scaleFactor - 960f / 720f) < 0.001f, "the canvas is 720 units high on the CRT", canvas.scaleFactor);
                Check(RenderSettings.sun != sunWas || RenderSettings.ambientMode == AmbientMode.Trilight, "the stage lights itself while it is up");
                stage.Frame();
                Physics.SyncTransforms();
                bool pic = stage.PictureOnWindow(out float pw, out float ph, out Rect box);
                Check(pic && box.xMin > 0f && box.yMin > 0f && box.xMax < 1920f && box.yMax < 1080f && ph > 1080f * 0.70f,
                      "at 1920 x 1080 the whole picture is in view and over 70% of the window's height",
                      pic ? pw.ToString("0") + " x " + ph.ToString("0") + " px, fov " + stage.UseFov.ToString("0.0") : "not in view");
                Check(pic && Mathf.Abs(pw / Mathf.Max(1f, ph) - 4f / 3f) < 0.03f, "the picture is 4:3 on the window", pic ? (pw / ph).ToString("0.000") : null);
                var want = new Vector2(0.25f, 0.75f);
                bool there = stage.UvToScreen(want, out var px);
                Vector2 uv = default;
                bool back = there && stage.Device.ScreenUV(stage.PixelRay(px), out uv);
                Check(there && back && Vector2.Distance(uv, want) < 0.002f, "a point of the picture and its place on the window agree both ways", uv);
                var corner = stage.BackButtonOnWindow();
                Check(corner.width > 1f, "the corner button is built", corner);
                stage.Leave();
                Check(!stage.Up && canvas.renderMode == RenderMode.ScreenSpaceOverlay && canvas.GetComponent<GraphicRaycaster>().enabled &&
                      canvas.GetComponent<CanvasScaler>().enabled && !stage.Device.Connected,
                      "left: the canvas is an overlay again with its scaler and raycaster on");
                Check(RenderSettings.ambientMode == ambientWas && RenderSettings.sun == sunWas && RenderSettings.defaultReflectionMode == reflWas,
                      "left: the scene's ambient, sun and reflection are what they were",
                      "ambient " + ambientWas + " -> " + RenderSettings.ambientMode + ", sun " + (sunWas != null ? sunWas.name : "none") + " -> " +
                      (RenderSettings.sun != null ? RenderSettings.sun.name : "none") + ", reflection " + reflWas + " -> " + RenderSettings.defaultReflectionMode);
            }
            finally
            {
                if (stage != null && stage.Up) stage.Leave();
                PcWindows.On = deskWas;
                if (stage != null && stage.Camera != null) stage.Camera.targetTexture = null;
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                Object.DestroyImmediate(host);
                var feedGo = GameObject.Find("CRT feed");
                if (feedGo != null) Object.DestroyImmediate(feedGo);
            }
        }
    }
}
