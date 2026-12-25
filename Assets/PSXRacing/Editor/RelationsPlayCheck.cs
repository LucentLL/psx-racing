using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND RELATIONS, PLAYED (2026-12-13): a shift at Tony's with an order
    /// for a business - delivered well, then late, then damaged - and the
    /// standing, the yard's price and the map's marker following; a business
    /// served at an address; a special delivery failed (nothing revealed) and
    /// one made (the hidden shop on the map and the phone); the LAB row off.
    ///
    ///   Unity -batchmode -psx-mute -projectPath &lt;sandbox&gt; -executeMethod
    ///         PSXRacing.EditorTools.RelationsPlayCheck.Run   (no -quit, NOT -nographics)
    ///   -> PSXRacing_relations_play_check.txt, Screenshots/RelationsPlay
    ///
    /// The counter's PICK UP and the door's DELIVER are the game's own foot
    /// targets, and the grading, the pay-out and the standing are the game's
    /// own calls. PLACED, and said so in the log: the walker is stood at the
    /// shop and at each door (the drive there is TownHomePlayCheck's, not
    /// repeated here), a late run is the run's own clock set past its par, a
    /// damaged one is the order's own condition set to half, and the order's
    /// kind is forced the way the debug row forces it.
    /// </summary>
    public static class RelationsPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;
        internal static string Root => Path.GetDirectoryName(Application.dataPath);
        internal static string ShotDir => Path.Combine(Root, "Screenshots", "RelationsPlay");

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || !File.Exists(scenes[0].path) || TrackCatalog.TownSceneIndex <= 0)
            {
                Check(false, "the LifeHome and Town scenes are built");
                Finish();
                EditorApplication.Exit(1);
                return;
            }
            Directory.CreateDirectory(ShotDir);
            foreach (var f in Directory.GetFiles(ShotDir, "*.png")) File.Delete(f);

            HomeMenu.On = true;
            PhoneLine.On = false;   // (this check walks the PHONE page; a call over the page has PhoneOverPlayCheck)
            PcWindows.On = false;   // (this check walks the computer of one page at a time; the desk with windows has DeskPlayCheck)
            PcModel.On = false;   // (round PCMODEL-1215) the computer filling the window: this check's pointer speaks the window's pixels
            Relations.On = true;
            LifeHomeScreen.PcOnline = true;
            LifeSimManager.StartNewGame("Relations Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.money = 2000;
            S.health = 100f;
            var spec = CarCatalog.All.FirstOrDefault(c => !c.IsRaceCar && !c.IsRallyCar &&
                                                          CarShell.DefFor(c) != null && c.price < 20000);
            Check(spec != null, "a road car for the career", spec != null ? spec.name : "none");
            if (spec != null)
            {
                var car = CarMarket.MakeOwnedCar(S, spec, 92, 3000f, spec.price);
                car.fuel = 95f;
                S.activeCar = car.id;
            }
            Junkyard.RefreshStock(S);
            bool found = false;
            int day0 = S.day;
            for (int d = day0; d < day0 + 14 && !found; d++)
                for (int sl = 0; sl < LifeRules.SlotCount && !found; sl++)
                {
                    S.day = d;
                    S.slotIndex = sl;
                    if (WorkSchedule.CanClockOn(S)) found = true;
                }
            Check(found, "a block with a shift to take", LifeRules.DateLabel(S.day) + " " +
                  LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0, LifeRules.SlotCount - 1)]);
            Duty.lastNotice = null;
            Places.lastHeard = null;
            LifeSimManager.Save();

            RaceHandoff.ClearAll();
            EditorSceneManager.OpenScene(scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update += Watchdog;
            EditorApplication.EnterPlaymode();
        }

        static double startedAt;
        const double TimeoutS = 900;

        static void Watchdog()
        {
            if (EditorApplication.timeSinceStartup - startedAt < TimeoutS) return;
            EditorApplication.update -= Watchdog;
            Check(false, "the check finished inside " + TimeoutS + " s (it stopped part-way: see the editor log)");
            Finish();
            EditorApplication.Exit(1);
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("RelationsCheckRunner").AddComponent<RelationsCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Line(string s) => log.AppendLine(s);

        internal static void Finish()
        {
            log.AppendLine(failures == 0
                ? "RELATIONS: BUSINESS ORDERS, THE STANDING, THE PRICE, THE MAP, SPECIAL DELIVERIES, THE SWITCH - ALL PLAYED."
                : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Root, "PSXRacing_relations_play_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class RelationsCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => RelationsPlayCheck.Check(ok, what, got);
        static void Line(string s) => RelationsPlayCheck.Line(s);
        static LifeState S => LifeSimManager.State;
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static readonly (string name, int w, int h)[] Sizes =
        {
            ("phone_wide", 1998, 891), ("landscape_16x9", 1280, 720), ("tablet_4x3", 1024, 768), ("owner_2000x1077", 2000, 1077),
        };

        TownWorld world;
        LifeHomeScreen screen;

        void Awake() { DontDestroyOnLoad(gameObject); }

        IEnumerator WaitScene(int idx, float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetActiveScene().buildIndex != idx && Time.realtimeSinceStartup - t0 < seconds)
                yield return null;
            for (int i = 0; i < 20; i++) yield return null;
        }

        static IEnumerator Seconds(float s)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < s) yield return null;
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static GameObject Find(string name)
        {
            foreach (var t in Object.FindObjectsByType<RectTransform>())
                if (t.gameObject.activeInHierarchy && t.gameObject.name == name) return t.gameObject;
            return null;
        }

        static Text TextWith(System.Func<string, bool> test) =>
            Object.FindObjectsByType<Text>().FirstOrDefault(t => t.isActiveAndEnabled && t.text != null && test(t.text));

        static Button FindButton(Component under, string label)
        {
            if (under == null) return null;
            foreach (var bt in under.GetComponentsInChildren<Button>())
            {
                var t = bt.GetComponentInChildren<Text>();
                if (t != null && t.text == label) return bt;
            }
            return null;
        }

        void SetField(string name, object v) => typeof(LifeHomeScreen).GetField(name, Any)?.SetValue(screen, v);

        /// <summary>
        /// F. ROUND MENU-OPEN (2026-12-13): THE NIGHT SHIFT (known since section
        /// C) as a destination - the departure screen's row, the door in town at
        /// its deliveries' address, the walker's prompt, its counter with the car
        /// outside, the way back out - and the insurer's cover on the pause
        /// menu's fuel and tow rows, pressed on a real drive.
        /// </summary>
        static string Hy(string s) => (s ?? "").Replace("\u2014", "-");

        IEnumerator MenuOpenRoad()
        {
            Line("--- F1. menu-open: THE NIGHT SHIFT as a destination");
            string ns = Relations.NightShiftId;
            var night = Places.ById(ns);
            HomeMenu.On = true;
            Relations.On = true;
            TownReturn.Clear();
            HomeCalls.TaxiVisitOrd = -1;
            var car = S.ActiveCar;
            if (car == null || night == null || !Places.IsKnown(S, ns)) { Check(false, "a car, and THE NIGHT SHIFT known (section C)"); yield break; }
            car.standAt = "";
            car.fuel = 90f;
            car.insCover = Insurance.Full;
            S.roadsideMonth = 0;
            S.roadsideUsed = 0;
            S.money = Mathf.Max(S.money, 3000);
            Relations.DriveDest = "";

            var dgo = new GameObject("DepartCheck");
            var depart = dgo.AddComponent<DepartScreen>();
            typeof(DepartScreen).GetMethod("Build", Any).Invoke(depart, null);
            yield return Frames(4);
            var row = Find("Btn_depart_" + ns);
            Check(row != null && row.GetComponent<Button>() != null && row.GetComponent<Button>().interactable && Find("Btn_depart_" + Relations.SprayId) == null,
                  "the departure screen lists THE NIGHT SHIFT (known); UNIT 9 SPRAY (not known) is not on it");
            var dcanvas = dgo.GetComponentInChildren<Canvas>();
            if (dcanvas != null)
                foreach (var size in Sizes)
                    Shot("depart_hidden_" + size.name, size.w, size.h, dcanvas, (c, w, h) =>
                    {
                        // The row this round changed: its buttons and the line under them (the rest of the screen is as it was).
                        var rowText = row != null ? row.GetComponentInChildren<Text>() : null;
                        var townText = TextWith(t => t == "IN TOWN");
                        var blurb = TextWith(t => t.Contains("door with no sign"));
                        if (rowText != null) CheckText(c, rowText, w, h, "WHERE TO? - the hidden shop button at " + size.name);
                        if (townText != null) CheckText(c, townText, w, h, "WHERE TO? - IN TOWN beside it at " + size.name);
                        if (blurb != null) CheckText(c, blurb, w, h, "WHERE TO? - the line under the row at " + size.name);
                        else Check(false, "WHERE TO? - the line under the row is there at " + size.name);
                    });
            Line("  (placed: the screen is built in the house scene the way the junction builds it; the row's press - the drive into town - is the check's own way in, with the destination set as the row sets it)");
            Object.Destroy(dgo);
            Relations.DriveDest = ns;
            yield return HomeToTown();
            if (world == null || world.player == null) yield break;

            Line("--- F2. menu-open: the door at its address");
            world.RefreshHiddenDoors();
            yield return Frames(3);
            var door = world.HiddenDoorOf(ns);
            int idx = Relations.DoorIndex(ns, world.dropDoors.Length);
            Transform dt = idx >= 0 ? world.dropDoors[idx] : null;
            Check(door != null && dt != null && door.title == night.name && door.verb == "ENTER" && door.onUse != null && door.transform.parent == dt,
                  "in town: a door prompt at THE NIGHT SHIFT's address (the door its deliveries go to, " + (idx + 1) + " of " + world.dropDoors.Length + ")",
                  door != null ? door.title + " / " + door.action + " / " + door.verb : "no door");
            Check(world.HiddenDoorOf(Relations.SprayId) == null, "UNIT 9 SPRAY, not known: no door, no prompt");
            if (door == null || dt == null) yield break;
            bool mapOn = TownWorld.MapTarget(out Vector2 at);
            Check(world.dropMarkers[idx] != null && world.dropMarkers[idx].activeSelf && mapOn && Vector2.Distance(at, new Vector2(dt.position.x, dt.position.z)) < 1f,
                  "picked as the destination: its door carries the pin and the map points at it");
            yield return Seconds(1f);
            Line("  the signpost with it picked: " + (TownWorld.Cue ?? "(none)"));
            Relations.On = false;
            world.RefreshHiddenDoors();
            yield return Frames(3);
            Check(world.HiddenDoorOf(ns) == null && !world.dropMarkers[idx].activeSelf && !TownWorld.MapTarget(out at), "LAB relations OFF: no door, no pin, no map target");
            Relations.On = true;
            world.RefreshHiddenDoors();
            yield return Frames(3);
            door = world.HiddenDoorOf(ns);
            Check(door != null, "ON again: the door is back");
            if (door == null) yield break;

            Line("--- F3. menu-open: the insurer on the road - the pause menu's fuel row");
            var setOpen = typeof(PauseMenu).GetMethod("SetOpen", Any);
            System.Func<PauseMenu, string, Text> lab = (m, f) => typeof(PauseMenu).GetField(f, Any).GetValue(m) as Text;
            var pm = Object.FindFirstObjectByType<PauseMenu>();
            var tank = world.player.GetComponent<FuelTank>();
            Check(pm != null && tank != null && setOpen != null, "a pause menu and a tank on this drive");
            if (!Insurance.On) Line("  NOT RUN: insurance is off in this run");
            else if (pm != null && tank != null && setOpen != null)
            {
                tank.percent = 40f;
                car.fuel = 40f;
                int cash = S.money;
                setOpen.Invoke(pm, new object[] { true });
                yield return Frames(3);
                var fuel = lab(pm, "fuelLabel");
                Check(fuel != null && fuel.text == "FUEL TRUCK: COVERED - 2 OF 2 LEFT", "full cover, both call-outs left: the fuel row says so before it is pressed",
                      fuel != null ? fuel.text : "no fuel row");
                if (fuel != null)
                {
                    foreach (var size in Sizes)
                        Shot("pause_covered_" + size.name, size.w, size.h, fuel.canvas.rootCanvas, (c, w, h) => CheckText(c, fuel, w, h, "the covered fuel row at " + size.name));
                    var fb = fuel.GetComponentInParent<Button>();
                    bool ok = fb != null && Click(fb.gameObject, out string hit);
                    if (!ok && fb != null) { fb.onClick.Invoke(); Line("  (the pointer did not land on the row; its own press was called)"); }
                    yield return Frames(3);
                    Check(S.money == cash && tank.percent >= 99.5f && HomeCalls.RoadsideLeft(S) == 1,
                          "pressed: the tank is filled, nothing is charged, one call-out is off the month",
                          MenuKit.Money(cash - S.money) + " charged, tank " + Mathf.RoundToInt(tank.percent) + "%, " + HomeCalls.RoadsideLeft(S) + " left");
                    string last = S.calendarLog.Count > 0 ? S.calendarLog[S.calendarLog.Count - 1] : "";
                    Check(last.Contains("fuel truck call-out - on the insurer"), "the diary says it was on the insurer", last);
                    // None left this month: the price, as before. (A car on a loan is always FULL cover, so the count is what the check takes away.)
                    int usedKeep = S.roadsideUsed;
                    S.roadsideUsed = HomeCalls.RoadsideFreePerMonth;
                    tank.percent = 40f;
                    setOpen.Invoke(pm, new object[] { false });
                    setOpen.Invoke(pm, new object[] { true });
                    yield return Frames(3);
                    int cost = LifeRules.CallOutRefuelCost(tank.percent, tank.Profile);
                    // (A label draws the long dash as a hyphen: both sides are compared with hyphens.)
                    Check(Hy(fuel.text) == Hy("CALL FUEL TRUCK — " + MenuKit.Money(cost)), "no call-out left this month: the row shows the price, as before", fuel.text);
                    foreach (var size in Sizes)
                        Shot("pause_price_" + size.name, size.w, size.h, fuel.canvas.rootCanvas, (c, w, h) => CheckText(c, fuel, w, h, "the priced fuel row at " + size.name));
                    cash = S.money;
                    int usedWas = S.roadsideUsed;
                    if (fb != null) fb.onClick.Invoke();
                    yield return Frames(3);
                    Check(S.money == cash - cost && S.roadsideUsed == usedWas && tank.percent >= 99.5f, "pressed: charged the price, the month's count untouched",
                          MenuKit.Money(cash - S.money));
                    S.roadsideUsed = usedKeep;
                    // The switch OFF with full cover: the seat pays.
                    car.insCover = Insurance.Full;
                    tank.percent = 40f;
                    HomeMenu.On = false;
                    setOpen.Invoke(pm, new object[] { false });
                    setOpen.Invoke(pm, new object[] { true });
                    yield return Frames(3);
                    Check(Hy(fuel.text).StartsWith(Hy("CALL FUEL TRUCK — ")), "LAB homemenu OFF, full cover: the price, as before", fuel.text);
                    HomeMenu.On = true;
                }
                setOpen.Invoke(pm, new object[] { false });
                yield return Frames(3);
            }

            Line("--- F4. menu-open: the door, the counter, the way back out");
            world.RefreshHiddenDoors();   // the switch was flipped under it above: the door as it stands now
            yield return Frames(3);
            door = world.HiddenDoorOf(ns);
            if (door == null) { Check(false, "the door is there after the pause menu's checks"); yield break; }
            var fm = ForecourtMode.Instance;
            if (fm == null) { Check(false, "a forecourt to walk on"); yield break; }
            Vector3 carWas;
            fm.BeginAfoot(dt.position + dt.forward * 1.6f - Vector3.up * 0.9f, Quaternion.LookRotation(-dt.forward, Vector3.up));
            Line("  (placed: the walker is stood at the door, as the delivery check stands him; the car is where the drive into town left it)");
            yield return Seconds(0.8f);
            var prompt = TextWith(t => t == night.name);
            var promptLine = TextWith(t => t.Contains(door.action));
            Check(prompt != null && promptLine != null, "on foot at the door: the prompt names THE NIGHT SHIFT and offers " + door.action + " on " + door.verb,
                  (prompt != null ? prompt.text : "no title") + " / " + (promptLine != null ? promptLine.text : "no prompt line"));
            if (prompt != null)
                foreach (var size in Sizes)
                    Shot("hidden_door_" + size.name, size.w, size.h, prompt.canvas.rootCanvas, (c, w, h) =>
                    {
                        CheckText(c, prompt, w, h, "the door's title at " + size.name);
                        if (promptLine != null) CheckText(c, promptLine, w, h, "the door's prompt line at " + size.name);
                    });
            carWas = world.player.transform.position;   // where the door finds the car
            door.onUse();
            yield return WaitScene(0, 120f);
            yield return Seconds(2.5f);
            screen = Object.FindFirstObjectByType<LifeHomeScreen>();
            string tabNow = screen != null ? typeof(LifeHomeScreen).GetField("tab", Any).GetValue(screen) as string : "";
            Check(screen != null && tabNow == "service" && CarWhere.HerePlace(S) == night && CarWhere.CarAt(S, car, night) && Relations.DriveDest == "",
                  "ENTER: THE NIGHT SHIFT's counter, the car standing outside", tabNow + " / " + (CarWhere.HerePlace(S) != null ? CarWhere.HerePlace(S).name : "nowhere"));
            Check(TextWith(t => t.StartsWith("AT THE COUNTER - " + night.name)) != null && Find("Btn_counter_leave") != null,
                  "the page says AT THE COUNTER - THE NIGHT SHIFT, with LEAVE IT HERE, CAB HOME (a forecourt's choices)");
            Check(CarWhere.CounterRefusal(S, car, CarWhere.VenueMechanic) == null && HomeCalls.PricePlaceFor(car, CarWhere.VenueMechanic) == ns,
                  "its rows take the money there, at its own price", CarWhere.CounterRefusal(S, car, CarWhere.VenueMechanic));
            TownReturn.Go();
            yield return WaitScene(TrackCatalog.TownSceneIndex, 150f);
            yield return Seconds(3f);
            world = Object.FindFirstObjectByType<TownWorld>();
            float moved = world != null && world.player != null ? Vector3.Distance(world.player.transform.position, carWas) : -1f;
            Check(moved >= 0f && moved < 8f, "back out of the door: the car stands where it was left", moved.ToString("0.0") + " m");
            if (world == null || world.player == null) yield break;

            Line("--- F5. menu-open: the insurer on the road - the tow");
            if (!Insurance.On) { Line("  NOT RUN: insurance is off in this run"); yield break; }
            car = S.ActiveCar;
            car.insCover = Insurance.Full;
            var temp = world.player.GetComponent<EngineTemp>();
            if (temp != null) temp.Seize();
            Line("  (placed: the engine is seized by the check, so the car needs a tow)");
            yield return Frames(5);
            if (!CareerDrive.NeedsTow(world.player)) { Line("  NOT RUN: the car does not need a tow here (strict " + CareerDrive.Strict + ")"); yield break; }
            pm = Object.FindFirstObjectByType<PauseMenu>();
            if (pm == null) { Check(false, "a pause menu"); yield break; }
            int left = HomeCalls.RoadsideLeft(S);
            setOpen.Invoke(pm, new object[] { true });
            yield return Frames(3);
            var exit = lab(pm, "exitLabel");
            Check(exit != null && exit.text == "TOW TRUCK: COVERED - " + left + " OF " + HomeCalls.RoadsideFreePerMonth + " LEFT" && left > 0,
                  "a car that needs a tow, covered: the row says so before it is pressed", exit != null ? exit.text : "no row");
            if (exit == null) yield break;
            foreach (var size in Sizes)
                Shot("pause_tow_covered_" + size.name, size.w, size.h, exit.canvas.rootCanvas, (c, w, h) => CheckText(c, exit, w, h, "the covered tow row at " + size.name));
            int cashT = S.money;
            var eb = exit.GetComponentInParent<Button>();
            if (eb != null) eb.onClick.Invoke();
            yield return WaitScene(0, 120f);
            yield return Seconds(2.5f);
            bool towSaid = false;
            for (int i = Mathf.Max(0, S.calendarLog.Count - 6); i < S.calendarLog.Count; i++) towSaid |= S.calendarLog[i].Contains("tow truck home - on the insurer");
            Check(S.money == cashT && HomeCalls.RoadsideLeft(S) == left - 1 && towSaid,
                  "pressed: towed home on the policy - nothing charged, the month's count down one, the diary says so",
                  MenuKit.Money(cashT - S.money) + " charged, " + HomeCalls.RoadsideLeft(S) + " left");
            screen = Object.FindFirstObjectByType<LifeHomeScreen>();
        }

        IEnumerator Page(string tab, string view = null, string place = null)
        {
            SetField("pcStart", false);
            SetField("pcListPage", 0);
            if (view != null) SetField("pcView", view);
            if (place != null) SetField("pcPlace", place);
            SetField("phonePlace", "");
            SetField("tab", tab);
            typeof(LifeHomeScreen).GetMethod("Rebuild", Any).Invoke(screen, null);
            yield return Frames(4);
        }

        /// <summary>ROUND COMPUTER 2: the list beside the map shows what fits and turns with
        /// MORE PLACES. Turn it to the page that has this place's row.</summary>
        IEnumerator ListRow(string id)
        {
            for (int page = 0; page < 6 && Find("Btn_place_" + id) == null; page++)
            {
                SetField("pcListPage", page);
                typeof(LifeHomeScreen).GetMethod("Rebuild", Any).Invoke(screen, null);
                yield return Frames(4);
            }
        }

        /// <summary>A pointer at the control's own place on screen: what the
        /// ray hits first gets the click (a mouse button or a finger).</summary>
        static bool Click(GameObject target, out string hit)
        {
            hit = "nothing";
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null || target == null) return false;
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4];
            ((RectTransform)target.transform).GetWorldCorners(corners);
            Vector2 at = RectTransformUtility.WorldToScreenPoint(null, (corners[0] + corners[2]) * 0.5f);
            var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = at, button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            es.RaycastAll(ped, hits);
            if (hits.Count == 0) return false;
            hit = hits[0].gameObject.name;
            var handler = UnityEngine.EventSystems.ExecuteEvents.GetEventHandler<UnityEngine.EventSystems.IPointerClickHandler>(hits[0].gameObject);
            if (handler == null) return false;
            bool onTarget = handler == target || handler.transform.IsChildOf(target.transform);
            UnityEngine.EventSystems.ExecuteEvents.Execute(handler, ped, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            return onTarget;
        }

        static bool Near(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < 0.02f && Mathf.Abs(a.g - b.g) < 0.02f && Mathf.Abs(a.b - b.b) < 0.02f;

        static Color MarkerColor(string id)
        {
            var go = Find("PcMarker_" + id);
            var img = go != null ? go.GetComponent<Image>() : null;
            return img != null ? img.color : Color.clear;
        }

        static int Pips(string id)
        {
            var go = Find("PcMarker_" + id);
            int n = 0;
            if (go != null) foreach (Transform c in go.transform) if (c.name == "Pip") n++;
            return n;
        }

        static string RowMark(string id)
        {
            var go = Find("Btn_place_" + id);
            if (go == null) return null;
            foreach (var t in go.GetComponentsInChildren<Text>())
                if (t.text == "++" || t.text == "+" || t.text == "=" || t.text == "-" || t.text == "--") return t.text;
            return "";
        }

        // ------------------------------------------------------------------
        //  the shift's steps
        // ------------------------------------------------------------------
        IEnumerator HomeToTown()
        {
            LifeHomeScreen.PendingTab = "drivehome";
            SceneManager.LoadScene(0);
            yield return WaitScene(TrackCatalog.TownSceneIndex, 150f);
            yield return Seconds(3f);
            world = Object.FindFirstObjectByType<TownWorld>();
            Check(SceneManager.GetActiveScene().buildIndex == TrackCatalog.TownSceneIndex && world != null && world.player != null,
                  "DRIVE from the house loads the town", SceneManager.GetActiveScene().name);
        }

        /// <summary>The counter's own PICK UP, the walker stood at the shop's door.</summary>
        IEnumerator Pick(string what)
        {
            var fm = ForecourtMode.Instance;
            Transform hook = world.pizzaHooks != null && world.pizzaHooks.Length > 0 ? world.pizzaHooks[0] : null;
            if (fm == null || hook == null) { Check(false, "a forecourt and a shop door to stand at"); yield break; }
            fm.BeginAfoot(hook.position + hook.forward * -1.2f, Quaternion.LookRotation(hook.forward, Vector3.up));
            yield return Seconds(0.8f);
            var pick = hook.GetComponentInChildren<FootTarget>(true);
            Check(pick != null && pick.onUse != null && pick.verb == "PICK UP", what + ": the counter offers a run on PICK UP",
                  pick != null ? pick.action + " / " + pick.verb : "no target");
            if (pick == null || pick.onUse == null) yield break;
            pick.onUse();
            yield return Seconds(0.8f);
        }

        Transform DropDoorNow()
        {
            if (PizzaRun.DropHouse >= PizzaRun.OwnDoorBase)
                return PizzaRun.DropPlace == "dealer" ? world.dealerDoor : PizzaRun.DropPlace == "junkyard" ? world.yardGate
                     : PizzaRun.DropPlace == "mechanic" ? world.mechanicDoor : world.paintDoor;
            return PizzaRun.DropHouse >= 0 && PizzaRun.DropHouse < world.dropDoors.Length ? world.dropDoors[PizzaRun.DropHouse] : null;
        }

        /// <summary>The door's own DELIVER, the walker stood at it. Leaves the done panel up.</summary>
        IEnumerator Deliver(string what)
        {
            var door = DropDoorNow();
            if (door == null) { Check(false, what + ": a door for the order"); yield break; }
            var fm = ForecourtMode.Instance;
            fm.BeginAfoot(door.position + door.forward * 1.6f - Vector3.up * 0.9f, Quaternion.LookRotation(-door.forward, Vector3.up));
            yield return Seconds(0.8f);
            FootTarget drop = null;
            foreach (var t in door.GetComponentsInChildren<FootTarget>(true)) if (t.verb == "DELIVER" && t.onUse != null) drop = t;
            Check(drop != null, what + ": the door takes the order on DELIVER",
                  drop != null ? drop.title + " / " + drop.action : "no DELIVER target at " + door.name);
            if (drop == null) yield break;
            drop.onUse();
            yield return Seconds(0.8f);
        }

        IEnumerator Next()
        {
            var done = DeliveryDoneScreen.Open;
            var next = done != null ? FindButton(done, "NEXT ORDER") : null;
            Check(next != null, "the panel offers NEXT ORDER");
            if (next != null) next.onClick.Invoke();
            yield return Seconds(0.8f);
        }

        IEnumerator Start()
        {
            for (int i = 0; i < 30; i++) yield return null;
            screen = Object.FindFirstObjectByType<LifeHomeScreen>();
            Check(screen != null, "the home screen is up");
            if (screen == null) { Done(); yield break; }
            var lab = LabSwitches.Rows().Find(r => r.id == "relations");
            Check(lab != null && lab.Present && Relations.On, "the LAB row is there and NEW", lab != null ? lab.name : "none");

            // An iteration aid (round MENU-OPEN): PSX_RELCHECK_F_ONLY=1 runs section F alone, the hidden shop made known by the check.
            if (System.Environment.GetEnvironmentVariable("PSX_RELCHECK_F_ONLY") == "1")
            {
                Line("--- (F ONLY: sections A-E not run; PLACED: THE NIGHT SHIFT is made known by the check, not by a special delivery)");
                Places.Learn(S, Relations.NightShiftId, "check", quiet: true);
                Places.lastHeard = null;
                yield return MenuOpenRoad();
                LifeSimManager.Save();
                Done();
                yield break;
            }
            // ==== A. day one: the map before any delivery ====
            Line("--- A. at home, day one: the map");
            yield return Page("computer", "map");
            Check(Near(MarkerColor("junkyard"), Relations.LevelColors[2]) && Near(MarkerColor("dealer"), Relations.LevelColors[2]) &&
                  Near(MarkerColor("herald"), Relations.NoStandingColor),
                  "every business's marker is NEUTRAL's colour; the paper's is the plain one", MarkerColor("junkyard"));
            Check(RowMark("junkyard") == "=" && RowMark("herald") == "" && Pips("junkyard") == 0,
                  "the list beside the map marks each business '=' (neutral); the paper has no mark", RowMark("junkyard"));
            Check(TextWith(t => t == "TRUSTED") != null && TextWith(t => t == "BAD") != null && TextWith(t => t == "NONE") != null,
                  "the legend names the levels, and NONE for a place with no standing");
            Check(Find("PcMarker_" + Relations.NightShiftId) == null && Find("PcMarker_" + Relations.SprayId) == null,
                  "no marker for a hidden shop");
            YardPart part = null;
            foreach (var p in S.junkyard) if (p != null && Junkyard.PartValue(p) > 60) { part = p; break; }
            Check(part != null, "a yard part to watch the price of", part != null ? part.label : "none");
            int k0 = part != null ? Junkyard.RackKeepPrice(part) : 0;
            int fare0 = HomeCalls.TaxiReturnFare;

            // ==== B. the shift ====
            Line("--- B. a shift: a business order delivered well, late, damaged; a business at an address");
            S.relations.forceBusiness = "junkyard";
            LifeSimManager.Save();
            yield return HomeToTown();
            if (world == null || world.player == null) { Done(); yield break; }
            Line("  (placed: the walker is stood at the shop and at each door; the drive is TownHomePlayCheck's)");

            yield return Pick("order 1");
            Check(PizzaRun.Carrying && PizzaRun.LocalDrop && PizzaRun.DropPlace == "junkyard" && !PizzaRun.Special &&
                  PizzaRun.DropName == Junkyard.YardName && PizzaRun.DropHouse >= PizzaRun.OwnDoorBase,
                  "the order is for the yard, to the yard's own gate on the town's map",
                  PizzaRun.DropName + ", par " + LifeRules.DeliveryClock(PizzaRun.ParSeconds) + ", quote $" + PizzaRun.Pay);
            var toast = TextWith(t => t.Contains("ORDER UP"));
            Check(toast != null && toast.text.Contains(Junkyard.YardName) && toast.text.Contains("A BUSINESS ORDER"),
                  "the counter says so: the business's name, and that it counts with them", toast != null ? toast.text : "no toast");
            yield return Seconds(0.6f);
            Check(TownWorld.MapTarget(out Vector2 at) && world.yardGate != null &&
                  Vector2.Distance(at, new Vector2(world.yardGate.position.x, world.yardGate.position.z)) < 0.5f,
                  "the map's destination is the yard's gate", at.ToString("0.0"));
            var pin = GameObject.Find("OwnDoorPin_junkyard");
            int lit = world.dropMarkers != null ? world.dropMarkers.Count(m => m != null && m.activeInHierarchy) : 0;
            Check(pin != null && pin.activeInHierarchy && lit == 0, "a pin stands over the yard's gate, and no house is marked",
                  pin != null ? "pin at " + pin.transform.position.ToString("0") : "no pin");
            Check(TownWorld.Cue != null && TownWorld.Cue.Contains(Junkyard.YardName), "the signpost names the yard", TownWorld.Cue);
            if (toast != null) foreach (var size in Sizes) Shot("order_business_" + size.name, size.w, size.h, toast.canvas.rootCanvas, (c, w, h) => CheckText(c, toast, w, h, "the order's toast at " + size.name));
            yield return Deliver("order 1");
            var done = DeliveryDoneScreen.Open;
            Check(done != null && !PizzaRun.Carrying, "delivered: the panel is up");
            if (done == null) { Done(); yield break; }
            Check(done.note == "ON TIME AND INTACT - STANDING NOW GOOD", "the panel says how it went with them", done.note);
            Check(Relations.LevelName(S, "junkyard") == "GOOD" && Relations.Points(S, "junkyard") == Relations.GoodDelta,
                  "on time and intact: the standing with the yard is GOOD", Relations.Points(S, "junkyard"));
            Check(part != null && Junkyard.RackKeepPrice(part) == Mathf.RoundToInt(k0 * 0.95f),
                  "and the yard's price follows: 5% off", "$" + k0 + " -> $" + (part != null ? Junkyard.RackKeepPrice(part) : 0));
            Check(GameObject.Find("OwnDoorPin_junkyard") == null, "the pin is gone with the order");
            var gateT = world.yardGate.GetComponentInChildren<FootTarget>(true);
            Check(gateT != null && gateT.verb != "DELIVER" && gateT.onUse == null, "and the gate is the yard's sign again", gateT != null ? gateT.action + "/" + gateT.verb : "none");
            foreach (var size in Sizes) ShotPanel("done_business_good_" + size.name, size.w, size.h, done);

            yield return Next();
            S.relations.forceBusiness = "junkyard";
            yield return Pick("order 2");
            PizzaRun.LocalSeconds = PizzaRun.ParSeconds * 1.6f;
            Line("  (placed: the run's clock is set past its par - " + LifeRules.DeliveryClock(PizzaRun.LocalSeconds) + " against " + LifeRules.DeliveryClock(PizzaRun.ParSeconds) + ")");
            yield return Deliver("order 2");
            done = DeliveryDoneScreen.Open;
            Check(done != null && done.note == "LATE - STANDING NOW NEUTRAL" && Relations.LevelName(S, "junkyard") == "NEUTRAL",
                  "a late delivery lowers it: NEUTRAL again", done != null ? done.note : "no panel");
            Check(part != null && Junkyard.RackKeepPrice(part) == k0, "and the price is the list price again", "$" + (part != null ? Junkyard.RackKeepPrice(part) : 0));

            yield return Next();
            S.relations.forceBusiness = "junkyard";
            yield return Pick("order 3");
            PizzaRun.CarryCondition = 0.5f;
            Line("  (placed: the order's condition is set to half)");
            yield return Deliver("order 3");
            done = DeliveryDoneScreen.Open;
            Check(done != null && done.note == "DAMAGED - STANDING NOW POOR" && Relations.LevelName(S, "junkyard") == "POOR",
                  "a damaged delivery lowers it: POOR", done != null ? done.note : "no panel");
            Check(part != null && Junkyard.RackKeepPrice(part) == Mathf.RoundToInt(k0 * 1.05f), "and the yard charges 5% more",
                  "$" + k0 + " -> $" + (part != null ? Junkyard.RackKeepPrice(part) : 0));
            if (done != null) foreach (var size in Sizes) ShotPanel("done_business_bad_" + size.name, size.w, size.h, done);

            yield return Next();
            S.relations.forceBusiness = "taxi";
            yield return Pick("order 4");
            lit = world.dropMarkers.Count(m => m != null && m.activeInHierarchy);
            Check(PizzaRun.DropPlace == "taxi" && PizzaRun.DropName == HomeCalls.TaxiName && PizzaRun.DropHouse >= 0 &&
                  PizzaRun.DropHouse < world.dropDoors.Length && lit == 1,
                  "the cab company has no spot on this map: its order goes to an address the job reaches, and that house is marked",
                  PizzaRun.DropName + " at " + (PizzaRun.DropHouse >= 0 && PizzaRun.DropHouse < world.dropNames.Length ? world.dropNames[PizzaRun.DropHouse] : "?"));
            toast = TextWith(t => t.Contains("ORDER UP"));
            Check(toast != null && toast.text.Contains(HomeCalls.TaxiName + " AT "), "the counter gives the address with the name", toast != null ? toast.text : "no toast");
            yield return Deliver("order 4");
            done = DeliveryDoneScreen.Open;
            Check(done != null && done.note == "ON TIME AND INTACT - STANDING NOW GOOD" &&
                  HomeCalls.TaxiReturnFare == Mathf.RoundToInt(fare0 * 0.95f),
                  "delivered well: GOOD with the cab company, and its fare follows", done != null ? done.note + ", fare $" + fare0 + " -> $" + HomeCalls.TaxiReturnFare : "no panel");

            // ==== C. the special delivery ====
            Line("--- C. a special delivery: failed, then made");
            yield return Next();
            Check(Relations.DebugForceSpecial(S).Contains("IS A SPECIAL DELIVERY"), "the debug row's action arms one");
            yield return Pick("order 5");
            toast = TextWith(t => t.Contains("ORDER UP"));
            bool addressOnly = PizzaRun.DropHouse >= 0 && PizzaRun.DropHouse < world.dropNames.Length && PizzaRun.DropName == world.dropNames[PizzaRun.DropHouse];
            Check(PizzaRun.Special && PizzaRun.DropPlace == Relations.NightShiftId && addressOnly,
                  "a special delivery: to an address, and nobody is named", PizzaRun.DropName);
            Check(toast != null && toast.text.Contains("SPECIAL DELIVERY, AN ADDRESS NOT ON YOUR MAP") && !toast.text.Contains(Relations.NightShiftName),
                  "the counter says so", toast != null ? toast.text : "no toast");
            if (toast != null) foreach (var size in Sizes) Shot("order_special_" + size.name, size.w, size.h, toast.canvas.rootCanvas, (c, w, h) => CheckText(c, toast, w, h, "the special order's toast at " + size.name));
            // The NEXT ORDER line holds the signpost's slot for six seconds; then the order's own line.
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 9f && !(TownWorld.Cue != null && TownWorld.Cue.Contains("SPECIAL DELIVERY"));) yield return null;
            Check(TownWorld.Cue != null && TownWorld.Cue.Contains("SPECIAL DELIVERY"), "and the signpost, once the NEXT ORDER line has gone", TownWorld.Cue);
            PizzaRun.LocalSeconds = PizzaRun.ParSeconds * 1.6f;
            Line("  (placed: the run's clock is set past its par)");
            yield return Deliver("order 5");
            done = DeliveryDoneScreen.Open;
            Check(done != null && done.note.StartsWith("SPECIAL DELIVERY FAILED - LATE") && !Places.IsKnown(S, Relations.NightShiftId) &&
                  string.IsNullOrEmpty(Places.lastHeard),
                  "failed: nothing is revealed", done != null ? done.note : "no panel");
            if (done != null) foreach (var size in Sizes) ShotPanel("done_special_failed_" + size.name, size.w, size.h, done);

            yield return Next();
            Relations.DebugForceSpecial(S);
            yield return Pick("order 6");
            Check(PizzaRun.Special && PizzaRun.DropPlace == Relations.NightShiftId, "it comes round again");
            yield return Deliver("order 6");
            done = DeliveryDoneScreen.Open;
            Check(done != null && done.note == "MADE IT - YOU HEARD ABOUT " + Relations.NightShiftName,
                  "made on time and intact: the panel says who it was", done != null ? done.note : "no panel");
            Check(Places.IsKnown(S, Relations.NightShiftId) && Relations.LevelName(S, Relations.NightShiftId) == "GOOD",
                  "the hidden shop is known, and the standing with it starts GOOD");
            if (done != null) foreach (var size in Sizes) ShotPanel("done_special_made_" + size.name, size.w, size.h, done);

            var end = done != null ? FindButton(done, "END SHIFT") : null;
            Check(end != null, "END SHIFT");
            if (end == null) { Done(); yield break; }
            end.onClick.Invoke();
            yield return WaitScene(0, 120f);
            yield return Seconds(2.5f);

            // ==== D. home again: the map, the pages, the phone ====
            Line("--- D. at home after the shift: the map, the pages, the phone");
            screen = Object.FindFirstObjectByType<LifeHomeScreen>();
            Check(SceneManager.GetActiveScene().buildIndex == 0 && screen != null, "home");
            if (screen == null) { Done(); yield break; }
            bool heard = false;
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 6f && !heard;)
            {
                heard = TextWith(t => t.Contains("YOU HEARD ABOUT " + Relations.NightShiftName)) != null;
                yield return null;
            }
            Check(heard, "the toast: YOU HEARD ABOUT " + Relations.NightShiftName);
            LifeHomeScreen.PcOnline = true;
            yield return Page("computer", "map");
            Check(Find("PcMarker_" + Relations.NightShiftId) != null && Near(MarkerColor(Relations.NightShiftId), Relations.LevelColors[3]),
                  "the hidden shop has its marker, in GOOD's colour");
            Check(Near(MarkerColor("junkyard"), Relations.LevelColors[1]) && RowMark("junkyard") == "-" && Pips("junkyard") == 1,
                  "the yard's marker is POOR's colour, with its mark: '-' in the list, one pip on the marker", MarkerColor("junkyard") + " " + RowMark("junkyard"));
            yield return ListRow("taxi");
            Check(Near(MarkerColor("taxi"), Relations.LevelColors[3]) && RowMark("taxi") == "+" && Near(MarkerColor("dealer"), Relations.LevelColors[2]),
                  "the cab company's is GOOD's, '+'; the dealer's is still NEUTRAL's");
            Check(Find("PcMarker_" + Relations.SprayId) == null, "the other hidden shop is still off the map");
            yield return Page("computer", "site", "junkyard");
            var line = TextWith(t => t.StartsWith("YOUR STANDING HERE:"));
            Check(line != null && line.text.StartsWith("YOUR STANDING HERE: POOR (-)  -  5% more: they remember a bad delivery"),
                  "the yard's page says the standing in words", line != null ? line.text : "none");
            yield return Page("computer", "site", Relations.NightShiftId);
            line = TextWith(t => t.StartsWith("YOUR STANDING HERE:"));
            Check(line != null && line.text.Contains("GOOD (+)") && line.text.Contains("24% under the day shop's price") &&
                  TextWith(t => t == "HERE") != null && TextWith(t => t.StartsWith("CALL  555-01")) != null,
                  "the hidden shop's page: its standing, its prices beside the day shop's, its number", line != null ? line.text : "none");
            // A POINTER (a mouse button or a finger) on the hidden shop's marker, then on its page's CALL.
            yield return Page("computer", "map");
            bool hitOk = Click(Find("PcMarker_" + Relations.NightShiftId), out string hit);
            yield return Frames(5);
            Check(hitOk && (string)typeof(LifeHomeScreen).GetField("pcView", Any).GetValue(screen) == "site" &&
                  (string)typeof(LifeHomeScreen).GetField("pcPlace", Any).GetValue(screen) == Relations.NightShiftId,
                  "a click on the hidden shop's marker opens its page", hit);
            hitOk = Click(Find("Btn_CALL " + Relations.NightShiftId), out hit);
            yield return Frames(5);
            Check(hitOk && (string)typeof(LifeHomeScreen).GetField("tab", Any).GetValue(screen) == "phone" &&
                  (string)typeof(LifeHomeScreen).GetField("phonePlace", Any).GetValue(screen) == Relations.NightShiftId &&
                  TextWith(t => t.Contains(Relations.NightShiftName + ", workshop")) != null,
                  "a click on CALL dials it, and it answers as a workshop", hit);
            yield return Page("phone");
            Check(Find("Btn_phone_" + Relations.NightShiftId) != null && Find("Btn_phone_" + Relations.SprayId) == null,
                  "the phone list has its number, and not the other's");

            // ROUND COMPUTER 2: START > PLACES has it too, and a click goes straight to its page.
            yield return Page("computer", "desktop");
            SetField("pcStart", true);
            SetField("pcStartSub", "places");
            typeof(LifeHomeScreen).GetMethod("Rebuild", Any).Invoke(screen, null);
            yield return Frames(4);
            Check(Find("Btn_start_place_" + Relations.NightShiftId) != null && Find("Btn_start_place_" + Relations.SprayId) == null,
                  "START > PLACES lists the hidden shop the player heard about, and not the other");
            hitOk = Click(Find("Btn_start_place_" + Relations.NightShiftId), out hit);
            yield return Frames(5);
            Check(hitOk && (string)typeof(LifeHomeScreen).GetField("pcView", Any).GetValue(screen) == "site" &&
                  (string)typeof(LifeHomeScreen).GetField("pcPlace", Any).GetValue(screen) == Relations.NightShiftId,
                  "a click on it in the Start menu opens its page", hit);

            // ==== E. the switch ====
            Line("--- E. the LAB row OFF, under the map");
            yield return Page("computer", "map");
            Relations.On = false;
            yield return Frames(6);
            Check(Find("PcMarker_" + Relations.NightShiftId) == null && Find("Btn_place_" + Relations.NightShiftId) == null,
                  "OFF: the hidden shop is off the map again");
            Check(Near(MarkerColor("junkyard"), new Color(1f, 0.62f, 0.25f, 1f)) && TextWith(t => t == "TRUSTED") == null && Pips("junkyard") == 0,
                  "OFF: the markers have their old colours, and there is no legend", MarkerColor("junkyard"));
            Check(part != null && Junkyard.RackKeepPrice(part) == k0 && HomeCalls.TaxiReturnFare == fare0, "OFF: the yard and the cab charge their list prices");
            bool sp;
            S.relations.forceSpecial = true;
            Check(Relations.RollOrder(S, true, out sp) == null && !sp, "OFF: no business order and no special delivery at the counter");
            S.relations.forceSpecial = false;
            yield return Page("phone");
            Check(Find("Btn_phone_" + Relations.NightShiftId) == null, "OFF: its number is off the phone list");
            yield return Page("computer", "map");
            Relations.On = true;
            yield return Frames(6);
            Check(Find("PcMarker_" + Relations.NightShiftId) != null && Near(MarkerColor("junkyard"), Relations.LevelColors[1]),
                  "ON again: as it was");
            yield return MenuOpenRoad();   // round MENU-OPEN
            LifeSimManager.Save();
            Done();
        }

        // ------------------------------------------------------------------
        //  pictures at the four sizes, and the text on them
        // ------------------------------------------------------------------
        void ShotPanel(string name, int w, int h, DeliveryDoneScreen done) =>
            Shot(name, w, h, done.GetComponentInChildren<Canvas>(), (c, ww, hh) => CheckPanel(c, done.transform, ww, hh, name));

        static void Shot(string name, int W, int H, Canvas ui, System.Action<Camera, int, int> measure)
        {
            if (ui == null) { Check(false, "a canvas for " + name); return; }
            var main = Camera.main;
            var go = new GameObject("CheckCam");
            var cam = go.AddComponent<Camera>();
            if (main != null)
            {
                cam.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
                cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor;
            }
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 2500f;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            RenderMode mode = ui.renderMode;
            Camera oldCam = ui.worldCamera;
            ui.renderMode = RenderMode.ScreenSpaceCamera;
            ui.worldCamera = cam;
            ui.planeDistance = 1f;
            var scaler = ui.GetComponent<CanvasScaler>();
            CanvasScaler.ScaleMode oldScale = CanvasScaler.ScaleMode.ConstantPixelSize;
            float oldFactor = 1f;
            if (scaler != null)
            {
                oldScale = scaler.uiScaleMode; oldFactor = scaler.scaleFactor;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                // The canvas's own rule at this size: MenuKit's design height, or the
                // scaler's own reference and match (the walker's screen: 1280x720, 0.5).
                float f = H / MenuKit.DesignHeight;
                if (oldScale == CanvasScaler.ScaleMode.ScaleWithScreenSize)
                {
                    var r = scaler.referenceResolution;
                    float m = scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.MatchWidthOrHeight ? scaler.matchWidthOrHeight : 1f;
                    f = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(W / r.x, 2f), Mathf.Log(H / r.y, 2f), m));
                }
                scaler.scaleFactor = f;
            }
            // Every line laid out again AT THIS SIZE, so what is measured is what is drawn.
            foreach (var g in ui.GetComponentsInChildren<Graphic>()) g.SetAllDirty();
            Canvas.ForceUpdateCanvases();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest();
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, req))
            {
                req.destination = rt;
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
            }
            else cam.Render();
            measure?.Invoke(cam, W, H);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            string path = Path.Combine(RelationsPlayCheck.ShotDir, "relations_" + name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            ui.renderMode = mode; ui.worldCamera = oldCam;
            if (scaler != null) { scaler.uiScaleMode = oldScale; scaler.scaleFactor = oldFactor; }
            foreach (var g in ui.GetComponentsInChildren<Graphic>()) g.SetAllDirty();
            Canvas.ForceUpdateCanvases();
            cam.targetTexture = null;
            rt.Release();
            Destroy(tex);
            Destroy(go);
        }

        static bool Glyphs(Camera cam, Text t, out Rect glyphs, out Rect box, out bool truncated)
        {
            glyphs = box = default;
            truncated = false;
            var gen = t.cachedTextGenerator;
            if (gen == null || gen.vertexCount == 0) return false;
            truncated = gen.characterCountVisible < t.text.Replace(" ", "").Replace("\n", "").Length && gen.characterCountVisible < t.text.Length;
            float upp = 1f / Mathf.Max(0.0001f, t.pixelsPerUnit);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var v in gen.verts)
            {
                Vector2 sp = RectTransformUtility.WorldToScreenPoint(cam, t.rectTransform.TransformPoint(v.position * upp));
                x0 = Mathf.Min(x0, sp.x); x1 = Mathf.Max(x1, sp.x); y0 = Mathf.Min(y0, sp.y); y1 = Mathf.Max(y1, sp.y);
            }
            glyphs = Rect.MinMaxRect(x0, y0, x1, y1);
            var c = new Vector3[4];
            t.rectTransform.GetWorldCorners(c);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, c[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
            box = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
            return true;
        }

        /// <summary>The counter's toast: all of it drawn, inside the width of
        /// its box and inside the screen (it wraps and hangs down from the top,
        /// so its own height is not its limit), and over no other line of the
        /// walker's screen.</summary>
        static void CheckText(Camera cam, Text t, int w, int h, string what)
        {
            const float Slack = 2f;
            if (!Glyphs(cam, t, out Rect g, out Rect box, out bool cut)) { Check(false, what + ": drawn"); return; }
            bool inBox = g.xMin >= box.xMin - Slack && g.xMax <= box.xMax + Slack;
            bool onScreen = g.xMin >= -Slack && g.xMax <= w + Slack && g.yMin >= -Slack && g.yMax <= h + Slack;
            var over = new List<string>();
            foreach (var o in t.canvas.rootCanvas.GetComponentsInChildren<Text>())
            {
                if (o == t || !o.isActiveAndEnabled || string.IsNullOrEmpty(o.text)) continue;
                if (!Glyphs(cam, o, out Rect og, out _, out _)) continue;
                if (g.xMin < og.xMax - 1f && og.xMin < g.xMax - 1f && g.yMin < og.yMax - 1f && og.yMin < g.yMax - 1f)
                    over.Add(o.text.Length > 28 ? o.text.Substring(0, 28) + "..." : o.text);
            }
            Check(!cut && inBox && onScreen && over.Count == 0, what + ": whole, inside its box's width and the screen, over no other line",
                  (cut ? "truncated " : "") + (inBox ? "" : "wider than its box ") + (onScreen ? "" : "off the screen ") +
                  (over.Count > 0 ? "over '" + string.Join("' and '", over.ToArray()) + "' " : "") +
                  Mathf.RoundToInt(g.width) + "x" + Mathf.RoundToInt(g.height) + " px of " + w + "x" + h);
        }

        /// <summary>The delivery-done panel: no line clipped by its own box or
        /// the screen, none on top of another or of a button.</summary>
        static void CheckPanel(Camera cam, Transform root, int w, int h, string what)
        {
            const float Slack = 2f;
            var boxes = new List<(Rect r, string s)>();
            var issues = new List<string>();
            foreach (var t in root.GetComponentsInChildren<Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrEmpty(t.text)) continue;
                if (!Glyphs(cam, t, out Rect g, out Rect box, out bool cut)) { issues.Add("'" + t.text + "' drew nothing"); continue; }
                if (cut) issues.Add("'" + t.text + "' truncated");
                if (g.xMin < box.xMin - Slack || g.xMax > box.xMax + Slack || g.yMin < box.yMin - Slack || g.yMax > box.yMax + Slack)
                    issues.Add("'" + t.text + "' spills out of its own box");
                if (g.xMin < -Slack || g.xMax > w + Slack || g.yMin < -Slack || g.yMax > h + Slack)
                    issues.Add("'" + t.text + "' is off the screen");
                boxes.Add((g, t.text));
            }
            bool Over(Rect r1, Rect r2) =>
                r1.xMin < r2.xMax - 1f && r2.xMin < r1.xMax - 1f && r1.yMin < r2.yMax - 1f && r2.yMin < r1.yMax - 1f;
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                    if (Over(boxes[i].r, boxes[j].r)) issues.Add("'" + boxes[i].s + "' overlaps '" + boxes[j].s + "'");
            foreach (var btn in root.GetComponentsInChildren<Button>())
            {
                var c = new Vector3[4];
                ((RectTransform)btn.transform).GetWorldCorners(c);
                Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, c[0]);
                Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
                var br = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
                var own = btn.GetComponentInChildren<Text>();
                foreach (var bx in boxes)
                    if ((own == null || bx.s != own.text) && Over(bx.r, br))
                        issues.Add("'" + bx.s + "' runs over the " + (own != null ? own.text : btn.name) + " button");
            }
            Check(issues.Count == 0, what + ": " + boxes.Count + " lines, none clipped, none overlapping",
                  issues.Count == 0 ? null : string.Join(" | ", issues));
        }

        static void Done()
        {
            RelationsPlayCheck.Finish();
            EditorApplication.Exit(RelationsPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
