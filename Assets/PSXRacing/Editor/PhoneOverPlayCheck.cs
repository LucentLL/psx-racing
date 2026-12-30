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
using PSXRacing.Devices;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A CALL OVER THE PAGE, PLAYED in the running game, headless and silent (as PhonePlayCheck):
    ///   1. no PHONE page in the strip; the pad's VIEW takes the phone out over MAIN, the pad reaches the numbers, B puts it away;
    ///   2. on the computer: SIGN UP on an event's page with the pad; picked up, dialed (the right digits, in order), ringing,
    ///      the organizer; B hangs up and the page is the one that was there, control by control;
    ///   3. again, A = no waiting; the car, the fee, signed up with the keyboard's digits; the money, the calendar, the maps, the save;
    ///   4. a shop rings over the page: B lets the machine get it; four rings do too; P picks it up: the estimate, all of it;
    ///   5. the pointer on the handset's own keys; an answer that leads out of the house ends the call;
    ///   6. the row OFF: the PHONE page is back.
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PhoneOverPlayCheck.Run   (no -quit)
    ///   -> PSXRacing_phoneover_play_check.txt
    /// </summary>
    public static class PhoneOverPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || !File.Exists(scenes[0].path)) { Check(false, "the LifeHome scene is built"); Finish(); EditorApplication.Exit(1); return; }
            HomeMenu.On = true;
            ShopTalk.On = true;
            ShopTalk.FullDayOverride = 0;
            ShopTalk.Ringing = null;
            bool asStarted = PhoneLine.On, row = LabSwitches.Find("phoneover").Default;
            Check(asStarted && row, "the phone over the screen is ON as the game starts", "LAB row: " + (row ? "ON" : "OFF") + ", code: " + (asStarted ? "ON" : "OFF"));
            PhoneLine.On = true;   // (so that the rest still tells something when it was not)
            LifeHomeScreen.PcOnline = true;
            LifeSimManager.UseScratchSave("PhoneOverPlayCheck");   // (a new game is started and saved: under its own key)
            LifeSimManager.StartNewGame("Call Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.day = 40; S.slotIndex = 1; S.money = 9000; S.health = 100f; S.jobFrom = Duty.Ord(400, 0); S.racingRep = 60f;
            var rookie = Events.ById("rookie");
            var spec = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && PSXRacing.OnFoot.CarShell.DefFor(c) != null &&
                                                 Events.CarRefusal(rookie, new OwnedCar { specId = c.id, engine = 100f, paint = 100f }) == null);
            S.cars.Clear();
            for (int i = 0; i < 2; i++)
            {
                var car = CarMarket.MakeOwnedCar(S, spec, 85, 60000f, spec.price);
                if (!S.cars.Contains(car)) S.cars.Add(car);
                car.faults.Clear();
                car.fuel = 95f; car.tires = car.engine = car.coolant = 90f;
            }
            S.activeCar = S.cars[0].id;
            foreach (var id in new[] { "ball_joint", "alternator" }) { var f = FaultCatalog.MakeById(id, "jpn"); f.hidden = false; f.diagnosed = true; S.cars[1].faults.Add(f); }
            HomeCalls.Tow(S, S.cars[1], "mechanic");
            Junkyard.RefreshStock(S);
            CarMarket.RefreshListings(S);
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
            new GameObject("PhoneOverCheckRunner").AddComponent<PhoneOverCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            string line = "  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "");
            log.AppendLine(line);
            Debug.Log("[call check]" + line);
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "A CALL OVER THE PAGE: ALL PLAYED (PAD, KEYS, POINTER)." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_phoneover_play_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class PhoneOverCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => PhoneOverPlayCheck.Check(ok, what, got);
        static LifeState S => LifeSimManager.State;
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        Gamepad pad;
        Keyboard keys;
        Mouse mouse;
        Touchscreen touch;
        LifeHomeScreen screen;
        float stopAt;
        InputSettings.BackgroundBehavior backgroundWas;
        InputSettings.EditorInputBehaviorInPlayMode behaviourWas;
        readonly List<PhoneStep> steps = new List<PhoneStep>();
        readonly List<bool> bells = new List<bool>();
        int hangUps;

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        T Get<T>(string name) => (T)typeof(LifeHomeScreen).GetField(name, Any).GetValue(screen);
        void Set(string name, object v) => typeof(LifeHomeScreen).GetField(name, Any).SetValue(screen, v);
        void Rebuild() => typeof(LifeHomeScreen).GetMethod("Rebuild", Any).Invoke(screen, null);
        Talk Now => Get<Talk>("talk");
        PhoneOver Over { get { var o = Get<PhoneOver>("over"); return o != null && o.Up ? o : null; } }
        static string Sel() { var go = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null; return go != null ? go.name : ""; }

        IEnumerator Page(string tab, params (string, object)[] f)
        {
            Set("tab", tab);
            foreach (var (n, v) in f) Set(n, v);
            Rebuild();
            yield return Frames(12);
        }

        static GameObject Find(string name)
        {
            foreach (var t in FindObjectsByType<RectTransform>()) if (t.gameObject.activeInHierarchy && t.gameObject.name == name) return t.gameObject;
            return null;
        }

        IEnumerator Press(GamepadButton b)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b));
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(4);
        }

        IEnumerator Type(Key k)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(k));
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(4);
        }
        IEnumerator Digit(int d) => Type(new[] { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 }[d]);

        /// <summary>The middle of a control, on the window: through the computer's glass where it is drawn there.</summary>
        Vector2 Mid(string name, bool onGlass)
        {
            var go = Find(name);
            Check(go != null, "there is " + name);
            if (go == null) return default;
            Canvas.ForceUpdateCanvases();
            var c = new Vector3[4];
            ((RectTransform)go.transform).GetWorldCorners(c);
            var mid = (c[0] + c[2]) * 0.5f;
            if (!onGlass) return mid;
            var stage = Get<DeviceStage>("deviceStage");
            if (stage == null || !Get<bool>("deviceUp")) { Check(false, "the computer is on the modelled PC"); return mid; }
            Physics.SyncTransforms();
            Vector3 f = stage.Device.FeedCamera.WorldToScreenPoint(mid);
            var px = stage.Device.FeedPixels;
            stage.UvToScreen(new Vector2(f.x / px.x, f.y / px.y), out var on);
            return on;
        }

        /// <summary>The device's own events: down and up at one place of the window.</summary>
        IEnumerator Point(bool finger, Vector2 px)
        {
            if (finger) InputSystem.QueueStateEvent(touch, new TouchState { touchId = 5, phase = UnityEngine.InputSystem.TouchPhase.Began, position = px });
            else
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = px });
                yield return Frames(2);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = px }.WithButton(MouseButton.Left, true));
            }
            yield return Frames(3);
            if (finger) InputSystem.QueueStateEvent(touch, new TouchState { touchId = 5, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = px });
            else InputSystem.QueueStateEvent(mouse, new MouseState { position = px });
            yield return Frames(6);
        }

        IEnumerator SignUpBy(bool finger, EventDef ev)
        {
            string by = finger ? "a tap" : "a click";
            yield return Page("computer", ("pcView", "site"), ("pcPlace", "event:" + ev.id));
            Check(Events.ActiveEntry(S, ev) == null && Find("Btn_SIGNUP " + ev.id) != null, "not signed up, the page again");
            int cash = S.money, prints = S.prints != null ? S.prints.Count : 0;
            yield return Point(finger, Mid("Btn_SIGNUP " + ev.id, true));
            Check(Over != null && PhoneLine.Now != null && PhoneLine.Now.place == "event:" + ev.id, by + " on SIGN UP: he calls them, over the page", PhoneLine.Now);
            yield return Until(() => At(PhoneStep.Talk), 20f);
            Check(Now != null && Now.node == "ev.hello", "the organizer answers", Now?.node);
            yield return Point(finger, Mid("Btn_talk_1", false));
            Check(Now != null && Now.node == "ev.fee", by + " on his car: he says the fee", Now?.Said);
            yield return Point(finger, Mid("Btn_talk_1", false));
            Check(Events.ActiveEntry(S, ev) != null && S.money == cash - ev.fee && Now != null && Now.node == "ev.done", by + " on SIGN ME UP: signed up, the fee is paid", MenuKit.Money(cash - S.money));
            if (PcSites.On) Check(S.prints != null && S.prints.Count == prints + ev.races.Length, "the maps are printed", S.prints != null ? S.prints.Count - prints : 0);
            yield return Point(finger, Mid("Btn_HANG_UP", false));
            yield return Frames(10);
            Check(Over == null && PhoneLine.Now == null && Get<string>("tab") == "computer" && Get<string>("pcPlace") == "event:" + ev.id, by + " on HANG UP: the same page", Get<string>("pcPlace"));
            Check(FindObjectsByType<Text>().Any(t => t.text == "SIGNED UP"), "the page has the stamp");
        }

        /// <summary>The handset is all the way up: it rises by steps that are capped, so a full PC takes longer over it than the clock says.</summary>
        IEnumerator Risen()
        {
            var lift = typeof(PhoneOver).GetField("lift", BindingFlags.NonPublic | BindingFlags.Instance);
            yield return Until(() => Over != null && (float)lift.GetValue(Over) >= 1f, 8f);
            yield return Frames(4);
        }

        IEnumerator PadTo(string name)
        {
            // the shortest way over the links the page gives its controls, then the real presses along it (feeling along all four
            // ways took longer than a phone rings on a full PC, and a page with a way back at its end was walked in a ring)
            int n = 0;
            var went = new List<string> { Sel() };   // (for a wrong line: every press, where it stood after it, and how long the frames were)
            for (int tries = 0; tries < 3 && Sel() != name; tries++)
            {
                var go = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                var from = go != null ? go.GetComponent<Selectable>() : null;
                if (from == null) { yield return Press(GamepadButton.DpadDown); n++; continue; }
                var came = new Dictionary<Selectable, (Selectable at, GamepadButton by)> { [from] = (null, default) };
                var line = new Queue<Selectable>(); line.Enqueue(from);
                Selectable goal = null;
                while (line.Count > 0 && goal == null)
                {
                    var s = line.Dequeue();
                    foreach (var (to, by) in new[] { (s.FindSelectableOnUp(), GamepadButton.DpadUp), (s.FindSelectableOnDown(), GamepadButton.DpadDown), (s.FindSelectableOnLeft(), GamepadButton.DpadLeft), (s.FindSelectableOnRight(), GamepadButton.DpadRight) })
                    {
                        if (to == null || came.ContainsKey(to) || !to.IsActive() || !to.IsInteractable()) continue;
                        came[to] = (s, by); line.Enqueue(to);
                        if (to.name == name) { goal = to; break; }
                    }
                }
                if (goal == null) break;
                var way = new List<GamepadButton>();
                for (var s = goal; came[s].at != null; s = came[s].at) way.Insert(0, came[s].by);
                foreach (var by in way)
                {
                    int f = Time.frameCount;
                    float t = Time.unscaledTime;
                    // (let go as soon as it moved: held longer than the menu's repeat delay, which three frames can be on a full PC, it moves twice)
                    string stood = Sel();
                    InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(by));
                    for (int held = 0; held < 3 && (held == 0 || Sel() == stood); held++) yield return null;
                    InputSystem.QueueStateEvent(pad, new GamepadState());
                    yield return Frames(4);
                    n++;
                    went.Add(by + " (" + ((Time.unscaledTime - t) * 1000f / Mathf.Max(1, Time.frameCount - f)).ToString("0") + " ms a frame) " + Sel());
                }
            }
            Check(Sel() == name, "the pad reaches " + name, Sel() == name ? n + " presses" : "it stands on " + Sel() + "; " + string.Join(" > ", went));
        }

        IEnumerator Until(Func<bool> ok, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!ok() && Time.realtimeSinceStartup < end) yield return null;
            yield return Frames(3);
        }
        bool At(PhoneStep s) => PhoneLine.Now != null && PhoneLine.Now.step == s && Get<PhoneStep>("overStep") == s;

        /// <summary>A press of the pointer at a point of the window, through whatever it hits first.</summary>
        IEnumerator ClickAt(Vector2 px, string want, string what)
        {
            var ped = new PointerEventData(EventSystem.current) { position = px, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, hits);
            Check(hits.Count > 0 && hits[0].gameObject.name == want, what, hits.Count > 0 ? hits[0].gameObject.name : "nothing");
            var h = hits.Count > 0 ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) : null;
            if (h != null) { ped.pointerCurrentRaycast = ped.pointerPressRaycast = hits[0]; ExecuteEvents.Execute(h, ped, ExecuteEvents.pointerClickHandler); }
            yield return Frames(6);
        }

        /// <summary>Where a key of the handset is on the window.</summary>
        Vector2 KeyPx(char k)
        {
            var o = Over;
            var cam = o.GetComponentInChildren<Camera>(true);
            var key = o.Handset.Key(k);
            var c = new Vector3[4];
            ((RectTransform)Find("PhonePicture").transform).GetWorldCorners(c);
            var v = cam.WorldToViewportPoint(key.GetComponentInChildren<Renderer>().bounds.center);
            return new Vector2(Mathf.Lerp(c[0].x, c[2].x, v.x), Mathf.Lerp(c[0].y, c[2].y, v.y));
        }

        /// <summary>Every control and every word of the page that is up, without the phone's own canvas and the passing message.</summary>
        List<string> Shown()
        {
            Canvas.ForceUpdateCanvases();
            var l = new List<string>();
            foreach (var g in FindObjectsByType<Graphic>())
            {
                if (!g.isActiveAndEnabled) continue;
                var root = g.canvas != null ? g.canvas.rootCanvas : null;
                if (root == null || root.name == "PhoneOverCanvas" || g.transform.root.name == "PhoneOver") continue;
                bool skip = false;
                for (var t = g.transform; t != null; t = t.parent) if (t.name == "Toast" || t.name == "PcCursor") skip = true;
                if (skip || g is Text fps && fps.text.Contains(" FPS ")) continue;   // (the frame counter's own figures)
                var c = new Vector3[4];
                g.rectTransform.GetWorldCorners(c);
                l.Add(g.name + " " + c[0].x.ToString("0.0") + "," + c[0].y.ToString("0.0") + " " + (c[2].x - c[0].x).ToString("0.0") + "x" + (c[2].y - c[0].y).ToString("0.0") + (g is Text t2 ? " '" + t2.text.Replace('\n', ' ') + "'" : ""));
            }
            l.Sort(StringComparer.Ordinal);
            return l;
        }
        static void Same(List<string> was, List<string> now, string what)
        {
            var gone = was.Except(now).ToList(); var came = now.Except(was).ToList();
            Check(gone.Count == 0 && came.Count == 0, what, was.Count + " things" + (gone.Count + came.Count == 0 ? "" : "; gone: " + string.Join(" | ", gone.Take(4)) + "; new: " + string.Join(" | ", came.Take(4))));
        }

        /// <param name="page">The page under it, with the phone put aside (the parts shop while they are on the line).</param>
        void OnScreen(string where, bool page = false)
        {
            Canvas.ForceUpdateCanvases();
            var o = Over;
            if (!page && o == null) { Check(false, where + ": the phone is up"); return; }
            var off = new List<string>();
            foreach (var s in page ? screen.GetComponentsInChildren<Selectable>().Concat(FindObjectsByType<Selectable>()).Distinct() : o.Body.GetComponentsInChildren<Selectable>())
            {
                var c = new Vector3[4];
                ((RectTransform)s.transform).GetWorldCorners(c);
                if (c[0].x < -2f || c[0].y < -2f || c[2].x > Screen.width + 2f || c[2].y > Screen.height + 2f) off.Add(s.name);
            }
            Check(off.Count == 0, where + ": every control is on screen", off.Count == 0 ? Screen.width + "x" + Screen.height : string.Join(" ", off));
        }

        int doubled;
        string sawTwo;
        /// <summary>One phone: in its base or in the hand (the frame it changes hands in does not count).</summary>
        void LateUpdate()
        {
            doubled = FindObjectsByType<PhoneHandset>(FindObjectsSortMode.None).Length > 1 ? doubled + 1 : 0;
            if (doubled == 3 && sawTwo == null) sawTwo = PhoneLine.Now != null ? PhoneLine.Now.step.ToString() : "nobody on the phone";
        }

        void Update()
        {
            if (stopAt > 0f && Time.realtimeSinceStartup > stopAt) { Check(false, "finished in time"); Done(); }
        }

        /// <summary>PARTS AND TUNING while they are on the line (life151, slide 3), with the pad alone: the call, three jobs from three categories, one order.</summary>
        IEnumerator PartsByPhone()
        {
            var jobs = new List<PendingPart>(S.pendingParts);
            int money = S.money;
            S.money = 60000;
            yield return Page("main");
            IEnumerator Call()
            {
                yield return Press(GamepadButton.Select);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return PadTo("Btn_phone_mechanic");
                yield return Press(GamepadButton.South);
                yield return Until(() => At(PhoneStep.Talk), 20f);
                for (int i = 0; i < 2 && Get<string>("partsCall") == "" && Now != null; i++)   // (which car, when there are two)
                {
                    int at = Now.Answers().FindIndex(a => a.key == "parts" || a.key == "car") + 1;
                    Check(at > 0, "PARTS AND TUNING is an answer", Now.Said);
                    if (at == 0) break;
                    yield return PadTo("Btn_talk_" + at);
                    yield return Press(GamepadButton.South);
                    yield return Frames(10);
                }
                Check(Get<string>("partsCall") == "mechanic" && Get<string>("tab") == "tune" && Over == null, "the parts shop opens, they are on the line", Get<string>("tab"));
            }
            yield return Call();
            var car = S.FindCar(Get<string>("garageCarId"));
            OnScreen("the shop on the phone", true);
            foreach (var (tile, line, stage) in new[] { ("Btn_BRAKES", "brakes", 2), ("Btn_TIRES", "tires", 1), ("Btn_WEIGHT", "strip", 0) })
            {
                yield return PadTo(tile);
                yield return Press(GamepadButton.South);
                if (stage == 0) { yield return PadTo("Btn_part_" + line); yield return Press(GamepadButton.South); }
                Check(Get<string>("tab") == "partline" && Get<string>("partLine") == line, "A: " + line, Get<string>("tab"));
                if (stage > 1) { yield return PadTo("Btn_stage" + stage); yield return Press(GamepadButton.South); }
                Check(Find("Btn_BUY") == null && Find("Btn_way_diy") == null, "nothing is bought alone, and nothing is his own work: he is on the phone");
                OnScreen(line, true);
                yield return PadTo("Btn_toorder");
                yield return Press(GamepadButton.South);
                Check(WorkOrder.Picked(car, PartShop.Find(line)) == Mathf.Max(1, stage), "A: on the order", string.Join(", ", car.workPicks));
                for (int i = 0; i < 3 && Get<string>("tab") != "tune"; i++) yield return Press(GamepadButton.East);
                Check(Get<string>("tab") == "tune" && Get<string>("partsCall") == "mechanic", "B: the shop, still on the line", Get<string>("tab"));
            }
            yield return PadTo("Btn_WORK ORDER");
            yield return Press(GamepadButton.South);
            var spec = CarCatalog.Get(car);
            var q = WorkOrder.Of(S, car, spec, WorkOrder.Items(S, car, spec), true);
            Check(Get<string>("tab") == "workorder" && WorkOrder.Items(S, car, spec).Count == 3, "WORK ORDER: three jobs", WorkOrder.Items(S, car, spec).Count);
            OnScreen("the order on the phone", true);
            yield return PadTo("Btn_BUY");
            yield return Press(GamepadButton.South);
            yield return Until(() => At(PhoneStep.Talk), 6f);
            var mine = S.pendingParts.Where(p => p.carId == car.id && !jobs.Contains(p)).ToList();
            Check(mine.Count == 3 && mine.Select(p => p.readyDay).Distinct().Count() == 1 && mine.All(p => p.venue == CarWhere.VenueMechanic) && S.money == 60000 - q.total, "A: told: one order, one day, paid once", mine.Count + " jobs, " + MenuKit.Money(60000 - S.money));
            Check(Now != null && Now.node == "parts.booked" && Get<string>("partsCall") == "", "and they say it back", Now?.Said);
            OnScreen("the talk after it");
            yield return Press(GamepadButton.East);
            yield return Frames(10);
            Check(Over == null && PhoneLine.Now == null && Get<string>("tab") == "main", "B: hung up, MAIN again", Get<string>("tab"));

            yield return Call();
            yield return Press(GamepadButton.East);
            yield return Until(() => At(PhoneStep.Talk), 6f);
            Check(Now != null && Now.node == "parts.none" && S.pendingParts.Count(p => p.carId == car.id && !jobs.Contains(p)) == 3, "B in the shop: nothing ordered, back to the talk", Now?.Said);
            yield return Press(GamepadButton.East);
            yield return Frames(10);
            S.pendingParts.RemoveAll(p => !jobs.Contains(p));
            S.money = money;
            LifeSimManager.Save();
        }

        IEnumerator Start()
        {
            stopAt = Time.realtimeSinceStartup + 900f;
            yield return Frames(30);
            screen = FindFirstObjectByType<LifeHomeScreen>();
            Check(screen != null, "the home screen is up");
            if (screen == null) { Done(); yield break; }
            backgroundWas = InputSystem.settings.backgroundBehavior;
            behaviourWas = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            pad = InputSystem.AddDevice<Gamepad>();
            keys = InputSystem.AddDevice<Keyboard>();
            PhoneLine.Step += c => steps.Add(c.step);
            PhoneLine.Bell += on => bells.Add(on);
            PhoneLine.HungUp += c => hangUps++;
            yield return Frames(5);
            var ev = Events.ById("rookie");
            string part = Environment.GetEnvironmentVariable("PSX_PHONEOVER_ONLY") ?? "";
            yield return PartsByPhone();
            if (part == "parts") { Done(); yield break; }

            // ---- 1. MAIN: no PHONE page; the pad's VIEW ----
            yield return Page("main");
            Check(Find("Btn_take_phone") != null, "the strip has the phone at its end");
            Check(!FindObjectsByType<Text>().Any(t => t.text == "PHONE" || t.text != null && t.text.StartsWith("PHONE (")), "and no PHONE page");
            var main = Shown();
            yield return Press(GamepadButton.Select);
            Check(Over != null && At(PhoneStep.PickUp) && Get<string>("tab") == "main", "VIEW: the phone is in the hand over MAIN", Get<string>("tab"));
            yield return new WaitForSecondsRealtime(0.5f);
            OnScreen("the numbers");
            Check(Find("Btn_phone_mechanic") != null, "the numbers stand beside it");
            yield return PadTo("Btn_phone_mechanic");
            yield return PadTo("Btn_HANG_UP");
            yield return Press(GamepadButton.East);
            Check(Over == null && PhoneLine.Now == null && Get<string>("tab") == "main", "B: put away, still on MAIN", Get<string>("tab"));
            yield return Frames(10);
            Same(main, Shown(), "MAIN is what it was");

            // ---- 2. the computer: SIGN UP ----
            yield return Page("computer", ("pcView", "site"), ("pcPlace", "event:rookie"));
            yield return new WaitForSecondsRealtime(2.5f);   // (the move in to the screen)
            for (int i = 0; i < 400 && Get<DeviceStage>("deviceStage") is DeviceStage desk0 && desk0 != null && desk0.Moving; i++) yield return null;
            yield return Frames(4);
            var page = Shown();
            Check(Find("Btn_SIGNUP rookie") != null, "the event's page is on the screen");
            yield return PadTo("Btn_SIGNUP rookie");
            string selWas = Sel();
            steps.Clear(); PhoneSounds.Played.Clear();
            yield return Press(GamepadButton.South);
            Check(Over != null && PhoneLine.Now != null && PhoneLine.Now.place == "event:rookie" && Get<string>("tab") == "computer", "A: he calls them, over the page", PhoneLine.Now);
            yield return Until(() => At(PhoneStep.Talk), 12f);
            Check(steps.SequenceEqual(new[] { PhoneStep.PickUp, PhoneStep.Dial, PhoneStep.Tone, PhoneStep.Talk }), "picked up, dialed, it rang, somebody answered", string.Join(" ", steps));
            string number = new string(Places.ById("event:rookie").phone.Where(char.IsDigit).ToArray());
            string dialed = string.Concat(PhoneSounds.Played.Where(p => p.Length == 1 && char.IsDigit(p[0])));
            Check(dialed == number, "the keys were the number's", dialed + " of " + number);
            Check(PhoneSounds.Played.IndexOf("Lift") == 0 && PhoneSounds.Played.Contains("Far on") && PhoneSounds.Played.Last() == "Open", "the sounds, in order", string.Join(" ", PhoneSounds.Played));
            Check(Now != null && Now.node == "ev.hello" && Now.ev == ev, "the organizer asks for the car", Now?.Said);
            OnScreen("the organizer");
            for (int i = 1; Now != null && i <= Now.Answers().Count; i++) yield return PadTo("Btn_talk_" + i);
            int cash = S.money;
            yield return Press(GamepadButton.East);
            Check(Over == null && Get<string>("tab") == "computer" && Get<string>("pcPlace") == "event:rookie" && S.money == cash, "B: hung up, nothing paid, the same page", Get<string>("pcPlace"));
            yield return Frames(15);
            Same(page, Shown(), "the event's page is what it was, control by control");
            Check(Sel() == selWas, "and the cursor stands where it stood", Sel());

            // ---- 3. again, no waiting, all the way ----
            string before = JsonUtility.ToJson(S);
            steps.Clear();
            yield return Press(GamepadButton.South);
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Press(GamepadButton.South);
            yield return Frames(3);
            Check(At(PhoneStep.Talk), "A while it dials: no waiting", string.Join(" ", steps));
            yield return Digit(1);
            Check(Now != null && Now.node == "ev.fee" && Now.car != null, "1: this car; he says the fee", Now?.Said);
            Check(Now != null && Now.Answers()[0].key == "ev.pay", "SIGN ME UP is the first answer");
            int prints = S.prints != null ? S.prints.Count : 0;
            yield return Digit(1);
            var entry = Events.ActiveEntry(S, ev);
            Check(entry != null && S.money == cash - ev.fee && entry.fee == ev.fee, "1: signed up, the fee is paid", MenuKit.Money(cash - S.money));
            Check(PhoneLine.Now != null && PhoneLine.Now.result == "signed" && Now.node == "ev.done", "and he says so", Now?.Said);
            if (PcSites.On) Check(S.prints != null && S.prints.Count == prints + ev.races.Length, "the maps are printed", S.prints != null ? S.prints.Count - prints : 0);
            yield return Digit(0);
            Check(Over == null && Get<string>("pcPlace") == "event:rookie", "0: hung up");
            yield return Frames(10);
            Check(FindObjectsByType<Text>().Any(t => t.text == "SIGNED UP"), "the page has the stamp");
            var saved = LifeSimManager.Loaded;
            Check(saved != null && Events.ActiveEntry(saved, ev) != null && saved.money == S.money, "and it is in the save");

            // the same from start to finish with a pointer alone: SIGN UP through the curved glass, the answers on the window
            mouse = InputSystem.AddDevice<Mouse>();
            touch = InputSystem.AddDevice<Touchscreen>();
            foreach (bool finger in new[] { false, true })
            {
                JsonUtility.FromJsonOverwrite(before, S);
                yield return SignUpBy(finger, ev);
            }
            InputSystem.RemoveDevice(mouse); mouse = null;
            InputSystem.RemoveDevice(touch); touch = null;
            yield return Frames(4);

            // ---- 4. a shop rings over the page ----
            var car = S.cars[1];
            yield return Page("computer", ("pcView", "site"), ("pcPlace", "junkyard"));
            yield return new WaitForSecondsRealtime(1f);
            page = Shown();
            var c = ShopTalk.StartLook(S, car, Places.ById("mechanic"), false);
            ShopTalk.Look(S, c);
            var m = new PhoneMessage { place = "mechanic", carId = car.id, kind = ShopTalk.MsgEstimate, ord = Duty.NowOrd(S) };
            ShopTalk.Book(S).messages.Clear();
            ShopTalk.Book(S).messages.Add(m);
            Duty.lastNotice = null;
            bells.Clear(); PhoneSounds.Played.Clear();
            ShopTalk.Ringing = m;
            yield return Frames(6);
            Check(At(PhoneStep.Bell) && Over != null && Get<string>("tab") == "computer" && Find("Btn_popup_yes") != null, "it rings over the page", PhoneLine.Now);
            Check(bells.Count == 1 && bells[0] && PhoneSounds.Played.Contains("Bell on"), "the bell is on (what stands on the desk hears it)", string.Join(" ", bells));
            OnScreen("the bell");
            yield return PadTo("Btn_popup_no");
            yield return PadTo("Btn_popup_yes");
            yield return Press(GamepadButton.East);
            Check(Over == null && bells.Count == 2 && !m.heard && ShopTalk.Unheard(S) == 1, "B: the machine has it", ShopTalk.Unheard(S) + " waiting");
            yield return Frames(10);
            Same(page, Shown(), "the yard's page is what it was");
            // (in a window of his shape for this ring: the base is in sight beside the monitor, and the phone rings there)
            var stage = Get<DeviceStage>("deviceStage");
            RenderTexture wide = null;
            if (Get<bool>("deviceUp") && stage != null && stage.Room != null && stage.Room.Set && stage.Camera.targetTexture == null) { stage.Camera.targetTexture = wide = new RenderTexture(1920, 1080, 24); yield return Frames(4); }
            ShopTalk.Ringing = m;
            yield return Frames(6);
            if (wide == null) PhoneOverPlayCheck.log.AppendLine("  NOT CHECKED: where the phone rings (no desk on show in this run)");
            else
            {
                Check(stage.PhoneInSight, "at 16:9 the phone's base is in sight from the page", stage.Camera.pixelWidth + "x" + stage.Camera.pixelHeight);
                Check(At(PhoneStep.Bell) && !PhoneOver.Out && stage.Room != null && stage.Room.PhoneHome && stage.Room.PhoneRings && stage.Room.ChargeLit, "it rings in its base, nothing in the hand", PhoneOver.Out ? "in the hand" : "in the base");
            }
            float rang = Time.realtimeSinceStartup;
            yield return Until(() => PhoneLine.Now == null, 16f);
            Check(PhoneLine.Now == null && !m.heard, "nobody picks up: it stops by itself", (Time.realtimeSinceStartup - rang).ToString("0.0") + " s");
            ShopTalk.Ringing = m;
            yield return Frames(6);
            yield return Type(Key.P);
            yield return Until(() => At(PhoneStep.Talk), 4f);
            if (wide != null)
            {
                Check(PhoneOver.Out && !stage.Room.PhoneHome && !stage.Room.ChargeLit, "picked up: in the hand, the base empty and dark", PhoneOver.Out ? "in the hand" : "in the base");
                stage.Camera.targetTexture = null;
                UnityEngine.Object.Destroy(wide);
                yield return Frames(4);
            }
            Check(Now != null && Now.node == "shop.estimate" && m.heard, "P: picked up, the estimate", Now?.Said);
            OnScreen("the estimate");
            int at = Now != null ? Now.Answers().FindIndex(a => a.key == "all") + 1 : 0;
            cash = S.money;
            yield return Digit(at);
            Check(ShopTalk.CaseOf(S, car).state == ShopTalk.Working && S.money == cash, at + ": do all of it, nothing paid yet", Now?.Said);

            // ---- 5. the pointer on the handset's own keys ----
            yield return Risen();
            yield return ClickAt(KeyPx('0'), "PhonePicture", "the pointer hits the handset");
            Check(Over == null, "its 0: hung up");
            PhoneLine.TakeOut();
            yield return Risen();
            Check(Over != null, "the phone is out");
            if (Over != null)
            {
                Set("phoneListPage", 0);
                yield return ClickAt(KeyPx('E'), "PhonePicture", "the pointer hits the handset's end key");
                Check(Over == null, "its end key: put away");
            }
            // an answer that leads out of the house
            for (int i = 0; i < 40 && ShopTalk.CaseOf(S, car).state != ShopTalk.Ready; i++) LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
            while (!ShopTalk.AnswersNow(S, Places.ById("mechanic"))) LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
            Duty.lastNotice = null; ShopTalk.Ringing = null; ShopTalk.lastNews = null;
            yield return Page("main");
            if (Get<string>("tab") == "popup") { yield return Press(GamepadButton.East); yield return Page("main"); }
            string no = PhoneLine.Ring("mechanic", PhoneLine.AboutCar, car.id);
            Check(no == null, "a call about the car that is done", no);
            yield return Until(() => At(PhoneStep.Talk), 12f);
            int cab = Now != null ? Now.Answers().FindIndex(a => a.key == "cab") + 1 : 0;
            Check(cab > 0, "it is ready, and a cab goes there", Now?.Said);
            int ended = hangUps;
            if (cab > 0) yield return Digit(cab);
            Check(Over == null && PhoneLine.Now == null && hangUps == ended + 1 && Get<string>("tab") == "service", "the cab: the phone is away, he stands at their counter", Get<string>("tab"));

            // ---- 6. the row OFF ----
            HomeCalls.TaxiVisitOrd = -1;
            yield return Page("main");
            PhoneLine.On = false;
            yield return Frames(10);
            Check(Find("Btn_take_phone") == null && FindObjectsByType<Text>().Any(t => t.text != null && t.text.StartsWith("PHONE")), "the row OFF: the PHONE page is in the strip again");
            PhoneLine.On = true;
            yield return Frames(10);
            Check(Find("Btn_take_phone") != null, "ON: the phone itself again");
            Done();
        }

        void Done()
        {
            stopAt = 0f;
            foreach (var d in new InputDevice[] { mouse, touch }) if (d != null) try { InputSystem.RemoveDevice(d); } catch { }
            if (pad != null) { try { InputSystem.RemoveDevice(pad); } catch { } }
            if (keys != null)
            {
                try { InputSystem.RemoveDevice(keys); } catch { }
                InputSystem.settings.backgroundBehavior = backgroundWas;
                InputSystem.settings.editorInputBehaviorInPlayMode = behaviourWas;
            }
            Check(sawTwo == null, "one phone all the way: never one in the hand and one in the base", sawTwo);
            ShopTalk.FullDayOverride = -1;
            PhoneOverPlayCheck.Finish();
            EditorApplication.Exit(PhoneOverPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
