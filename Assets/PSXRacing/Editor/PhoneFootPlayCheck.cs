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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PHONE ON FOOT, PLAYED in the real street (LAB "phoneover"), headless and silent:
    ///   1. into his own house by the menu's way; P takes the phone out, he stands still, ESC puts it away and does not pause;
    ///   2. in the garage: the mechanic, dialed and answered; START pauses over the talk and ESC gives the talk back; 0 hangs up;
    ///   3. a shop rings while he stands there; P, the estimate, hung up, he walks on;
    ///   4. the truck takes a car while he talks: the street is loaded again without it;
    ///   5. at the pizza shop: an answer that leads home has to wait, the talk goes on.
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PhoneFootPlayCheck.Run   (no -quit; it photographs)
    ///   -> PSXRacing_phonefoot_play_check.txt, Screenshots/phone1225/foot_*.png
    /// WORK (PhoneFootPlayCheck.RunWork -> PSXRacing_work_play_check.txt, Screenshots/phone1225/work_*.png): GO TO WORK on THE JOB page,
    /// he stands at Tony's counter with the car at the curb, the first order is called in, taken by phone and at the counter; the
    /// next one he lets ring.
    /// </summary>
    public static class PhoneFootPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;
        internal static string Root => Path.GetDirectoryName(Application.dataPath);
        internal static string Shots => Path.Combine(Root, "Screenshots", "phone1225");

        /// <summary>The run goes to work instead of home.</summary>
        internal static bool work;
        public static void RunWork() { work = true; desk = false; Begin(); }
        public static void Run() { work = desk = false; Begin(); }
        /// <summary>... and the shop has its computer (ShopPlayCheck.cs) -> PSXRacing_shop_play_check.txt, work_desk_*.png</summary>
        internal static bool desk;
        public static void RunDesk() { work = desk = true; Begin(); }

        static void Begin()
        {
            log = new StringBuilder();
            failures = 0;
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || !File.Exists(scenes[0].path) || TownLayout.HomeSceneIndex <= 0) { Check(false, "the LifeHome and Town scenes are built"); Finish(); EditorApplication.Exit(1); return; }
            Directory.CreateDirectory(Shots);
            HomeMenu.On = true;
            ShopScreen.On = desk;
            ShopTalk.On = true;
            ShopTalk.FullDayOverride = 0;
            ShopTalk.Ringing = null;
            PhoneLine.On = true;
            Debug.Log("[phone on foot] " + PhoneModelImport.Apply());
            LifeSimManager.UseScratchSave("PhoneFootPlayCheck");   // (a new game is started and saved: under its own key)
            LifeSimManager.StartNewGame("Foot Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.day = 40; S.slotIndex = 1; S.money = 9000; S.health = 100f; S.jobFrom = Duty.Ord(400, 0);
            var spec = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && CarShell.DefFor(c) != null && c.price < 25000);
            S.cars.Clear();
            for (int i = 0; i < 3; i++)
            {
                var car = CarMarket.MakeOwnedCar(S, spec, 85, 60000f, spec.price);
                if (!S.cars.Contains(car)) S.cars.Add(car);
                car.faults.Clear();
                car.fuel = 95f; car.tires = car.engine = car.coolant = 90f;
            }
            S.activeCar = S.cars[0].id;
            foreach (var id in new[] { "ball_joint", "alternator" }) { var f = FaultCatalog.MakeById(id, "jpn"); f.hidden = false; f.diagnosed = true; S.cars[1].faults.Add(f); }
            HomeCalls.Tow(S, S.cars[1], "mechanic");
            CarMarket.RefreshListings(S);
            Duty.lastNotice = null;
            Places.lastHeard = null;
            LifeSimManager.Save();
            RaceHandoff.ClearAll();
            if (work)
            {
                S.jobFrom = 0;
                for (int d = S.day; d < S.day + 9 && !WorkSchedule.CanClockOn(S); d++) { S.day = d; for (S.slotIndex = 0; S.slotIndex < LifeRules.SlotCount - 1 && !WorkSchedule.CanClockOn(S);) S.slotIndex++; }
                Check(WorkSchedule.CanClockOn(S), "a shift is on", LifeRules.LogDate(S.day) + " " + LifeRules.SlotNames[S.slotIndex]);
                LifeSimManager.Save();
            }
            LifeHomeScreen.PendingTab = work ? "jobs" : "garagewalk";   // (MY CARS' own way into the house)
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
            var go = new GameObject("PhoneFootCheckRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PhoneFootCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            string line = "  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "");
            log.AppendLine(line);
            Debug.Log("[phone on foot]" + line);
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? (desk ? "TONY'S COMPUTER" : work ? "WORK" : "THE PHONE ON FOOT") + ": ALL PLAYED." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Root, desk ? "PSXRacing_shop_play_check.txt" : work ? "PSXRacing_work_play_check.txt" : "PSXRacing_phonefoot_play_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public partial class PhoneFootCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => PhoneFootPlayCheck.Check(ok, what, got);
        static LifeState S => LifeSimManager.State;
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        Gamepad pad;
        Keyboard keys;
        LifeHomeScreen menu;
        float stopAt;
        InputSettings.BackgroundBehavior backgroundWas;
        InputSettings.EditorInputBehaviorInPlayMode behaviourWas;

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        T Get<T>(string name) => (T)typeof(LifeHomeScreen).GetField(name, Any).GetValue(menu);
        void Call(string name) => typeof(LifeHomeScreen).GetMethod(name, Any).Invoke(menu, null);
        PhoneOver Over { get { var o = Get<PhoneOver>("over"); return o != null && o.Up ? o : null; } }
        static FirstPersonWalk Walk => FindFirstObjectByType<FirstPersonWalk>();
        static FootScreen Line => ForecourtMode.Instance != null ? ForecourtMode.Instance.Screen : null;
        static string Told(FootScreen s) => s == null ? "" : (string)typeof(FootScreen).GetField("toast", Any).GetValue(s) ?? "";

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
        IEnumerator Until(Func<bool> ok, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!ok() && Time.realtimeSinceStartup < end) yield return null;
            yield return Frames(3);
        }
        static bool At(PhoneStep s) => PhoneLine.Now != null && PhoneLine.Now.step == s;

        void Update() { if (stopAt > 0f && Time.realtimeSinceStartup > stopAt) { Check(false, "finished in time"); Done(); } }

        /// <summary>He is stood at a place (no walk): what he would be looking at there.</summary>
        static IEnumerator Stand(Vector3 at, Vector3 look)
        {
            var w = Walk;
            var cc = w.GetComponent<CharacterController>();
            cc.enabled = false;
            var to = look - at; to.y = 0f;
            if (Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at.y = hit.point.y + 0.08f;
            w.transform.SetPositionAndRotation(at, Quaternion.LookRotation(to, Vector3.up));
            w.SnapYawToTransform();
            cc.enabled = true;
            yield return new WaitForSecondsRealtime(0.8f);
        }

        IEnumerator Arrived(string what)
        {
            yield return Until(() => ForecourtMode.OnFoot && HomeArrival.Settled && FindFirstObjectByType<PhoneInHand>() != null, 150f);
            yield return Frames(20);
            var hand = FindFirstObjectByType<PhoneInHand>();
            Check(ForecourtMode.OnFoot && hand != null, what);
            menu = hand != null ? hand.GetComponentInChildren<LifeHomeScreen>() : null;
        }

        void Hands()
        {
            backgroundWas = InputSystem.settings.backgroundBehavior;
            behaviourWas = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            pad = InputSystem.AddDevice<Gamepad>();
            keys = InputSystem.AddDevice<Keyboard>();
        }

        static GameObject Find(string name)
        {
            foreach (var t in FindObjectsByType<RectTransform>()) if (t.gameObject.activeInHierarchy && t.gameObject.name == name) return t.gameObject;
            return null;
        }

        // =================== to work ===================

        IEnumerator Work()
        {
            yield return Frames(40);
            Hands();
            yield return Frames(5);
            var go = Find("Btn_now_go_work");
            Check(go != null && Find("Btn_now_drive_work") != null, "THE JOB page: straight to work, or the drive");
            if (go == null) { Done(); yield break; }
            go.GetComponent<Button>().onClick.Invoke();
            yield return Arrived("on foot, the phone on him");
            if (menu == null) { Done(); yield break; }
            var town = FindFirstObjectByType<TownWorld>();
            var w = Walk;
            var counter = town.pizzaHooks[town.pizzaHooks.Length - 1].position;
            Check(Vector2.Distance(new Vector2(w.transform.position.x, w.transform.position.z), new Vector2(counter.x, counter.z)) < 1.5f, "he stands inside Tony's", w.transform.position);
            Check(town.player != null && Vector3.Distance(town.player.transform.position, town.pizzaKerb.position) < 3f, "his car at the curb", town.player != null ? town.player.transform.position : (object)"none");
            Check(PizzaRun.AtWork && !PizzaRun.ShiftOn && S.slotIndex >= 0, "nothing is spent yet");
            yield return Shot("work_counter", 1920, 1080);
            yield return Until(() => At(PhoneStep.Bell), 15f);
            Check(At(PhoneStep.Bell) && Over != null && PhoneLine.Now.matter == PhoneTalk.AboutOrder, "the first order is called in", PhoneLine.Now);
            yield return Shot("work_rings", 1920, 1080);
            var o = PizzaRun.Waiting;
            int money = S.money, slot = S.slotIndex, pay = o != null ? o.pay : 0;
            yield return Type(Key.P);
            yield return Until(() => At(PhoneStep.Talk), 6f);
            Check(At(PhoneStep.Talk) && Get<Talk>("talk") != null && Get<Talk>("talk").node == "order.hello", "somebody is hungry", Get<Talk>("talk")?.Said);
            yield return Shot("work_order", 1920, 1080);
            yield return Shot("work_order_43", 1440, 1080);
            yield return Type(Key.Digit1);
            Check(Get<Talk>("talk") != null && Get<Talk>("talk").node == "order.bye", "1: you got it", Get<Talk>("talk")?.Said);
            yield return Shot("work_bye", 1920, 1080);
            yield return Type(Key.Digit1);
            Check(Over == null && w.enabled, "hung up, he walks on");
            Check(o != null && o.byPhone && o.state == PizzaRun.OrderState.Up && PizzaRun.Waiting == o && o.pay == pay && S.money == money && S.slotIndex == slot, "the ticket stands at the counter, the same one", o != null ? o.name + " " + o.pay : "none");
            yield return new WaitForSecondsRealtime(4f);
            Check(PhoneLine.Now == null, "and nobody calls about it twice");
            string no = town.Take(town.NextOrder());
            Check(no == null && PizzaRun.Carrying && PizzaRun.Pay == pay && PizzaRun.Orders.Count == 1 && PizzaRun.ShiftOn, "taken out at the counter: clocked on, the same pay", no);
            Check(o.byPhone, "it is still the one from the phone");
            // ---- the next one: he lets it ring ----
            PizzaRun.Delivered(60f, 4);
            PizzaRun.ClearRun();
            for (int i = 0; i < 6 && !At(PhoneStep.Bell); i++)
            {
                yield return Until(() => At(PhoneStep.Bell), 11f);
                if (!At(PhoneStep.Bell) && PizzaRun.Waiting != null) PizzaRun.Orders.Remove(PizzaRun.Waiting);   // (six in ten are called in: the next)
            }
            Check(At(PhoneStep.Bell), "a later order is called in too", PhoneLine.Now);
            var next = PizzaRun.Waiting;
            yield return Until(() => PhoneLine.Now == null, 20f);
            Check(PhoneLine.Now == null && Told(Line).Contains("TONY"), "nobody picks up: Tony has it", Told(Line));
            Check(next != null && !next.byPhone && PizzaRun.Waiting == next, "and the ticket stands all the same");
            Done();
        }

        IEnumerator Start()
        {
            stopAt = Time.realtimeSinceStartup + 1500f;   // (the street, loaded twice, in software)
            if (PhoneFootPlayCheck.desk) { yield return AtTheComputer(); yield break; }
            if (PhoneFootPlayCheck.work) { yield return Work(); yield break; }
            yield return Arrived("on foot at his own house, the phone on him");
            if (menu == null) { Done(); yield break; }
            Hands();
            yield return Frames(5);

            // ---- 1. out and away ----
            Check(PhoneLine.Here, "there is a phone here");
            Check(FindFirstObjectByType<PhoneInHand>().AtHome, "and he is at home", Line.place);
            yield return Type(Key.P);
            Check(Over != null && At(PhoneStep.PickUp), "P: the phone is in his hand", PhoneLine.Now);
            Check(Walk == null || !Walk.enabled, "he stands still");
            Check(!FindFirstObjectByType<FootInteractor>(FindObjectsInactive.Include).enabled && !Line.show, "nothing else is on offer");
            yield return Type(Key.Escape);
            Check(Over == null && PhoneLine.Now == null && !PauseMenu.IsOpen, "ESC puts it away, and pauses nothing");
            Check(Walk.enabled && Line.show, "he walks on");

            // ---- 2. the garage, the mechanic ----
            var g = FindFirstObjectByType<GarageWorld>();
            var bay = g.bays[0];
            yield return Stand(bay.position + bay.right * 1.9f + bay.forward * 1.7f, bay.position - bay.forward * 0.6f);
            var hold = GameObject.Find("GarageCanvas") != null ? GameObject.Find("GarageCanvas").GetComponent<Canvas>() : null;
            yield return Shot("foot_garage_hint", 1920, 1080, hold);
            yield return Press(GamepadButton.Select);
            Check(Over != null, "the pad's VIEW: the phone, in the garage");
            yield return Shot("foot_garage_numbers", 1920, 1080);
            typeof(LifeHomeScreen).GetMethod("OverDial", Any).Invoke(menu, new object[] { "mechanic", "", "" });
            yield return Until(() => At(PhoneStep.Talk), 14f);
            Check(At(PhoneStep.Talk) && Get<Talk>("talk") != null, "the mechanic answers", Get<Talk>("talk")?.Said);
            yield return Shot("foot_garage_talk", 1920, 1080);
            yield return Shot("foot_garage_talk_43", 1440, 1080);
            yield return Press(GamepadButton.Start);
            Check(PauseMenu.IsOpen && Over != null, "START pauses, over the talk");
            yield return Type(Key.Escape);
            Check(!PauseMenu.IsOpen && Over != null && At(PhoneStep.Talk), "ESC goes on: the talk is still there", PhoneLine.Now);
            yield return Type(Key.Digit0);
            Check(Over == null && Walk.enabled, "0: hung up, he walks on");

            // ---- 3. it rings ----
            yield return Until(() => !PhoneLine.Busy, 2f);
            var car = S.cars[1];
            ShopTalk.Look(S, ShopTalk.StartLook(S, car, Places.ById("mechanic"), false));
            var m = new PhoneMessage { place = "mechanic", carId = car.id, kind = ShopTalk.MsgEstimate, ord = Duty.NowOrd(S) };
            ShopTalk.Book(S).messages.Clear();
            ShopTalk.Book(S).messages.Add(m);
            ShopTalk.Ringing = m;
            yield return Until(() => At(PhoneStep.Bell), 3f);
            Check(At(PhoneStep.Bell) && Over != null, "a shop calls: it rings in the garage", PhoneLine.Now);
            yield return Shot("foot_garage_rings", 1920, 1080);
            yield return Type(Key.P);
            yield return Until(() => At(PhoneStep.Talk), 6f);
            Check(At(PhoneStep.Talk) && m.heard, "P: picked up, the estimate", Get<Talk>("talk")?.Said);
            yield return Shot("foot_garage_estimate", 1920, 1080);
            if (PhoneLine.Now != null) PhoneLine.HangUp();
            yield return Frames(6);
            Check(Over == null && Walk.enabled, "hung up, he walks on");

            // ---- 4. the truck ----
            int before = CarWhere.HomeOrder(S).Count;
            yield return Type(Key.P);
            string no = HomeCalls.Tow(S, S.cars[2], "mechanic");   // (the truck's own pages are PhonePlayCheck's)
            Check(no == null && Over != null, "the truck takes a car while he is on the phone", no);
            var old = menu;
            yield return Type(Key.Escape);
            yield return Until(() => old == null, 60f);
            yield return Arrived("the street is loaded again");
            if (menu == null) { Done(); yield break; }
            yield return Frames(30);
            Check(CarWhere.HomeOrder(S).Count == before - 1 && Told(Line).Length > 0, "without the car, and he is told", Told(Line));

            // ---- 5. at the pizza shop ----
            var town = FindFirstObjectByType<TownWorld>();
            var hook = town.pizzaHooks[town.pizzaHooks.Length - 1];
            yield return Stand(new Vector3(hook.position.x, 1f, hook.position.z), hook.position - hook.forward * 3f);
            yield return Stand(new Vector3(hook.position.x, 1f, hook.position.z) - hook.forward * 0.7f, hook.position - hook.forward * 3f);   // (the header names a place after a few steps)
            Check(!FindFirstObjectByType<PhoneInHand>().AtHome, "at the pizza shop he is out", Line.place);
            yield return Type(Key.P);
            typeof(LifeHomeScreen).GetMethod("OverDial", Any).Invoke(menu, new object[] { "event:rookie", PhoneLine.AboutEvent, "rookie" });
            yield return Until(() => At(PhoneStep.Talk), 14f);
            Check(At(PhoneStep.Talk), "a call from there: an organizer", Get<Talk>("talk")?.Said);
            yield return Shot("foot_pizza_talk", 1920, 1080);
            typeof(LifeHomeScreen).GetMethod("PhoneDoor", Any).Invoke(menu, new object[] { "market" });
            yield return Frames(4);
            Check(Over != null && At(PhoneStep.Talk) && Get<string>("tab") != "market", "what leads home has to wait, the talk goes on");
            yield return Type(Key.Digit0);
            Check(Over == null && Walk.enabled, "hung up in the shop, he walks on");
            Done();
        }

        /// <summary>What the camera sees with the phone (or the canvases named) over it, at this size.</summary>
        IEnumerator Shot(string name, int w, int h, params Canvas[] ui)
        {
            var sizeWas = MenuKit.ScreenSizeOverride;
            MenuKit.ScreenSizeOverride = new Vector2(w, h);
            var o = Over;
            if (ui.Length == 0 && o != null) { o.Place(); Call("OverDraw"); ui = new[] { o.Canvas }; }
            yield return new WaitForSecondsRealtime(0.5f);
            var cam = Camera.main;
            var undo = new List<Action>();
            foreach (var c in ui)
            {
                if (c == null) continue;
                var canvas = c;
                var scaler = c.GetComponent<CanvasScaler>();
                var mode = c.renderMode;
                var modeS = scaler.uiScaleMode;
                float f = scaler.scaleFactor;
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = c.name == "PhoneOverCanvas" ? h / MenuKit.DesignHeight : Mathf.Sqrt(w / 1280f * (h / 720f));
                undo.Add(() => { canvas.renderMode = mode; canvas.worldCamera = null; scaler.uiScaleMode = modeS; scaler.scaleFactor = f; });
            }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var target = cam.targetTexture;
            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            if (o != null) o.RenderNow();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, req)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); else cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = target;
            File.WriteAllBytes(Path.Combine(PhoneFootPlayCheck.Shots, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            rt.Release();
            foreach (var u in undo) u();
            MenuKit.ScreenSizeOverride = sizeWas;
            if (o != null && o.Up) { o.Place(); Call("OverDraw"); }
            yield return Frames(3);
            PhoneFootPlayCheck.log.AppendLine("  picture " + name + ".png");
        }

        void Done()
        {
            if (stopAt < 0f) return;
            stopAt = -1f;
            StopAllCoroutines();
            if (pad != null) InputSystem.RemoveDevice(pad);
            if (keys != null)
            {
                InputSystem.RemoveDevice(keys);
                InputSystem.settings.backgroundBehavior = backgroundWas;
                InputSystem.settings.editorInputBehaviorInPlayMode = behaviourWas;
            }
            ShopTalk.FullDayOverride = -1;
            PhoneFootPlayCheck.Finish();
            EditorApplication.Exit(PhoneFootPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
