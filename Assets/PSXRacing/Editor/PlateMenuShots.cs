using System.IO;
using System.Reflection;
using System.Text;
using PSXRacing.LifeSim;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PLATES-1220 proof: the car's page (MY CARS, OPEN THIS CAR) with its plate line, and the CHANGE PLATE page before
    /// and after keys are pressed, at 1920 x 1080 and 1280 x 720 (EDITOR, outside play mode; nothing is saved). Logs every
    /// button that leaves the screen or overlaps another. Screenshots/plates1220/menu_*.png, PSXRacing_plates1220.txt.
    /// </summary>
    public static class PlateMenuShots
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static string Root => Directory.GetParent(Application.dataPath).FullName;
        static string Out => Path.Combine(Root, "Screenshots", "plates1220");
        static readonly StringBuilder log = new StringBuilder();
        static void L(string s) { log.AppendLine(s); Debug.Log("[Plates1220] " + s); File.WriteAllText(Path.Combine(Root, "PSXRacing_plates1220.txt"), log.ToString()); }

        /// <summary>One job: the 58-shell sheet (PlateLampProbe.PlateSheet), then the menus.</summary>
        public static void Final() { try { PlateLampProbe.PlateSheet(); } catch (System.Exception e) { Debug.LogError("[Plates1220] sheet threw " + e); } try { PlateNightShots.Run(); } catch (System.Exception e) { Debug.LogError("[Plates1220] night threw " + e); } Capture(); }

        public static void Capture()
        {
            Directory.CreateDirectory(Out);
            L("PLATES-1220 MENU SHOTS (EDITOR)");
            foreach (var (w, h) in new[] { (1920, 1080), (1280, 720) })
            {
                try { Page(w, h, "carmenu", null); } catch (System.Exception e) { L("carmenu " + w + " FAILED: " + e); }
                try { Page(w, h, "plate", null); } catch (System.Exception e) { L("plate " + w + " FAILED: " + e); }
                try { Page(w, h, "plate", new[] { "CLEAR", "P", "S", "X", "SPACE", "R", "A", "C", "E" }); } catch (System.Exception e) { L("plate typed " + w + " FAILED: " + e); }
            }
            L("done");
        }

        static void Page(int W, int H, string tab, string[] keys)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Random.InitState(1220);
            var s = LifeRules.SeedNewGame("DRIVER", 25, 0, LifeRules.NewGameDay);
            LifeRules.SeedFallbackCar(s);
            s.slotIndex = 1;
            var car = s.ActiveCar ?? s.cars[0];
            typeof(LifeSimManager).GetField("state", Any).SetValue(null, s);
            MenuKit.ScreenSizeOverride = new Vector2(W, H);
            HomeMenu.On = true;
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.04f, 0.09f);
            cam.orthographic = true;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var screen = new GameObject("LifeHome").AddComponent<LifeHomeScreen>();
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(screen, tab);
            typeof(LifeHomeScreen).GetField("garageCarId", Any).SetValue(screen, car.id);
            typeof(LifeHomeScreen).GetMethod("Start", Any).Invoke(screen, null);
            foreach (var c in Object.FindObjectsByType<Canvas>())
            {
                if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 10f;
                var cs = c.GetComponent<CanvasScaler>();
                if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = H / MenuKit.DesignHeight; }
            }
            Canvas.ForceUpdateCanvases();
            if (keys != null)
                foreach (var k in keys)
                {
                    var go = GameObject.Find(k == "CLEAR" ? "Btn_PLATE_CLEAR" : "Key_" + k);
                    if (go == null) { L("  key " + k + " NOT FOUND"); continue; }
                    go.GetComponent<Button>().onClick.Invoke();
                }
            Canvas.ForceUpdateCanvases();
            cam.Render();
            string name = "menu_" + tab + (keys != null ? "_typed" : "") + "_" + W + ".png";
            Save(rt, name);
            // every button on the screen, none over another
            var btns = Object.FindObjectsByType<Button>();
            int off = 0, over = 0, n = 0;
            var rects = new System.Collections.Generic.List<(string, Rect)>();
            foreach (var b in btns)
            {
                if (!b.gameObject.activeInHierarchy) continue;
                var r = (RectTransform)b.transform;
                var cs = new Vector3[4]; r.GetWorldCorners(cs);
                Vector2 a = cam.WorldToScreenPoint(cs[0]), c2 = cam.WorldToScreenPoint(cs[2]);
                var rr = Rect.MinMaxRect(a.x, a.y, c2.x, c2.y);
                n++;
                if (rr.xMin < -1 || rr.yMin < -1 || rr.xMax > W + 1 || rr.yMax > H + 1) { off++; L("  OFF SCREEN " + b.name + " " + rr); }
                foreach (var (on, o) in rects)
                    if (rr.xMin < o.xMax - 1 && o.xMin < rr.xMax - 1 && rr.yMin < o.yMax - 1 && o.yMin < rr.yMax - 1) { over++; L("  OVERLAP " + b.name + " / " + on); }
                rects.Add((b.name, rr));
            }
            L(name + ": " + n + " buttons, off screen " + off + ", overlapping " + over + ", plate " + car.plate);
            cam.targetTexture = null; rt.Release();
            MenuKit.ScreenSizeOverride = Vector2.zero;
        }

        static void Save(RenderTexture rt, string name)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(Out, name), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
