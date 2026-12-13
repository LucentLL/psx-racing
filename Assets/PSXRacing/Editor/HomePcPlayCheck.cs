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
    /// THE HOUSE MENU, played in the running game, headless and silent (the
    /// EventsPlayCheck pattern). From a seeded save, in play mode, in LifeHome:
    ///
    ///   A. WITH A PAD (a virtual gamepad, real presses): RB to the COMPUTER
    ///      tab, the dial-up is up, any button skips it, the map; DOWN to the
    ///      junkyard in the list, A opens its web page; to CALL, A; the phone
    ///      has the yard dialled; option 2 opens the parts desk; a racked part
    ///      is ordered (the yard's own order code); the calendar marks the day
    ///      it is ready; B walks back: the desk, the phone, the web page.
    ///   B. WITH A MOUSE (a pointer ray at the control's place on screen, the
    ///      click delivered to what the ray hits first - a touch is the same
    ///      path): the COMPUTER tab, the junkyard's marker ON THE MAP, CALL,
    ///      option 1 answered in text, BACK TO THE WEB PAGE; then the PHONE
    ///      tab, the ROOKIE CUP's number, SIGN UP, and the week of its first
    ///      race in the calendar says EVENT.
    ///   C. THE UNLOCK: the debug row on the phone list reveals the hidden
    ///      test place: toast, marker, number.
    ///   D. THE SWITCH: LAB off under the page puts the old tabs back.
    ///
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.HomePcPlayCheck.Run   (no -quit)
    ///   -> PSXRacing_homepc_play_check.txt
    /// </summary>
    public static class HomePcPlayCheck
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
            LifeHomeScreen.PcOnline = false;
            LifeSimManager.StartNewGame("House Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.money = 20000;
            S.health = 100f;
            S.mechSkill = 80f;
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
            new GameObject("HomePcCheckRunner").AddComponent<HomePcCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Section(string s) => log.AppendLine("--- " + s);
        internal static void Note(string s) => log.AppendLine("       " + s);

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "HOUSE MENU: COMPUTER, MAP, WEB PAGE, CALL, PHONE, BOOKING, CALENDAR - ALL PLAYED (PAD AND POINTER)."
                                         : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_homepc_play_check.txt"),
                              log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class HomePcCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => HomePcPlayCheck.Check(ok, what, got);
        static void Note(string s) => HomePcPlayCheck.Note(s);
        static LifeState S => LifeSimManager.State;
        Gamepad pad;
        LifeHomeScreen screen;
        float hardStop;

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        T Get<T>(string name)
        {
            var f = typeof(LifeHomeScreen).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            return f != null ? (T)f.GetValue(screen) : default;
        }

        static string Sel()
        {
            var es = EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            return go != null ? go.name : "";
        }

        static bool TextOnScreen(Func<string, bool> test) =>
            UnityEngine.Object.FindObjectsByType<Text>().Any(t => t.isActiveAndEnabled && t.text != null && test(t.text));

        IEnumerator Press(GamepadButton b)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b));
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(3);
        }

        /// <summary>Walk the pad's cursor to a control by its name, as a player
        /// would: DOWN until it is there, then the other ways. The presses are
        /// counted and reported.</summary>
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
                    if (Sel() == was && i > 2) break;   // this way has run out
                }
            }
            done(Sel().StartsWith(name) ? presses : -1);
        }

        /// <summary>A pointer at the control's own place on screen: what the
        /// ray hits first gets the click (a mouse button or a finger).</summary>
        static bool Click(GameObject target, out string hit)
        {
            hit = "nothing";
            var es = EventSystem.current;
            if (es == null || target == null) return false;
            Canvas.ForceUpdateCanvases();
            var rt = (RectTransform)target.transform;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Vector2 at = RectTransformUtility.WorldToScreenPoint(null, (corners[0] + corners[2]) * 0.5f);
            var ped = new PointerEventData(es) { position = at, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            es.RaycastAll(ped, hits);
            if (hits.Count == 0) return false;
            hit = hits[0].gameObject.name;
            var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            if (handler == null) return false;
            bool onTarget = handler == target || handler.transform.IsChildOf(target.transform);
            ExecuteEvents.Execute(handler, ped, ExecuteEvents.pointerClickHandler);
            return onTarget;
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

        /// <summary>A row of a long list: brought into view the way a drag or
        /// the wheel would, then clicked where it stands.</summary>
        IEnumerator ClickRow(string name)
        {
            var row = Find(name);
            Check(row != null, name + " is on the page");
            if (row == null) yield break;
            var sr = row.GetComponentInParent<ScrollRect>();
            if (sr != null) { MenuNavWatch.EnsureVisible(sr, (RectTransform)row.transform); Canvas.ForceUpdateCanvases(); yield return Frames(2); }
            bool ok = Click(row, out string hit);
            yield return Frames(5);
            Check(ok, "a click on " + name, hit);
        }

        void Update()
        {
            if (hardStop > 0f && Time.realtimeSinceStartup > hardStop)
            {
                Check(false, "the check finished inside its five minutes");
                Done();
            }
        }

        IEnumerator Start()
        {
            hardStop = Time.realtimeSinceStartup + 300f;
            yield return Frames(30);
            screen = FindFirstObjectByType<LifeHomeScreen>();
            Check(screen != null, "the home screen is up");
            if (screen == null) { Done(); yield break; }
            try { pad = InputSystem.AddDevice<Gamepad>(); }
            catch (Exception e) { Check(false, "a virtual pad", e.Message); Done(); yield break; }
            yield return Frames(5);

            var tabs = Get<string[]>("tabIds");
            Check(tabs != null && string.Join(",", tabs) == "main,garage,inventory,computer,phone",
                  "the strip: MAIN, MY CARS, INVENTORY, COMPUTER, PHONE", tabs != null ? string.Join(",", tabs) : "none");

            // ================= A. the pad =================
            HomePcPlayCheck.Section("A. a pad: computer, dial-up, map, the junkyard's page, CALL, the parts desk, the calendar");
            for (int i = 0; i < 3; i++) yield return Press(GamepadButton.RightShoulder);
            Check(Get<string>("tab") == "computer", "RB three times: the COMPUTER tab", Get<string>("tab"));
            Check(!LifeHomeScreen.PcOnline && TextOnScreen(t => t == "Connect To LOL"), "the dial-up is up: Connect To LOL");
            Check(Find("PcTaskbar") != null && TextOnScreen(t => t == "Start"), "the desktop's taskbar is there, with Start");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(LifeHomeScreen.PcOnline && TextOnScreen(t => t == "PLACES YOU KNOW"), "any button skips it: on line, the city map");
            int markers = UnityEngine.Object.FindObjectsByType<PcClick>().Length;
            int known = Places.Known(S).Count;
            Check(markers == known && known >= 6, "one marker for each place the player knows", markers + " markers, " + known + " known");
            Check(Find("PcMarker_" + Places.TestPlaceId) == null && FindStarts("PcMarker_club:") == null,
                  "no marker for the hidden place or for a club nobody has named");

            int n = -2;
            yield return PadTo("Btn_place_junkyard", v => n = v);
            Check(n >= 0, "the pad reaches the junkyard in the list", n + " presses, on " + Sel());
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(Get<string>("pcView") == "site" && Get<string>("pcPlace") == "junkyard" &&
                  TextOnScreen(t => t == Junkyard.YardName), "A: the junkyard's web page", Get<string>("pcView") + " " + Get<string>("pcPlace"));
            int stock = S.junkyard.Count;
            Check(stock > 0 && TextOnScreen(t => t == S.junkyard[0].label), "its stock is the yard's own (" + stock + " parts), with prices", S.junkyard[0].label);
            int moneyAtPage = S.money, jobsAtPage = S.pendingParts.Count, shelfAtPage = S.partsShelf.Count;
            Check(UnityEngine.Object.FindObjectsByType<InputField>().Length == 0, "nothing on the page takes typing (no address bar to type in)");

            n = -2;
            yield return PadTo("Btn_CALL", v => n = v);
            Check(n >= 0, "the pad reaches CALL", n + " presses, on " + Sel());
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(Get<string>("tab") == "phone" && Get<string>("phonePlace") == "junkyard" && Get<string>("phoneFrom") == "computer",
                  "A on CALL: the phone, the yard's number dialled", Get<string>("tab") + " " + Get<string>("phonePlace"));
            Check(S.money == moneyAtPage && S.pendingParts.Count == jobsAtPage && S.partsShelf.Count == shelfAtPage,
                  "the web page sold and booked nothing");

            n = -2;
            yield return PadTo("Btn_phoneopt_2", v => n = v);
            Check(n >= 0, "the pad reaches option 2", n + " presses, on " + Sel());
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(Get<string>("tab") == "junkyard", "option 2: the yard's parts desk", Get<string>("tab"));

            // A part that fits the car: ordered by the yard's own code, it is a job with a ready day.
            var car = S.ActiveCar;
            var spec = CarCatalog.Get(car.specId);
            YardPart want = null;
            Junkyard.Quote wq = default;
            foreach (var part in S.junkyard)
            {
                var q = Junkyard.GetQuote(S, car, spec, part);
                if (q.available && q.price <= S.money && q.days > 0) { want = part; wq = q; break; }
            }
            Check(want != null, "the yard has a part that fits the car and takes days to fit", want != null ? want.label + " " + wq.days + "d" : "none");
            if (want != null)
            {
                string rowName = "Btn_yard_" + want.shelf + "_" + want.label;
                n = -2;
                yield return PadTo(rowName, v => n = v);
                Check(n >= 0, "the pad reaches the part's row", n + " presses, on " + Sel());
                int money = S.money, jobs = S.pendingParts.Count;
                yield return Press(GamepadButton.South);
                yield return Frames(5);
                Check(S.pendingParts.Count == jobs + 1 && S.money == money - wq.price,
                      "A: ordered, at the yard's own price", MenuKit.Money(money - S.money) + " for " + want.label);
                var job = S.pendingParts.Count > jobs ? S.pendingParts[S.pendingParts.Count - 1] : null;
                var marks = typeof(LifeHomeScreen).GetMethod("DayMarks", BindingFlags.NonPublic | BindingFlags.Instance);
                string mark = job != null && marks != null ? (string)marks.Invoke(screen, new object[] { job.readyDay }) : "";
                Check(job != null && mark.Contains("P"), "the calendar marks the day it is ready (P, the month view)",
                      job != null ? LifeRules.DateLabel(job.readyDay) + " \"" + mark + "\"" : "no job");
            }
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "phone" && Get<string>("phonePlace") == "junkyard", "B: back at the phone, the yard still dialled", Get<string>("tab"));
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "computer" && Get<string>("pcView") == "site" && Get<string>("pcPlace") == "junkyard",
                  "B: back on the web page the call came from", Get<string>("tab") + " " + Get<string>("pcView"));
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "computer" && Get<string>("pcView") == "map", "B: the map", Get<string>("pcView"));

            // ================= B. the pointer =================
            HomePcPlayCheck.Section("B. a mouse / a finger: the marker on the map, CALL, an answer in text, an event sign-up, the calendar");
            bool ok = Click(Find("Btn_PHONE"), out string hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "phone", "a click on the PHONE tab", hit);
            ok = Click(Find("Btn_COMPUTER"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "computer" && TextOnScreen(t => t == "PLACES YOU KNOW"),
                  "a click on the COMPUTER tab: the map at once (dialled in already this session)", hit);
            ok = Click(Find("PcMarker_junkyard"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("pcView") == "site" && Get<string>("pcPlace") == "junkyard",
                  "a click on the junkyard's MARKER: its web page", hit);
            ok = Click(FindStarts("Btn_CALL"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "phone" && Get<string>("phonePlace") == "junkyard", "a click on CALL: the phone", hit);
            ok = Click(Find("Btn_phoneopt_1"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("phoneSaid").Contains("Racked today"), "option 1 answers in text", Get<string>("phoneSaid"));
            ok = Click(Find("Btn_9   BACK TO THE WEB PAGE"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "computer" && Get<string>("pcView") == "site", "9: back to the web page", hit);

            var ev = Events.ById("rookie");
            ok = Click(Find("Btn_PHONE"), out hit);
            yield return Frames(5);
            var row = Find("Btn_phone_event:rookie");
            Check(row != null, "the ROOKIE CUP's number is in the list (sanctioned: public)");
            // The list is long: bring the row under the pointer the way a drag or the wheel would.
            var sr = row != null ? row.GetComponentInParent<ScrollRect>() : null;
            if (sr != null) { MenuNavWatch.EnsureVisible(sr, (RectTransform)row.transform); Canvas.ForceUpdateCanvases(); yield return Frames(2); }
            ok = Click(row, out hit);
            yield return Frames(5);
            Check(ok && Get<string>("phonePlace") == "event:rookie", "a click on it: dialled", hit);
            int cash = S.money;
            ok = Click(Find("Btn_phoneopt_2"), out hit);
            yield return Frames(5);
            var entry = Events.ActiveEntry(S, ev);
            Check(ok && entry != null && S.money == cash - ev.fee, "option 2, SIGN UP: entered by the events' own code, the fee paid",
                  entry != null ? MenuKit.Money(cash - S.money) : hit);
            if (entry != null)
            {
                int raceDay = Events.RaceDay(ev, entry.edition, 0);
                typeof(LifeHomeScreen).GetField("tab", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, "main");
                var cv = typeof(LifeHomeScreen).GetField("calView", BindingFlags.NonPublic | BindingFlags.Instance);
                typeof(LifeHomeScreen).GetMethod("Rebuild", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(screen, null);
                cv.SetValue(screen, Enum.Parse(cv.FieldType, "Week"));
                typeof(LifeHomeScreen).GetField("calWeekDay", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, raceDay);
                typeof(LifeHomeScreen).GetMethod("Rebuild", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(screen, null);
                yield return Frames(5);
                Check(TextOnScreen(t => t == "EVENT"), "the calendar's week of " + LifeRules.DateLabel(raceDay) + " has the race: EVENT");
            }

            // ================= E. the tow truck and the taxi =================
            HomePcPlayCheck.Section("E. the tow truck and the taxi on the phone (HomeCalls)");
            S.ActiveCar.fuel = 40f;
            ok = Click(Find("Btn_PHONE"), out hit);
            yield return Frames(5);
            if (!string.IsNullOrEmpty(Get<string>("phonePlace"))) { Click(Find("Btn_0   HANG UP"), out hit); yield return Frames(5); }
            yield return ClickRow("Btn_phone_tow");
            Check(Get<string>("phonePlace") == "tow", "the tow company's number is public: dialled", Get<string>("phonePlace"));
            int fuelCost = LifeRules.CallOutRefuelCost(S.ActiveCar);
            cash = S.money;
            ok = Click(Find("Btn_phoneopt_2"), out hit);
            yield return Frames(5);
            Check(ok && S.ActiveCar.fuel >= 99.5f && S.money == cash - fuelCost,
                  "option 2, BRING FUEL: the tank is filled at the game's own call-out price", MenuKit.Money(cash - S.money));
            ok = Click(Find("Btn_phoneopt_3"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "service" && Get<string>("garageCarId") == S.activeCar,
                  "option 3, to the mechanic: the service desk, for that car", Get<string>("tab"));
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "phone" && Get<string>("phonePlace") == "tow", "B: back at the phone", Get<string>("tab"));
            Check(Find("Btn_phoneopt_6") != null && !Find("Btn_phoneopt_6").GetComponent<Button>().interactable &&
                  Find("Btn_phoneopt_7") != null && !Find("Btn_phoneopt_7").GetComponent<Button>().interactable,
                  "TOW IT HOME and THROUGH YOUR INSURER are greyed rows");

            Click(Find("Btn_0   HANG UP"), out hit);
            yield return Frames(5);
            yield return ClickRow("Btn_phone_taxi");
            Check(Get<string>("phonePlace") == "taxi", "the cab company's number is public: dialled", Get<string>("phonePlace"));
            cash = S.money;
            int ordBefore = Duty.NowOrd(S);
            ok = Click(Find("Btn_phoneopt_1"), out hit);
            yield return Frames(8);
            Check(ok && Get<string>("tab") == "dealer" && S.money == cash - HomeCalls.TaxiReturnFare,
                  "option 1, the cab to the dealership: on the lot, the fare paid", Get<string>("tab") + " " + MenuKit.Money(cash - S.money));
            Check(Duty.NowOrd(S) == ordBefore + 1, "the trip took one block", LifeRules.SlotNames[S.slotIndex]);
            Check(HomeCalls.ByTaxi(S) && !TextOnScreen(t => t.Contains("TRADE-IN")),
                  "by cab: the lot offers no trade-in of a car that is not there");
            Check(S.dealerLot.Count > 0 && TextOnScreen(t => t.Contains(CarWhere.DealerName)), "the lot's own page, with its cars", S.dealerLot.Count);
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "phone" && !HomeCalls.ByTaxi(S), "B: home again, at the phone; the visit is over", Get<string>("tab"));

            // ================= C. the unlock =================
            HomePcPlayCheck.Section("C. the unlock: a hidden place, revealed by the phone list's debug row");
            S.debugMode = true;
            typeof(LifeHomeScreen).GetField("tab", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, "phone");
            typeof(LifeHomeScreen).GetField("phonePlace", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, "");
            typeof(LifeHomeScreen).GetMethod("Rebuild", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(screen, null);
            yield return Frames(5);
            Check(Find("Btn_phone_" + Places.TestPlaceId) == null, "before: no number for it");
            var dbg = FindStarts("Btn_DEBUG - HEAR ABOUT");
            Check(dbg != null, "the debug row is on the phone list (debug careers only)");
            if (dbg != null)
            {
                var dsr = dbg.GetComponentInParent<ScrollRect>();
                if (dsr != null) { MenuNavWatch.EnsureVisible(dsr, (RectTransform)dbg.transform); Canvas.ForceUpdateCanvases(); yield return Frames(2); }
                ok = Click(dbg, out hit);
                yield return Frames(10);
                Check(ok && Places.IsKnown(S, Places.TestPlaceId), "pressed: the place is known", hit);
                // The toast waits its turn behind the one already up.
                for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 12f;)
                {
                    if (TextOnScreen(t => t.Contains("YOU HEARD ABOUT THE BACK ROOM"))) break;
                    yield return null;
                }
                Check(TextOnScreen(t => t.Contains("YOU HEARD ABOUT THE BACK ROOM")), "the toast: YOU HEARD ABOUT THE BACK ROOM");
                Check(Find("Btn_phone_" + Places.TestPlaceId) != null, "its number is in the phone list");
                ok = Click(Find("Btn_COMPUTER"), out hit);
                yield return Frames(5);
                Check(Find("PcMarker_" + Places.TestPlaceId) != null, "and its marker is on the map");
            }
            S.debugMode = false;

            // ================= D. the switch =================
            HomePcPlayCheck.Section("D. the LAB row OFF under the page: the old tabs");
            HomeMenu.On = false;
            yield return Frames(5);
            tabs = Get<string[]>("tabIds");
            Check(tabs != null && string.Join(",", tabs) == "main,garage,wheels,news" && Get<string>("tab") == "main",
                  "OFF: MAIN, MY CARS, STORED WHEELS, NEWS, standing on MAIN", tabs != null ? string.Join(",", tabs) : "none");
            Check(Find("PcTaskbar") == null, "and the desktop's taskbar is gone");
            HomeMenu.On = true;
            yield return Frames(5);
            tabs = Get<string[]>("tabIds");
            Check(tabs != null && tabs.Length == 5 && tabs[3] == "computer", "ON again: the house menu", tabs != null ? string.Join(",", tabs) : "none");

            Done();
        }

        void Done()
        {
            hardStop = 0f;
            if (pad != null) { try { InputSystem.RemoveDevice(pad); } catch { } }
            HomePcPlayCheck.Finish();
            EditorApplication.Exit(HomePcPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
