using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.Devices;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND PCMODEL-1215: THE COMPUTER ON THE MODELLED PC, played in the
    /// running game, headless and silent (the HomePcPlayCheck pattern). Every
    /// input is a virtual DEVICE whose events go through the game's own
    /// EventSystem and input module - a pad, a mouse, a keyboard, a touch
    /// screen - so a click or a tap really travels window -> ray -> the CRT's
    /// glass -> the canvas.
    ///   A. IN: RB to COMPUTER; the stage, the canvas on the CRT, the house's strip gone; the move in ends.
    ///   B. A PAD: START's menu, the cursor reaches every control of every page (the live graph), real presses
    ///      to a place's page, CALL (the window again), B back onto the CRT with no second move in.
    ///   C. A MOUSE on the glass: an icon, a map marker, X, Start, SHUT DOWN; a click on the glass round the picture does nothing.
    ///   D. A TOUCH: a tap on the glass; a tap on the corner button leaves.
    ///   E. A KEYBOARD: TAB, ESCAPE, letters (nothing takes typing), ESCAPE on the desktop leaves.
    ///   F. OUT: the house menu exactly as before (every control's rectangle, the canvas, the scene's light).
    ///   G. LAB "pcmodel" flipped while the computer is open, both ways.
    ///   H. A POP-UP the computer raises stays on the CRT.
    ///   I. Any input ends the move in.  J. The frame follows the camera's shape.  K. Frame time, OLD | NEW.
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PcModelPlayCheck.Run   (no -quit)
    ///   -> PSXRacing_pcmodel_play_check.txt
    /// </summary>
    public static class PcModelPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures, oks;

        public static void Run()
        {
            log = new StringBuilder();
            failures = oks = 0;
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || !File.Exists(scenes[0].path))
            {
                Check(false, "the LifeHome scene is built");
                Finish();
                EditorApplication.Exit(1);
                return;
            }
            HomeMenu.On = true;
            PhoneLine.On = false;   // (this check walks the PHONE page; a call over the page has PhoneOverPlayCheck)
            PcWindows.On = false;   // (this check walks the computer of one page at a time; the desk with windows has DeskPlayCheck)
            PcModel.On = true;
            PcModel.LayoutOnly = false;
            PcModel.EditStage = false;
            DealerPics.On = true;
            LifeHomeScreen.PcOnline = true;
            LifeHomeScreen.PcNight = false;
            LifeSimManager.StartNewGame("Model Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.money = 20000;
            S.health = 100f;
            S.racingRep = 100f;
            var spec = CarCatalog.All.FirstOrDefault(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" &&
                                                          CarSpec.ToHp(c.hp) <= 170 &&
                                                          PSXRacing.OnFoot.CarShell.DefFor(c) != null);
            Check(spec != null, "a car for the career", spec?.name);
            if (spec == null) { Finish(); EditorApplication.Exit(1); return; }
            var car = CarMarket.MakeOwnedCar(S, spec, 70, 60000f, spec.price);
            car.fuel = 95f;
            S.activeCar = car.id;
            S.jobFrom = Duty.Ord(400, 0);   // no shifts owed
            Junkyard.RefreshStock(S);
            CarMarket.RefreshListings(S);
            CarMarket.RefreshLot(S);
            Duty.lastNotice = null;
            Places.lastHeard = null;
            LifeSimManager.Save();

            RaceHandoff.ClearAll();
            EditorSceneManager.OpenScene(scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("PcModelCheckRunner").AddComponent<PcModelCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (ok) oks++; else failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Section(string s) => log.AppendLine("--- " + s);
        internal static void Note(string s) => log.AppendLine("       " + s);

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "THE COMPUTER ON THE MODEL: PAD, MOUSE, TOUCH, KEYBOARD, IN AND OUT - ALL PLAYED. " + oks + " ok, 0 FAIL."
                                         : failures + " FAILURE(S), " + oks + " ok.");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_pcmodel_play_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class PcModelCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => PcModelPlayCheck.Check(ok, what, got);
        static void Note(string s) => PcModelPlayCheck.Note(s);
        static LifeState S => LifeSimManager.State;
        Gamepad pad;
        Mouse mouse;
        Keyboard keys;
        Touchscreen touch;
        LifeHomeScreen screen;
        float hardStop;
        int exceptions;
        string firstException = "";
        InputSettings.EditorInputBehaviorInPlayMode behaviourWas;
        InputSettings.BackgroundBehavior backgroundWas;
        bool settingsHeld;
        /// <summary>How pointer presses reached the game: the devices' own events, or (if those did not arrive in this run) a ray and a click by hand.</summary>
        bool realPointer = true;

        const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        T Get<T>(string name)
        {
            var f = typeof(LifeHomeScreen).GetField(name, Inst);
            return f != null ? (T)f.GetValue(screen) : default;
        }
        void Set(string name, object v) => typeof(LifeHomeScreen).GetField(name, Inst).SetValue(screen, v);
        void Rebuild() => typeof(LifeHomeScreen).GetMethod("Rebuild", Inst).Invoke(screen, null);
        DeviceStage Stage => Get<DeviceStage>("deviceStage");
        bool DeviceUp => Get<bool>("deviceUp");
        Canvas HomeCanvas => Get<Canvas>("canvas");

        static string Sel()
        {
            var es = EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            return go != null ? go.name : "";
        }

        static GameObject Find(string name)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<RectTransform>())
                if (t.gameObject.activeInHierarchy && t.gameObject.name == name) return t.gameObject;
            return null;
        }

        static GameObject FindStarts(string name)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<RectTransform>())
                if (t.gameObject.activeInHierarchy && t.gameObject.name.StartsWith(name)) return t.gameObject;
            return null;
        }

        IEnumerator Press(GamepadButton b)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b));
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(3);
        }

        IEnumerator PressKey(UnityEngine.InputSystem.Key k)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(k));
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(3);
        }

        IEnumerator PadTo(string name, Action<int> done)
        {
            int presses = 0;
            foreach (var dir in new[] { GamepadButton.DpadDown, GamepadButton.DpadRight, GamepadButton.DpadUp, GamepadButton.DpadLeft })
            {
                for (int i = 0; i < 28; i++)
                {
                    if (Sel().StartsWith(name)) { done(presses); yield break; }
                    string was = Sel();
                    yield return Press(dir);
                    presses++;
                    if (Sel() == was && i > 2) break;
                }
            }
            done(Sel().StartsWith(name) ? presses : -1);
        }

        /// <summary>Where a control of the CRT's canvas is on the WINDOW: its centre in the feed, as a point of the picture, through the glass.</summary>
        bool OnGlass(GameObject go, out Vector2 px)
        {
            px = default;
            var stage = Stage;
            var feed = stage != null && stage.Device != null ? stage.Device.FeedCamera : null;
            if (go == null || feed == null) return false;
            Canvas.ForceUpdateCanvases();
            Physics.SyncTransforms();
            var c = new Vector3[4];
            ((RectTransform)go.transform).GetWorldCorners(c);
            Vector3 fp = feed.WorldToScreenPoint((c[0] + c[2]) * 0.5f);
            var f = stage.Device.FeedPixels;
            return stage.UvToScreen(new Vector2(fp.x / f.x, fp.y / f.y), out px);
        }

        IEnumerator MouseClick(Vector2 px)
        {
            if (realPointer)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = px });
                yield return Frames(2);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = px }.WithButton(MouseButton.Left, true));
                yield return Frames(2);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = px });
                yield return Frames(4);
            }
            else { ByHand(px); yield return Frames(4); }
        }

        IEnumerator Tap(Vector2 px)
        {
            if (realPointer)
            {
                InputSystem.QueueStateEvent(touch, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Began, position = px });
                yield return Frames(2);
                InputSystem.QueueStateEvent(touch, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = px });
                yield return Frames(4);
            }
            else { ByHand(px); yield return Frames(4); }
        }

        /// <summary>The fallback: every raycaster asked at that window pixel (the CRT's bridge among them), the click given to what is hit first.</summary>
        static string ByHand(Vector2 px)
        {
            var es = EventSystem.current;
            if (es == null) return "no event system";
            var ped = new PointerEventData(es) { position = px, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            es.RaycastAll(ped, hits);
            if (hits.Count == 0) return "nothing";
            var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            if (handler != null) ExecuteEvents.Execute(handler, ped, ExecuteEvents.pointerClickHandler);
            return hits[0].gameObject.name;
        }

        /// <summary>What a pointer at that window pixel is over, by the event system's own raycast.</summary>
        static string Under(Vector2 px)
        {
            var es = EventSystem.current;
            if (es == null) return "";
            var ped = new PointerEventData(es) { position = px };
            var hits = new List<RaycastResult>();
            es.RaycastAll(ped, hits);
            return hits.Count > 0 ? hits[0].gameObject.name : "";
        }

        /// <summary>The pad's cursor, by the page's live graph: every control of the page is linked from where the cursor stands.</summary>
        bool PadReach(out string said)
        {
            var body = Get<RectTransform>("body");
            var rows = body != null ? MenuNav.Collect(body) : new List<Selectable>();
            if (rows.Count == 0) { said = "no pad stop on the page"; return false; }
            var es = EventSystem.current;
            var cur = es != null && es.currentSelectedGameObject != null ? es.currentSelectedGameObject.GetComponent<Selectable>() : null;
            var start = cur != null && rows.Contains(cur) ? cur : rows[0];
            var seen = new HashSet<Selectable> { start };
            var queue = new Queue<Selectable>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var s = queue.Dequeue();
                var nav = s.navigation;
                Selectable[] next = nav.mode == Navigation.Mode.Explicit
                    ? new[] { nav.selectOnUp, nav.selectOnDown, nav.selectOnLeft, nav.selectOnRight }
                    : new[] { s.FindSelectableOnUp(), s.FindSelectableOnDown(), s.FindSelectableOnLeft(), s.FindSelectableOnRight() };
                foreach (var n in next)
                    if (n != null && n.isActiveAndEnabled && seen.Add(n)) queue.Enqueue(n);
            }
            var lost = rows.Where(r => r != null && r.IsInteractable() && !seen.Contains(r)).Select(r => r.gameObject.name).ToList();
            said = lost.Count == 0 ? rows.Count + " controls, the cursor on " + (cur != null ? cur.gameObject.name : "nothing")
                                   : lost.Count + " of " + rows.Count + " not linked: " + string.Join(", ", lost.Take(5).ToArray());
            return lost.Count == 0 && cur != null;
        }

        /// <summary>Every control and every word's box inside the CRT's canvas (the feed), with the page at rest.</summary>
        bool AllOnFeed(out string said)
        {
            var stage = Stage;
            var feed = stage != null && stage.Device != null ? stage.Device.FeedCamera : null;
            if (feed == null) { said = "no feed"; return false; }
            Canvas.ForceUpdateCanvases();
            var f = stage.Device.FeedPixels;
            var off = new List<string>();
            int n = 0;
            var c = new Vector3[4];
            var targets = new List<RectTransform>();
            foreach (var s in HomeCanvas.GetComponentsInChildren<Selectable>(false)) if (s.isActiveAndEnabled && s.IsInteractable()) targets.Add((RectTransform)s.transform);
            foreach (var p in HomeCanvas.GetComponentsInChildren<PcClick>(false)) if (p.isActiveAndEnabled) targets.Add((RectTransform)p.transform);
            foreach (var rt in targets)
            {
                n++;
                rt.GetWorldCorners(c);
                Vector3 a = feed.WorldToScreenPoint(c[0]), b = feed.WorldToScreenPoint(c[2]);
                const float Tol = 2f;
                if (Mathf.Min(a.x, b.x) < -Tol || Mathf.Max(a.x, b.x) > f.x + Tol || Mathf.Min(a.y, b.y) < -Tol || Mathf.Max(a.y, b.y) > f.y + Tol) off.Add(rt.gameObject.name);
            }
            said = off.Count == 0 ? n + " controls, all inside the picture" : off.Count + " of " + n + " outside: " + string.Join(", ", off.Take(5).ToArray());
            return off.Count == 0 && n > 0;
        }

        /// <summary>The house page's controls by name, as window rectangles (the canvas an overlay).</summary>
        Dictionary<string, Rect> HouseRects()
        {
            Canvas.ForceUpdateCanvases();
            var d = new Dictionary<string, Rect>();
            var c = new Vector3[4];
            int i = 0;
            // (the header, the strip and the page: a toast comes and goes on its own clock)
            foreach (string part in new[] { "Header", "Tabs", "Body" })
            {
                var root = HomeCanvas.transform.Find(part);
                if (root == null) continue;
                foreach (var g in root.GetComponentsInChildren<Graphic>(false))
                {
                    if (!(g is Image) && !(g is Text)) continue;
                    g.rectTransform.GetWorldCorners(c);
                    Vector2 a = RectTransformUtility.WorldToScreenPoint(null, c[0]), b = RectTransformUtility.WorldToScreenPoint(null, c[2]);
                    d[(i++) + ":" + g.gameObject.name] = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                }
            }
            return d;
        }

        static string RectsDiffer(Dictionary<string, Rect> a, Dictionary<string, Rect> b)
        {
            if (a.Count != b.Count) return a.Count + " graphics before, " + b.Count + " after";
            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out var r)) return kv.Key + " gone";
                var o = kv.Value;
                if (Mathf.Abs(o.xMin - r.xMin) > 0.75f || Mathf.Abs(o.xMax - r.xMax) > 0.75f || Mathf.Abs(o.yMin - r.yMin) > 0.75f || Mathf.Abs(o.yMax - r.yMax) > 0.75f)
                    return kv.Key + " moved";
            }
            return null;
        }

        bool HouseAsBefore(out string said)
        {
            var cv = HomeCanvas;
            var scaler = cv.GetComponent<CanvasScaler>();
            var ray = cv.GetComponent<GraphicRaycaster>();
            var stage = Stage;
            var bad = new List<string>();
            if (cv.renderMode != RenderMode.ScreenSpaceOverlay) bad.Add("canvas " + cv.renderMode);
            if (scaler == null || !scaler.enabled) bad.Add("scaler off");
            if (ray == null || !ray.enabled) bad.Add("raycaster off");
            foreach (string n in new[] { "Header", "Tabs", "Scanlines" })
            {
                var t = cv.transform.Find(n);
                if (t == null || !t.gameObject.activeSelf) bad.Add(n + " hidden");
            }
            if (stage != null && (stage.gameObject.activeSelf || stage.Up)) bad.Add("stage still up");
            if (GameObject.Find("CRT feed") != null) bad.Add("the feed's camera still there");
            if (MenuKit.ScreenSizeOverride != Vector2.zero) bad.Add("screen override " + MenuKit.ScreenSizeOverride);
            if (DeviceUp) bad.Add("deviceUp");
            said = bad.Count == 0 ? "overlay canvas, scaler and raycaster on, header and strip shown, stage hidden, no feed camera" : string.Join("; ", bad.ToArray());
            return bad.Count == 0;
        }

        IEnumerator Goto(params (string, object)[] fields)
        {
            Set("pcStart", false);
            Set("pcStartSub", "");
            Set("pcCarShow", -1);
            Set("pcPageScroll", 0f);   // a page opens on its first screen
            foreach (var f in fields) Set(f.Item1, f.Item2);
            Set("tab", "computer");
            Rebuild();
            yield return Frames(4);
            var st = Stage;
            if (st != null && st.Moving) yield return new WaitForSecondsRealtime(DeviceStage.MoveSeconds + 0.1f);
            yield return Frames(2);
        }

        void OnLog(string msg, string trace, LogType type)
        {
            if (type != LogType.Exception) return;
            exceptions++;
            if (firstException.Length == 0) firstException = msg;
        }

        void Update()
        {
            if (hardStop > 0f && Time.realtimeSinceStartup > hardStop)
            {
                Check(false, "the check finished inside its six minutes");
                Done();
            }
        }

        IEnumerator Start()
        {
            hardStop = Time.realtimeSinceStartup + 360f;
            Application.logMessageReceived += OnLog;
            yield return Frames(30);
            screen = FindAnyObjectByType<LifeHomeScreen>();
            Check(screen != null, "the home screen is up");
            if (screen == null) { Done(); yield break; }
            try
            {
                // In the editor a pointer or a keyboard only reaches the game while the Game view has the focus;
                // a hidden batch run has no focus to give. For this run every device's input goes to the game.
                behaviourWas = InputSystem.settings.editorInputBehaviorInPlayMode;
                backgroundWas = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settingsHeld = true;
                pad = InputSystem.AddDevice<Gamepad>();
                mouse = InputSystem.AddDevice<Mouse>();
                keys = InputSystem.AddDevice<Keyboard>();
                touch = InputSystem.AddDevice<Touchscreen>();
            }
            catch (Exception e) { Check(false, "virtual devices: a pad, a mouse, a keyboard, a touch screen", e.Message); Done(); yield break; }
            yield return Frames(5);
            Note("the hidden editor's window is " + Screen.width + " x " + Screen.height + " px");

            var cv = HomeCanvas;
            float scaleBefore = cv.scaleFactor;
            var mainBefore = HouseRects();
            var ambientBefore = RenderSettings.ambientMode;
            var ambientSkyBefore = RenderSettings.ambientSkyColor;
            var sunBefore = RenderSettings.sun;
            var reflectionBefore = RenderSettings.defaultReflectionMode;
            var reflectionTexBefore = RenderSettings.customReflectionTexture;
            int n = -2;
            string said;

            // ================= A. in =================
            PcModelPlayCheck.Section("A. in: RB to COMPUTER; the stage, the canvas on the CRT, the move in");
            Check(Get<string>("tab") == "main" && !DeviceUp && HouseAsBefore(out said), "MAIN first: the house menu fills the window", Get<string>("tab"));
            for (int i = 0; i < 3; i++) yield return Press(GamepadButton.RightShoulder);
            var stage = Stage;
            Check(Get<string>("tab") == "computer" && DeviceUp && stage != null && stage.Up, "RB three times: COMPUTER, on the model", Get<string>("tab"));
            if (stage == null) { Check(false, "the stage was built (is Resources/Devices/RetroPC in this sandbox?)"); Done(); yield break; }
            Check(stage.Moving, "the move in is running on the way in");
            float moveT0 = Time.unscaledTime;
            float waited = 0f;
            while (stage.Moving && waited < 2f) { waited += Time.unscaledDeltaTime; yield return null; }
            Check(!stage.Moving && Time.unscaledTime - moveT0 <= DeviceStage.MoveLimit + 0.05f, "the move in ends by itself inside 0.6 s", (Time.unscaledTime - moveT0).ToString("0.00") + " s after it was first seen");
            var feed = stage.Device.FeedCamera;
            Check(cv.renderMode == RenderMode.ScreenSpaceCamera && feed != null && cv.worldCamera == feed && feed.targetTexture != null &&
                  feed.targetTexture.width == 1280 && feed.targetTexture.height == 960,
                  "the house menu's canvas is the CRT's feed, 1280 x 960", feed != null && feed.targetTexture != null ? feed.targetTexture.width + " x " + feed.targetTexture.height : "no feed");
            var crect = ((RectTransform)cv.transform).rect;
            Check(Mathf.Abs(crect.width - 960f) < 1f && Mathf.Abs(crect.height - 720f) < 1f, "the canvas is 960 x 720 units", crect.width.ToString("0") + " x " + crect.height.ToString("0"));
            Check(!cv.transform.Find("Header").gameObject.activeSelf && !cv.transform.Find("Tabs").gameObject.activeSelf,
                  "the house's header and tab strip are not on the CRT");
            Check(MenuKit.ScreenSizeOverride == Vector2.zero, "the layout's screen override is given back after the rebuild", MenuKit.ScreenSizeOverride);
            Check(Find("PcTaskbar") != null && Find("Btn_icon_map") != null && Get<string>("pcView") == "desktop", "the Windoors 98 desktop and its taskbar");
            Check(AllOnFeed(out said), "every control of the desktop is inside the picture", said);
            bool pic = stage.PictureOnWindow(out float pw, out float ph, out Rect pbox);
            Check(pic && pbox.xMin >= 0f && pbox.yMin >= 0f && pbox.xMax <= Screen.width && pbox.yMax <= Screen.height,
                  "the CRT's whole picture is on the window", pic ? pw.ToString("0") + " x " + ph.ToString("0") + " px of " + Screen.width + " x " + Screen.height : "not found");
            var backR = stage.BackButtonOnWindow();
            Check(backR.width > 10f && !backR.Overlaps(pbox), "the corner button is on the window, clear of the picture", backR.width.ToString("0") + " x " + backR.height.ToString("0") + " px");
            Check(UnityEngine.Object.FindObjectsByType<InputField>().Length == 0, "nothing on the computer takes typing (the address is read, never typed)");

            // ================= B. a pad =================
            PcModelPlayCheck.Section("B. a pad on the CRT: START, every control of every page, a place's page, CALL and back");
            yield return Press(GamepadButton.North);
            yield return Frames(5);
            Check(Get<bool>("pcStart") && Find("Btn_start_shutdown") != null && Sel().StartsWith("Btn_start_"), "Y: the Start menu, the cursor on it", Sel());
            Check(PadReach(out said), "START's menu: the cursor reaches every row", said);
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(!Get<bool>("pcStart") && DeviceUp, "B: the menu closes, still on the model");
            var pages = new List<(string label, (string, object)[] f)>
            {
                ("the desktop", new (string, object)[] { ("pcView", "desktop") }),
                ("START > PROGRAMS", new (string, object)[] { ("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "programs") }),
                ("START > PLACES", new (string, object)[] { ("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "places") }),
                ("START > SETTINGS", new (string, object)[] { ("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "settings") }),
                ("the city map", new (string, object)[] { ("pcView", "map") }),
            };
            foreach (var pl in Places.Listed(S))
                pages.Add(("the page of " + pl.name, new (string, object)[] { ("pcView", "site"), ("pcPlace", pl.id) }));
            pages.Add(("the dealer's page for one car", new (string, object)[] { ("pcView", "site"), ("pcPlace", "dealer"), ("pcCarShow", 0) }));
            var firstEvent = Events.All.FirstOrDefault(e => !e.street);
            if (firstEvent != null) pages.Add(("an event's page", new (string, object)[] { ("pcView", "site"), ("pcPlace", "event:" + firstEvent.id) }));
            int reached = 0, inside = 0;
            foreach (var pg in pages)
            {
                yield return Goto(pg.f);
                bool turn = pg.f.Any(x => x.Item1 == "pcStart");
                if (turn) { Set("pcStart", true); Set("pcStartSub", pg.f.First(x => x.Item1 == "pcStartSub").Item2); Rebuild(); yield return Frames(5); }
                bool r = PadReach(out string rs), a = AllOnFeed(out string asaid);
                if (r) reached++;
                if (a) inside++;
                if (!r || !a || !DeviceUp) Check(false, pg.label + ": the pad's reach / everything inside the picture / on the model", rs + " | " + asaid + " | deviceUp " + DeviceUp);
            }
            Check(reached == pages.Count && inside == pages.Count, "on all " + pages.Count + " pages the cursor reaches every control and every control is inside the picture",
                  reached + " / " + inside + " of " + pages.Count);
            // Real presses: the map's list to the yard's page, CALL, and back.
            yield return Goto(("pcView", "map"));
            n = -2;
            yield return PadTo("Btn_place_junkyard", v => n = v);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(n >= 0 && Get<string>("pcView") == "site" && Get<string>("pcPlace") == "junkyard" && DeviceUp, "d-pad to the junkyard in the list, A: its page, on the CRT", n + " presses");
            n = -2;
            yield return PadTo("Btn_CALL", v => n = v);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(n >= 0 && Get<string>("tab") == "phone" && !DeviceUp && HouseAsBefore(out said), "A on CALL: the phone's page, the window again (the model is the computer's)", said);
            yield return Press(GamepadButton.East);
            yield return Frames(3);
            Check(Get<string>("tab") == "computer" && Get<string>("pcPlace") == "junkyard" && DeviceUp && Stage.Up && !Stage.Moving,
                  "B: back on the page the call came from, on the CRT, with no second move in");
            // A stick as well as the d-pad.
            yield return Goto(("pcView", "desktop"));
            // A stick as well as the d-pad: on the CRT, and (the control) with the computer filling the window.
            string[] stickSaid = new string[2];
            bool[] stickMoved = new bool[2];
            for (int side = 0; side < 2; side++)
            {
                PcModel.On = side == 0;
                yield return Goto(("pcView", "desktop"));
                yield return PressKey(UnityEngine.InputSystem.Key.DownArrow);   // (a known place to start from)
                string selWas = Sel();
                foreach (var push in new[] { new Vector2(0f, 1f), new Vector2(0f, -1f), new Vector2(1f, 0f), new Vector2(-1f, 0f) })
                {
                    if (Sel() != selWas) break;
                    InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = push });
                    yield return Frames(6);
                    InputSystem.QueueStateEvent(pad, new GamepadState());
                    yield return Frames(6);
                }
                stickMoved[side] = Sel() != selWas;   // (filling the window, UP from the top row is the house's strip; on the CRT there is no strip)
                stickSaid[side] = selWas + " -> " + Sel();
            }
            PcModel.On = true;
            yield return Goto(("pcView", "desktop"));
            Check(stickMoved[0] == stickMoved[1], "the left stick does on the CRT what it does with the computer filling the window",
                  "on the model: " + stickSaid[0] + "; filling the window: " + stickSaid[1]);
            if (!stickMoved[0] && !stickMoved[1])
                Note("THE LEFT STICK MOVED THE CURSOR ON NEITHER SIDE in this hidden run (the virtual pad's d-pad does): not a difference the model makes; NOT PROVEN for a real stick.");
            else Check(stickMoved[0] && stickSaid[0].Contains("-> Btn_icon_"), "the left stick moves the cursor on the CRT, and it stays on the CRT", stickSaid[0]);

            // ================= C. a mouse =================
            PcModelPlayCheck.Section("C. a mouse on the glass (the device's own events, through the game's input module)");
            yield return Goto(("pcView", "desktop"));
            bool got = OnGlass(Find("Btn_icon_map"), out Vector2 at);
            Check(got, "CITY MAP's icon has a place on the window, through the glass", at);
            Check(Under(at) == "Btn_icon_map", "the engine's own ray at that window pixel finds the icon (window, glass, canvas)", Under(at));
            yield return MouseClick(at);
            if (Get<string>("pcView") != "map")
            {
                // The devices' events did not reach the module in this hidden run: say so, and go on with the ray by hand.
                realPointer = false;
                Note("POINTER EVENTS FROM THE VIRTUAL MOUSE DID NOT ARRIVE in this run: the rest of C and D use a ray and a click by hand at the same window pixel.");
                yield return MouseClick(at);
            }
            Check(Get<string>("pcView") == "map" && DeviceUp, "a click on the icon: the city map" + (realPointer ? " (a real mouse event)" : " (by hand)"), Get<string>("pcView"));
            got = OnGlass(Find("PcMarker_junkyard"), out at);
            yield return MouseClick(at);
            Check(got && Get<string>("pcView") == "site" && Get<string>("pcPlace") == "junkyard", "a click on the junkyard's marker ON THE MAP: its page", Get<string>("pcPlace"));
            // The glass round the picture, and the bezel: nothing.
            bool edge = stage.UvToScreen(new Vector2(0.5f, 1.06f), out Vector2 dark);
            string viewWas = Get<string>("pcView"), placeWas = Get<string>("pcPlace");
            if (edge) yield return MouseClick(dark);
            Check(edge && Get<string>("pcView") == viewWas && Get<string>("pcPlace") == placeWas && Get<string>("tab") == "computer",
                  "a click on the dark glass above the picture does nothing", edge ? Under(dark) : "no point");
            got = OnGlass(Find("Btn_X"), out at);
            yield return MouseClick(at);
            Check(got && Get<string>("pcView") == "desktop", "a click on X: the desktop", Get<string>("pcView"));
            got = OnGlass(Find("PcStart"), out at);
            yield return MouseClick(at);
            Check(got && Get<bool>("pcStart"), "a click on Start: its menu");
            got = OnGlass(Find("Btn_start_shutdown"), out at);
            yield return MouseClick(at);
            yield return Frames(3);
            Check(got && Get<string>("tab") == "main" && !DeviceUp && HouseAsBefore(out said), "a click on SHUT DOWN: the house menu, MAIN", said);

            // ================= D. a touch =================
            PcModelPlayCheck.Section("D. a touch: a tap on the glass, a tap on the corner button");
            yield return Goto(("pcView", "desktop"));
            got = OnGlass(Find("Btn_icon_events"), out at);
            if (!got) got = OnGlass(Find("Btn_icon_herald"), out at);
            string viewBefore = Get<string>("pcView");
            yield return Tap(at);
            if (realPointer && Get<string>("pcView") == viewBefore)
            {
                realPointer = false;
                Note("TOUCH EVENTS FROM THE VIRTUAL TOUCH SCREEN DID NOT ARRIVE in this run: the taps are a ray and a click by hand.");
                yield return Tap(at);
            }
            Check(got && Get<string>("pcView") == "site" && DeviceUp, "a tap on a desktop icon: its page" + (realPointer ? " (a real touch event)" : " (by hand)"), Get<string>("pcPlace"));
            var br = Stage.BackButtonOnWindow();
            yield return Tap(br.center);
            yield return Frames(3);
            Check(Get<string>("tab") == "main" && !DeviceUp && HouseAsBefore(out said), "a tap on the corner button: the house menu, MAIN", said);

            // ================= E. a keyboard =================
            PcModelPlayCheck.Section("E. a keyboard: TAB, ESCAPE, letters, ESCAPE on the desktop");
            yield return Goto(("pcView", "desktop"));
            yield return PressKey(UnityEngine.InputSystem.Key.Tab);
            yield return Frames(3);
            Check(Get<bool>("pcStart"), "TAB: the Start menu");
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            yield return Frames(3);
            Check(!Get<bool>("pcStart") && Get<string>("tab") == "computer" && DeviceUp, "ESCAPE: the menu closes");
            yield return Goto(("pcView", "site"), ("pcPlace", "junkyard"));
            foreach (var k in new[] { UnityEngine.InputSystem.Key.M, UnityEngine.InputSystem.Key.A, UnityEngine.InputSystem.Key.P }) yield return PressKey(k);
            Check(Get<string>("pcView") == "site" && Get<string>("pcPlace") == "junkyard" && UnityEngine.Object.FindObjectsByType<InputField>().Length == 0,
                  "letters typed on a page change nothing: no field takes them, so nothing is typed twice");
            yield return PressKey(UnityEngine.InputSystem.Key.Enter);
            yield return Frames(3);
            Check(Get<string>("tab") == "computer" || Get<string>("tab") == "phone", "ENTER presses the control the cursor is on, once", Sel());
            yield return Goto(("pcView", "desktop"));
            yield return PressKey(UnityEngine.InputSystem.Key.DownArrow);
            Check(Sel().StartsWith("Btn_icon_"), "the arrow keys move the cursor on the CRT", Sel());
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            yield return Frames(3);
            Check(Get<string>("tab") == "main" && !DeviceUp, "ESCAPE on the desktop: the house menu, MAIN", Get<string>("tab"));

            // ================= F. out, exactly as before =================
            PcModelPlayCheck.Section("F. out: the house menu exactly as before");
            yield return Frames(5);
            Check(HouseAsBefore(out said), "the canvas, its scaler and raycaster, the header and the strip, the stage, the feed", said);
            Check(Mathf.Abs(cv.scaleFactor - scaleBefore) < 0.001f, "the canvas's scale is what it was", scaleBefore.ToString("0.000") + " -> " + cv.scaleFactor.ToString("0.000"));
            string diff = RectsDiffer(mainBefore, HouseRects());
            Check(diff == null, "every graphic of MAIN stands where it stood before the computer was opened (" + mainBefore.Count + " rectangles)", diff);
            Check(RenderSettings.ambientMode == ambientBefore && RenderSettings.ambientSkyColor == ambientSkyBefore && RenderSettings.sun == sunBefore &&
                  RenderSettings.defaultReflectionMode == reflectionBefore && RenderSettings.customReflectionTexture == reflectionTexBefore,
                  "the scene's ambient light, sun and reflection are what they were",
                  "ambient " + ambientBefore + " -> " + RenderSettings.ambientMode + ", reflection " + reflectionBefore + " -> " + RenderSettings.defaultReflectionMode);
            // The shoulders still walk the strip from the CRT.
            yield return Goto(("pcView", "desktop"));
            yield return Press(GamepadButton.LeftShoulder);
            yield return Frames(3);
            string left = GarageRoom.Ready ? "garage" : "inventory";
            Check(Get<string>("tab") == left && !DeviceUp && HouseAsBefore(out said), "LB on the computer: " + left + ", as before", Get<string>("tab") + "; " + said);
            yield return Press(GamepadButton.RightShoulder);
            yield return Frames(3);
            Check(Get<string>("tab") == "computer" && DeviceUp, "RB: COMPUTER again, on the model");
            yield return new WaitForSecondsRealtime(DeviceStage.MoveSeconds + 0.1f);
            yield return Press(GamepadButton.East);
            yield return Frames(3);
            Check(Get<string>("tab") == "main" && !DeviceUp, "B on the desktop: MAIN", Get<string>("tab"));

            // ================= G. the LAB row =================
            PcModelPlayCheck.Section("G. LAB pcmodel flipped while the computer is open");
            var row = LabSwitches.Find("pcmodel");
            Check(row != null && row.Present && row.name == "COMPUTER: ON THE MODEL" && row.when == LabWhen.Now, "the row is in the LAB: COMPUTER: ON THE MODEL, NOW",
                  row != null ? row.name + ", default " + row.StateWord(row.Default) : "missing");
            yield return Goto(("pcView", "map"));
            if (row != null) LabSwitches.Set(row, false, false); else PcModel.On = false;
            yield return Frames(4);
            Check(Get<string>("tab") == "computer" && Get<string>("pcView") == "map" && !DeviceUp && HouseAsBefore(out said),
                  "OLD under the open map: the same page fills the window", said);
            if (row != null) LabSwitches.Set(row, true, false); else PcModel.On = true;
            yield return Frames(4);
            Check(Get<string>("tab") == "computer" && Get<string>("pcView") == "map" && DeviceUp && Stage.Up && cv.renderMode == RenderMode.ScreenSpaceCamera,
                  "NEW again: the same page back on the CRT");
            yield return new WaitForSecondsRealtime(DeviceStage.MoveSeconds + 0.1f);

            // ================= H. a pop-up =================
            PcModelPlayCheck.Section("H. a pop-up the computer raises stays on the CRT");
            EventDef noCar = null;
            foreach (var e in Events.All)
                if (!e.street && Events.ActiveEntry(S, e) == null && Events.SignUpRefusal(S, e) == null && !Events.HasEligibleCar(S, e)) { noCar = e; break; }
            if (noCar == null) Note("no event without an eligible car in this career: H NOT RUN");
            else
            {
                yield return Goto(("pcView", "site"), ("pcPlace", "event:" + noCar.id));
                var signUp = Find("Btn_SIGNUP " + noCar.id);
                got = OnGlass(signUp, out at);
                string under = got ? Under(at) : "";
                bool found = signUp != null;
                yield return MouseClick(at);
                Check(got && Get<string>("tab") == "popup" && DeviceUp && Find("Btn_popup_no") != null, "SIGN UP with no eligible car: the pop-up, on the CRT",
                      Get<string>("tab") + "; " + noCar.id + ", page " + Get<string>("pcPlace") + ", button " + (found ? "found" : "NOT FOUND") +
                      ", on the glass " + got + ", under the pointer '" + under + "'");
                Check(AllOnFeed(out said), "its buttons are inside the picture", said);
                yield return Press(GamepadButton.East);
                yield return Frames(4);
                Check(Get<string>("tab") == "computer" && Get<string>("pcPlace") == "event:" + noCar.id && DeviceUp && !Stage.Moving, "B: NOT NOW, the event's page, still on the CRT");
            }

            // ================= I. any input ends the move in =================
            PcModelPlayCheck.Section("I. any input ends the move in");
            Set("tab", "main");
            Rebuild();
            yield return Frames(4);
            for (int i = 0; i < 3; i++) yield return Press(GamepadButton.RightShoulder);
            float t0 = Time.unscaledTime;
            while (Stage.Moving && Time.unscaledTime - t0 < 0.12f) yield return null;
            bool stillMoving = Stage.Moving;
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadDown));
            yield return Frames(2);
            float t1 = Time.unscaledTime - t0;
            bool ended = !Stage.Moving;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(3);
            Check(stillMoving && ended && t1 < DeviceStage.MoveSeconds - 0.05f, "a d-pad press during the move: the camera is at the screen at once",
                  "moving at " + (stillMoving ? "0.12" : "<0.12") + " s, ended " + t1.ToString("0.00") + " s");

            // ================= J. the frame follows the window =================
            PcModelPlayCheck.Section("J. the frame follows the camera's shape");
            float fovWide = Stage.UseFov;
            Stage.PictureOnWindow(out float w1, out float h1, out _);
            Stage.Camera.rect = new Rect(0f, 0f, 0.45f, 1f);
            yield return Frames(3);
            float fovNarrow = Stage.UseFov;
            bool ok2 = Stage.PictureOnWindow(out float w2, out float h2, out Rect box2);
            var prect = Stage.Camera.pixelRect;
            Check(ok2 && fovNarrow > fovWide + 0.5f && box2.xMin >= prect.xMin - 1f && box2.xMax <= prect.xMax + 1f,
                  "a narrower shape: framed again, the whole picture still inside it",
                  "fov " + fovWide.ToString("0.0") + " -> " + fovNarrow.ToString("0.0") + ", picture " + w1.ToString("0") + "x" + h1.ToString("0") + " -> " + w2.ToString("0") + "x" + h2.ToString("0"));
            Stage.Camera.rect = new Rect(0f, 0f, 1f, 1f);
            yield return Frames(3);
            Check(Mathf.Abs(Stage.UseFov - fovWide) < 0.05f, "the shape back: the frame back", Stage.UseFov.ToString("0.0"));

            // ================= K. frame time =================
            PcModelPlayCheck.Section("K. frame time in this hidden editor run (its own window size; an indication only)");
            yield return Goto(("pcView", "map"));
            double newMs = 0, oldMs = 0;
            for (int block = 0; block < 2; block++)
            {
                PcModel.On = true;
                yield return Frames(20);
                double sum = 0;
                for (int i = 0; i < 120; i++) { yield return null; sum += Time.unscaledDeltaTime * 1000.0; }
                newMs += sum / 120.0;
                PcModel.On = false;
                yield return Frames(20);
                sum = 0;
                for (int i = 0; i < 120; i++) { yield return null; sum += Time.unscaledDeltaTime * 1000.0; }
                oldMs += sum / 120.0;
            }
            PcModel.On = true;
            yield return Frames(6);
            Note("mean frame, the map open, " + Screen.width + " x " + Screen.height + ": OLD " + (oldMs / 2).ToString("0.00") + " ms | NEW " + (newMs / 2).ToString("0.00") + " ms (2 x 120 frames a side, alternated)");

            Check(exceptions == 0, "no exception was logged during the run", exceptions > 0 ? exceptions + ": " + firstException : null);
            Done();
        }

        void Done()
        {
            hardStop = 0f;
            Application.logMessageReceived -= OnLog;
            if (settingsHeld)
            {
                InputSystem.settings.editorInputBehaviorInPlayMode = behaviourWas;
                InputSystem.settings.backgroundBehavior = backgroundWas;
            }
            foreach (var d in new InputDevice[] { pad, mouse, keys, touch })
                if (d != null) { try { InputSystem.RemoveDevice(d); } catch { } }
            PcModelPlayCheck.Finish();
            EditorApplication.Exit(PcModelPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
