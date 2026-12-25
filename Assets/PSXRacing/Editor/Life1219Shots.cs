using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Round LIFE-1219's proof pictures, EDITOR, outside play mode (-executeMethod PSXRacing.EditorTools.Life1219Shots.Capture):
    ///  slide 11 - the HUD's warning lamps (OLD: the "! TEMP" line; NEW: lamps in his boxes) and the cabin's tach face;
    ///  slide 12 - the computer's desktop with the pad cursor on an icon (OLD: the clear tile; NEW: the navy block) and the
    ///             pad graph of the desktop (which icon UP / DOWN / LEFT / RIGHT goes to);
    ///  slide 9  - a new game on 1 June after its first block (OLD: owed since day 1; NEW: owed from the first block), the
    ///             house's MAIN page for each.
    /// Writes Screenshots/life1219/*.png and PSXRacing_life1219.txt in the project.
    /// </summary>
    public static class Life1219Shots
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static StringBuilder log;
        static string Root => Directory.GetParent(Application.dataPath).FullName;
        static string Out => Path.Combine(Root, "Screenshots", "life1219");
        static void L(string s) { log.AppendLine(s); Debug.Log("[Life1219] " + s); File.WriteAllText(Path.Combine(Root, "PSXRacing_life1219.txt"), log.ToString()); }

        public static void Capture()
        {
            log = new StringBuilder();
            Directory.CreateDirectory(Out);
            L("LIFE-1219 SHOTS " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " (EDITOR, outside play mode)");
            bool newGauges = GaugeLook.On;
            GaugeLook.On = false;   // these boxes and this painted face are the old dials' (GaugeShots has the new ones)
            try { Lamps(); } catch (System.Exception e) { L("LAMPS FAILED: " + e); }
            try { Cabin(); } catch (System.Exception e) { L("CABIN FAILED: " + e); }
            try { NewGame(); } catch (System.Exception e) { L("NEWGAME FAILED: " + e); }
            try { Desktop(); } catch (System.Exception e) { L("DESKTOP FAILED: " + e); }
            WarningLamps.ForceMask = -1;
            WarningLamps.On = true;
            GaugeLook.On = newGauges;
            L("done");
        }

        // ------------------------------------------------------------------ slide 11, the HUD
        static void Lamps()
        {
            const int W = 1920, H = 1080;
            foreach (bool on in new[] { false, true })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                WarningLamps.On = on;
                var cam = new GameObject("Cam").AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.03f, 0.03f, 0.035f);   // his slide: a night road
                cam.orthographic = true;
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                var cgo = new GameObject("ClusterCanvas");
                var cv = cgo.AddComponent<Canvas>();
                cv.renderMode = RenderMode.ScreenSpaceCamera;
                cv.worldCamera = cam;
                cv.planeDistance = 5f;
                var cs = cgo.AddComponent<CanvasScaler>();
                cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                cs.referenceResolution = new Vector2(1280f, 720f);
                cs.matchWidthOrHeight = 0.5f;
                var go = new GameObject("Cluster", typeof(RectTransform));
                go.transform.SetParent(cgo.transform, false);
                var crt = (RectTransform)go.transform;
                crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one; crt.offsetMin = crt.offsetMax = Vector2.zero;
                var cluster = go.AddComponent<GaugeCluster>();
                Canvas.ForceUpdateCanvases();
                cluster.Build();
                cluster.PoseNeedles(4200f, 47f);
                cluster.PoseSubGauges(0.86f, 0.12f);   // the coolant past its red, the tank near E: what the lamps say
                int mask = (1 << (int)WarningLamps.Lamp.Temp) | (1 << (int)WarningLamps.Lamp.Brake) | (1 << (int)WarningLamps.Lamp.Fuel);
                if (on)
                {
                    WarningLamps.ForceMask = mask;
                    var row = typeof(GaugeCluster).GetField("lamps", Any).GetValue(cluster) as WarningLamps.Row;
                    if (row == null) L("HUD: NO LAMPS BUILT"); else row.Set(mask, true);
                }
                else
                {
                    // OLD: RaceHUD's line, as it stood top right (a stand-in at its place and size)
                    var t = new GameObject("OldTempLine", typeof(RectTransform)).AddComponent<Text>();
                    t.transform.SetParent(cgo.transform, false);
                    t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    t.fontSize = 22; t.alignment = TextAnchor.MiddleRight;
                    t.color = new Color(1f, 0.35f, 0.30f);
                    t.text = "! TEMP 114C";
                    var r = t.rectTransform;
                    r.anchorMin = r.anchorMax = new Vector2(1f, 1f); r.pivot = new Vector2(1f, 1f);
                    r.anchoredPosition = new Vector2(-14f, -40f); r.sizeDelta = new Vector2(300f, 30f);
                }
                Canvas.ForceUpdateCanvases();
                cam.Render();
                Save(rt, "slide11_hud_" + (on ? "NEW" : "OLD") + ".png");
                if (on) CheckLampsClear(go.transform, cam);
                cam.targetTexture = null; rt.Release();
            }
            WarningLamps.ForceMask = -1;
        }

        /// <summary>Every lamp clear of both dials' discs and of the gear box, in pixels of the picture.</summary>
        static void CheckLampsClear(Transform cluster, Camera cam)
        {
            Rect Px(Transform t)
            {
                var c = new Vector3[4];
                ((RectTransform)t).GetWorldCorners(c);
                Vector2 a = cam.WorldToScreenPoint(c[0]), b = cam.WorldToScreenPoint(c[2]);
                return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            }
            var tach = cluster.Find("Tach"); var speedo = cluster.Find("Speedo"); var gear = cluster.Find("Panel/Gear");
            var lamps = cluster.Find("WarningLamps");
            if (tach == null || speedo == null || gear == null || lamps == null) { L("HUD CHECK: a part is missing"); return; }
            Rect rt = Px(tach), rs = Px(speedo), rg = Px(gear);
            int bad = 0;
            foreach (Transform l in lamps)
            {
                var r = Px(l);
                float dT = Gap(r, rt), dS = Gap(r, rs);
                bool overGear = r.Overlaps(rg);
                if (dT < 0f || dS < 0f || overGear) bad++;
                L("HUD " + l.name + " at " + r.center.x.ToString("0") + "," + r.center.y.ToString("0") + " size " + r.width.ToString("0") +
                  " px: clear of the tach's disc by " + dT.ToString("0") + " px, the speedo's by " + dS.ToString("0") + " px" + (overGear ? ", OVER THE GEAR BOX" : ""));
            }
            L(bad == 0 ? "HUD CHECK OK: seven lamps, none on a dial or the gear box" : "HUD CHECK FAIL: " + bad + " lamp(s) overlap");
        }

        /// <summary>The nearest a box's corner or edge comes to a dial's disc (negative: inside it).</summary>
        static float Gap(Rect box, Rect dial)
        {
            Vector2 c = dial.center; float rad = dial.width * 0.5f;
            float nx = Mathf.Clamp(c.x, box.xMin, box.xMax), ny = Mathf.Clamp(c.y, box.yMin, box.yMax);
            return new Vector2(nx - c.x, ny - c.y).magnitude - rad;
        }

        // ------------------------------------------------------------------ slide 11, the cabin's tach face
        static void Cabin()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var g = new CockpitGauges();
            g.Add("tach", q.GetComponent<Renderer>(), false);
            if (g.Get("tach") == null) { L("CABIN: no PSX/CabinGauge shader"); return; }
            WarningLamps.On = true;
            WarningLamps.ForceMask = 0;
            g.Refresh(null);
            g.Tick(0f, null, null, null, null, false);
            SaveTex(g.Get("tach").face, "slide11_cabin_tach_OLD.png");
            WarningLamps.ForceMask = (1 << WarningLamps.Count) - 1;   // every lamp, to show every window
            g.Tick(0f, null, null, null, null, false);
            SaveTex(g.Get("tach").face, "slide11_cabin_tach_NEW_all_lit.png");
            WarningLamps.ForceMask = (1 << (int)WarningLamps.Lamp.Temp) | (1 << (int)WarningLamps.Lamp.Brake) | (1 << (int)WarningLamps.Lamp.Fuel);
            g.Tick(0f, null, null, null, null, false);
            SaveTex(g.Get("tach").face, "slide11_cabin_tach_NEW.png");
            g.Destroy();
            WarningLamps.ForceMask = -1;
            L("CABIN: tach face painted OLD / NEW (all lit) / NEW (temp, brake, fuel)");
        }

        // ------------------------------------------------------------------ slide 9
        static LifeState Seed(bool fixedClock)
        {
            Random.InitState(1219);
            var s = LifeRules.SeedNewGame("DRIVER", 25, 0, LifeRules.NewGameDay);
            LifeRules.SeedFallbackCar(s);
            if (!fixedClock) s.dutyFrom = s.jobFrom = 0;   // OLD: both clocks left at 0, as before the fix
            // the intro drive takes the dawn block; the house opens in the morning (his slide)
            s.slotIndex = 1;
            Duty.Settle(s);
            return s;
        }

        static void NewGame()
        {
            foreach (bool nu in new[] { false, true })
            {
                var s = Seed(nu);
                string tag = nu ? "NEW" : "OLD";
                L("NEWGAME " + tag + ": " + LifeRules.DateLabel(s.day) + " block " + s.slotIndex + ", job " + s.playerJob +
                  ", status " + WorkSchedule.StatusWord(s) + ", laid off " + s.laidOff + ", duty records " + (s.dutyLog != null ? s.dutyLog.Count : 0));
                if (s.dutyLog != null) foreach (var r in s.dutyLog) L("   duty " + LifeRules.DateLabel(r.day) + " " + LifeRules.SlotNames[r.slot] + " " + r.kind + " " + r.outcome);
                int st = WorkSchedule.ShiftStartOn(s.playerJob, s.day);
                L("   today's shift starts in block " + st + (st >= 0 ? " (" + LifeRules.SlotNames[st] + ")" : ""));
                int was = s.slotIndex;
                if (st >= 0) { s.slotIndex = st; L("   at " + LifeRules.SlotNames[st] + ": clock on? " + (WorkSchedule.ClockOnRefusal(s) ?? "YES")); s.slotIndex = was; }
                for (int i = Mathf.Max(0, s.calendarLog.Count - 6); i < s.calendarLog.Count; i++) L("   diary: " + s.calendarLog[i]);
                // the repair for a save already hit by it
                if (!nu)
                {
                    var copy = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
                    LifeSimManager.RepairPreCareerMisses(copy);
                    L("   REPAIR of that save on load: status " + WorkSchedule.StatusWord(copy) + ", laid off " + copy.laidOff +
                      ", duty records " + copy.dutyLog.Count + ", owed from " + copy.dutyFrom);
                }
                MainPage(s, "slide09_main_" + tag + ".png");
            }
        }

        static void MainPage(LifeState s, string file)
        {
            const int W = 1920, H = 1080;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            typeof(LifeSimManager).GetField("state", Any).SetValue(null, s);
            MenuKit.ScreenSizeOverride = new Vector2(W, H);
            PcModel.On = false; PcModel.EditStage = false; PcModel.LayoutOnly = false;
            HomeMenu.On = true;
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.04f, 0.09f);
            cam.orthographic = true;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var screen = new GameObject("LifeHome").AddComponent<LifeHomeScreen>();
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(screen, "main");
            typeof(LifeHomeScreen).GetMethod("Start", Any).Invoke(screen, null);
            foreach (var c in Object.FindObjectsByType<Canvas>())
            {
                if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 10f;
                var cs = c.GetComponent<CanvasScaler>();
                if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = H / MenuKit.DesignHeight; }
            }
            Canvas.ForceUpdateCanvases();
            cam.Render();
            Save(rt, file);
            cam.targetTexture = null; rt.Release();
            MenuKit.ScreenSizeOverride = Vector2.zero;
        }

        // ------------------------------------------------------------------ slide 12
        static void Desktop()
        {
            bool menuWas = HomeMenu.On;
            HomeMenu.On = true;
            LifeHomeScreen.PcOnline = true;
            LifeHomeScreen.PcNight = false;
            var career = typeof(PSXRacing.EditorTools.HomePcPreview).GetMethod("PcModelCareer", Any);
            career.Invoke(null, null);
            var build = typeof(PcModelShots).GetMethod("BuildNew", Any);
            foreach (bool nu in new[] { false, true })
            {
                var args = new object[] { ("landscape_16x9", 1920, 1080), new (string, object)[] { ("pcView", "desktop") }, null, null };
                var stage = build.Invoke(null, args) as DeviceStage;
                var screen = args[2] as LifeHomeScreen;
                var rt = args[3] as RenderTexture;
                if (stage == null || screen == null) { L("DESKTOP: no stage (the PC's prefab?)"); return; }
                var home = GameObject.Find("HomeCanvas");
                Button icon = null;
                foreach (var b in home.GetComponentsInChildren<Button>(false)) if (b.name == "Btn_icon_ranks") icon = b;
                if (icon == null) { L("DESKTOP: no Rankings icon"); return; }
                if (!nu) icon.image.color = new Color(1f, 1f, 1f, 0f);   // OLD: the clear tile
                // the pad cursor on Rankings, as the EventSystem's Select gives it (the SELECTED tint, at once)
                icon.targetGraphic.CrossFadeColor(icon.colors.selectedColor * icon.colors.colorMultiplier, 0f, true, true);
                Canvas.ForceUpdateCanvases();
                stage.RenderNow();
                Save(rt, "slide12_desktop_" + (nu ? "NEW" : "OLD") + ".png");
                if (nu) PadGraph(screen);
                stage.Camera.targetTexture = null;
                rt.Release();
                MenuKit.ScreenSizeOverride = Vector2.zero;
            }
            HomeMenu.On = menuWas;
        }

        /// <summary>The desktop's pad graph as the game wires it one frame after a build (MenuNav.Grid over the
        /// page's rows, START included).</summary>
        static void PadGraph(LifeHomeScreen screen)
        {
            var body = typeof(LifeHomeScreen).GetField("body", Any).GetValue(screen) as RectTransform;
            var start = typeof(LifeHomeScreen).GetField("pcStartBtn", Any).GetValue(screen) as Button;
            var rows = MenuNav.Collect(body);
            if (start != null && start.isActiveAndEnabled) rows.Add(start);
            Canvas.ForceUpdateCanvases();
            MenuNav.Grid(rows);
            L("DESKTOP PAD GRAPH (" + rows.Count + " stops; START " + (start != null ? "is" : "IS NOT") + " one):");
            string N(Selectable s) => s == null ? "-" : s.name;
            foreach (var s in rows)
            {
                var n = s.navigation;
                L("   " + s.name + ": up " + N(n.selectOnUp) + ", down " + N(n.selectOnDown) + ", left " + N(n.selectOnLeft) + ", right " + N(n.selectOnRight));
            }
        }

        // ------------------------------------------------------------------ files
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
            L("wrote " + name);
        }

        static void SaveTex(Texture2D t, string name)
        {
            var copy = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false);
            copy.SetPixels32(t.GetPixels32(0));
            copy.Apply();
            File.WriteAllBytes(Path.Combine(Out, name), copy.EncodeToPNG());
            Object.DestroyImmediate(copy);
            L("wrote " + name);
        }
    }
}
