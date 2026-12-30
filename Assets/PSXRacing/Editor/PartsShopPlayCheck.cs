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
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PARTS SHOP AND THE TUNING PAGE, played in the running game, headless and silent
    /// (the HomePcPlayCheck pattern): a pointer (what the ray hits gets the click: a mouse or a
    /// finger) and a virtual pad, from the car's own page.
    ///
    ///   A. BUY A PART, DO IT YOURSELF: the brakes, pads + fluid: the money, the job, the car stays home.
    ///   B. BUY A PART AT THE SHOP: the tires: the price, the car is gone; nothing else can be ordered.
    ///   C. THE JOBS END: both parts are on the car; the tiles and the tuning page know it.
    ///   D. A ONE-OFF PART with the pad (sway bars); no money, no skill; engine back to stock asks twice.
    ///   E. TUNING with the pad: a nudge, the live numbers, CANCEL, OK, DEFAULT; saved; it reaches the car.
    ///   F. A LOCKED SETTING goes to the part that opens it; BACK; the counter's door and the bench's.
    ///
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PartsShopPlayCheck.Run   (no -quit)
    ///   -> PSXRacing_partsshop_play_check.txt
    /// </summary>
    public static class PartsShopPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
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
            PcModel.On = false;
            LifeSimManager.UseScratchSave("partscheck");   // never the career of an editor open on this PC
            LifeSimManager.StartNewGame("Parts Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.money = 40000;
            S.health = 100f;
            S.mechSkill = 80f;
            var spec = CarCatalog.Get("honda_civic_sir_ii__eg___91");
            var car = CarMarket.MakeOwnedCar(S, spec, 85, 60000f, spec.price);
            car.faults.Clear();
            car.fuel = 95f;
            S.activeCar = car.id;
            S.jobFrom = Duty.Ord(400, 0);   // no shifts owed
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
            new GameObject("PartsShopCheckRunner").AddComponent<PartsShopCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "PARTS SHOP AND TUNING PAGE: ALL PLAYED (PAD AND POINTER)." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_partsshop_play_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class PartsShopCheckRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        static void Check(bool ok, string what, object got = null) => PartsShopPlayCheck.Check(ok, what, got);
        static void Section(string s) => PartsShopPlayCheck.log.AppendLine("--- " + s);
        static LifeState S => LifeSimManager.State;
        static OwnedCar Car => S.ActiveCar;
        Gamepad pad;
        LifeHomeScreen screen;
        float hardStop;
        string hit;

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        T Get<T>(string name) => (T)typeof(LifeHomeScreen).GetField(name, Any).GetValue(screen);
        void Set(string name, object v) => typeof(LifeHomeScreen).GetField(name, Any).SetValue(screen, v);
        string Tab => Get<string>("tab");
        void SetTab(string t) { Set("tab", t); typeof(LifeHomeScreen).GetMethod("Rebuild", Any).Invoke(screen, null); }

        static string Sel()
        {
            var es = EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            return go != null ? go.name : "";
        }

        static GameObject Find(string name)
        {
            foreach (var t in FindObjectsByType<RectTransform>()) if (t.gameObject.activeInHierarchy && t.gameObject.name == name) return t.gameObject;
            return null;
        }

        static bool Has(string part) => FindObjectsByType<Text>().Any(t => t.isActiveAndEnabled && t.text != null && t.text.Contains(part));
        static bool Live(string name) { var g = Find(name); var b = g != null ? g.GetComponent<Button>() : null; return b != null && b.interactable; }

        IEnumerator Press(GamepadButton b)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b));
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(3);
        }

        /// <summary>Walk the cursor to a control as a player would, by looking where it is: the presses are counted.</summary>
        IEnumerator PadTo(string name, Action<int> done)
        {
            int presses = 0;
            for (; presses < 40 && Sel() != name; presses++)
            {
                var es = EventSystem.current;
                var at = es.currentSelectedGameObject != null ? es.currentSelectedGameObject.GetComponent<RectTransform>() : null;
                var to = Find(name);
                if (at == null || to == null) break;
                Vector2 d = Px((RectTransform)to.transform).center - Px(at).center;
                bool side = Mathf.Abs(d.x) > Mathf.Abs(d.y) * 1.5f;
                var a = side ? (d.x > 0f ? GamepadButton.DpadRight : GamepadButton.DpadLeft) : (d.y > 0f ? GamepadButton.DpadUp : GamepadButton.DpadDown);
                var b = side ? (d.y > 0f ? GamepadButton.DpadUp : GamepadButton.DpadDown) : (d.x > 0f ? GamepadButton.DpadRight : GamepadButton.DpadLeft);
                string was = Sel();
                yield return Press(a);
                if (Sel() == was) { yield return Press(b); presses++; }
            }
            done(Sel() == name ? presses : -1);
        }

        static Rect Px(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(null, c[0]), b = RectTransformUtility.WorldToScreenPoint(null, c[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        /// <summary>A pointer at the control's own middle: whatever the ray hits first gets the click.</summary>
        IEnumerator Click(string name)
        {
            var go = Find(name);
            Check(go != null, name + " is on the page");
            if (go == null) yield break;
            Canvas.ForceUpdateCanvases();
            var es = EventSystem.current;
            var ped = new PointerEventData(es) { position = Px((RectTransform)go.transform).center, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            es.RaycastAll(ped, hits);
            hit = hits.Count > 0 ? hits[0].gameObject.name : "nothing";
            var h = hits.Count > 0 ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) : null;
            bool on = h == go;
            if (h != null) ExecuteEvents.Execute(h, ped, ExecuteEvents.pointerClickHandler);
            yield return Frames(5);
            Check(on, "a click on " + name, on ? null : hit);
        }

        /// <summary>The name of the button on screen whose text contains this, or null.</summary>
        static string Named(string part)
        {
            var b = FindObjectsByType<Button>().FirstOrDefault(x => x.isActiveAndEnabled && x.GetComponentsInChildren<Text>().Any(t => t.text != null && t.text.Contains(part)));
            return b != null ? b.name : null;
        }

        void Page(string what)
        {
            Canvas.ForceUpdateCanvases();
            var off = new List<string>();
            var screenPx = new Rect(0f, 0f, Screen.width, Screen.height);
            foreach (var s in FindObjectsByType<Selectable>())
            {
                if (s == null || !s.isActiveAndEnabled || !s.IsInteractable()) continue;
                var r = Px((RectTransform)s.transform);
                if (r.xMin < screenPx.xMin - 2f || r.xMax > screenPx.xMax + 2f || r.yMin < screenPx.yMin - 2f || r.yMax > screenPx.yMax + 2f) off.Add(s.name);
            }
            Check(off.Count == 0 && Find("Btn_pager_next") == null, what + ": one screen, no pager, every control on it", off.Count == 0 ? null : string.Join(", ", off.ToArray()));
        }

        void Update()
        {
            if (hardStop > 0f && Time.realtimeSinceStartup > hardStop) { Check(false, "the check finished inside its five minutes"); Done(); }
        }

        PendingPart Job(Upgrades.Kind k) => PartShop.PendingOf(S, Car, CarCatalog.Get(Car.specId), PartShop.Find(k == Upgrades.Kind.Brakes ? "brakes" : k == Upgrades.Kind.Tires ? "tires" : "suspension"));

        IEnumerator Start()
        {
            hardStop = Time.realtimeSinceStartup + 300f;
            yield return Frames(30);
            screen = FindFirstObjectByType<LifeHomeScreen>();
            Check(screen != null, "the home screen is up");
            if (screen == null) { Done(); yield break; }
            pad = InputSystem.AddDevice<Gamepad>();
            yield return Frames(5);
            var spec = CarCatalog.Get(Car.specId);
            int n = -2;

            // ================= A. do it yourself =================
            Section("A. brakes, stage 1, fitted by yourself (a pointer)");
            Set("garageCarId", Car.id);
            SetTab("carmenu");
            yield return Frames(5);
            yield return Click("Btn_PARTS + TUNING");
            Check(Tab == "tune", "the car's page: PARTS + TUNING opens the shop", Tab);
            Page("the shop");
            Check(Has("STOCK") && Find("Btn_BRAKES") != null && Find("Btn_ADVANCED TUNING") != null && Find("Btn_REPAIRS") != null, "tiles for the groups, and the two doors");
            yield return Click("Btn_BRAKES");
            Check(Tab == "partline" && Get<string>("partLine") == "brakes", "a group with one part goes straight to it", Tab);
            Page("the part");
            yield return Click("Btn_stage3");
            Check(Get<int>("partStage") == 3 && Has("STAGES 1 TO 3") && Live("Btn_BUY") && Live("Btn_toorder"), "a later stage: all three at once, or on the work order");
            yield return Click("Btn_stage1");
            yield return Click("Btn_way_diy");
            int money = S.money;
            var plan = Upgrades.NextStagePlan(S, Car, spec, Upgrades.Kind.Brakes);
            yield return Click("Btn_BUY");
            var job = Job(Upgrades.Kind.Brakes);
            Check(S.money == money - plan.diyPrice, "it cost the do-it-yourself price", money + " > " + S.money + ", price " + plan.diyPrice);
            Check(job != null && job.upgradeStage == 1 && job.venue == CarWhere.VenueDiy && !CarWhere.Away(S, Car), "the job is on at home, the car is on the drive");
            Check(Upgrades.GetStage(Car, Upgrades.Kind.Brakes) == 0 && Has("ON ITS WAY") && !Live("Btn_BUY"), "not on the car yet: the page says ON ITS WAY, and cannot sell it twice");
            yield return Press(GamepadButton.East);
            Check(Tab == "tune" && Has("READY"), "B: the shop, the tile says when it is ready", Tab);

            // ================= B. the shop =================
            Section("B. tires, stage 1, left at the shop (a pointer)");
            yield return Click("Btn_TIRES");
            yield return Click("Btn_way_shop");
            money = S.money;
            plan = Upgrades.NextStagePlan(S, Car, spec, Upgrades.Kind.Tires);
            yield return Click("Btn_BUY");
            job = Job(Upgrades.Kind.Tires);
            Check(S.money == money - plan.shopPrice && plan.shopPrice > plan.diyPrice, "it cost the shop's price", money + " > " + S.money + ", price " + plan.shopPrice);
            Check(job != null && job.venue == CarWhere.VenueMechanic && CarWhere.Away(S, Car), "the shop has the car", CarWhere.WhereName(S, Car));
            yield return Press(GamepadButton.East);
            yield return Click("Btn_WEIGHT");
            Check(Has("CAR IS AT") && Live("Btn_BUY") && Has("BOOK THE SHOP"), "a car that is away: more work only where it stands, and the page says where");
            yield return Press(GamepadButton.East);

            // ================= C. the jobs end =================
            Section("C. the jobs end");
            S.day = S.pendingParts.Max(p => p.readyDay) + 1;
            typeof(LifeRules).GetMethod("TickPendingParts", Any).Invoke(null, new object[] { S });
            LifeSimManager.Save();
            Check(Upgrades.GetStage(Car, Upgrades.Kind.Brakes) == 1 && Upgrades.GetStage(Car, Upgrades.Kind.Tires) == 1 && CarWhere.WaitingAt(S, Car), "both are on the car, and it waits at the shop");
            SetTab("tune");
            yield return Frames(5);
            if (Tab == "popup")   // (the shop calls about it: the machine gets it, and the page is there)
            {
                yield return Press(GamepadButton.East);
                Check(Tab == "tune", "the phone rings over the page; B: the machine gets it", Tab);
            }
            Check(Has("READY FOR PICKUP"), "the shop page says where the car is and that it is ready");
            // The way back, as the player does it: the PHONE tab at home, the cab, the counter, DRIVE IT HOME.
            SetTab("main");
            yield return Frames(5);
            yield return Click(Named("PHONE"));
            Check(Tab == "phone", "the PHONE tab opens the phone", Tab);
            for (int i = 0; i < 3 && Find("Btn_phone_taxi") == null && Find("Btn_phone_more") != null; i++) yield return Click("Btn_phone_more");
            yield return Click("Btn_phone_taxi");
            string ride = Named("TO " + CarWhere.MechanicName);
            Check(ride != null, "the cab company drives to the shop that has the car", CarWhere.MechanicName);
            money = S.money;
            yield return Click(ride);
            Check(Tab == "service" && Get<string>("garageCarId") == Car.id && S.money == money - HomeCalls.TaxiReturnFare, "the cab: at the counter, the fare paid", Tab + ", " + (money - S.money) + " paid");
            Page("the counter");
            Check(Has("DRIVE IT HOME") && Live("Btn_counter_collect"), "the counter: READY FOR PICKUP - DRIVE IT HOME");
            money = S.money;
            yield return Click("Btn_counter_collect");
            Check(!CarWhere.Away(S, Car) && S.activeCar == Car.id && Tab == "garage", "a press on it: the car is home and is the one he drives", Tab + ", " + CarWhere.PlaceOf(S, Car));
            string cannot = LifeRules.DriveRefusal(S, Car);
            Check(cannot == null && CarWhere.Available(S, Car), "it can be driven", cannot);
            Check(S.money == money, "nothing more to pay at the pick-up: the part was paid once, when it was ordered", money + " > " + S.money);
            var home = LifeSimManager.Reload().FindCar(Car.id);
            Check(home != null && !CarWhere.Away(S, home) && S.activeCar == home.id && Upgrades.GetStage(home, Upgrades.Kind.Tires) == 1 && Upgrades.GetStage(home, Upgrades.Kind.Brakes) == 1 && S.money == money,
                  "the saved game: home, the tires and the brakes on it, the same money", home != null ? "tires " + Upgrades.GetStage(home, Upgrades.Kind.Tires) + ", brakes " + Upgrades.GetStage(home, Upgrades.Kind.Brakes) + ", " + S.money : "no car");
            Set("garageCarId", Car.id);
            SetTab("carmenu");
            yield return Frames(5);
            yield return Click("Btn_PARTS + TUNING");
            Check(Has("PADS + FLUID") && Has("SPORT TIRES"), "the tiles name what is fitted");

            // ================= D. one-off parts, refusals, revert =================
            Section("D. sway bars with the pad; no money; no skill; engine back to stock");
            yield return PadTo("Btn_SUSPENSION", v => n = v);
            Check(n >= 0, "the pad reaches SUSPENSION", n + " presses, on " + Sel());
            yield return Press(GamepadButton.South);
            Check(Tab == "partgroup", "a group with more than one part: its list", Tab);
            Page("the group");
            yield return PadTo("Btn_part_sway_bars", v => n = v);
            yield return Press(GamepadButton.South);
            Check(n >= 0 && Tab == "partline" && Get<string>("partLine") == "sway_bars", "the pad opens SWAY BARS", n + " presses");
            yield return PadTo("Btn_BUY", v => n = v);
            money = S.money;
            yield return Press(GamepadButton.South);
            yield return Frames(3);
            Check(n >= 0 && Car.swayBars && S.money < money, "A on BUY: on the car today", (money - S.money) + " paid");
            Check(Find("Btn_setitup") != null, "and the way to its settings is there");
            yield return Press(GamepadButton.East);
            Check(Tab == "partgroup", "B: the group", Tab);
            yield return Press(GamepadButton.East);
            Check(Tab == "tune", "B: the shop", Tab);
            int keep = S.money; float skill = S.mechSkill;
            S.money = 12;
            yield return Click("Btn_WEIGHT");
            Check(!Live("Btn_BUY") && Has("SHORT"), "no money: the button is dead and says how much is missing");
            S.money = keep; S.mechSkill = 1f;
            SetTab("partline");
            yield return Frames(5);
            Check(Has("NEEDS SKILL") && Get<int>("partHow") == -1 && Live("Btn_BUY") && Has("BOOK THE SHOP"), "no skill: says which, and the page offers the shop");
            S.mechSkill = skill;
            Upgrades.SetStage(Car, Upgrades.Kind.Power, 1);
            Set("partLine", "engine_na"); Set("partStage", 1);
            SetTab("partline");
            yield return Frames(5);
            money = S.money;
            yield return Click("Btn_REVERT");
            Check(Upgrades.GetStage(Car, Upgrades.Kind.Power) == 1 && S.money == money, "ENGINE BACK TO STOCK: the first press only asks");
            yield return Click("Btn_REVERT");
            Check(Upgrades.GetStage(Car, Upgrades.Kind.Power) == 0 && S.money > money, "the second does it, and pays half", "+" + (S.money - money));

            // ================= E. tuning =================
            Section("E. the tuning page with the pad: brake pressure");
            SetTab("tune");
            yield return Frames(5);
            yield return PadTo("Btn_ADVANCED TUNING", v => n = v);
            yield return Press(GamepadButton.South);
            Check(n >= 0 && Tab == "setup", "the pad opens ADVANCED TUNING", n + " presses, on " + Tab);
            yield return Click("Btn_setuppage0");
            Page("the tuning page");
            var facts = FindObjectsByType<Text>().Where(t => t.isActiveAndEnabled).ToDictionary(t => t.GetEntityId(), t => t.text);
            yield return PadTo("Btn_tune_BrakePressure_dec", v => n = v);
            Check(n >= 0, "the pad reaches BRAKE PRESSURE, less", n + " presses, on " + Sel());
            Check(Has("BRAKE PRESSURE    -"), "the foot explains the setting under the cursor");
            yield return Press(GamepadButton.South);
            yield return Press(GamepadButton.South);
            float v0 = CarSetupGate.SetupOf(Car).brakePressure;
            Check(Mathf.Abs(v0 + 0.2f) < 1e-3f && Sel() == "Btn_tune_BrakePressure_dec", "two presses: two steps, and the cursor stays", v0);
            int moved = FindObjectsByType<Text>().Count(t => t.isActiveAndEnabled && facts.TryGetValue(t.GetEntityId(), out var was) && was != t.text);
            Check(moved >= 2 && Has("was "), "the value and the car's number (STOPS AT, with what it was) changed at once", moved + " texts");
            yield return PadTo("Btn_tune_CANCEL", v => n = v);
            yield return Press(GamepadButton.South);
            Check(n >= 0 && Tab == "tune" && CarSetupGate.SetupOf(Car).brakePressure == 0f, "CANCEL: as it was, and out", CarSetupGate.SetupOf(Car).brakePressure);
            yield return Click("Btn_ADVANCED TUNING");
            yield return Click("Btn_tune_BrakePressure_inc");
            Check(CarSetupGate.SetupOf(Car).brakePressure == 0f, "full pressure is the factory's: more does nothing and stores nothing", CarSetupGate.SetupOf(Car).brakePressure);
            for (int i = 0; i < 3; i++) yield return Click("Btn_tune_BrakePressure_dec");
            yield return Click("Btn_setuppage2");
            for (int i = 0; i < 2; i++) yield return Click("Btn_tune_ArbFront_inc");
            yield return Click("Btn_tune_OK");
            string id = Car.id;
            var back = LifeSimManager.Reload().FindCar(id);
            Check(Tab == "tune" && back != null && Mathf.Abs(back.setup.brakePressure + 0.3f) < 1e-3f && Mathf.Abs(back.setup.arbFront - 0.2f) < 1e-3f,
                  "OK: kept, over two pages, and in the save", back != null ? back.setup.brakePressure + " / " + back.setup.arbFront : "no car");

            // ... and on the car that races
            LifeHomeScreen.FillCarRequestFor(S, Car);
            Check(RaceHandoff.Setup != null && Mathf.Abs(RaceHandoff.Setup.brakePressure + 0.3f) < 1e-3f, "the race's request carries it");
            var stock = Bench(spec, null); var tuned = Bench(spec, RaceHandoff.Setup);
            Check(tuned.brakeDemandG < stock.brakeDemandG * 0.99f && tuned.antiRollFront > stock.antiRollFront * 1.01f && tuned.antiRollRear == stock.antiRollRear,
                  "the car in the race brakes softer and is stiffer in front",
                  stock.brakeDemandG.ToString("0.000") + " > " + tuned.brakeDemandG.ToString("0.000") + " g, " + stock.antiRollFront.ToString("0") + " > " + tuned.antiRollFront.ToString("0") + " N/m");
            Destroy(stock.gameObject); Destroy(tuned.gameObject);

            SetTab("tune");
            yield return Frames(5);
            yield return Click("Btn_ADVANCED TUNING");
            yield return Click("Btn_setuppage0");
            yield return Click("Btn_tune_DEFAULT");
            Check(CarSetupGate.SetupOf(Car).brakePressure == 0f && Mathf.Abs(CarSetupGate.SetupOf(Car).arbFront - 0.2f) < 1e-3f, "DEFAULT: this page at the factory's, the others as they were");

            // ================= F. the locks and the doors =================
            Section("F. a locked setting leads to its part; the counter's door; the bench's; repairs");
            yield return Click("Btn_setuppage2");
            Check(Find("Btn_tune_SpringFront_locked") != null && Has("NEEDS"), "springs: there, greyed, with the part that opens them");
            yield return Click("Btn_tune_SpringFront_locked");
            Check(Tab == "partline" && Get<string>("partLine") == "suspension", "a press goes to that part in the shop", Get<string>("partLine") + " " + Get<int>("partStage"));
            for (int p = 0; p < 6; p++)
            {
                SetTab("setup");
                yield return Frames(3);
                yield return Click("Btn_setuppage" + p);
                Page("tuning, system " + (p + 1));
            }
            SetTab("tune");
            yield return Frames(3);
            yield return Click("Btn_REPAIRS");
            Check(Tab == "repairs" && Live("Btn_INSPECT"), "REPAIRS: nothing known, so the way to find out", Tab);
            yield return Press(GamepadButton.East);
            Check(Tab == "tune", "B: the shop", Tab);
            SetTab("service");
            yield return Frames(5);
            if (Find("Btn_parts_door") != null)
            {
                yield return Click("Btn_parts_door");
                Check(Tab == "tune", "the counter's door to the shop", Tab);
                yield return Press(GamepadButton.East);
                Check(Tab == "service", "B: the counter again", Tab);
            }
            else Check(false, "the counter has a door to the parts shop");
            Inspection.Enter(S, Car);
            Set("inspectCarId", Car.id);
            SetTab("inspect");
            yield return Frames(5);
            yield return Click("Btn_PARTS + TUNING");
            Check(Tab == "tune", "the bench's door to the shop", Tab);
            yield return Press(GamepadButton.East);
            Check(Tab == "inspect", "B: the bench again", Tab);
            Done();
        }

        static MethodInfo Next()
        {
            string c = Environment.GetEnvironmentVariable("PSX_PARTS_THEN");
            return string.IsNullOrEmpty(c) ? null : typeof(PartsShopPlayCheck).Assembly.GetType("PSXRacing.EditorTools." + c)?.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        }

        static void ThenNext(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= ThenNext;
            Next().Invoke(null, null);
        }

        static CarController Bench(CarSpec spec, CarSetup setup)
        {
            var go = new GameObject("PartsCheckCar");
            go.SetActive(false);
            go.AddComponent<Rigidbody>().isKinematic = true;
            var car = go.AddComponent<CarController>();
            typeof(CarController).GetMethod("Awake", Any)?.Invoke(car, null);
            car.SetSetup(setup);
            car.ApplySpec(spec, Upgrades.StagesOf(Car));
            return car;
        }

        void Done()
        {
            hardStop = 0f;
            if (pad != null) { try { InputSystem.RemoveDevice(pad); } catch { } }
            PartsShopPlayCheck.Finish();
            // PSX_PARTS_THEN=<class>: another play check of these tools in the same start (it ends the editor itself).
            if (Next() != null)
            {
                EditorApplication.playModeStateChanged += ThenNext;
                EditorApplication.ExitPlaymode();
                return;
            }
            EditorApplication.Exit(PartsShopPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
