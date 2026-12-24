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
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// SOLO RUNS, played through in the running game (v35, TrackRecords / SoloRun), headless, on a scratch career:
    ///   A. the doors and the page: by pad, keyboard and pointer; every button reached; no scrolling, at three window shapes
    ///   B. a clean run on autopilot from the page's own button to the board it comes home to
    ///   C. a crash, D. a reset, E. a cut across the loop: driven, home, not on the board, not paid
    ///   F. the same road the other way: its own board, nothing lost on the first
    ///   H. a run given up from the pause menu
    ///   G. the last night of the month: the run counts, the month is paid once, the result opens by itself
    /// PSX_REC_ROAD / PSX_REC_LOOP = other tracks, PSX_REC_DO=AEG = only those sections (B brings C and D). -> PSXRacing_records_play_check.txt
    /// </summary>
    public static class TrackRecordsPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || !File.Exists(scenes[0].path)) { Check(false, "the LifeHome scene is built"); Finish(); EditorApplication.Exit(1); return; }
            // a sandbox's scene list can be the short one: the roads of this test join it (see RaceFlowPlayCheck)
            var list = new List<EditorBuildSettingsScene>(scenes);
            foreach (var id in new[] { TrackRecordsRunner.Road, TrackRecordsRunner.Loop })
            {
                string path = TrackCatalog.TryIndexOf(id, out int t) ? TrackCatalog.ScenePathOf(TrackCatalog.SceneIdOf(t)) : "";
                if (!File.Exists(path)) { Check(false, id + " is built here", path); Finish(); EditorApplication.Exit(1); return; }
                if (!list.Any(x => x.path == path)) list.Add(new EditorBuildSettingsScene(path, true));
            }
            if (list.Count > scenes.Length) EditorBuildSettings.scenes = list.ToArray();
            LifeSimManager.UseScratchSave("trackrecords");
            LifeSimManager.StartNewGame("Records Check", 24, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            s.cars.Clear();
            foreach (var id in new[] { "honda_civic_type_r__ek___98", "nismo_skyline_gt_r_r_tune__r34___99" })
            {
                var spec = CarCatalog.Get(id);
                var car = CarMarket.MakeOwnedCar(s, spec, 95, 3000f, spec.price);
                if (!s.cars.Contains(car)) s.cars.Add(car);
                car.fuel = 100f;
            }
            s.activeCar = s.cars[0].id;
            s.money = 20000;
            s.health = 100f;
            s.dutyFrom = s.jobFrom = Duty.Ord(2000, 0);
            s.day = TrackRecords.FirstDay(TrackRecords.MonthKey(LifeRules.NewGameDay) + 1) + 14;
            s.slotIndex = LifeRules.MorningSlot;
            Duty.lastNotice = null;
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
            new GameObject("RecordsRunner").AddComponent<TrackRecordsRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            Line("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Line(string s)
        {
            log.AppendLine(s);
            Save(log + "(NOT FINISHED)\n");
        }

        static void Save(string s) => File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_records_play_check.txt"), s);

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "SOLO RUNS: FROM THE PAGE TO THE BOARD, ALL PLAYED." : failures + " FAILURE(S).");
            Save(log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class TrackRecordsRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        static void Check(bool ok, string what, object got = null) => TrackRecordsPlayCheck.Check(ok, what, got);
        static void Line(string s) => TrackRecordsPlayCheck.Line(s);
        static LifeState S => LifeSimManager.State;
        static string Env(string name, string or) { var v = Environment.GetEnvironmentVariable(name); return string.IsNullOrEmpty(v) ? or : v; }
        internal static string Road => Env("PSX_REC_ROAD", "LangstonBridge");
        internal static string Loop => Env("PSX_REC_LOOP", "ChimneyRock");
        static bool Do(char section) => Env("PSX_REC_DO", "ABEFHG").IndexOf(section) >= 0;
        LifeHomeScreen screen;
        Gamepad pad;
        Keyboard keys;
        float started;
        int thrown;

        void OnEnable()
        {
            started = Time.realtimeSinceStartup;
            Application.logMessageReceived += Heard;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind;
        }
        void OnDisable() { Application.logMessageReceived -= Heard; UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind; }
        /// <summary>The null device cannot draw a particle's billboards (the editor dies in DrawSharedGeometryJobs, 12-24, on
        /// a night start): with no card the race's cameras are given nothing to draw.</summary>
        static void Blind(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams)
        {
            foreach (var c in cams) if (c != null && c.name != "RecordsCheckCamera") c.cullingMask = 0;
        }
        void Heard(string what, string stack, LogType type)
        {
            if (type != LogType.Exception || thrown++ >= 8) return;
            Check(false, "nothing throws", what + " @ " + (stack ?? "").Split('\n')[0]);
            // one out of this runner itself has ended its coroutine: nothing more would be played
            if ((stack ?? "").Contains(nameof(TrackRecordsRunner))) { started = float.MaxValue; Done(); }
        }
        void LateUpdate()
        {
            if (Time.realtimeSinceStartup - started < 1500f) return;
            started = float.MaxValue;
            Check(false, "done within 25 minutes");
            Done();
        }

        object Get(string name) => typeof(LifeHomeScreen).GetField(name, Any)?.GetValue(screen);
        void Set(string name, object v)
        {
            var f = typeof(LifeHomeScreen).GetField(name, Any);
            if (f == null) Check(false, "LifeHomeScreen has a field " + name); else f.SetValue(screen, v);
        }
        void Call(string name, params object[] args)
        {
            var m = typeof(LifeHomeScreen).GetMethod(name, Any);
            if (m == null) Check(false, "LifeHomeScreen has a method " + name); else m.Invoke(screen, args);
        }
        string Tab => Get("tab") + "/" + Get("recView");

        static Button Find(string name) => Object.FindObjectsByType<Button>().FirstOrDefault(b => b.isActiveAndEnabled && b.gameObject.name == name);
        static bool Shows(string text) => Object.FindObjectsByType<Text>().Any(t => t.isActiveAndEnabled && t.text != null && t.text.Contains(text));
        static string Sel() { var g = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null; return g != null ? g.name : ""; }
        static IEnumerator Frames(int n = 5) { for (int i = 0; i < n; i++) yield return null; }

        IEnumerator WaitScene(int idx, float seconds = 240f)
        {
            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetActiveScene().buildIndex != idx && Time.realtimeSinceStartup - t0 < seconds) yield return null;
            yield return Frames(20);
        }

        IEnumerator FindHome()
        {
            yield return WaitScene(0);
            screen = null;
            float t0 = Time.realtimeSinceStartup;
            while (screen == null && Time.realtimeSinceStartup - t0 < 30f) { screen = Object.FindAnyObjectByType<LifeHomeScreen>(); yield return null; }
            yield return Frames(10);
        }

        IEnumerator Open(string tab, params (string, object)[] fields)
        {
            Set("tab", tab);
            foreach (var (n, v) in fields) Set(n, v);
            Call("Rebuild");
            yield return Frames();
        }

        IEnumerator Pad(GamepadButton b)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b));
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(3);
        }

        IEnumerator Key_(Key k)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(k));
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(3);
        }

        /// <summary>The house on a screen of this size: its canvases on a camera with a picture that big (without a window
        /// the editor's own screen is 640x480, and what lies outside that is neither drawn nor hit).</summary>
        IEnumerator HomeOn(int w, int h)
        {
            MenuKit.ScreenSizeOverride = new Vector2(w, h);
            SceneManager.LoadScene(0);
            yield return null;
            yield return FindHome();
            var cam = new GameObject("RecordsCheckCamera").AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, -9000f, 0f);
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 10f;
            cam.targetTexture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            foreach (var c in Object.FindObjectsByType<Canvas>())
                if (c.isRootCanvas && c.isActiveAndEnabled && c.renderMode == RenderMode.ScreenSpaceOverlay) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
            yield return Frames();
        }

        static Camera CamOf(Component c)
        {
            var root = c.GetComponentInParent<Canvas>().rootCanvas;
            return root.renderMode == RenderMode.ScreenSpaceCamera ? root.worldCamera : null;
        }

        /// <summary>What a finger or a mouse at this point touches: the topmost graphic that takes a ray.</summary>
        static GameObject Under(Vector2 at)
        {
            Graphic top = null;
            Canvas on = null;
            foreach (var ray in Object.FindObjectsByType<GraphicRaycaster>())
            {
                var canvas = ray.GetComponent<Canvas>();
                if (!ray.isActiveAndEnabled || canvas == null) continue;
                var list = GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas);   // (no enumerator on it)
                for (int i = 0; i < list.Count; i++)
                {
                    var g = list[i];
                    if (!g.raycastTarget || g.canvasRenderer.cull || g.depth == -1 || !RectTransformUtility.RectangleContainsScreenPoint(g.rectTransform, at, CamOf(canvas)) || !g.Raycast(at, CamOf(canvas))) continue;
                    if (top == null || canvas.sortingOrder > on.sortingOrder || canvas.sortingOrder == on.sortingOrder && g.depth > top.depth) { top = g; on = canvas; }
                }
            }
            return top != null ? top.gameObject : null;
        }

        static GameObject Touched(Button b, out Vector2 at)
        {
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4];
            ((RectTransform)b.transform).GetWorldCorners(corners);
            at = RectTransformUtility.WorldToScreenPoint(CamOf(b), (corners[0] + corners[2]) * 0.5f);
            return Under(at);
        }

        static bool Tap(Button b, out string hit)
        {
            hit = "nothing";
            if (b == null) return false;
            var top = Touched(b, out Vector2 at);
            if (top == null) return false;
            hit = top.name;
            var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(top);
            if (handler != b.gameObject) return false;
            ExecuteEvents.Execute(handler, new PointerEventData(EventSystem.current) { position = at, button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
            return true;
        }

        /// <summary>The page as it stands: one screen, nothing scrolls, and the four directions of a pad or the arrow keys
        /// reach every live button of it.</summary>
        void PageHolds(string what)
        {
            Canvas.ForceUpdateCanvases();
            int pages = (int)Get("pagerPages");
            var body = Get("body") as RectTransform;
            float bodyH = (float)typeof(LifeHomeScreen).GetProperty("BodyH", Any).GetValue(null);
            float low = 0f, wide = 0f;
            foreach (RectTransform rt in body)
                if (rt.gameObject.activeSelf && rt.anchorMin.y > 0.99f && rt.anchorMax.y > 0.99f)
                {
                    low = Mathf.Min(low, rt.anchoredPosition.y - rt.sizeDelta.y * rt.pivot.y);
                    wide = Mathf.Max(wide, Mathf.Abs(rt.anchoredPosition.x) );
                }
            var scroll = body.GetComponentInParent<ScrollRect>();
            bool moves = scroll != null && scroll.isActiveAndEnabled && scroll.vertical && body.rect.height > ((RectTransform)scroll.transform).rect.height + 1f;
            Check(pages <= 1 && -low <= bodyH + 0.5f && !moves, what + ": one screen, nothing to scroll", pages + " page(s), " + Mathf.RoundToInt(-low / bodyH * 100f) + "% full" + (moves ? ", SCROLLS" : ""));
            var live = body.GetComponentsInChildren<Button>().Where(b => b.isActiveAndEnabled && b.interactable && b.navigation.mode != Navigation.Mode.None).ToList();
            var from = EventSystem.current.currentSelectedGameObject != null ? EventSystem.current.currentSelectedGameObject.GetComponent<Selectable>() : null;
            var start = from ?? live.FirstOrDefault();
            var seen = new HashSet<Selectable>();
            var next = new Queue<Selectable>();
            if (start != null) next.Enqueue(start);
            while (next.Count > 0)
            {
                var b = next.Dequeue();
                if (b == null || !seen.Add(b)) continue;
                next.Enqueue(b.FindSelectableOnUp()); next.Enqueue(b.FindSelectableOnDown()); next.Enqueue(b.FindSelectableOnLeft()); next.Enqueue(b.FindSelectableOnRight());
            }
            var lost = live.Where(b => !seen.Contains(b)).Select(b => b.name).ToList();
            var covered = live.Where(b => { var t = Touched(b, out _); return t == null || ExecuteEvents.GetEventHandler<IPointerClickHandler>(t) != b.gameObject; }).Select(b => b.name).ToList();
            Check(covered.Count == 0, what + ": a tap reaches every one of them, nothing lies over it", string.Join(", ", covered));
            Check(from != null && lost.Count == 0, what + ": pad and arrow keys reach all " + live.Count + " buttons", from == null ? "nothing is selected" : lost.Count == 0 ? "from " + from.name : "not " + string.Join(", ", lost));
            var small = live.Where(b => { var r = ((RectTransform)b.transform).rect; return Mathf.Min(r.width, r.height) < 40f; }).Select(b => b.name).ToList();
            Check(small.Count == 0, what + ": every button is big enough for a finger (40 units)", string.Join(", ", small));
        }

        static int TrackAt(string id) { TrackCatalog.TryIndexOf(id, out int i); return i; }

        /// <summary>From the track's page into the race, by its own button, and the green light with the autopilot in the seat.</summary>
        IEnumerator Go(string track, Action<RaceManager> ready)
        {
            yield return Open("records", ("recTrack", track), ("recView", ""), ("recCls", -1), ("recFrom", "main"));
            var b = Find("Btn_now_go_solo");
            Check(b != null && b.interactable, "SOLO RUN is live on " + track, b == null ? "no button" : string.Join(" / ", b.GetComponentsInChildren<Text>().Select(t => t.text)));
            if (b == null || !b.interactable) { ready(null); yield break; }
            b.onClick.Invoke();
            Check(RaceHandoff.RecordRun && RaceHandoff.Solo && RaceHandoff.TrafficLevel == TrafficLevels.None && RaceHandoff.RunTargetMs > 0 && RaceHandoff.PurseWin == 0,
                  "it hands over a run alone, no traffic, no purse, with a time to beat", RaceHandoff.RunTargetWhat + " " + TrackRecords.Clock(RaceHandoff.RunTargetMs) + " " + RaceHandoff.RunTargetName);
            yield return WaitScene(TrackCatalog.SceneIndex(TrackAt(track)));
            float t0 = Time.realtimeSinceStartup;
            while (RaceManager.Instance == null && Time.realtimeSinceStartup - t0 < 60f) yield return null;
            var rm = RaceManager.Instance;
            Time.timeScale = 4f;
            Time.maximumDeltaTime = 0.4f;
            t0 = Time.realtimeSinceStartup;
            while (rm != null && rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup - t0 < 60f) yield return null;
            bool up = rm != null && rm.State == RaceManager.RaceState.Racing && rm.playerCar != null;
            Check(up && rm.allCars.Count(c => c != null && c.isActiveAndEnabled) == 1 && SoloRun.Instance != null, "the green light, one car on the road, the watcher on",
                  rm == null ? "no race" : rm.State + ", " + rm.allCars.Count(c => c != null && c.isActiveAndEnabled) + " cars");
            if (!up) { ready(null); yield break; }
            string scene = Path.GetFileNameWithoutExtension(TrackCatalog.ScenePathOf(TrackCatalog.SceneIdOf(TrackAt(track))));
            float roadM = rm.path.HasEnds && rm.path.finishIndex > 0 ? (rm.path.finishIndex - rm.GetProgress(rm.playerCar).nearestIdx) * rm.path.spacing : rm.path.TotalLength * rm.totalLaps;
            float parM = TrackPars.All.Where(x => x.id == track).Select(x => (float)x.meters).FirstOrDefault();
            Check(SceneManager.GetActiveScene().name == scene && Mathf.Abs(roadM - parM) < Mathf.Max(60f, parM * 0.06f), "the right road, as long as the times are for", SceneManager.GetActiveScene().name + ", " + roadM.ToString("0") + " m, the times " + parM.ToString("0") + " m");
            var hud = Object.FindFirstObjectByType<RaceHUD>();
            Check(hud != null && hud.posText != null && hud.posText.text.StartsWith("BEAT "), "the HUD shows the time to beat where the position stands", hud != null && hud.posText != null ? hud.posText.text : "no HUD");
            var car = rm.playerCar;
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) { input.inputEnabled = false; input.enabled = false; }
            Autopilot(rm);
            ready(rm);
        }

        static void Autopilot(RaceManager rm)
        {
            var auto = rm.playerCar.gameObject.AddComponent<AIDriver>();
            auto.path = rm.path;
            auto.skill = 0.86f;
            auto.PlanMistake(-1f);
            rm.playerCar.allowReverse = false;
        }

        IEnumerator UntilFlag(RaceManager rm, float seconds)
        {
            float t0 = Time.time;
            // every 20 s of the race: where the car is and how fast, and its fastest since the last
            var trace = new List<string>();
            float at = Time.time, top = 0f;
            while (rm != null && rm.State == RaceManager.RaceState.Racing && Time.time - t0 < seconds)
            {
                var car = rm.playerCar;
                top = Mathf.Max(top, car.speedKmh);
                if (Time.time - at >= 20f)
                {
                    var p = rm.GetProgress(car);
                    trace.Add(Mathf.RoundToInt(p.progress) + " m " + Mathf.RoundToInt(car.speedKmh * 0.6214f) + "/" + Mathf.RoundToInt(top * 0.6214f) + " mph");
                    at = Time.time; top = 0f;
                }
                yield return null;
            }
            if (trace.Count > 2) Line("       every 20 s, place and speed / fastest since: " + string.Join(", ", trace));
            Check(rm != null && rm.State == RaceManager.RaceState.Finished, "over the line", rm != null ? rm.State + " after " + (Time.time - t0).ToString("0.0") + " s" : "");
            yield return Frames(5);
        }

        /// <summary>The rest of a run that is lost already: put down short of the line.</summary>
        IEnumerator SkipToFlag(RaceManager rm)
        {
            var car = rm.playerCar;
            var path = rm.path;
            int last = path.HasEnds && path.finishIndex > 0 ? path.finishIndex : path.Count - 1;
            int at = Mathf.Max(2, last - 14);
            var p = rm.GetProgress(car);
            car.TeleportTo(path.GetPoint(at) + Vector3.up * 0.4f, path.GetRotation(at));
            if (p != null) p.nearestIdx = at;
            if (car.GetComponent<AIDriver>() == null) Autopilot(rm);
            yield return new WaitForFixedUpdate();
            car.SetRolling(18f);
            yield return UntilFlag(rm, 40f);
        }

        IEnumerator GoHome()
        {
            Time.timeScale = 1f;
            Time.maximumDeltaTime = 1f / 3f;
            SceneManager.LoadScene(0);   // (what R, the pad's A and the touch button do on the results sheet)
            yield return null;
            yield return FindHome();
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            yield return Frames(30);
            yield return FindHome();
            Check(screen != null, "the house is up");
            if (screen == null) { Done(); yield break; }
            // (an editor without a window has no focus: its keyboard goes to the game all the same)
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            try { pad = InputSystem.AddDevice<Gamepad>(); keys = InputSystem.AddDevice<Keyboard>(); }
            catch (Exception e) { Check(false, "a virtual pad and keyboard", e.Message); Done(); yield break; }
            yield return Frames(5);
            string road = Road, loop = Loop;
            int cls = TrackRecords.ClassOf(S.ActiveCar);
            Line("  the car: " + S.ActiveCar.displayName + ", " + TrackRecords.ClassNames[cls] + "; " + LifeRules.DateLabel(S.day));

            // ================= A. the doors and the page =================
            if (Do('A'))
            {
                Line("--- A. THE PAGE: its doors, pad, keyboard, pointer, three window shapes");
                S.trackIndex = TrackAt(loop);
                foreach (var (on, w, h) in new[] { ("1080", 1920, 1080), ("phone", 2400, 1080), ("4:3", 1024, 768) })
                {
                    yield return HomeOn(w, h);
                    yield return Open("prerace");
                    PageHolds(on + ", the race page");
                    var door = Find("Btn_TRACK_TIMES");
                    Check(door != null, on + ": the race page has the strip", door != null ? string.Join(" / ", door.GetComponentsInChildren<Text>().Select(t => t.text)) : "no strip");
                    if (door != null) { EventSystem.current.SetSelectedGameObject(door.gameObject); yield return Pad(GamepadButton.South); }
                    Check(Tab == "records/", on + ": pad A on it opens the page", Tab);
                    PageHolds(on + ", the track");
                    foreach (int c in new[] { 1, 2, 0 })
                    {
                        var tabB = Find("Btn_rec_class_" + c);
                        if (tabB != null) tabB.onClick.Invoke();
                        yield return Frames(3);
                        Check((int)Get("recCls") == c, on + ": " + TrackRecords.ClassNames[c], Get("recCls"));
                    }
                    string was = (string)Get("recTrack");
                    EventSystem.current.SetSelectedGameObject(Find("Btn_rec_next")?.gameObject);
                    yield return Key_(Key.Enter);
                    Check((string)Get("recTrack") != was, on + ": Enter on > is the next track", Get("recTrack"));
                    Check(Sel() == "Btn_rec_next", on + ": and the cursor stays on it", Sel());
                    EventSystem.current.SetSelectedGameObject(Find("Btn_rec_mine")?.gameObject);
                    yield return Pad(GamepadButton.South);
                    Check(Tab == "records/mine", on + ": MY TIMES", Tab);
                    yield return Pad(GamepadButton.East);
                    Check(Tab == "records/", on + ": pad B is back at the track", Tab);
                    bool tapped = Tap(Find("Btn_rec_mine"), out string hit);
                    yield return Frames();
                    Check(tapped && Tab == "records/mine", on + ": a tap on MY TIMES", hit + ", " + Tab);
                    PageHolds(on + ", MY TIMES");
                    if (Tab != "records/mine") yield return Open("records", ("recView", "mine"));
                    yield return Key_(Key.Escape);
                    Check(Tab == "records/", on + ": Escape is back at the track", Tab);
                    yield return Key_(Key.Escape);
                    Check((string)Get("tab") == "prerace", on + ": and then at the race page it came from", Tab);
                }
                // MY TIMES with a time on every road there is
                string kept0 = JsonUtility.ToJson(S);
                foreach (var r in TrackPars.All) TrackRecords.Submit(S, r.id, 0, new RecTime { ms = TrackRecords.Record(S, r.id, 0).ms + 4000, s1 = 1, s2 = 2, s3 = 3, day = S.day, car = S.ActiveCar.specId, hp = 180 }, true, null);
                foreach (var (on, w, h) in new[] { ("1080", 1920, 1080), ("phone", 2400, 1080), ("4:3", 1024, 768) })
                {
                    yield return HomeOn(w, h);
                    yield return Open("records", ("recView", "mine"), ("recPage", 0));
                    PageHolds(on + ", MY TIMES with " + TrackPars.All.Count() + " boards");
                    int turned = 0;
                    bool each = true;
                    while ((bool)Get("pagerHasNext") && each && turned < 60)
                    {
                        int was = (int)Get("recPage");
                        if (turned % 2 == 0) yield return Pad(GamepadButton.RightShoulder); else yield return Key_(Key.PageDown);
                        each = (int)Get("recPage") == was + 1;
                        turned++;
                    }
                    Check(turned >= 2 && each, on + ": R1 and Page Down turn its pages, one at a time, to the last", (turned + 1) + " pages");
                    PageHolds(on + ", MY TIMES' last page");
                }
                JsonUtility.FromJsonOverwrite(kept0, S);
                MenuKit.ScreenSizeOverride = Vector2.zero;
                S.lastRaceDay = S.day;
                SceneManager.LoadScene(0);
                yield return null;
                yield return FindHome();
                var row = Object.FindObjectsByType<Button>().FirstOrDefault(b => b.isActiveAndEnabled && b.interactable && b.GetComponentsInChildren<Text>().Any(t => t.text.Contains("SOLO RUN")));
                Check(row != null, "with the day's purse race run, the house's race row says SOLO RUN");
                if (row != null) { row.onClick.Invoke(); yield return Frames(); Check(Tab == "records/", "and opens the page", Tab); }
                S.lastRaceDay = 0;
            }

            // ================= B. a clean run =================
            RaceManager rm = null;
            TrackBoard mine = null;
            int kept = -1, money = 0;
            if (Do('B'))   // (with C and D)
            {
                Line("--- B. A CLEAN RUN on " + road);
                money = S.money;
                int day = S.day, slot = S.slotIndex, races = S.streetRacesTotal;
                float fuel = S.ActiveCar.fuel, odo = S.ActiveCar.odoMiles;
                yield return Go(road, r => rm = r);
                if (rm == null) { Done(); yield break; }
                yield return UntilFlag(rm, 400f);
                var sp = RaceHandoff.RunSplits ?? new int[3];
                Check(RaceHandoff.ResultReady && RaceHandoff.RunClean, "it counts", RaceHandoff.RunWhy);
                Check(sp[0] > 0 && sp[1] > sp[0] && sp[2] > sp[1] && sp[2] < RaceHandoff.RaceTimeSeconds * 1000f, "the clock at a quarter, half and three quarters",
                      string.Join(" ", sp.Select(TrackRecords.Clock)) + " of " + TrackRecords.Clock(Mathf.RoundToInt(RaceHandoff.RaceTimeSeconds * 1000f)));
                var par = TrackRecords.Record(S, road, cls);
                Line("       the autopilot: " + TrackRecords.Clock(Mathf.RoundToInt(RaceHandoff.RaceTimeSeconds * 1000f)) + ", the record " + TrackRecords.Clock(par.ms) + " by " + par.name + ", " + par.car);
                yield return GoHome();
                mine = TrackRecords.Mine(S, road, cls);
                var o = TrackRecords.Last;
                Check(mine != null && mine.best.Has && mine.all.Has && o != null && o.clean && mine.best.ms == o.ms, "the time is on the board", mine != null ? TrackRecords.Clock(mine.best.ms) + ", " + TrackRecords.Ordinal(o.place) : "no board");
                Check(Tab == "records/" && (string)Get("recTrack") == road && Shows("YOUR RUN") && o != null && Shows(TrackRecords.Clock(o.ms)), "home on its page, with the run on it", Tab + " " + Get("recTrack"));
                Check((S.day != day || S.slotIndex == slot + 1) && S.ActiveCar.fuel < fuel && S.ActiveCar.odoMiles > odo, "it cost its block, fuel and miles",
                      LifeRules.SlotNames[S.slotIndex] + ", fuel " + S.ActiveCar.fuel.ToString("0.0") + "%");
                Check(S.money == money + (o != null ? o.bonus : 0) && S.streetRacesTotal == races && !LifeRules.RacedToday(S), "no purse, and the day's race is still to come", MenuKit.Money(S.money - money));
                LifeSimManager.Reload();
                mine = TrackRecords.Mine(S, road, cls);
                Check(mine != null && mine.best.Has, "it is in the save", mine != null ? TrackRecords.Clock(mine.best.ms) : "gone");
                kept = mine != null ? mine.best.ms : 0;

                // ================= C, D. a crash, a reset =================
                foreach (var kind in new[] { "CRASHED", "PUT BACK ON THE ROAD" })
                {
                    Line("--- " + (kind == "CRASHED" ? "C. A CRASH" : "D. A RESET") + " on " + road);
                    yield return FindHome();
                    foreach (var c in S.cars) { c.fuel = 100f; c.faults.Clear(); }
                    S.slotIndex = LifeRules.MorningSlot;
                    money = S.money;
                    float rep = S.streetRep;
                    yield return Go(road, r => rm = r);
                    if (rm == null) continue;
                    yield return new WaitForSeconds(4f);
                    var car = rm.playerCar;
                    Check(SoloRun.Instance.Lost == null, "clean so far", SoloRun.Instance.Lost);
                    if (kind == "CRASHED")
                    {
                        for (int k = 0; k < 6 && SoloRun.Instance.Lost == null; k++)
                        {
                            car.Body.linearVelocity = car.transform.right * 14f;
                            yield return new WaitForSeconds(1.2f);
                        }
                    }
                    else rm.RespawnCar(car);
                    yield return new WaitForSeconds(0.2f);
                    Check(SoloRun.Instance.Lost == kind, "the run is lost, and why", SoloRun.Instance.Lost ?? "still counts");
                    Check(SoloRun.Instance.Banner != null && SoloRun.Instance.Banner.Contains(kind), "the HUD says so", SoloRun.Instance.Banner);
                    yield return SkipToFlag(rm);
                    Check(RaceHandoff.ResultReady && !RaceHandoff.RunClean && RaceHandoff.RunWhy == kind, "stamped as not counting", RaceHandoff.RunWhy);
                    yield return GoHome();
                    mine = TrackRecords.Mine(S, road, cls);
                    Check(mine != null && mine.best.ms == kept && mine.all.ms == kept && S.money <= money && S.streetRep <= rep, "the board, the money and the rep are as they were", mine != null ? TrackRecords.Clock(mine.best.ms) : "gone");
                    Check(Tab == "records/" && Shows("DOES NOT COUNT") && Shows(kind), "the page says it does not count, and why", Tab);
                }
            }

            // ================= E. a cut =================
            if (Do('E'))
                foreach (var (what, acrossM, minM, maxM) in new[] { ("round a tight hairpin", 45f, 180f, 300f), ("from one leg to the next", 125f, 400f, 900f) })
                {
                    Line("--- E. A CUT " + what + " on " + loop);
                    foreach (var c in S.cars) { c.fuel = 100f; c.faults.Clear(); }
                    S.slotIndex = LifeRules.MorningSlot;
                    yield return Go(loop, r => rm = r);
                    if (rm == null) continue;
                    var path = rm.path;
                    int from = -1, to = -1;
                    float bestGain = 0f;
                    int end = path.HasEnds && path.finishIndex > 0 ? path.finishIndex : path.Count - 1;
                    for (int i = 40; i < end - 40; i++)
                        for (int j = i + Mathf.CeilToInt(minM / path.spacing); j < Mathf.Min(end - 20, i + Mathf.CeilToInt(maxM / path.spacing)); j++)
                        {
                            float across = Vector3.Distance(path.GetPoint(i), path.GetPoint(j)), gain = (j - i) * path.spacing - across;
                            if (across < acrossM && gain > bestGain) { bestGain = gain; from = i; to = j; }
                        }
                    if (from < 0) Line("       this road has no such place");
                    else
                    {
                        float road_ = (to - from) * path.spacing;
                        var car = rm.playerCar;
                        var run = SoloRun.Instance;
                        var ai = car.GetComponent<AIDriver>();
                        if (ai != null) Object.Destroy(ai);
                        // up to the place without the watcher (this is the tool's hand, not the player's), then across it, watched
                        run.enabled = false;
                        var p = rm.GetProgress(car);
                        car.TeleportTo(path.GetPoint(from) + Vector3.up * 0.5f, path.GetRotation(from));
                        p.nearestIdx = from;
                        yield return new WaitForSeconds(0.6f);
                        typeof(SoloRun).GetField("teleports", Any).SetValue(run, car.TeleportCount);
                        typeof(SoloRun).GetField("rolling", Any).SetValue(run, false);
                        typeof(SoloRun).GetField("ahead", Any).SetValue(run, 0f);
                        run.enabled = true;
                        yield return Frames(3);
                        float p0 = p.progress;
                        var body = car.Body;
                        bool kin = body.isKinematic;
                        body.isKinematic = true;
                        body.detectCollisions = false;   // (a tree on the way would be a crash: here only the road left out is judged)
                        Vector3 a = body.position, b = path.GetPoint(to) + Vector3.up * 0.6f;
                        float len = Vector3.Distance(a, b);
                        for (float d = 0f; d < len; d += 14f * Time.fixedDeltaTime) { body.MovePosition(Vector3.Lerp(a, b, d / len)); yield return new WaitForFixedUpdate(); }
                        body.position = b; body.rotation = path.GetRotation(to);
                        body.detectCollisions = true;
                        body.isKinematic = kin;
                        yield return new WaitForSeconds(0.4f);
                        // Either the course follows him over (and the run is lost), or it stays where he left the road: then he
                        // has to go back for it, or be put back, and that is a reset.
                        float gained = p.progress - p0;
                        bool lost = run.Lost == "PART OF THE ROAD WAS LEFT OUT";
                        Check(lost || run.Lost == null && gained < len * 1.5f, len.ToString("0") + " m of grass for " + road_.ToString("0") + " m of road: " + (lost ? "the run is lost" : "the course gives nothing for it"),
                              (run.Lost ?? "still counts") + ", the course went on " + gained.ToString("0") + " m");
                        yield return SkipToFlag(rm);
                        Check(!RaceHandoff.RunClean, "stamped as not counting", RaceHandoff.RunWhy);
                    }
                    yield return GoHome();
                    Check(TrackRecords.Mine(S, loop, cls) == null || !TrackRecords.Mine(S, loop, cls).all.Has, "and " + loop + " has no time of his");
                }

            // ================= F. the other way =================
            if (Do('F'))
            {
                string rev = TrackRecords.HasBoard(loop + "Rev") ? loop + "Rev" : null;
                foreach (var way in new[] { loop, rev })
                {
                    if (way == null) continue;
                    Line("--- F. THE WHOLE ROAD on autopilot, " + way);
                    foreach (var c in S.cars) { c.fuel = 100f; c.faults.Clear(); }
                    S.slotIndex = LifeRules.MorningSlot;
                    yield return Go(way, r => rm = r);
                    if (rm == null) continue;
                    yield return UntilFlag(rm, 900f);
                    bool clean = RaceHandoff.RunClean;
                    string why = RaceHandoff.RunWhy;
                    int ms = Mathf.RoundToInt(RaceHandoff.RaceTimeSeconds * 1000f);
                    Line("       " + (clean ? "clean, " : "does not count (" + why + "), ") + TrackRecords.Clock(ms) + "; the record " + TrackRecords.Clock(TrackRecords.Record(S, way, cls).ms) +
                     "; quarters " + string.Join(" ", (RaceHandoff.RunSplits ?? new int[3]).Select(TrackRecords.Clock)) + ", the time to beat's " + string.Join(" ", (RaceHandoff.RunTargetSplits ?? new int[3]).Select(TrackRecords.Clock)));
                    yield return GoHome();
                    mine = TrackRecords.Mine(S, way, cls);
                    Check(clean == (mine != null && mine.all.Has && Mathf.Abs(mine.all.ms - ms) <= 1), clean ? "on its board" : "not on its board", way);
                }
                if (rev != null)
                {
                    var fwd = TrackRecords.Mine(S, loop, cls);
                    var back = TrackRecords.Mine(S, rev, cls);
                    Check(fwd == null || back == null || fwd != back, "each way keeps its own", (fwd != null && fwd.all.Has ? TrackRecords.Clock(fwd.all.ms) : "-") + " / " + (back != null && back.all.Has ? TrackRecords.Clock(back.all.ms) : "-"));
                }
                if (kept > 0) Check((TrackRecords.Mine(S, road, cls)?.all?.ms ?? -1) == kept, "and " + road + " still has its own", TrackRecords.Clock(kept));
            }

            // ================= H. given up =================
            if (Do('H'))
            {
                Line("--- H. A RUN GIVEN UP on " + road);
                foreach (var c in S.cars) { c.fuel = 100f; c.faults.Clear(); }
                S.slotIndex = LifeRules.MorningSlot; S.lastRaceDay = 0;
                int had = TrackRecords.Mine(S, road, cls)?.all?.ms ?? 0, cash = S.money, boards = S.recBoards.Count;
                yield return Go(road, r => rm = r);
                var pause = Object.FindFirstObjectByType<PauseMenu>();
                Check(pause != null, "there is a pause menu");
                if (rm != null && pause != null)
                {
                    yield return new WaitForSeconds(6f);
                    Time.maximumDeltaTime = 1f / 3f;
                    typeof(PauseMenu).GetMethod("ExitToMenu", Any).Invoke(pause, null);
                    yield return null;
                    yield return FindHome();
                    Check(S.recBoards.Count == boards && (TrackRecords.Mine(S, road, cls)?.all?.ms ?? 0) == had && S.money <= cash, "no time, no money", had > 0 ? TrackRecords.Clock(had) + " stands" : "no board");
                    Check(S.slotIndex == LifeRules.NoonSlot && !LifeRules.RacedToday(S), "it cost its block, and the day's race is still to come", LifeRules.SlotNames[S.slotIndex]);
                    Check(!Shows("YOUR RUN"), "home without a run on the page", Tab);
                }
            }

            // ================= G. the last night of the month =================
            if (Do('G'))
            {
                Line("--- G. THE LAST NIGHT OF THE MONTH on " + road);
                foreach (var c in S.cars) { c.fuel = 100f; c.faults.Clear(); }
                int month = TrackRecords.MonthKey(S.day);
                S.day = TrackRecords.LastDay(month); S.slotIndex = LifeRules.NightSlot;
                TrackRecords.Tick(S);
                // (whoever leads: the autopilot's best is put under him, so the month has a holder)
                var lead = TrackRecords.Board(S, road, cls)[0];
                if (!lead.player) TrackRecords.Submit(S, road, cls, new RecTime { ms = lead.ms - 300, s1 = 1, s2 = 2, s3 = 3, day = S.day, car = CarCatalog.Get(S.ActiveCar.specId).id, hp = 180 }, true, null);
                int due = TrackRecords.Standing(S, month, TrackRecords.LastDay(month)).Sum(r => r.prize);
                LifeSimManager.Save();
                int letters = S.mail.Count(m => m.subject.Contains("TRACK TIMES"));
                yield return Go(road, r => rm = r);
                if (rm != null)
                {
                    yield return UntilFlag(rm, 400f);
                    Check(RaceHandoff.RunClean, "a clean run at night", RaceHandoff.RunWhy);
                    yield return GoHome();
                    Check(TrackRecords.MonthKey(S.day) == month + 1, "the night is over, and the month with it", LifeRules.DateLabel(S.day));
                    Check(due > 0 && S.recResults.Sum(r => r.prize) == due && S.mail.Count(m => m.subject.Contains("TRACK TIMES")) == letters + 1, "the held board is paid once, with one letter", MenuKit.Money(due));
                    Check(Tab == "records/" && Shows("YOUR RUN"), "first the run", Tab);
                    yield return Pad(GamepadButton.East);
                    yield return Frames();
                    Check(Tab == "records/result" && Shows("IS OVER") && Shows("PAID " + MenuKit.Money(due)), "then the month's result, by itself", Tab);
                    PageHolds("the month's result");
                    Check(S.recResultsSeen, "shown is shown");
                    var on = Find("Btn_rec_newmonth");
                    if (on != null) { EventSystem.current.SetSelectedGameObject(on.gameObject); yield return Pad(GamepadButton.South); }
                    Check(Tab == "records/", "THE NEW MONTH is the boards again", Tab);
                    Check(!TrackRecords.Board(S, road, cls).Any(r => r.player), "and they are empty of him");
                    Call("GoBack");
                    yield return Frames();
                    Check((string)Get("tab") == "main" , "BACK is the house, and the result does not come again", Tab);
                    int cash = S.money;
                    LifeSimManager.Reload();
                    TrackRecords.Tick(S);
                    SceneManager.LoadScene(0);
                    yield return null;
                    yield return FindHome();
                    Check(S.money == cash && (string)Get("tab") == "main", "nor after a load, and nothing is paid twice", Tab);
                }
            }
            Done();
        }

        static void Done()
        {
            Time.timeScale = 1f;
            TrackRecordsPlayCheck.Finish();
            LifeSimManager.DeleteSave();
            LifeSimManager.UseCareerSave();
            EditorApplication.Exit(TrackRecordsPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
