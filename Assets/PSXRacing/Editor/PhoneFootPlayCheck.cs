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
    ///   5. at the pizza shop: an answer that leads home has to wait, the talk goes on;
    ///   6. as close as he can get to a wall in the garage, in the house and at Tony's, and beside a car, at three window shapes:
    ///      the whole handset is in the picture (counted, pixel by pixel) and nothing lies over it.
    /// The row "phoneover" is as the game starts it: this check does not switch it on.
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
        /// <summary>PSX_VISIT_OUT: the visit's pictures and its report somewhere else (a lent box stays as it was).</summary>
        static string Out => visit ? Environment.GetEnvironmentVariable("PSX_VISIT_OUT") : null;
        internal static string Shots => !string.IsNullOrEmpty(Out) ? Out : Path.Combine(Root, "Screenshots", "phone1225");

        /// <summary>The run goes to work instead of home.</summary>
        internal static bool work;
        public static void RunWork() { work = true; desk = false; Begin(); }
        public static void Run() { work = desk = false; Begin(); }
        /// <summary>... and the shop has its computer (ShopPlayCheck.cs) -> PSXRacing_shop_play_check.txt, work_desk_*.png</summary>
        internal static bool desk;
        public static void RunDesk() { work = desk = true; Begin(); }
        /// <summary>... or he goes to see a car in Charlotte (VisitPlayCheck.cs) -> PSXRacing_visit_play_check.txt</summary>
        internal static bool visit;
        public static void RunVisit() { visit = true; work = desk = false; Begin(); }

        static void Begin()
        {
            log = new StringBuilder();
            failures = 0;
            Directory.CreateDirectory(Shots);
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || !File.Exists(scenes[0].path) || (!visit && TownLayout.HomeSceneIndex <= 0)) { Check(false, "the LifeHome and Town scenes are built"); Finish(); EditorApplication.Exit(1); return; }
            HomeMenu.On = true;
            ShopScreen.On = desk;
            ShopTalk.On = true;
            ShopTalk.FullDayOverride = 0;
            ShopTalk.Ringing = null;
            bool asStarted = PhoneLine.On;
            Check(asStarted && LabSwitches.Find("phoneover").Default, "the phone over the screen is ON as the game starts", "LAB row: " + (LabSwitches.Find("phoneover").Default ? "ON" : "OFF") + ", code: " + (asStarted ? "ON" : "OFF") + ", PSX_PHONEOVER: " + (Environment.GetEnvironmentVariable("PSX_PHONEOVER") ?? "not set"));
            PhoneLine.On = true;   // (so that the rest still tells something when it was not)
            Debug.Log("[phone on foot] " + PhoneModelImport.Apply());
            LifeSimManager.UseScratchSave("PhoneFootPlayCheck");   // (a new game is started and saved: under its own key)
            LifeSimManager.StartNewGame("Foot Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.day = 40; S.slotIndex = 1; S.money = 9000; S.health = 100f; S.jobFrom = Duty.Ord(400, 0);
            // four cars of one name: three years of it, and the first of them once more in another paint
            var kin = CarCatalog.All.Where(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && CarShell.DefFor(c) != null && c.price < 25000)
                                    .GroupBy(c => PhoneTalk.CarWord(c.name)).First(k => k.Count() > 2).ToList();
            kin = new List<CarSpec> { kin[0], kin[kin.Count / 2], kin[kin.Count - 1] };
            // (the first of them that comes in two paints with a name)
            string[] Paints(CarSpec x) { var d = Paint.DefFor(x); return d == null || d.skinNames == null ? new string[0] : Enumerable.Range(0, d.skinNames.Length).Where(k => Showroom.PaintName(d, k) != null).GroupBy(k => Showroom.PaintName(d, k)).Select(k => d.skinNames[k.First()]).ToArray(); }
            int twin = Mathf.Max(0, kin.FindIndex(x => Paints(x).Length > 1));
            kin.Add(kin[twin]);
            S.cars.Clear();
            for (int i = 0; i < 4; i++)
            {
                var spec = kin[i];
                var car = CarMarket.MakeOwnedCar(S, spec, 85, 60000f, spec.price);
                if (!S.cars.Contains(car)) S.cars.Add(car);
                if (i == 3)
                {
                    var two = Paints(spec);
                    if (two.Length > 1) { S.cars[twin].paintSkin = two[0]; car.paintSkin = two[1]; }
                    else car.odoMiles = 84000f;
                }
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
            if (visit)
            {
                CityVisit.On = true;
                // the city out of a bake that is there already, as WeatherLayerShots takes it (building the tiles here takes minutes)
                string bake = Environment.GetEnvironmentVariable("PSX_WLSHOTS_TILES");
                if (!string.IsNullOrEmpty(bake) && City.CityTileCache.Manifest.Load(bake) is City.CityTileCache.Manifest m)
                {
                    Environment.SetEnvironmentVariable("PSX_TILECACHE_DIR", bake);
                    City.CityTileCache.EditorFingerprint = () => m.fingerprint;
                    log.AppendLine("  note the city's tiles from " + bake + ": " + m.tiles.Count + ", " + m.note);
                }
                S.money = 90000; S.slotIndex = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_VISIT_SLOT"), out int at) ? at : 2;
                S.cars.RemoveAll(c => c.id != S.cars[0].id);
                if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_VISIT_SPOT"), out int no) || (no = 3) > 0) { foreach (var l in S.newspaper) l.citySpot = 0; S.newspaper[0].citySpot = no; }
                LifeSimManager.Save();
            }
            LifeHomeScreen.PendingTab = visit ? "market" : work ? "jobs" : "garagewalk";   // (MY CARS' own way into the house)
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
            log.AppendLine(failures == 0 ? (visit ? "A CAR FOR SALE IN CHARLOTTE" : desk ? "TONY'S COMPUTER" : work ? "WORK" : "THE PHONE ON FOOT") + ": ALL PLAYED." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(visit && !string.IsNullOrEmpty(Out) ? Out : Root, visit ? "PSXRacing_visit_play_check.txt" : desk ? "PSXRacing_shop_play_check.txt" : work ? "PSXRacing_work_play_check.txt" : "PSXRacing_phonefoot_play_check.txt"), log.ToString());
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
            int last = Time.frameCount + Mathf.CeilToInt(seconds * 15f);   // (a PC with other work: the game is given its frames, not only its seconds)
            while (!ok() && (Time.realtimeSinceStartup < end || Time.frameCount < last)) yield return null;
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

        /// <summary>A picture in software takes longer than Tony waits: the first order is called in when the pictures before it are taken.</summary>
        void HoldRing(bool hold) => typeof(PhoneInHand).GetField("ringAt", Any).SetValue(FindFirstObjectByType<PhoneInHand>(), hold ? float.MaxValue : Time.unscaledTime);
        bool holdBell;
        /// <summary>... and longer than the phone rings, even one frame does when the phone is drawn for the first time: while this is on the
        /// four rings stand still (their clock is set ahead).</summary>
        IEnumerator HoldBell()
        {
            var at = typeof(LifeHomeScreen).GetField("overAt", Any);
            holdBell = true;
            while (holdBell)
            {
                if (At(PhoneStep.Bell)) at.SetValue(menu, Time.unscaledTime + 1000f);
                yield return null;
            }
        }

        IEnumerator Work()
        {
            yield return Frames(40);
            Hands();
            yield return Frames(5);
            var go = Find("Btn_now_go_work");
            Check(go != null && Find("Btn_now_drive_work") == null, "THE JOB page: straight to work, no drive to it");
            if (go == null) { Done(); yield break; }
            go.GetComponent<Button>().onClick.Invoke();
            yield return Arrived("on foot, the phone on him");
            if (menu == null) { Done(); yield break; }
            var town = FindFirstObjectByType<TownWorld>();
            var w = Walk;
            var counter = town.pizzaHooks[town.pizzaHooks.Length - 1].position;
            Check(Vector2.Distance(new Vector2(w.transform.position.x, w.transform.position.z), new Vector2(counter.x, counter.z)) < 1.5f, "he stands inside Tony's", w.transform.position);
            Check(town.player != null && Vector3.Distance(town.player.transform.position, town.pizzaKerb.position) < 3f, "his car at the curb", town.player != null ? town.player.transform.position : (object)"none");
            HoldRing(true);
            Check(!PizzaRun.ShiftOn && S.slotIndex >= 0 && ShopScreen.Up == null, "nothing is spent yet");
            yield return Shot("work_counter", 1920, 1080);
            StartCoroutine(HoldBell());
            HoldRing(false);
            yield return Until(() => At(PhoneStep.Bell), 15f);
            Check(At(PhoneStep.Bell) && Over != null && PhoneLine.Now.matter == PhoneTalk.AboutOrder, "the first order is called in", PhoneLine.Now);
            yield return Shot("work_rings", 1920, 1080);
            holdBell = false;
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
            stopAt = Time.realtimeSinceStartup + 2700f;   // (the street, loaded twice, in software; the pictures by the walls)
            if (PhoneFootPlayCheck.visit) { yield return AtTheSellers(); yield break; }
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
            // (under the roof, by a wall, looking at the car; 1.9 m beside the bay is the grass on the other side of the siding)
            bool under = Close(bay.position, false, out var by, out var inward, out var whichWall);
            Check(under, "a place in the garage, under its roof", whichWall);
            yield return under ? Stand(by + inward * 0.25f, bay.position) : Stand(bay.position + bay.right * 1.9f + bay.forward * 1.7f, bay.position - bay.forward * 0.6f);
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
            Check(Over != null && At(PhoneStep.PickUp) && !Walk.enabled, "0: hung up, the numbers again, as he came from them", PhoneLine.Now);
            yield return Type(Key.Digit0);
            Check(Over == null && Walk.enabled, "0 again: put away, he walks on");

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
            if (!At(PhoneStep.Bell))   // (the picture took longer than the four rings: it rings once more)
            {
                yield return Until(() => !PhoneLine.Busy, 4f);
                m.heard = false;
                if (!ShopTalk.Book(S).messages.Contains(m)) ShopTalk.Book(S).messages.Add(m);
                ShopTalk.Ringing = m;
                yield return Until(() => At(PhoneStep.Bell), 3f);
            }
            yield return Type(Key.P);
            yield return Until(() => At(PhoneStep.Talk), 6f);
            Check(At(PhoneStep.Talk) && m.heard, "P: picked up, the estimate", Get<Talk>("talk")?.Said);
            Check(PhoneLine.On, "the row is still on");
            yield return Shot("foot_garage_estimate", 1920, 1080);
            if (PhoneLine.Now != null) PhoneLine.HangUp();
            yield return Frames(6);
            Check(Over == null && Walk.enabled, "hung up, he walks on");

            // ---- 3b. close to things ----
            yield return Beside("garage_wall", bay.position, false, null);
            foreach (var b in g.bays.OrderBy(x => (x.position - bay.position).sqrMagnitude))   // (the nearest car there is)
                if (b == g.bays[g.bays.Length - 1] || Close(b.position, true, out _, out _, out _)) { yield return Beside("garage_car", b.position, true, null); break; }
            if (g.beds.Length > 0) yield return Beside("house_wall", g.beds[0].position, false, null);
            else Check(false, "the house has a bed to stand by");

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
            var said = new List<string>();
            foreach (var b in Over.Body.GetComponentsInChildren<Button>())
                if (b.name.StartsWith("Btn_talk_")) said.Add(string.Join(" ", b.GetComponentsInChildren<Text>().Select(t => t.text).Where(t => t.Length > 1)));
            Check(said.Count > 2 && said.Distinct().Count() == said.Count, "with four cars of one name every answer reads differently", string.Join(" | ", said));
            yield return Shot("foot_pizza_talk", 1920, 1080);
            yield return Shot("foot_pizza_talk_43", 1440, 1080);
            yield return Shot("foot_pizza_talk_his", 2572, 1447);
            typeof(LifeHomeScreen).GetMethod("PhoneDoor", Any).Invoke(menu, new object[] { "market" });
            yield return Frames(4);
            Check(Over != null && At(PhoneStep.Talk) && Get<string>("tab") != "market", "what leads home has to wait, the talk goes on");
            yield return Type(Key.Digit0);
            yield return Type(Key.Digit0);
            Check(Over == null && Walk.enabled, "hung up and put away in the shop, he walks on");
            yield return LongNames();
            yield return Beside("pizza_wall", hook.position - hook.forward * 0.7f, false, hook);
            Done();
        }

        // ------------------------------------------------------------------
        //  the longest car names
        // ------------------------------------------------------------------

        static OwnedCar Told(CarSpec x) => new OwnedCar { id = "long" + x.id, specId = x.id, displayName = x.name, odoMiles = 60000f, engine = 100f, paint = 100f, fuel = 95f, tires = 90f, coolant = 90f };

        /// <summary>He owns the four cars that take the most words to tell apart: the organizer's answers, the shop's, the truck's rows.</summary>
        IEnumerator LongNames()
        {
            var kin = CarCatalog.All.Where(c => !c.IsRaceCar && !c.IsRallyCar).GroupBy(c => PhoneTalk.CarWord(c.name)).Where(k => k.Count() > 1).ToList();
            EventDef ev = null;
            List<OwnedCar> cars = null;
            int most = 0;
            foreach (var e in Events.All)
            {
                if (e.street || Events.SignUpRefusal(S, e) != null) continue;
                var pairs = new List<(int long2, OwnedCar a, OwnedCar b)>();
                foreach (var k in kin)
                {
                    var l = k.Select(Told).Where(c => Events.CarRefusal(e, c) == null).ToList();
                    (int long2, OwnedCar a, OwnedCar b) best = (0, null, null);
                    for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++)
                    {
                        var two = new[] { l[i], l[j] };
                        int n = PhoneTalk.CarTold(two, l[i]).Length + PhoneTalk.CarTold(two, l[j]).Length;
                        if (n > best.long2) best = (n, l[i], l[j]);
                    }
                    if (best.a != null) pairs.Add(best);
                }
                pairs = pairs.OrderByDescending(x => x.long2).Take(2).ToList();
                if (pairs.Count < 2 || pairs.Sum(x => x.long2) <= most) continue;
                most = pairs.Sum(x => x.long2); ev = e;
                cars = pairs.SelectMany(x => new[] { x.a, x.b }).ToList();
            }
            Check(cars != null, "four cars with long names one event takes", ev?.name);
            if (cars == null) yield break;
            var was = new List<OwnedCar>(S.cars);
            string active = S.activeCar;
            S.cars.Clear(); S.cars.AddRange(cars); S.activeCar = cars[0].id;
            foreach (var (what, place, about, id) in new[] { ("organizer", "event:" + ev.id, PhoneLine.AboutEvent, ev.id), ("shop", "mechanic", "", ""), ("truck", "tow", "", "") })
            {
                yield return Type(Key.P);
                yield return Until(() => Over != null, 2f);
                typeof(LifeHomeScreen).GetMethod("OverDial", Any).Invoke(menu, new object[] { place, about, id });
                yield return Until(() => At(PhoneStep.Talk), 20f);
                Check(At(PhoneStep.Talk), "long names, the " + what + " answers", what == "organizer" ? string.Join(" | ", cars.Select(c => PhoneTalk.CarTold(cars, c))) : null);
                if (Over != null)
                {
                    atSize = size => { string cut = Cut(); Check(cut == "", "long names, the " + what + ": nothing is cut", cut == "" ? size : size + ": " + cut); };
                    yield return Shot("foot_long_" + what, 1920, 1080);
                    yield return Shot("foot_long_" + what + "_43", 1440, 1080);
                    yield return Shot("foot_long_" + what + "_640", 640, 480);
                    atSize = null;
                }
                for (int i = 0; i < 3 && Over != null; i++) yield return Type(Key.Digit0);
                if (PhoneLine.Now != null) PhoneLine.HangUp();
                yield return Until(() => Over == null, 2f);
            }
            S.cars.Clear(); S.cars.AddRange(was); S.activeCar = active;
        }

        Action<string> atSize;

        /// <summary>The words on the call's buttons that do not fit: fewer letters drawn than written, or wider or taller than their button.</summary>
        string Cut()
        {
            var bad = new List<string>();
            var c = new Vector3[4];
            foreach (var b in Over.Body.GetComponentsInChildren<Button>())
            {
                ((RectTransform)b.transform).GetWorldCorners(c);
                float l = c.Min(p => p.x), r = c.Max(p => p.x), lo = c.Min(p => p.y), hi = c.Max(p => p.y), one = (r - l) / Mathf.Max(1f, ((RectTransform)b.transform).rect.width);
                foreach (var t in b.GetComponentsInChildren<Text>())
                {
                    if (!t.isActiveAndEnabled || string.IsNullOrEmpty(t.text)) continue;
                    var g = t.cachedTextGenerator;
                    g.Populate(t.text, t.GetGenerationSettings(t.rectTransform.rect.size));
                    var at = t.rectTransform;
                    float k = 1f / t.pixelsPerUnit;
                    var p0 = at.TransformPoint(new Vector3(g.verts.Count > 0 ? g.verts.Min(v => v.position.x) * k : 0f, g.verts.Count > 0 ? g.verts.Min(v => v.position.y) * k : 0f, 0f));
                    var p1 = at.TransformPoint(new Vector3(g.verts.Count > 0 ? g.verts.Max(v => v.position.x) * k : 0f, g.verts.Count > 0 ? g.verts.Max(v => v.position.y) * k : 0f, 0f));
                    if (g.characterCountVisible < g.characterCount - 1) bad.Add(t.text + " (" + g.characterCountVisible + " of " + (g.characterCount - 1) + " letters)");
                    else if (t.text.Contains("\u2026")) bad.Add(t.text + " (shortened)");
                    else if (p0.x < l - one || p1.x > r + one || p0.y < lo - one || p1.y > hi + one) bad.Add(t.text + " (over the edge of its button)");
                }
            }
            return string.Join("; ", bad);
        }

        // ------------------------------------------------------------------
        //  close to a wall, beside a car
        // ------------------------------------------------------------------

        static bool OfACar(Collider c)
        {
            if (c.GetComponentInParent<CarController>() != null) return true;
            for (var t = c.transform; t != null; t = t.parent) if (t.name.IndexOf("shell", StringComparison.OrdinalIgnoreCase) >= 0 || t.name.IndexOf("OwnedCar", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return Get2(c.transform);
        }
        /// <summary>One of the cars standing in the bays (GarageWorld keeps them to itself).</summary>
        static bool Get2(Transform t)
        {
            var g = FindFirstObjectByType<GarageWorld>();
            if (g == null) return false;
            foreach (var st in (IEnumerable)typeof(GarageWorld).GetField("bayStates", Any).GetValue(g))
            {
                var shell = (Transform)st.GetType().GetField("shell").GetValue(st);
                if (shell != null && t.IsChildOf(shell)) return true;
            }
            return false;
        }

        /// <summary>The nearest place where he can stand right against a wall (or a car): as close as his own body lets him, free, and under a roof.</summary>
        static bool Close(Vector3 from, bool car, out Vector3 at, out Vector3 normal, out string what)
        {
            const int Solid = ~(1 << 2);
            const QueryTriggerInteraction No = QueryTriggerInteraction.Ignore;
            var cc = Walk.GetComponent<CharacterController>();
            float gap = cc.radius + cc.skinWidth + 0.005f, best = float.MaxValue;
            at = normal = Vector3.zero;
            int rays = 0, flat = 0, tall = 0, free = 0, roofed = 0;
            string of = "nothing";
            // a wall: from there outward, at a few heights (the point may be on a bed); a car: from all around toward it
            foreach (float up in car ? new[] { 0.45f, 0.8f } : new[] { 1.1f, 0.6f, 0.1f })
                for (int i = 0; i < 72; i++)
                {
                    float r = car ? 0f : i / 24 * 0.75f;
                    var d = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                    var o = from + Vector3.up * up + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * r;
                    if (car) { o += d * 4f; d = -d; }
                    var hit = Physics.RaycastAll(o, d, car ? 4f : 9f, Solid, No).Where(x => x.collider != cc && (!car || OfACar(x.collider))).OrderBy(x => x.distance).FirstOrDefault();
                    if (hit.collider == null || OfACar(hit.collider) != car || hit.distance + r >= best) continue;
                    rays++;
                    var n = hit.normal; n.y = 0f;
                    if (n.sqrMagnitude < 0.3f) continue;
                    n.Normalize();
                    flat++;
                    // (a car is wider below or above that height: a little further out until he fits)
                    for (float more = 0f; more <= (car ? 0.5f : 0.01f); more += 0.04f)
                    {
                        var p = hit.point + n * (gap + more);
                        var floor = Physics.RaycastAll(new Vector3(p.x, hit.point.y + 0.1f, p.z), Vector3.down, 3f, Solid, No).Where(x => x.collider != cc).OrderBy(x => x.distance).FirstOrDefault();
                        if (floor.collider == null) break;
                        p.y = floor.point.y;
                        // a wall stands there from his knees to over his eyes
                        if (!car && new[] { 0.5f, 1.1f, 1.7f }.Any(h => !Physics.Raycast(p + Vector3.up * h, -n, out var w, gap + 0.1f, Solid, No) || Mathf.Abs(w.distance - gap) > 0.06f)) break;
                        tall++;
                        if (Physics.OverlapCapsule(p + Vector3.up * 0.42f, p + Vector3.up * 1.45f, cc.radius, Solid, No).Any(c => c != cc)) continue;
                        free++;
                        if (!Physics.Raycast(p + Vector3.up * 1.7f, Vector3.up, 8f, Solid, No)) { if (!car) break; }
                        else roofed++;
                        best = hit.distance + r; at = p; normal = n; of = hit.collider.name;
                        break;
                    }
                }
            what = of + " (" + rays + " seen, " + flat + " upright, " + tall + " tall enough, " + free + " free, " + roofed + " under a roof)";
            return best < float.MaxValue;
        }

        IEnumerator Beside(string name, Vector3 from, bool car, Transform within)
        {
            if (!Close(from, car, out var at, out var n, out var what)) { Check(false, name + ": a place to stand against", what); yield break; }
            // the wall at his right hand, where the handset is; then straight in front of him
            foreach (var (view, turn) in new[] { ("right", -55f), ("front", 0f) })
            {
                var look = Quaternion.Euler(0f, turn, 0f) * -n;
                yield return Stand(at, at + look);
                var w = Walk.transform;
                var off = w.position - at; off.y = 0f;
                Check(off.magnitude < 0.12f, name + " " + view + ": he stands against it", what + ", moved " + off.magnitude.ToString("0.00") + " m");
                yield return Type(Key.P);
                yield return Until(() => Over != null, 2f);
                yield return new WaitForSecondsRealtime(0.8f);
                Check(Over != null, name + " " + view + ": the phone is out");
                if (Over == null) continue;
                Check(OverIt(out var above), name + " " + view + ": the game draws it after the world, and nothing lies over it", above);
                yield return Shot("foot_" + name + "_" + view, 1920, 1080);
                if (view == "right")
                {
                    yield return Shot("foot_" + name + "_" + view + "_his", 2572, 1447);
                    yield return Shot("foot_" + name + "_" + view + "_43", 1440, 1080);
                }
                yield return Type(Key.Digit0);
                yield return Until(() => Over == null, 2f);
                Check(Over == null && Walk.enabled, name + " " + view + ": put away, he walks on");
            }
        }

        static Rect OnScreen(RectTransform r)
        {
            var c = new Vector3[4];
            r.GetWorldCorners(c);   // (an overlay canvas: pixels of the window)
            return Rect.MinMaxRect(c.Min(p => p.x), c.Min(p => p.y), c.Max(p => p.x), c.Max(p => p.y));
        }

        /// <summary>As it stands in the game, before any picture is taken: an overlay, and no other overlay with something to see over the handset.</summary>
        bool OverIt(out string above)
        {
            var o = Over;
            var pic = (RawImage)typeof(PhoneOver).GetField("picture", Any).GetValue(o);
            var at = OnScreen(pic.rectTransform);
            var over = new List<string>();
            foreach (var g in FindObjectsByType<Graphic>(FindObjectsSortMode.None))
            {
                var c = g.canvas;
                if (c == null || !g.isActiveAndEnabled || g.canvasRenderer.cull || g.color.a * g.canvasRenderer.GetInheritedAlpha() < 0.01f) continue;
                var top = c.rootCanvas;
                if (!top.enabled || top.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                if (top == o.Canvas ? g == pic || g.depth <= pic.depth : top.sortingOrder < o.Canvas.sortingOrder) continue;
                if (g is Text t && string.IsNullOrEmpty(t.text)) continue;
                if (OnScreen(g.rectTransform).Overlaps(at)) over.Add(top.name + "/" + g.name);
            }
            above = o.Canvas.renderMode + ", order " + o.Canvas.sortingOrder + ", over it: " + (over.Count == 0 ? "nothing" : string.Join(", ", over));
            return o.Canvas.renderMode == RenderMode.ScreenSpaceOverlay && over.Count == 0;
        }

        static readonly float[] Lin = Enumerable.Range(0, 256).Select(i => Mathf.GammaToLinearSpace(i / 255f)).ToArray();

        /// <summary>One camera's picture, now, as the pipeline draws it.</summary>
        static Color32[] Draw(Camera cam, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var target = cam.targetTexture;
            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, req)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); else cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = prev;
            cam.targetTexture = target;
            RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32();
            Destroy(tex);
            return px;
        }

        /// <summary>
        /// What the player sees with the phone (or the canvases named) over it, at this size. The world is drawn first and the menus
        /// after it, over it, as the game draws an overlay: by a camera of their own far from everything, on black and on white, which
        /// gives how much of the world shows through. (A canvas hung before the world's own camera is cut by a wall nearer than it.)
        /// </summary>
        float settle;
        /// <summary>No pictures (a run without the card); and the world as another tool draws it.</summary>
        static bool blind;
        static Func<Camera, int, int, Color32[]> worldPicture;
        IEnumerator Shot(string name, int w, int h, params Canvas[] ui)
        {
            if (blind) { yield return Frames(2); yield break; }
            var sizeWas = MenuKit.ScreenSizeOverride;
            MenuKit.ScreenSizeOverride = new Vector2(w, h);
            var o = Over;
            bool phone = ui.Length == 0 && o != null;
            if (phone) { o.Place(); Call("OverDraw"); ui = new[] { o.Canvas }; }
            yield return new WaitForSecondsRealtime(0.5f);
            var cam = Camera.main;
            var world = worldPicture != null ? worldPicture(cam, w, h) : Draw(cam, w, h);
            var go = new GameObject("PictureUiCamera");
            go.transform.position = new Vector3(0f, -3000f, 0f);
            var own = go.AddComponent<Camera>();
            own.enabled = false; own.clearFlags = CameraClearFlags.SolidColor; own.nearClipPlane = 0.1f; own.farClipPlane = 5f; own.allowHDR = own.allowMSAA = false;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(own);
            data.renderPostProcessing = false; data.renderShadows = false;
            var undo = new List<Action>();
            foreach (var c in ui)
            {
                if (c == null) continue;
                var canvas = c;
                var scaler = c.GetComponent<CanvasScaler>();
                var mode = c.renderMode;
                var modeS = scaler.uiScaleMode;
                float f = scaler.scaleFactor;
                var eye = c.worldCamera; float plane = c.planeDistance; bool lines480 = mode == RenderMode.ScreenSpaceCamera;   // (the driving lines: 480 units tall)
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = own; c.planeDistance = 1f;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = lines480 ? h / 480f : c.name == "PhoneOverCanvas" ? h / MenuKit.DesignHeight : Mathf.Sqrt(w / 1280f * (h / 720f));
                undo.Add(() => { canvas.renderMode = mode; canvas.worldCamera = eye; canvas.planeDistance = plane; scaler.uiScaleMode = modeS; scaler.scaleFactor = f; });
            }
            if (settle > 0f)   // (the instruments lay themselves out for this window first)
            {
                var glass = new RenderTexture(w, h, 24);
                own.targetTexture = glass;
                yield return new WaitForSecondsRealtime(settle);
                yield return Frames(4);
                own.targetTexture = null;
                glass.Release();
            }
            if (o != null) o.RenderNow();
            Color32[] Over2(Color back) { own.backgroundColor = back; own.targetTexture = null; return Draw(own, w, h); }
            var black = Over2(Color.black);
            var white = Over2(Color.white);
            var all = new Color32[world.Length];
            byte Mix(byte b, byte wh, byte under) => (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(Lin[b] + Mathf.Clamp01(Lin[wh] - Lin[b]) * Lin[under]) * 255f), 0, 255);
            for (int i = 0; i < all.Length; i++)
                all[i] = black[i].r == white[i].r && black[i].g == white[i].g && black[i].b == white[i].b ? black[i]
                       : new Color32(Mix(black[i].r, white[i].r, world[i].r), Mix(black[i].g, white[i].g, world[i].g), Mix(black[i].b, white[i].b, world[i].b), 255);
            if (phone && w > 640) Whole(name, o, own, cam, all, world, w, h, Over2);
            if (phone) atSize?.Invoke(w + "x" + h);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            for (int i = 0; i < all.Length; i++) all[i].a = 255;
            tex.SetPixels32(all);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(PhoneFootPlayCheck.Shots, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            foreach (var u in undo) u();
            Destroy(go);
            MenuKit.ScreenSizeOverride = sizeWas;
            if (o != null && o.Up) { o.Place(); Call("OverDraw"); }
            yield return Frames(3);
            PhoneFootPlayCheck.log.AppendLine("  picture " + name + ".png");
        }

        /// <summary>
        /// THE WHOLE HANDSET: every pixel of it as its own camera drew it must be there again in the finished picture. Its outline comes
        /// from the handset alone (no words, no dark), its size from the handset's own picture, so that an edge of the window, a panel or
        /// anything else over it is missed pixels. For comparison: whether a canvas hung 5 cm behind the near plane of the world's
        /// camera, as this check took its pictures first, would stand behind the nearest thing here.
        /// </summary>
        void Whole(string name, PhoneOver o, Camera own, Camera cam, Color32[] all, Color32[] world, int w, int h, Func<Color, Color32[]> draw)
        {
            var pic = (RawImage)typeof(PhoneOver).GetField("picture", Any).GetValue(o);
            var dim = (Image)typeof(PhoneOver).GetField("dim", Any).GetValue(o);
            var rt = (RenderTexture)typeof(PhoneOver).GetField("rt", Any).GetValue(o);
            var words = o.Body.gameObject.AddComponent<CanvasGroup>();
            words.alpha = 0f; dim.enabled = false;
            var b = draw(Color.black);
            var wh = draw(Color.white);
            words.alpha = 1f; DestroyImmediate(words); dim.enabled = true;
            // its own picture: how much of it is handset, and none of it at the edge
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = prev;
            var mine = tex.GetPixels32();
            int rw = rt.width, rh = rt.height, solid = 0, edge = 0, l = rw, r = -1, lo = rh, hi = -1;
            Destroy(tex);
            for (int i = 0; i < mine.Length; i++)
            {
                if (mine[i].a < 250) continue;
                solid++;
                int x = i % rw, y = i / rw;
                if (x == 0 || y == 0 || x == rw - 1 || y == rh - 1) edge++;
                l = Mathf.Min(l, x); r = Mathf.Max(r, x); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
            }
            float scale = h / MenuKit.DesignHeight;
            float want = (float)solid / mine.Length * pic.rectTransform.rect.width * pic.rectTransform.rect.height * scale * scale;
            int there = 0, seen = 0, sl = w, sr = -1, slo = h, shi = -1;
            for (int i = 0; i < b.Length; i++)
            {
                if (Mathf.Abs(b[i].r - wh[i].r) + Mathf.Abs(b[i].g - wh[i].g) + Mathf.Abs(b[i].b - wh[i].b) > 6) continue;
                there++;
                if (Mathf.Abs(b[i].r - all[i].r) + Mathf.Abs(b[i].g - all[i].g) + Mathf.Abs(b[i].b - all[i].b) > 8) continue;
                seen++;
                sl = Mathf.Min(sl, i % w); sr = Mathf.Max(sr, i % w); slo = Mathf.Min(slo, i / w); shi = Mathf.Max(shi, i / w);
            }
            // (2 of 100 are its soft outline: there it is half handset, half what stands behind it)
            float part = want > 0f ? seen / want : 0f, clear = there > 0 ? (float)seen / there : 0f;
            // from edge to edge as tall and as wide as it was drawn
            float px = pic.rectTransform.rect.width * scale / rw, py = pic.rectTransform.rect.height * scale / rh;
            bool full = Mathf.Abs((r - l + 1) * px - (sr - sl + 1)) <= 3f && Mathf.Abs((hi - lo + 1) * py - (shi - slo + 1)) <= 3f;
            // and whether the world's camera looks through the wall he stands at: what it sees nearest, at the edges of the picture
            float near = float.MaxValue;
            float aspectWas = cam.aspect;
            cam.aspect = (float)w / h;
            for (int y = 0; y <= 4; y++) for (int x = 0; x <= 8; x++)
            {
                var dir = cam.ViewportPointToRay(new Vector3(x / 8f, y / 4f, 0f)).direction;
                if (Physics.Raycast(cam.transform.position, dir, out var hit, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore) && !(hit.collider is CharacterController)) near = Mathf.Min(near, hit.distance * Vector3.Dot(dir, cam.transform.forward));
            }
            cam.aspect = aspectWas;
            Check(clear > 0.998f && part > 0.97f && part < 1.02f && full && edge == 0, name + ": the handset is whole", (clear * 100f).ToString("0.0") + " % of it to be seen at " + w + "x" + h + ", " + (sr - sl + 1) + " x " + (shi - slo + 1) + " pixels of " + ((r - l + 1) * px).ToString("0") + " x " + ((hi - lo + 1) * py).ToString("0") + ", area " + (part * 100f).ToString("0.0") + " %, " + edge + " pixels at its own picture's edge; nearest thing " + (near < 100f ? near.ToString("0.00") : "over 5") + " m, the camera begins at " + cam.nearClipPlane.ToString("0.00") + " m" + (near < cam.nearClipPlane + 0.05f ? " (a canvas hung before it at " + (cam.nearClipPlane + 0.05f).ToString("0.00") + " m would be cut here)" : "") + (near < cam.nearClipPlane ? " HE SEES THROUGH IT" : ""));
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
