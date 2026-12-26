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
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PHONE, PLAYED in the running game, headless and silent (as HomePcPlayCheck): the owner's evening of 2026-12-24.
    /// His car is at the mechanic's. With a PAD: the card, the call, LOOK IT OVER, hang up; a night's sleep; THE PHONE RINGS,
    /// picked up; with the KEYBOARD's digits: how much, all of it, hang up; the work is done while he is out; with a POINTER (a mouse or a
    /// finger): the message on the answering machine, call them back, the cab, the bill at the counter, the car home.
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PhonePlayCheck.Run   (no -quit)
    ///   -> PSXRacing_phone_play_check.txt
    /// </summary>
    public static class PhonePlayCheck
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
            PhoneLine.On = false;   // (this check walks the PHONE page; a call over the page has PhoneOverPlayCheck)
            ShopTalk.On = true;
            ShopTalk.FullDayOverride = 0;
            ShopTalk.Ringing = null;
            LifeSimManager.UseScratchSave("PhonePlayCheck");   // (a new game is started and saved: under its own key)
            LifeSimManager.StartNewGame("Phone Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.day = 40; S.slotIndex = 1; S.money = 9000; S.health = 100f; S.jobFrom = Duty.Ord(400, 0);
            var spec = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && PSXRacing.OnFoot.CarShell.DefFor(c) != null);
            S.cars.Clear();
            for (int i = 0; i < 2; i++)
            {
                var car = CarMarket.MakeOwnedCar(S, spec, 85, 60000f, spec.price);
                if (!S.cars.Contains(car)) S.cars.Add(car);
                car.faults.Clear();
                car.fuel = 95f; car.tires = car.engine = car.coolant = 90f;
            }
            S.activeCar = S.cars[0].id;
            foreach (var id in new[] { "ball_joint", "alternator" }) { var f = FaultCatalog.MakeById(id, "jpn"); f.hidden = false; f.diagnosed = true; S.cars[0].faults.Add(f); }
            HomeCalls.Tow(S, S.cars[0], "mechanic");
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
            new GameObject("PhoneCheckRunner").AddComponent<PhoneCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            string line = "  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "");
            log.AppendLine(line);
            Debug.Log("[phone check]" + line);
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "THE PHONE: TOWED CAR, CALL, CALL BACK, ORDER, MESSAGE, BILL - ALL PLAYED (PAD, KEYS, POINTER)." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_phone_play_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class PhoneCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => PhonePlayCheck.Check(ok, what, got);
        static LifeState S => LifeSimManager.State;
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        Gamepad pad;
        Keyboard keys;
        LifeHomeScreen screen;
        float stopAt;
        // (a keyboard is only heard in a window in front, unless these say otherwise: put back at the end)
        InputSettings.BackgroundBehavior backgroundWas;
        InputSettings.EditorInputBehaviorInPlayMode behaviourWas;

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        T Get<T>(string name) => (T)typeof(LifeHomeScreen).GetField(name, Any).GetValue(screen);
        void Page(string tab)
        {
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(screen, tab);
            typeof(LifeHomeScreen).GetField("phonePlace", Any).SetValue(screen, "");
            Rebuild();
        }
        void Rebuild() => typeof(LifeHomeScreen).GetMethod("Rebuild", Any).Invoke(screen, null);
        Talk Now => Get<Talk>("talk");
        static string Sel() { var go = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null; return go != null ? go.name : ""; }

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

        IEnumerator Digit(int d)
        {
            var k = new[] { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 }[d];
            InputSystem.QueueStateEvent(keys, new KeyboardState(k));
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(4);
        }

        IEnumerator PadTo(string name)
        {
            foreach (var dir in new[] { GamepadButton.DpadDown, GamepadButton.DpadRight, GamepadButton.DpadUp, GamepadButton.DpadLeft, GamepadButton.DpadDown })
                for (int i = 0; i < 20; i++)
                {
                    if (Sel() == name) { Check(true, "the pad reaches " + name); yield break; }
                    string was = Sel();
                    yield return Press(dir);
                    if (Sel() == was && i > 1) break;
                }
            Check(Sel() == name, "the pad reaches " + name, Sel());
        }

        IEnumerator Click(string name)
        {
            var go = Find(name);
            Check(go != null, name + " is on the page");
            if (go == null) yield break;
            Canvas.ForceUpdateCanvases();
            var c = new Vector3[4];
            ((RectTransform)go.transform).GetWorldCorners(c);
            var ped = new PointerEventData(EventSystem.current)
            { position = RectTransformUtility.WorldToScreenPoint(null, (c[0] + c[2]) * 0.5f), button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, hits);
            var h = hits.Count > 0 ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) : null;
            Check(h == go, "a pointer hits " + name, hits.Count > 0 ? hits[0].gameObject.name : "nothing");
            if (h != null) ExecuteEvents.Execute(h, ped, ExecuteEvents.pointerClickHandler);
            yield return Frames(6);
        }

        /// <summary>The button of the page that says this answer.</summary>
        string Row(string key)
        {
            if (Now == null) return "(no call, so no " + key + ")";
            var l = Now.Answers();
            int i = l.FindIndex(a => a.key == key);
            return i < 0 ? "(no " + key + ")" : "Btn_talk_" + (i + 1);
        }

        void OnScreen(string where)
        {
            Canvas.ForceUpdateCanvases();
            var off = new List<string>();
            foreach (var s in FindObjectsByType<Selectable>())
            {
                if (!s.isActiveAndEnabled || !s.IsInteractable()) continue;
                var c = new Vector3[4];
                ((RectTransform)s.transform).GetWorldCorners(c);
                Vector2 a = RectTransformUtility.WorldToScreenPoint(null, c[0]), b = RectTransformUtility.WorldToScreenPoint(null, c[2]);
                if (a.x < -2f || a.y < -2f || b.x > Screen.width + 2f || b.y > Screen.height + 2f) off.Add(s.name);
            }
            Check(off.Count == 0, where + ": every control is on screen", off.Count == 0 ? Screen.width + "x" + Screen.height : string.Join(" ", off));
        }

        void Update()
        {
            if (stopAt > 0f && Time.realtimeSinceStartup > stopAt) { Check(false, "finished in time"); Done(); }
        }

        IEnumerator Start()
        {
            stopAt = Time.realtimeSinceStartup + 400f;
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
            yield return Frames(5);
            var car = S.cars[0];

            // ---- the pad: call them about the car that was towed there ----
            for (int i = 0; i < 6 && Get<string>("tab") != "phone"; i++) yield return Press(GamepadButton.RightShoulder);
            Check(Get<string>("tab") == "phone", "RB to PHONE");
            Check(FindObjectsByType<Text>().Any(t => t.text != null && t.text.Contains("NO ORDERS YET")), "DELMAR AUTO's card says his car is there and has no orders");
            OnScreen("the numbers");
            yield return PadTo("Btn_phone_mechanic");
            yield return Press(GamepadButton.South);
            Check(Now != null && Now.node == "shop.here" && Now.car == car, "A: they pick up and know the car", Now?.Said);
            OnScreen("the call");
            for (int i = 1; i <= Now.Answers().Count; i++) yield return PadTo("Btn_talk_" + i);
            yield return PadTo("Btn_HANG_UP");
            yield return PadTo(Row("look"));
            yield return Press(GamepadButton.South);
            Check(ShopTalk.CaseOf(S, car).state == ShopTalk.Looking && Now.node == "shop.bye", "A: LOOK IT OVER AND CALL ME BACK", Now?.Said);
            yield return Press(GamepadButton.East);
            Check(Get<string>("tab") == "phone" && Get<string>("phonePlace") == "", "B: hung up, the list of numbers", Get<string>("phonePlace"));

            // ---- asleep at home: the phone rings ----
            for (int i = 0; i < 8 && ShopTalk.Ringing == null; i++) LifeRules.SpendActivitySlot(S, LifeRules.ActSleep);
            Rebuild();
            yield return Frames(8);
            Check(Get<string>("tab") == "popup" && Find("Btn_popup_yes") != null, "THE PHONE RINGS", Get<string>("tab"));
            yield return PadTo("Btn_popup_yes");
            yield return Press(GamepadButton.South);
            Check(Get<string>("tab") == "phone" && Now != null && Now.node == "shop.estimate", "picked up: the estimate", Now?.Said);
            OnScreen("the estimate");

            // ---- the keyboard's digits ----
            int at = Now.Answers().FindIndex(a => a.key == "much") + 1;
            yield return Digit(at);
            Check(ShopTalk.CaseOf(S, car).priced, at + ": HOW MUCH IS EACH", Now?.Said);
            at = Now.Answers().FindIndex(a => a.key == "all") + 1;
            int cash = S.money;
            yield return Digit(at);
            int bill = ShopTalk.BillOf(S, car);
            Check(ShopTalk.CaseOf(S, car).state == ShopTalk.Working && bill > 0 && S.money == cash, at + ": DO ALL OF IT, nothing paid yet", Now?.Said);
            OnScreen("the order");
            yield return Digit(0);
            Check(Get<string>("phonePlace") == "", "0: hung up");
            var saved = LifeSimManager.Loaded;
            Check(saved != null && ShopTalk.BillOf(saved, saved.FindCar(car.id)) == bill, "and it is in the save");

            // ---- out while the work is finished: the answering machine, with a pointer ----
            for (int i = 0; i < 40 && ShopTalk.CaseOf(S, car).state != ShopTalk.Ready; i++) LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
            Check(ShopTalk.Unheard(S) == 1 && ShopTalk.Ringing == null, "nobody home: one message");
            while (!ShopTalk.AnswersNow(S, Places.ById("mechanic"))) LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
            Rebuild();
            yield return Frames(8);
            Check(FindObjectsByType<Text>().Any(t => t.text == "PHONE (1)"), "the strip says PHONE (1)");
            yield return Click("Btn_phone_machine");
            Check(FindObjectsByType<Text>().Any(t => t.text != null && t.text.Contains("ANSWERING MACHINE")) && Find("Btn_talk_1") != null, "the machine plays it");
            OnScreen("the machine");
            yield return Click("Btn_talk_1");
            Check(Now != null && Now.node == "shop.ready", "CALL THEM BACK: it is ready", Now?.Said);
            OnScreen("ready");
            cash = S.money;
            yield return Click(Row("cab"));
            Check(Get<string>("tab") == "service" && S.money == cash - HomeCalls.TaxiReturnFare, "A CAB: at their counter", Get<string>("tab"));
            Check(FindObjectsByType<Text>().Any(t => t.text != null && t.text.Contains("PAY " + MenuKit.Money(bill))), "the button says what is owed", MenuKit.Money(bill));
            cash = S.money;
            yield return Click("Btn_counter_collect");
            Check(S.money == cash - bill && !CarWhere.Away(S, car) && ShopTalk.CaseOf(S, car) == null, "paid, and the car is home", MenuKit.Money(cash - S.money));
            Check(car.faults.Count == 0, "with nothing wrong with it", car.faults.Count);

            // ---- the other people: Tony with the pad, the paper and its seller with a pointer, the insurer with the digits ----
            S.jobFrom = Duty.Ord(S.day, 0);
            S.laidOff = false;
            S.dutyLog.Clear();
            while (!ShopTalk.AnswersNow(S, Places.ById(PhoneTalk.BossId)) || !WorkSchedule.NextShift(S, out _, out _)) LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
            CarMarket.RefreshListings(S);
            Page("phone");
            yield return Frames(8);
            yield return PadTo("Btn_phone_" + PhoneTalk.BossId);
            yield return Press(GamepadButton.South);
            Check(Now != null && Now.node == "boss.hello", "TONY picks up", Now?.Said);
            OnScreen("Tony");
            yield return PadTo(Row("boss.off"));
            yield return Press(GamepadButton.South);
            Check(WorkSchedule.DaysOff(S) == 1, "A: a day off", Now?.Said);
            yield return Press(GamepadButton.East);
            yield return Click("Btn_phone_herald");
            Check(Now != null && Now.node == "paper.hello", "THE PAPER", Now?.Said);
            OnScreen("the paper");
            yield return Click(Row("ad"));
            Check(Now != null && Now.node == "seller.hello" && Get<string>("phonePlace") == PhoneTalk.SellerId, "a click on an ad: its seller", Now?.Said);
            OnScreen("the seller");
            var ad = Now != null ? Now.ad : null;
            yield return Click(Row("seller.hold"));
            Check(ad != null && ad.heldUntil > S.day, "he holds the car", Now?.Said);
            yield return Digit(0);
            Check(Get<string>("phonePlace") == "" && FindObjectsByType<Text>().Any(x => x.text != null && x.text.Contains("HELD FOR YOU")), "0: hung up, and the paper's card says a car is held");
            yield return Click("Btn_phone_insurer");
            at = Now != null ? Now.Answers().FindIndex(x => x.key == "ins.about") + 1 : 0;
            yield return Digit(at);
            Check(Now != null && Now.node == "ins.car", at + ": about this car", Now?.Said);
            OnScreen("the insurer");
            yield return Digit(0);
            var kept = LifeSimManager.Loaded;
            Check(kept != null && WorkSchedule.DaysOff(kept) == 1 && kept.newspaper.Exists(x => x.heldUntil > 0), "all of it is in the save");
            Done();
        }

        void Done()
        {
            stopAt = 0f;
            if (pad != null) { try { InputSystem.RemoveDevice(pad); } catch { } }
            if (keys != null)
            {
                try { InputSystem.RemoveDevice(keys); } catch { }
                InputSystem.settings.backgroundBehavior = backgroundWas;
                InputSystem.settings.editorInputBehaviorInPlayMode = behaviourWas;
            }
            ShopTalk.FullDayOverride = -1;
            PhonePlayCheck.Finish();
            EditorApplication.Exit(PhonePlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
