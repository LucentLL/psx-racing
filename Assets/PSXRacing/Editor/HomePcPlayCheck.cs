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
    ///      tab, the dial-up, any button skips it, the map; DOWN to the
    ///      junkyard in the list, A opens its web page (stock, prices, nothing
    ///      to type in); CALL; the phone answers in text and takes no money; B
    ///      walks back to the page and the map. Then the EVENTS BOARD: an
    ///      event's page, SIGN UP on the page (the entry paid on line), the
    ///      calendar's week has the race.
    ///   B. WITH A MOUSE (a pointer ray at the control's place on screen, the
    ///      click delivered to what the ray hits first - a touch is the same
    ///      path): the marker ON THE MAP, CALL, an answer, BACK TO THE WEB
    ///      PAGE; an event with no eligible car: the pop-up, NOT NOW, then
    ///      SIGN UP ANYWAY; the eligible car sold: the pop-up "You no longer
    ///      have an eligible car", once.
    ///   E. THE TOW TRUCK AND THE TAXI: fuel brought to the house; a cab to
    ///      the yard, a racked part paid for AT THE YARD, the calendar marks
    ///      the day it is ready; a cab to the dealership (no trade-in rows);
    ///      the paper's advert has no BUY at home, only GO AND SEE IT.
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
            PhoneLine.On = false;   // (this check walks the PHONE page; a call over the page has PhoneOverPlayCheck)
            ShopTalk.On = false;   // (the phone's old page is what this check walks; the conversations have PhonePlayCheck)
            PcWindows.On = false;   // (this check walks the computer of one page at a time; the desk with windows has DeskPlayCheck)
            // Round PCMODEL-1215: this check plays the computer filling the window (its pointer speaks the
            // window's own pixels); the computer on the modelled PC has its own check, PcModelPlayCheck.
            PcModel.On = false;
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
        /// <summary>ROUND COMPUTER 3: a page with more than one screen of controls is cut into
        /// screens (PREVIOUS / NEXT at its foot). Turn to the screen that has this control, by
        /// pressing those buttons as a player would.</summary>
        IEnumerator TurnTo(string name)
        {
            for (int i = 0; i < 12 && Find(name) == null; i++)
            {
                var prev = Find("Btn_pager_prev");
                var pb = prev != null ? prev.GetComponent<Button>() : null;
                if (pb == null || !pb.interactable) break;
                Click(prev, out _);
                yield return Frames(4);
            }
            for (int i = 0; i < 12 && Find(name) == null; i++)
            {
                var next = Find("Btn_pager_next");
                var nb = next != null ? next.GetComponent<Button>() : null;
                if (nb == null || !nb.interactable) break;
                Click(next, out _);
                yield return Frames(4);
            }
        }

        /// <summary>A list that turns with its own MORE button (the board's cards, the map's places,
        /// the phone's numbers): press it until the control shows.</summary>
        IEnumerator TurnMore(string name)
        {
            for (int i = 0; i < 10 && Find(name) == null; i++)
            {
                GameObject more = null;
                foreach (var b in UnityEngine.Object.FindObjectsByType<Button>())
                    if (b != null && b.isActiveAndEnabled && b.interactable && b.gameObject.name.EndsWith("more")) { more = b.gameObject; break; }
                if (more == null) yield break;
                Click(more, out _);
                yield return Frames(5);
            }
        }

        /// <summary>The same, for a button known by the words on it.</summary>
        IEnumerator TurnToText(string prefix)
        {
            for (int i = 0; i < 12 && ButtonText(prefix) == null; i++)
            {
                var prev = Find("Btn_pager_prev");
                var pb = prev != null ? prev.GetComponent<Button>() : null;
                if (pb == null || !pb.interactable) break;
                Click(prev, out _);
                yield return Frames(4);
            }
            for (int i = 0; i < 12 && ButtonText(prefix) == null; i++)
            {
                var next = Find("Btn_pager_next");
                var nb = next != null ? next.GetComponent<Button>() : null;
                if (nb == null || !nb.interactable) break;
                Click(next, out _);
                yield return Frames(4);
            }
        }

        IEnumerator ClickRow(string name)
        {
            if (Find(name) == null) yield return TurnTo(name);
            if (Find(name) == null) yield return TurnMore(name);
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

        void SetTab(string t)
        {
            typeof(LifeHomeScreen).GetField("tab", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, t);
            typeof(LifeHomeScreen).GetMethod("Rebuild", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(screen, null);
        }

        // ---- the owner's rule, in the running game: a control is ON SCREEN, wholly, with the page at rest ----
        static Rect PxRect(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(null, c[0]), b = RectTransformUtility.WorldToScreenPoint(null, c[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        static bool OnScreen(GameObject go)
        {
            if (go == null || !go.activeInHierarchy) return false;
            Canvas.ForceUpdateCanvases();
            var r = PxRect((RectTransform)go.transform);
            var area = new Rect(0f, 0f, Screen.width, Screen.height);
            for (var p = go.transform.parent; p != null; p = p.parent)
            {
                if (p.GetComponent<RectMask2D>() == null) continue;
                var m = PxRect((RectTransform)p);
                area = Rect.MinMaxRect(Mathf.Max(area.xMin, m.xMin), Mathf.Max(area.yMin, m.yMin), Mathf.Min(area.xMax, m.xMax), Mathf.Min(area.yMax, m.yMax));
            }
            const float Tol = 2f;
            return r.xMin >= area.xMin - Tol && r.xMax <= area.xMax + Tol && r.yMin >= area.yMin - Tol && r.yMax <= area.yMax + Tol;
        }

        /// <summary>Every button that can be pressed and every click target, on screen at once.</summary>
        static bool AllControlsOnScreen(out string off)
        {
            var names = new List<string>();
            foreach (var s in UnityEngine.Object.FindObjectsByType<Selectable>())
                if (s != null && s.isActiveAndEnabled && s.IsInteractable() && !OnScreen(s.gameObject)) names.Add(s.gameObject.name);
            foreach (var c in UnityEngine.Object.FindObjectsByType<PcClick>())
                if (c != null && c.isActiveAndEnabled && !OnScreen(c.gameObject)) names.Add(c.gameObject.name);
            off = names.Count == 0 ? "all on screen" : names.Count + " off screen: " + string.Join(", ", names.Take(5).ToArray());
            return names.Count == 0;
        }

        static bool Greyed(string name)
        {
            var go = Find(name);
            var b = go != null ? go.GetComponent<Button>() : null;
            return b != null && !b.interactable;
        }

        IEnumerator Start()
        {
            hardStop = Time.realtimeSinceStartup + 480f;
            yield return Frames(30);
            screen = FindFirstObjectByType<LifeHomeScreen>();
            Check(screen != null, "the home screen is up");
            if (screen == null) { Done(); yield break; }
            try { pad = InputSystem.AddDevice<Gamepad>(); }
            catch (Exception e) { Check(false, "a virtual pad", e.Message); Done(); yield break; }
            yield return Frames(5);

            var tabs = Get<string[]>("tabIds");
            string strip = GarageRoom.Ready ? "main,garage,computer,phone" : "main,garage,inventory,computer,phone";   // (garage153: what the inventory held is in the garage)
            Check(tabs != null && string.Join(",", tabs) == strip,
                  "the strip: " + strip, tabs != null ? string.Join(",", tabs) : "none");
            var rookie = Events.ById("rookie");
            string hit;
            bool ok;
            int n = -2;

            // ================= A. the pad =================
            HomePcPlayCheck.Section("A. a pad: computer, dial-up, map, the junkyard's page, CALL; the events board, SIGN UP on the page, the calendar");
            for (int i = 0; i < 3; i++) yield return Press(GamepadButton.RightShoulder);
            Check(Get<string>("tab") == "computer", "RB three times: the COMPUTER tab", Get<string>("tab"));
            // ROUND COMPUTER 2: the desktop first, with icons that each do something.
            int icons = 0;
            foreach (var id in new[] { "map", "events", "herald", "phonebook", "calendar", "lol" }) if (OnScreen(Find("Btn_icon_" + id))) icons++;
            Check(Get<string>("pcView") == "desktop" && icons == 6 && !LifeHomeScreen.PcOnline,
                  "the Windoors 98 desktop: six icons, all on screen, not dialled in yet", icons + " icons");
            Check(Find("PcTaskbar") != null && TextOnScreen(t => t == "Start") && TextOnScreen(t => t == "Windoors 98"),
                  "the taskbar with Start, and the desktop's name");
            // START with a pad: Y opens it, down / A walks it, B closes a level.
            yield return Press(GamepadButton.North);
            yield return Frames(5);
            Check(Get<bool>("pcStart") && OnScreen(Find("Btn_start_programs")) && OnScreen(Find("Btn_start_places")) &&
                  OnScreen(Find("Btn_start_settings")) && OnScreen(Find("Btn_start_shutdown")) && Sel().StartsWith("Btn_start_"),
                  "Y: the Start menu - PROGRAMS, PLACES, SETTINGS, SHUT DOWN, the cursor on it", Sel());
            n = -2;
            yield return PadTo("Btn_start_settings", v => n = v);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(n >= 0 && Get<string>("pcStartSub") == "settings" && Find("Btn_start_dark") != null, "A on SETTINGS: the theme", Get<string>("pcStartSub"));
            n = -2;
            yield return PadTo("Btn_start_dark", v => n = v);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            var menu = Find("PcStartMenu");
            float face = menu != null ? menu.GetComponent<Image>().color.r : 1f;
            Check(n >= 0 && LifeHomeScreen.PcNight && face < 0.4f, "A on DARK THEME: dark windows", "face " + face.ToString("0.00"));
            n = -2;
            yield return PadTo("Btn_start_light", v => n = v);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            menu = Find("PcStartMenu");
            face = menu != null ? menu.GetComponent<Image>().color.r : 0f;
            Check(n >= 0 && !LifeHomeScreen.PcNight && face > 0.6f, "A on LIGHT THEME: the grey 1990s look again", "face " + face.ToString("0.00"));
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<bool>("pcStart") && Get<string>("pcStartSub") == "", "B: back to START's first menu", Get<string>("pcStartSub"));
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(!Get<bool>("pcStart") && Get<string>("tab") == "computer" && Get<string>("pcView") == "desktop", "B: the menu closes, the desktop");
            // The map's icon: the first thing that needs the net, so the dial-up comes up now.
            n = -2;
            yield return PadTo("Btn_icon_map", v => n = v);
            Check(n >= 0, "the pad reaches the CITY MAP icon", n + " presses, on " + Sel());
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(!LifeHomeScreen.PcOnline && TextOnScreen(t => t == "Connect To " + KolNet.Name), "A on CITY MAP: the dial-up, once a session: Connect To " + KolNet.Name);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(LifeHomeScreen.PcOnline && (Get<string>("pcView") == "map" && Find("PcMap") != null), "any button skips it: on line, the city map");
            Check(OnScreen(Find("Btn_< BACK")) && OnScreen(Find("Btn_HOME")) && Find("Btn_MAP") != null && OnScreen(Find("Btn_X")),
                  "the window's bar: BACK, HOME, MAP, and X, on screen");
            Check(AllControlsOnScreen(out string offMap), "every control of the map window is on screen at rest", offMap);
            int markers = UnityEngine.Object.FindObjectsByType<PcClick>().Count(c => c.gameObject.name.StartsWith("PcMarker_"));   // (START is a click target too)
            int listed = Places.Listed(S).Count;
            Check(markers == listed && listed == 9, "one marker for each place on the map (v32: the insurer is the ninth)", markers + " markers, " + listed + " listed");
            Check(Find("PcMarker_" + Places.TestPlaceId) == null && FindStarts("PcMarker_club:") == null && FindStarts("PcMarker_event:") == null,
                  "no marker for the hidden place, for a club nobody has named, or for an event (they are posted on the board)");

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
            n = -2;
            yield return PadTo("Btn_phoneopt_1", v => n = v);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(n >= 0 && Get<string>("phoneSaid").Contains("Racked today"), "option 1 is answered in text", Get<string>("phoneSaid"));
            n = -2;
            yield return PadTo("Btn_phoneopt_2", v => n = v);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(n >= 0 && Get<string>("tab") == "phone" && Get<string>("phoneSaid").Contains("Cash at the counter"),
                  "option 2, HOW DO I BUY: at the counter, in person", Get<string>("phoneSaid"));
            // round MENU-OPEN: the hold is built (section G1 plays it); the row is live while nothing is held.
            Check(!Greyed("Btn_phoneopt_3") && ButtonHas("HOLD A PART FOR ME") != null, "HOLD A PART FOR ME is a live row (the hold: section G1)");
            Check(S.money == moneyAtPage && S.pendingParts.Count == jobsAtPage && S.partsShelf.Count == shelfAtPage,
                  "the web page and the phone sold and booked nothing");
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "computer" && Get<string>("pcView") == "site" && Get<string>("pcPlace") == "junkyard",
                  "B: back on the web page the call came from", Get<string>("tab") + " " + Get<string>("pcView"));
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "computer" && Get<string>("pcView") == "map", "B: the map", Get<string>("pcView"));

            n = -2;
            yield return PadTo("Btn_place_" + Places.BoardId, v => n = v);
            Check(n >= 0, "the pad reaches the EVENTS BOARD in the list", n + " presses, on " + Sel());
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            // ROUND COMPUTER 3: the board shows the cards that fit and MORE EVENTS turns it (no card under
            // the fold). Every sanctioned event is a link on one of its screens; every control is on screen.
            int posted = Events.OfKind(false).Count, links = 0;
            var seenLinks = new HashSet<string>();
            bool boardOnScreen = AllControlsOnScreen(out string offBoardNow);
            for (int turn = 0; turn < 8; turn++)
            {
                foreach (var ev in Events.OfKind(false)) if (Find("Btn_board_" + ev.id) != null) seenLinks.Add(ev.id);
                var moreEvents = Find("Btn_board_more");
                if (moreEvents == null || seenLinks.Count >= posted) break;
                Click(moreEvents, out _);
                yield return Frames(5);
            }
            links = seenLinks.Count;
            Check(Get<string>("pcPlace") == Places.BoardId && links == posted && posted > 0,
                  "the board posts every sanctioned event, each a link (MORE EVENTS turns it)", links + " of " + posted);
            Check(boardOnScreen, "the board: every card shown, MORE EVENTS and the status bar's back are on screen at rest", offBoardNow);
            yield return TurnMore("Btn_board_rookie");
            Check(TextOnScreen(t => t.Contains("NO TRAFFIC")), "and says it plainly: sanctioned events run with NO TRAFFIC");
            // The board is cards now (owner, 2026-12-13: not a spreadsheet): a round badge, a bar of chips, a mark per race.
            {
                var card = Find("Btn_board_rookie");
                int badges = 0, bars = 0, marks = 0;
                if (card != null) foreach (Transform c in card.transform)
                {
                    if (c.name == "EvBadgeRing") badges++;
                    if (c.name == "EvBar") bars++;
                    if (c.name.StartsWith("EvMark_")) marks++;
                }
                Check(badges == 1 && bars == 1 && marks == rookie.races.Length && Find("PcTh") == null,
                      "each posting is a card: a round badge, a bar, one mark per race, and no table on the page",
                      badges + " badge, " + bars + " bar, " + marks + " marks of " + rookie.races.Length);
                Check(Find("EvStatus") != null && Find("Btn_EvBack") != null && TextOnScreen(t => t == MenuKit.Money(S.money)),
                      "the status bar is at the foot: back, the date, the money, the car");
            }
            bool streetPosted = false;
            foreach (var ev in Events.OfKind(true)) if (Find("Btn_board_" + ev.id) != null) streetPosted = true;
            Check(!streetPosted, "no street event is posted there");
            n = -2;
            yield return PadTo("Btn_board_rookie", v => n = v);
            Check(n >= 0, "the pad reaches the ROOKIE CUP's link", n + " presses, on " + Sel());
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            // Round MENUS-1214: the event's page no longer scrolls in its box; it is cut into screens of whole
            // rows and PAGE DOWN / PAGE UP on the bar turn them. Its parts are looked for over its screens
            // (pressed as a player would), and the page is left on its first screen again.
            bool evBanner = Find("EvBanner") != null, evRoad = false, evPrize = false, evMoney = false, evTable = false;
            int evScreens = 1;
            for (int scr = 0; scr < 8; scr++)
            {
                evRoad |= Find("EvRoad_" + (rookie.races.Length - 1)) != null;
                evPrize |= Find("EvPrize_6") != null;
                evMoney |= TextOnScreen(t => t == MenuKit.Money(rookie.prizes[0]));
                evTable |= Find("PcTh") != null;
                var down = Find("Btn_PAGE DOWN");
                var db = down != null ? down.GetComponent<Button>() : null;
                if (db == null || !db.interactable) break;
                Click(down, out _);
                evScreens++;
                yield return Frames(4);
            }
            for (int scr = 0; scr < 8; scr++)
            {
                var up = Find("Btn_PAGE UP");
                var ub = up != null ? up.GetComponent<Button>() : null;
                if (ub == null || !ub.interactable) break;
                Click(up, out _);
                yield return Frames(4);
            }
            Check(Get<string>("pcPlace") == "event:rookie" && evBanner && evRoad && evPrize && !evTable && evMoney,
                  "A: the event's page: the banner, a block per race (its road on a pill), six numbered prize tiles, no table",
                  Get<string>("pcPlace") + ", " + evScreens + " screen(s)");
            Check(Find("Btn_CALL event:rookie") == null, "no CALL on an event's page");
            n = -2;
            yield return PadTo("Btn_SIGNUP rookie", v => n = v);
            Check(n >= 0, "the pad reaches SIGN UP", n + " presses, on " + Sel());
            int cash = S.money;
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            var entry = Events.ActiveEntry(S, rookie);
            Check(entry != null && S.money == cash - rookie.fee && Get<string>("tab") == "computer",
                  "A on SIGN UP: entered by the events' own code, the entry paid on line, still on the page",
                  entry != null ? MenuKit.Money(cash - S.money) : Get<string>("tab"));
            Check(Greyed("Btn_SIGNUP rookie") && TextOnScreen(t => t == "SIGNED UP") && Find("EvStampRing") != null,
                  "the round button is now the SIGNED UP stamp");
            Check(Find("Btn_WITHDRAW rookie") != null == (Events.WithdrawRefusal(S, rookie) == null), "and WITHDRAW is there while the game allows it",
                  Events.WithdrawRefusal(S, rookie) ?? "allowed");
            if (entry != null)
            {
                int raceDay = Events.RaceDay(rookie, entry.edition, 0);
                SetTab("main");
                var cv = typeof(LifeHomeScreen).GetField("calView", BindingFlags.NonPublic | BindingFlags.Instance);
                cv.SetValue(screen, Enum.Parse(cv.FieldType, "Week"));
                typeof(LifeHomeScreen).GetField("calWeekDay", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, raceDay);
                SetTab("main");
                yield return Frames(5);
                Check(TextOnScreen(t => t == "EVENT"), "the calendar's week of " + LifeRules.DateLabel(raceDay) + " has the race: EVENT");
                cv.SetValue(screen, Enum.Parse(cv.FieldType, "Day"));
                SetTab("computer");
                yield return Frames(5);
            }
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("pcPlace") == Places.BoardId && Get<string>("pcView") == "site", "B: back to the board", Get<string>("pcPlace"));
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("pcView") == "map", "B: the map", Get<string>("pcView"));

            // ================= B. the pointer =================
            HomePcPlayCheck.Section("B. a mouse / a finger: the marker, CALL, an answer; the two eligibility pop-ups");
            ok = Click(Find("Btn_PHONE"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "phone", "a click on the PHONE tab", hit);
            // ROUND COMPUTER 2: the phone is a grid of tiles, every one on screen; a call's options likewise.
            int tiles = 0, tilesOn = 0;
            foreach (var pl in Places.Listed(S))
            {
                if (!pl.HasPhone) continue;
                tiles++;
                if (OnScreen(Find("Btn_phone_" + pl.id))) tilesOn++;
            }
            Check(tiles >= 8 && tilesOn == tiles && AllControlsOnScreen(out string offPhone),
                  "the phone: every number is a tile on screen, nothing to scroll to", tilesOn + " of " + tiles);
            ok = Click(Find("Btn_phone_tow"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("phonePlace") == "tow" && AllControlsOnScreen(out string offCall) && OnScreen(Find("Btn_0   HANG UP")),
                  "a call (the tow truck): every option and HANG UP on screen at once", hit);
            Click(Find("Btn_0   HANG UP"), out hit);
            yield return Frames(5);
            // START with a pointer: a click on the button, PLACES, a place's page, HOME, an icon.
            ok = Click(Find("Btn_COMPUTER"), out hit);
            yield return Frames(5);
            ok = Click(Find("PcStart"), out hit);
            yield return Frames(5);
            Check(ok && Get<bool>("pcStart"), "a click on START: the menu opens (it did nothing before)", hit);
            ok = Click(Find("Btn_start_places"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("pcStartSub") == "places" && AllControlsOnScreen(out string offPlaces),
                  "PLACES: every place the player knows, all on screen", Places.Listed(S).Count + " places");
            ok = Click(Find("Btn_start_place_junkyard"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("pcView") == "site" && Get<string>("pcPlace") == "junkyard" && !Get<bool>("pcStart"),
                  "a place in the menu: straight to its page", hit);
            Check(AllControlsOnScreen(out string offSite) && OnScreen(Find("Btn_< BACK")) && OnScreen(Find("Btn_HOME")) && OnScreen(Find("Btn_MAP")),
                  "the page: BACK, HOME, MAP and CALL on screen, the page's text in its own box", offSite);
            ok = Click(Find("Btn_HOME"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("pcView") == "desktop", "HOME: the desktop", Get<string>("pcView"));
            ok = Click(Find("Btn_icon_phonebook"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "phone", "the PHONE BOOK icon: the phone", Get<string>("tab"));
            ok = Click(Find("Btn_COMPUTER"), out hit);
            yield return Frames(5);
            ok = Click(Find("Btn_icon_map"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("pcView") == "map" && (Get<string>("pcView") == "map" && Find("PcMap") != null),
                  "the CITY MAP icon: the map at once (dialled in already this session)", hit);
            ok = Click(Find("Btn_PHONE"), out hit);
            yield return Frames(5);
            ok = Click(Find("Btn_COMPUTER"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "computer" && (Get<string>("pcView") == "map" && Find("PcMap") != null),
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
            Check(ok && Get<string>("phoneSaid").Contains("Racked today"), "option 1 answers in text", hit);
            ok = Click(Find("Btn_9   BACK TO THE WEB PAGE"), out hit);
            yield return Frames(5);
            Check(ok && Get<string>("tab") == "computer" && Get<string>("pcView") == "site", "9: back to the web page", hit);

            // An event the garage has no car for: the pop-up, both ways out.
            S.racingRep = 100f;
            EventDef noCar = null;
            foreach (var ev in Events.OfKind(false))
                if (Events.ActiveEntry(S, ev) == null && Events.SignUpRefusal(S, ev) == null && !Events.HasEligibleCar(S, ev)) { noCar = ev; break; }
            Check(noCar != null, "a sanctioned event open to sign-up that no car in the garage meets", noCar != null ? noCar.name + " (" + Events.RuleWords(noCar) + ")" : "none");
            if (noCar != null)
            {
                ok = Click(Find("Btn_MAP"), out hit);
                yield return Frames(5);
                ok = Click(Find("PcMarker_" + Places.BoardId), out hit);
                yield return Frames(5);
                Check(ok && Get<string>("pcPlace") == Places.BoardId, "a click on the EVENTS BOARD's marker", hit);
                yield return ClickRow("Btn_board_" + noCar.id);
                Check(Get<string>("pcPlace") == "event:" + noCar.id, "a click on the event's link: its page", Get<string>("pcPlace"));
                cash = S.money;
                ok = Click(Find("Btn_SIGNUP " + noCar.id), out hit);
                yield return Frames(5);
                Check(ok && Get<string>("tab") == "popup" && TextOnScreen(t => t.Contains("don't currently have an eligible car")) &&
                      TextOnScreen(t => t.Contains(noCar.name)),
                      "SIGN UP with no eligible car: the pop-up says so, naming the event", hit);
                Check(Find("Btn_popup_yes") != null && Find("Btn_popup_no") != null && Sel().StartsWith("Btn_popup"),
                      "it has two buttons, and the pad's cursor is on one", Sel());
                Check(Events.ActiveEntry(S, noCar) == null && S.money == cash, "nothing is signed or paid while it is up");
                ok = Click(Find("Btn_popup_no"), out hit);
                yield return Frames(5);
                Check(ok && Get<string>("tab") == "computer" && Events.ActiveEntry(S, noCar) == null && S.money == cash,
                      "NOT NOW: back on the page, not entered, nothing paid", Get<string>("tab"));
                ok = Click(Find("Btn_SIGNUP " + noCar.id), out hit);
                yield return Frames(5);
                // The pad this time: A on the button the cursor is on (SIGN UP ANYWAY).
                n = -2;
                yield return PadTo("Btn_popup_yes", v => n = v);
                yield return Press(GamepadButton.South);
                yield return Frames(5);
                Check(n >= 0 && Events.ActiveEntry(S, noCar) != null && S.money == cash - noCar.fee && Get<string>("tab") == "computer",
                      "SIGN UP ANYWAY (pad): entered without the car, the entry paid", MenuKit.Money(cash - S.money));
            }

            // The last eligible car sold: the pop-up, once.
            var civic = S.ActiveCar;
            CarSpec big = null;
            foreach (var c in CarCatalog.All)
                if (!c.IsRaceCar && !c.IsRallyCar && Events.RuleRefusal(rookie, c, CarSpec.ToHp(c.hp)) != null &&
                    PSXRacing.OnFoot.CarShell.DefFor(c) != null) { big = c; break; }
            Check(big != null, "a second car the ROOKIE CUP does not take", big?.name);
            if (big != null && entry != null)
            {
                var second = CarMarket.MakeOwnedCar(S, big, 80, 30000f, big.price);
                if (!S.cars.Contains(second)) S.cars.Add(second);
                second.fuel = 60f;
                CarMarket.QuickSell(S, civic);
                Check(!S.cars.Contains(civic) && Events.lostCarNotices.Count == 1, "the Civic is sold (the game's own sale): one notice is waiting",
                      Events.lostCarNotices.Count);
                LifeSimManager.Save();
                ok = Click(Find("Btn_MAIN"), out hit);
                yield return Frames(5);
                Check(Get<string>("tab") == "popup" && TextOnScreen(t => t.StartsWith("You no longer have an eligible car for the " + rookie.name + " on ")),
                      "the next page is the pop-up: You no longer have an eligible car for the ROOKIE CUP on <date>", Get<string>("tab"));
                Check(Find("Btn_popup_no") != null && Find("Btn_popup_yes") == null, "one button: OK");
                yield return Press(GamepadButton.East);
                yield return Frames(5);
                Check(Get<string>("tab") == "main", "B (or OK) closes it: MAIN", Get<string>("tab"));
                ok = Click(Find("Btn_PHONE"), out hit);
                yield return Frames(5);
                Check(Get<string>("tab") == "phone" && Events.lostCarNotices.Count == 0 && Events.ActiveEntry(S, rookie) == entry,
                      "it is said once; the entry stands", Get<string>("tab"));
            }

            // ================= E. the tow truck and the taxi =================
            HomePcPlayCheck.Section("E. the tow truck and the taxi on the phone; money changes hands in person");
            S.ActiveCar.fuel = 40f;
            ok = Click(Find("Btn_PHONE"), out hit);
            yield return Frames(5);
            if (!string.IsNullOrEmpty(Get<string>("phonePlace"))) { Click(Find("Btn_0   HANG UP"), out hit); yield return Frames(5); }
            Check(Find("Btn_phone_event:rookie") == null && Find("Btn_phone_" + Places.BoardId) == null,
                  "the phone list has no number for an event or for the board");
            yield return ClickRow("Btn_phone_tow");
            Check(Get<string>("phonePlace") == "tow", "the tow company's number is public: dialled", Get<string>("phonePlace"));
            int fuelCost = LifeRules.CallOutRefuelCost(S.ActiveCar);
            cash = S.money;
            ok = Click(Find("Btn_phoneopt_2"), out hit);
            yield return Frames(5);
            Check(ok && S.ActiveCar.fuel >= 99.5f && S.money == cash - fuelCost,
                  "option 2, BRING FUEL: the tank is filled at the game's own call-out price, paid to the driver", MenuKit.Money(cash - S.money));
            Check(!Greyed("Btn_phoneopt_3") && !Greyed("Btn_phoneopt_4") && !Greyed("Btn_phoneopt_5"),
                  "v32: TAKE IT TO, SEND THE TRUCK and the insurer' number are live rows (round 1 had them greyed)");

            Click(Find("Btn_0   HANG UP"), out hit);
            yield return Frames(5);
            yield return ClickRow("Btn_phone_taxi");
            Check(Get<string>("phonePlace") == "taxi", "the cab company's number is public: dialled", Get<string>("phonePlace"));
            cash = S.money;
            int ordBefore = Duty.NowOrd(S);
            ok = Click(Find("Btn_phoneopt_4"), out hit);
            yield return Frames(8);
            Check(ok && Get<string>("tab") == "junkyard" && S.money == cash - HomeCalls.TaxiReturnFare && Duty.NowOrd(S) == ordBefore + 1,
                  "option 4, the cab to the yard: at its counter, the fare paid to the driver, one block", Get<string>("tab") + " " + MenuKit.Money(cash - S.money));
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
                int money = S.money, jobs = S.pendingParts.Count;
                yield return ClickRow("Btn_yard_" + want.shelf + "_" + want.label);
                Check(S.pendingParts.Count == jobs + 1 && S.money == money - wq.price,
                      "paid for AT THE YARD, at the yard's own price", MenuKit.Money(money - S.money) + " for " + want.label);
                var job = S.pendingParts.Count > jobs ? S.pendingParts[S.pendingParts.Count - 1] : null;
                var marks = typeof(LifeHomeScreen).GetMethod("DayMarks", BindingFlags.NonPublic | BindingFlags.Instance);
                string mark = job != null && marks != null ? (string)marks.Invoke(screen, new object[] { job.readyDay }) : "";
                Check(job != null && mark.Contains("P"), "the calendar marks the day it is ready (P, the month view)",
                      job != null ? LifeRules.DateLabel(job.readyDay) + " \"" + mark + "\"" : "no job");
            }
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "phone", "B: home again, at the phone", Get<string>("tab"));

            cash = S.money;
            ordBefore = Duty.NowOrd(S);
            ok = Click(Find("Btn_phoneopt_1"), out hit);
            yield return Frames(8);
            Check(ok && Get<string>("tab") == "dealer" && S.money == cash - HomeCalls.TaxiReturnFare && Duty.NowOrd(S) == ordBefore + 1,
                  "option 1, the cab to the dealership: on the lot, the fare paid, one block", Get<string>("tab") + " " + MenuKit.Money(cash - S.money));
            Check(HomeCalls.ByTaxi(S) && !TextOnScreen(t => t.Contains("TRADE-IN")),
                  "by cab: the lot offers no trade-in of a car that is not there");
            Check(S.dealerLot.Count > 0 && TextOnScreen(t => t.Contains(CarWhere.DealerName)), "the lot's own page, with its cars", S.dealerLot.Count);
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "phone" && !HomeCalls.ByTaxi(S), "B: home again; the visit is over", Get<string>("tab"));

            // The paper's advert: a visit to arrange, no till.
            Click(Find("Btn_0   HANG UP"), out hit);
            yield return Frames(5);
            yield return ClickRow("Btn_phone_herald");
            if (S.newspaper != null && S.newspaper.Count > 0)
            {
                cash = S.money;
                int owned = S.cars.Count;
                ok = Click(Find("Btn_phoneopt_2"), out hit);
                yield return Frames(5);
                bool visit = false, till = false;
                foreach (var b in UnityEngine.Object.FindObjectsByType<Button>())
                {
                    var bt = b.GetComponentInChildren<Text>();
                    if (bt == null || !b.isActiveAndEnabled) continue;
                    if (bt.text.StartsWith("GO AND SEE IT")) visit = true;
                    if (bt.text.StartsWith("CASH")) till = true;
                }
                Check(ok && Get<string>("tab") == "buy" && visit && !till && TextOnScreen(t => t.StartsWith("You buy it at the seller's")),
                      "an advert's page at home: GO AND SEE IT, and no BUY (a car is bought at the seller's)", Get<string>("tab"));
                Check(S.money == cash && S.cars.Count == owned, "nothing was bought");
                yield return Press(GamepadButton.East);
                yield return Frames(5);
                yield return Press(GamepadButton.East);
                yield return Frames(5);
                Check(Get<string>("tab") == "phone", "B, B: the classifieds, then the phone", Get<string>("tab"));
            }
            else Check(false, "the paper has a car for sale");

            // ================= C. the unlock =================
            HomePcPlayCheck.Section("C. the unlock: a hidden place, revealed by the phone list's debug row");
            S.debugMode = true;
            typeof(LifeHomeScreen).GetField("phonePlace", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, "");
            SetTab("phone");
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
                typeof(LifeHomeScreen).GetField("pcView", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, "map");
                ok = Click(Find("Btn_COMPUTER"), out hit);
                yield return Frames(5);
                Check(Find("PcMarker_" + Places.TestPlaceId) != null, "and its marker is on the map");
            }
            S.debugMode = false;

            yield return Shops();
            yield return NightShift();
            yield return MenuOpen();   // round MENU-OPEN

            // ================= H. round COMPUTER 3: no option under the fold =================
            HomePcPlayCheck.Section("H. the no-scroll rule in the running game: MY CARS on one screen, the car's menu, a page that turns in screens");
            SetField("garageList", false);
            SetTab("garage");
            yield return Frames(5);
            Check(AllControlsOnScreen(out string offGarage) && Find(GarageRoom.Ready ? "Btn_garage_box" : "Btn_TOOLBOX") != null && Find("Btn_ALL MY CARS") != null,
                  "MY CARS: the stage and one row under it (TOOLBOX, the fuel truck, ALL MY CARS, the tapes), every control on screen", offGarage);
            ok = Click(Find("Btn_ALL MY CARS"), out hit);
            yield return Frames(5);
            Check(ok && FindStarts("Btn_CAR_") != null && AllControlsOnScreen(out string offList), "ALL MY CARS: the list of cars, a page of its own, on screen", hit);
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<string>("tab") == "garage" && Find("Btn_ALL MY CARS") != null, "B: the stage again", Get<string>("tab"));
            SetField("garageCarId", S.ActiveCar.id);
            SetTab("carmenu");
            yield return Frames(5);
            Check(AllControlsOnScreen(out string offCar) && ButtonText("SPECS") != null && ButtonText("PARTS + TUNING") != null,
                  "the car's menu: what you can do with it is under the stage, every control on screen", offCar);
            SetTab("tune");
            yield return Frames(5);
            bool tuneOnScreen = AllControlsOnScreen(out string offTune);
            Check(Find("Btn_pager_next") == null && Find("Btn_BRAKES") != null && tuneOnScreen,
                  "PARTS + TUNING is one screen of tiles, no pages to turn (PartsShopPlayCheck plays it)", offTune);
            SetTab("main");
            yield return Frames(5);

            // ================= I. round MENUS-1214 part B: the dealer's site with pictures =================
            HomePcPlayCheck.Section("I. the dealer's site: a line-up of cards with pictures, a page for one car, NEXT CAR; nothing scrolls");
            yield return DealerSite();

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
            Check(tabs != null && string.Join(",", tabs) == strip, "ON again: the house menu", tabs != null ? string.Join(",", tabs) : "none");

            Done();
        }

        /// <summary>The active button whose own label starts with this text.</summary>
        static Button ButtonText(string prefix)
        {
            foreach (var b in UnityEngine.Object.FindObjectsByType<Button>())
            {
                if (!b.isActiveAndEnabled) continue;
                foreach (var t in b.GetComponentsInChildren<Text>())
                    if (t.text != null && t.text.StartsWith(prefix)) return b;
            }
            return null;
        }

        IEnumerator ClickText(string prefix, Action<bool> done)
        {
            if (ButtonText(prefix) == null) yield return TurnToText(prefix);
            var b = ButtonText(prefix);
            if (b == null) { Note("no button \"" + prefix + "\""); done(false); yield break; }
            var sr = b.GetComponentInParent<ScrollRect>();
            if (sr != null) { MenuNavWatch.EnsureVisible(sr, (RectTransform)b.transform); Canvas.ForceUpdateCanvases(); yield return Frames(2); }
            string hit = "not pressed";
            bool ok = b.interactable && Click(b.gameObject, out hit);
            yield return Frames(6);
            if (!ok) Note("\"" + prefix + "\": interactable " + b.interactable + ", hit " + hit);
            done(ok);
        }

        static int LotCards(out int withPicture)
        {
            int cards = 0;
            withPicture = 0;
            foreach (var b in UnityEngine.Object.FindObjectsByType<Button>())
            {
                if (b == null || !b.isActiveAndEnabled || !b.gameObject.name.StartsWith("Lot_")) continue;
                cards++;
                var raw = b.GetComponentInChildren<RawImage>();
                if (raw != null && raw.texture != null && raw.color.a > 0.5f) withPicture++;
            }
            return cards;
        }

        /// <summary>
        /// I. THE DEALER'S SITE (round MENUS-1214 part B): the line-up opens at once and its
        /// pictures arrive one a frame; a pad opens a car's page; NEXT CAR walks the whole lot
        /// on that page; B goes back to the line-up; the LAB row OFF is the text table.
        /// </summary>
        IEnumerator DealerSite()
        {
            LifeHomeScreen.PcOnline = true;
            DealerPics.On = true;
            CarPics.Clear();
            if (S.dealerLot.Count == 0) CarMarket.RefreshLot(S);
            SetField("pcView", "site");
            SetField("pcPlace", "dealer");
            SetField("pcCarShow", -1);
            SetField("pcPageScroll", 0f);
            float t0 = Time.realtimeSinceStartup;
            SetTab("computer");
            float openMs = (Time.realtimeSinceStartup - t0) * 1000f;
            int cards = LotCards(out int pics);
            Check(cards > 0 && pics == 0 && Find("PcDealerMark") != null && Find("PcTh") == null,
                  "the dealer's page: a line-up of cards, built before any picture is drawn (no table)",
                  cards + " cards, " + pics + " pictures yet; the page built in " + openMs.ToString("0") + " ms");
            float worst = 0f;
            int frames = 0;
            while (frames < 90 && pics < cards)
            {
                float f0 = Time.realtimeSinceStartup;
                yield return null;
                worst = Mathf.Max(worst, (Time.realtimeSinceStartup - f0) * 1000f);
                frames++;
                cards = LotCards(out pics);
            }
            Check(pics == cards && cards > 0, "every card has its car's picture, one a frame",
                  pics + " of " + cards + " in " + frames + " frames; slowest frame " + worst.ToString("0") + " ms; slowest picture " +
                  CarPics.MaxMs.ToString("0.0") + " ms, all " + CarPics.Rendered + " in " + CarPics.TotalMs.ToString("0") + " ms");
            Check(AllControlsOnScreen(out string offLine), "the line-up: every control on screen", offLine);
            // A pad: DOWN from where the cursor stands until it is on a card (as a player would), and every
            // card of the screen is reached from there over the pad's own links (up / down / left / right).
            int n = 0;
            string startSel = Sel();
            for (int i = 0; i < 12 && !Sel().StartsWith("Lot_"); i++) { yield return Press(GamepadButton.DpadDown); n++; }
            int linked = 0;
            {
                var es = EventSystem.current;
                var from = es != null && es.currentSelectedGameObject != null ? es.currentSelectedGameObject.GetComponent<Selectable>() : null;
                var seenSel = new HashSet<Selectable>();
                var queue = new Queue<Selectable>();
                if (from != null) { seenSel.Add(from); queue.Enqueue(from); }
                while (queue.Count > 0 && seenSel.Count < 400)
                {
                    var cur = queue.Dequeue();
                    foreach (var nx in new[] { cur.FindSelectableOnUp(), cur.FindSelectableOnDown(), cur.FindSelectableOnLeft(), cur.FindSelectableOnRight() })
                        if (nx != null && nx.isActiveAndEnabled && seenSel.Add(nx)) queue.Enqueue(nx);
                }
                foreach (var one in seenSel) if (one.gameObject.name.StartsWith("Lot_")) linked++;
            }
            Check(Sel().StartsWith("Lot_") && linked == cards, "a pad: DOWN to the cards, and its links reach every card of the screen",
                  linked + " of " + cards + " cards, from " + startSel + ", " + n + " presses, on " + Sel());
            int opened = -1;
            if (Sel().StartsWith("Lot_")) int.TryParse(Sel().Split('_')[1], out opened);
            yield return Press(GamepadButton.South);
            yield return Frames(5);
            Check(opened >= 0 && Get<int>("pcCarShow") == opened && Find("ShowroomView") != null && FindStarts("LotCar_") != null,
                  "A on a card opens that car's page: the car on the turntable", "card " + opened + ", pcCarShow " + Get<int>("pcCarShow"));
            // (from the lot's first car, for the walk)
            SetField("pcCarShow", 0);
            SetTab("computer");
            yield return Frames(3);
            var seen = new HashSet<string>();
            var carName = FindStarts("LotCar_");
            if (carName != null) seen.Add(carName.name);
            // A pad: the cursor to NEXT CAR, and A twice - it stays on the button while the car changes.
            n = -2;
            yield return PadTo("Btn_PAGE DOWN", v => n = v);
            for (int k = 0; k < 2; k++)
            {
                yield return Press(GamepadButton.South);
                yield return Frames(3);
                carName = FindStarts("LotCar_");
                if (carName != null) seen.Add(carName.name);
            }
            Check(n >= 0 && Get<int>("pcCarShow") == 2 && Sel() == "Btn_PAGE DOWN" && seen.Count == 3,
                  "a pad: NEXT CAR, A twice - the third car, the cursor still on NEXT CAR", n + " presses, car " + (Get<int>("pcCarShow") + 1) + ", on " + Sel());
            for (int i = 0; i < 24; i++)
            {
                var next = Find("Btn_PAGE DOWN");
                var nb = next != null ? next.GetComponent<Button>() : null;
                if (nb == null || !nb.interactable) break;
                Click(next, out _);
                yield return Frames(3);
                carName = FindStarts("LotCar_");
                if (carName != null) seen.Add(carName.name);
            }
            Check(seen.Count == S.dealerLot.Count && Get<string>("tab") == "computer" && Get<string>("pcView") == "site",
                  "NEXT CAR walks the whole lot without leaving the page", seen.Count + " of " + S.dealerLot.Count + " cars");
            Check(AllControlsOnScreen(out string offCar), "the car's page: every control on screen", offCar);
            yield return Press(GamepadButton.East);
            yield return Frames(5);
            Check(Get<int>("pcCarShow") == -1 && FindStarts("Lot_") != null && Get<string>("pcView") == "site",
                  "B: the line-up again", "pcCarShow " + Get<int>("pcCarShow") + ", " + Get<string>("pcView"));
            DealerPics.On = false;
            SetField("pcPageScroll", 0f);
            SetTab("computer");
            yield return Frames(3);
            Check(FindStarts("Lot_") == null && Find("PcTh") != null, "the LAB row OFF: the text table", null);
            DealerPics.On = true;
            SetTab("main");
            yield return Frames(5);
        }

        void SetField(string name, object v) =>
            typeof(LifeHomeScreen).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(screen, v);

        void Phone(string place)
        {
            SetField("phonePlace", place);
            SetField("phoneFrom", "");
            SetField("phoneSaid", "");
            SetTab("phone");
        }

        /// <summary>
        /// E. THE SHOPS (round SHOPS, v32): (a) the tow to the mechanic, the
        /// cab to its counter, a service and a repair paid there, the repair
        /// done on its day, collected and driven home; (b) a car driven to the
        /// paint shop and left there, the cab home; (c) the insurer's line,
        /// covered and not; (d) the LAB row OFF: MY CARS takes the money at home.
        /// </summary>
        IEnumerator Shops()
        {
            HomePcPlayCheck.Section("E. the shops: a car at a place, the counter, the tow both ways, the insurer");
            bool ok = false;
            HomeMenu.On = true;
            Town.TownReturn.Clear();
            HomeCalls.TaxiVisitOrd = -1;
            var car = S.ActiveCar;
            Check(car != null, "a car to work on");
            if (car == null) yield break;
            foreach (var c in S.cars) c.standAt = "";
            S.pendingParts.RemoveAll(p => p != null && p.carId == car.id);
            S.money = Mathf.Max(S.money, 20000);
            car.fuel = 80f;
            SetField("garageCarId", car.id);

            // ---- (a) at home the mechanic's page takes no money ----
            SetTab("service");
            yield return Frames(5);
            int cash = S.money;
            string svc = LifeRules.MechanicServices[0].name;
            var svcBtn = ButtonText(svc);
            Check(svcBtn != null && !svcBtn.interactable && TextOnScreen(t => t.StartsWith("PAID IN PERSON")),
                  "(a) at home: the MECHANIC page's rows are greyed and say the work is paid at the counter");
            Check(Find("Btn_counter_drive") != null && Find("Btn_counter_tow") != null, "with DRIVE IT THERE and CALL THE TOW TRUCK");
            yield return ClickRow("Btn_counter_tow");
            Check(Get<string>("tab") == "phone" && Get<string>("phonePlace") == "tow", "CALL THE TOW TRUCK: the tow company on the phone");
            for (int i = 0; i < 6 && ButtonText("3   TAKE IT TO: " + CarWhere.MechanicName) == null; i++)
                yield return ClickText("3   TAKE IT TO:", v => ok = v);
            yield return ClickText("4   SEND THE TRUCK -", v => ok = v);
            Check(ok && CarWhere.StandPlace(S, car) != null && CarWhere.StandPlace(S, car).id == "mechanic" && S.money == cash - CareerDrive.TowHookUp,
                  "SEND THE TRUCK: the car is at the mechanic, the hook-up paid to the driver", MenuKit.Money(cash - S.money));
            SetTab("garage");
            yield return Frames(5);
            Check(TextOnScreen(t => t.Contains(CarWhere.MechanicName) && t.Contains("READY FOR PICKUP")) || TextOnScreen(t => t.Contains("MECHANIC")),
                  "MY CARS shows it away, at the mechanic");
            Check(!CarWhere.Available(S, car) && !CarWhere.HomeOrder(S).Contains(car), "it cannot be driven from home");

            Phone("taxi");
            yield return Frames(5);
            int ord = Duty.NowOrd(S);
            cash = S.money;
           var cabBtn = ButtonText("2   TO " + CarWhere.MechanicName) ?? ButtonText("1   TO " + CarWhere.MechanicName) ?? ButtonText("3   TO " + CarWhere.MechanicName);
            ok = cabBtn != null && Click(cabBtn.gameObject, out string _);
            yield return Frames(8);
            Check(ok && Get<string>("tab") == "service" && CarWhere.HerePlace(S) == Places.ById("mechanic") && S.money == cash - HomeCalls.TaxiReturnFare,
                  "the cab to the mechanic: at its counter, the fare paid", Get<string>("tab"));
            Check(TextOnScreen(t => t.StartsWith("AT THE COUNTER")), "the page says AT THE COUNTER");
            cash = S.money;
            int price = Clubs.MechanicPrice(S, car, LifeRules.ServiceCost(car, LifeRules.MechanicServices[0].cost));
            yield return ClickText(svc, v => ok = v);
            Check(ok && S.money == cash - price, "a service ordered and PAID AT THE COUNTER, at the game's own price", MenuKit.Money(cash - S.money));

            // A repair that keeps the car: a fault on it, the MECH row on the car's page.
            CarFault fault = null;
            foreach (var stat in new[] { "engine", "tires", "carHP", "paint" })
            {
                var f = FaultCatalog.RollWearFault(car, stat, false, "wear", "jpn");
                if (f == null) continue;
                var q = FaultCatalog.GetQuote(S, car, f, FaultCatalog.Venue.Mechanic);
                if (q.available && q.days > 0) { fault = f; break; }
            }
            Check(fault != null, "a fault the mechanic takes days over", fault != null ? fault.label : "none");
            if (fault != null)
            {
                fault.hidden = false;
                fault.diagnosed = true;
                car.faults.Add(fault);
                SetTab("repairs");   // MENUS-1222: the known faults with their prices are the REPAIRS page
                yield return Frames(5);
                cash = S.money;
                var fq = FaultCatalog.GetQuote(S, car, fault, FaultCatalog.Venue.Mechanic);
                yield return ClickText("MECH ", v => ok = v);
                var job = CarWhere.AwayJob(S, car);
                Check(ok && job != null && S.money < cash, "the repair ordered and paid at the counter: the car is in the workshop",
                      MenuKit.Money(cash - S.money) + ", ready " + CarWhere.ReadyLabel(S, car));
                HomeCalls.TaxiVisitOrd = -1;   // the cab home
                for (int i = 0; i < 40 && CarWhere.AwayJob(S, car) != null; i++) LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
                Check(CarWhere.AwayJob(S, car) == null && CarWhere.WaitingAt(S, car),
                      "home; on its day the job is done and the car WAITS at the mechanic", CarWhere.BlockedReason(S, car));
                Phone("taxi");
                yield return Frames(5);
                cabBtn = ButtonText("2   TO " + CarWhere.MechanicName) ?? ButtonText("1   TO " + CarWhere.MechanicName) ?? ButtonText("3   TO " + CarWhere.MechanicName);
                ok = cabBtn != null && Click(cabBtn.gameObject, out string _);
                yield return Frames(8);
                Check(ok && Get<string>("tab") == "service" && Find("Btn_counter_collect") != null, "the cab back: READY FOR PICKUP at the counter");
                yield return ClickRow("Btn_counter_collect");
                Check(!CarWhere.Away(S, car) && S.activeCar == car.id && Get<string>("tab") == "garage",
                      "collected and driven home: at home, in MY CARS", CarWhere.PlaceOf(S, car));
            }

            // ---- (b) driven to the paint shop, left there, the cab home ----
            HomeCalls.TaxiVisitOrd = -1;
            SetTab("paint");
            yield return Frames(5);
            yield return ClickRow("Btn_counter_drive");
            Check(Get<string>("tab") == "drive", "(b) DRIVE IT THERE opens the departure screen", Get<string>("tab"));
            // The drive itself is a scene load into the town: set the forecourt as TownVenue.GoToShop sets it.
            Town.TownReturn.Pending = true;
            Town.TownReturn.VenueName = CarWhere.PaintName;
            Town.TownReturn.CarId = car.id;
            SetField("garageCarId", car.id);
            SetTab("paint");
            yield return Frames(5);
            Check(TextOnScreen(t => t.StartsWith("AT THE COUNTER - " + CarWhere.PaintName)), "walked in at the paint shop: its counter");
            cash = S.money;
            yield return ClickRow("Btn_counter_leave");
            Check(CarWhere.StandPlace(S, car) == Places.ById("paint") && S.money == cash - HomeCalls.TaxiOneWayFare && !Town.TownReturn.Pending &&
                  Get<string>("tab") == "garage", "LEAVE IT HERE, CAB HOME: the car at the paint shop, the one-way fare paid, home", MenuKit.Money(cash - S.money));
            Check(TextOnScreen(t => t.Contains(CarWhere.PaintName)), "MY CARS says it is at " + CarWhere.PaintName);

            // ---- (c) the insurer, not covered and covered ----
            car.insCover = Insurance.Liability;
            bool loan = Insurance.HasLoan(S, car);
            Phone("insurer");
            yield return Frames(5);
            if (!loan)
                Check(TextOnScreen(t => t.Contains("NOT COVERED")) && ButtonText("5   SEND THE TRUCK") != null && !ButtonText("5   SEND THE TRUCK").interactable,
                      "(c) liability only: the insurer's line says NOT COVERED and sends no truck");
            car.insCover = Insurance.Full;
            SetTab("phone");
            yield return Frames(5);
            cash = S.money;
            Check(TextOnScreen(t => t.StartsWith("2   COVERED: FULL COVER")), "full cover: COVERED, the call-outs left this month");
            yield return ClickText("5   SEND THE TRUCK - ON THE POLICY", v => ok = v);
            Check(ok && !CarWhere.Away(S, car) && S.money == cash, "SEND THE TRUCK on the policy: towed home from the paint shop, nothing paid",
                  CarWhere.PlaceOf(S, car));

            // ---- (d) the LAB row OFF: MY CARS takes the money at home ----
            HomeMenu.On = false;
            SetField("garageCarId", car.id);
            SetTab("service");
            yield return Frames(5);
            cash = S.money;
            yield return ClickText(svc, v => ok = v);
            Check(ok && S.money < cash && Find("Btn_counter_drive") == null, "(d) OFF: the MECHANIC page at home takes the money, as before",
                  MenuKit.Money(cash - S.money));
            HomeMenu.On = true;
            SetTab("main");
            yield return Frames(5);
        }

        /// <summary>
        /// F. integrate1: a special delivery made well -> THE NIGHT SHIFT known
        /// -> the car towed there from the phone -> a cab there -> a service
        /// ordered and paid at its counter at its own price (0.80 of the day
        /// shop's, times the standing's factor) -> a repair -> home -> done ->
        /// the cab back and driven home. The delivery itself is PLACED: the
        /// job's own judge is handed an on-time, intact run (RelationsPlayCheck
        /// drives the walker through the real one).
        /// </summary>
        IEnumerator NightShift()
        {
            HomePcPlayCheck.Section("F. integrate1: THE NIGHT SHIFT - known by a special delivery, the car towed in, the counter at its own price");
            bool ok = false;
            Relations.On = true;
            HomeMenu.On = true;
            Town.TownReturn.Clear();
            HomeCalls.TaxiVisitOrd = -1;
            var car = S.ActiveCar;
            if (car == null) { Check(false, "a car"); yield break; }
            foreach (var c in S.cars) c.standAt = "";
            S.pendingParts.RemoveAll(p => p != null && p.carId == car.id);
            car.faults.Clear();
            S.money = Mathf.Max(S.money, 20000);
            string ns = Relations.NightShiftId;
            Check(!Places.IsKnown(S, ns), "before: THE NIGHT SHIFT is not known");
            string verdict = Relations.JudgeDelivery(S, ns, true,
                new LifeRules.DeliveryOutcome { seconds = 40f, parSeconds = 90f, condition = 1f, quoted = 30, tip = 30 }, 1f);
            Check(Places.IsKnown(S, ns) && verdict != null && verdict.Contains(Relations.NightShiftName),
                  "a special delivery made on time and intact: THE NIGHT SHIFT is known", verdict);

            // The tow there, from the phone.
            Phone("tow");
            yield return Frames(5);
            int cash = S.money, fee = HomeCalls.TowFee;
            for (int i = 0; i < 8 && ButtonText("3   TAKE IT TO: " + Relations.NightShiftName) == null; i++)
                yield return ClickText("3   TAKE IT TO:", v => ok = v);
            Check(ButtonText("3   TAKE IT TO: " + Relations.NightShiftName) != null, "the tow's destinations include THE NIGHT SHIFT");
            yield return ClickText("4   SEND THE TRUCK -", v => ok = v);
            Check(ok && CarWhere.StandPlace(S, car) != null && CarWhere.StandPlace(S, car).id == ns && S.money == cash - fee,
                  "SEND THE TRUCK: the car is at THE NIGHT SHIFT, the hook-up paid", MenuKit.Money(cash - S.money));

            // The cab there.
            Phone("taxi");
            yield return Frames(5);
            var cab = ButtonText("6   TO " + Relations.NightShiftName) ?? ButtonText("5   TO " + Relations.NightShiftName) ?? ButtonText("4   TO " + Relations.NightShiftName);
            cash = S.money;
            int fare = HomeCalls.TaxiReturnFare;
            ok = cab != null && cab.interactable && Click(cab.gameObject, out string _);
            yield return Frames(8);
            Check(ok && Get<string>("tab") == "service" && CarWhere.HerePlace(S) == Places.ById(ns) && S.money == cash - fare,
                  "the cab's rides include it: at THE NIGHT SHIFT's counter, the fare paid", Get<string>("tab") + " " + MenuKit.Money(cash - S.money));
            Check(TextOnScreen(t => t.StartsWith("AT THE COUNTER - " + Relations.NightShiftName)), "the page says AT THE COUNTER - THE NIGHT SHIFT");
            Check(TextOnScreen(t => t.StartsWith("YOUR STANDING HERE: " + Relations.LevelName(S, ns))) && Relations.DealText(S, ns).Contains("under the day shop's price"),
                  "and its deal, once: YOUR STANDING HERE, under the day shop's price", Relations.DealText(S, ns));

            // A service at its own price: 0.80 of the day shop's list x the standing's factor.
            var svc = LifeRules.MechanicServices[0];
            int list = LifeRules.ServiceListCost(car, svc.cost);
            int lvl = Relations.Level(S, ns);
            int expect = Mathf.RoundToInt(list * Relations.NightShiftBase * Relations.LevelFactor[lvl]);
            expect = Clubs.MechanicPrice(S, car, expect);
            int dayShop = Clubs.MechanicPrice(S, car, Relations.Price(S, "mechanic", list));
            cash = S.money;
            yield return ClickText(svc.name, v => ok = v);
            Check(ok && S.money == cash - expect && expect < dayShop,
                  "a service paid at THE NIGHT SHIFT's counter at its own price: list " + MenuKit.Money(list) + " x 0.80 x " +
                  Relations.LevelFactor[lvl].ToString("0.00") + " (" + Relations.LevelNames[lvl] + ")", MenuKit.Money(cash - S.money) + " (day shop " + MenuKit.Money(dayShop) + ")");

            // A repair that keeps the car, then home, done, collected.
            CarFault fault = null;
            foreach (var stat in new[] { "engine", "tires", "carHP", "paint" })
            {
                var f = FaultCatalog.RollWearFault(car, stat, false, "wear", "jpn");
                if (f == null) continue;
                var q = FaultCatalog.GetQuote(S, car, f, FaultCatalog.Venue.Mechanic);
                if (q.available && q.days > 0) { fault = f; break; }
            }
            if (fault != null)
            {
                fault.hidden = false;
                fault.diagnosed = true;
                car.faults.Add(fault);
                SetTab("repairs");   // MENUS-1222: the known faults with their prices are the REPAIRS page
                yield return Frames(5);
                cash = S.money;
                yield return ClickText("MECH ", v => ok = v);
                Check(ok && CarWhere.AwayJob(S, car) != null && S.money < cash && car.standAt == ns,
                      "a repair ordered and paid there: in THE NIGHT SHIFT's workshop", MenuKit.Money(cash - S.money));
                HomeCalls.TaxiVisitOrd = -1;
                for (int i = 0; i < 40 && CarWhere.AwayJob(S, car) != null; i++) LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
                Check(CarWhere.WaitingAt(S, car) && CarWhere.StandPlace(S, car).id == ns, "home; the job done, the car waits at THE NIGHT SHIFT",
                      CarWhere.BlockedReason(S, car));
                SetField("garageCarId", car.id);
                SetTab("service");
                yield return Frames(5);
                Check(Find("Btn_counter_drive") == null && Find("Btn_counter_cab") != null,
                      "from home: TAKE A CAB THERE, no DRIVE IT THERE (it has no forecourt)");
                yield return ClickRow("Btn_counter_cab");
                Check(CarWhere.HerePlace(S) == Places.ById(ns) && Find("Btn_counter_collect") != null, "the cab back: READY FOR PICKUP");
                yield return ClickRow("Btn_counter_collect");
                Check(!CarWhere.Away(S, car) && S.activeCar == car.id, "driven home from THE NIGHT SHIFT", CarWhere.PlaceOf(S, car));
            }
            else Check(false, "a fault the mechanic takes days over");

            // LAB relations OFF: the shop is gone everywhere.
            Relations.On = false;
            Check(!Places.IsKnown(S, ns) && HomeCalls.TowRefusal(S, car, ns) != null,
                  "relations OFF: THE NIGHT SHIFT is unknown and no tow goes there");
            Relations.On = true;
            SetTab("main");
            yield return Frames(5);
        }

        /// <summary>The active button with this text anywhere in one of its labels.</summary>
        static Button ButtonHas(string part)
        {
            foreach (var b in UnityEngine.Object.FindObjectsByType<Button>())
            {
                if (!b.isActiveAndEnabled) continue;
                foreach (var t in b.GetComponentsInChildren<Text>())
                    if (t.text != null && t.text.Contains(part)) return b;
            }
            return null;
        }

        /// <summary>A rack's name up to its long dash (THE BIN, THIS WEEK'S PULLS, THE BACK LOT).</summary>
        static string RackWords(int sh) => Junkyard.ShelfNames[sh].Split('\u2014')[0].Trim();

        IEnumerator ClickHas(string part, Action<bool> done)
        {
            var b = ButtonHas(part);
            if (b == null) { Note("no button with \"" + part + "\""); done(false); yield break; }
            var sr = b.GetComponentInParent<ScrollRect>();
            if (sr != null) { MenuNavWatch.EnsureVisible(sr, (RectTransform)b.transform); Canvas.ForceUpdateCanvases(); yield return Frames(2); }
            string hit = "not pressed";
            bool ok = b.interactable && Click(b.gameObject, out hit);
            yield return Frames(6);
            if (!ok) Note("\"" + part + "\": interactable " + b.interactable + ", hit " + hit);
            done(ok);
        }

        /// <summary>
        /// G. ROUND MENU-OPEN (2026-12-13): (1) the yard's hold - asked for on
        /// the phone, HELD FOR YOU on the yard's web page and at its counter,
        /// paid there; a second one left to lapse; (2) the swap at a counter,
        /// by pad; (4) the shop page's road to a known hidden shop. (3, the
        /// insurer on the road, needs a car on a road: the town check plays it.)
        /// </summary>
        IEnumerator MenuOpen()
        {
            HomePcPlayCheck.Section("G1. menu-open: a hold on a junkyard part - phone, web page, counter, lapse");
            bool ok = false;
            Relations.On = true;
            HomeMenu.On = true;
            LifeHomeScreen.PcOnline = true;
            Town.TownReturn.Clear();
            HomeCalls.TaxiVisitOrd = -1;
            var car = S.ActiveCar;
            if (car == null) { Check(false, "a car"); yield break; }
            foreach (var c in S.cars) c.standAt = "";
            S.pendingParts.RemoveAll(p => p != null && p.carId == car.id);
            S.money = Mathf.Max(S.money, 20000);
            Junkyard.DropHold(S);
            Junkyard.RefreshStock(S);
            Check(S.junkyard.Count > 0, "the yard has parts racked", S.junkyard.Count);

            Phone("junkyard");
            yield return Frames(5);
            Check(ButtonHas("HOLD A PART FOR ME") != null && ButtonHas("NOT AVAILABLE YET") == null,
                  "the yard's number: HOLD A PART FOR ME is a live row (it was greyed)");
            int cash = S.money;
            yield return ClickHas("HOLD A PART FOR ME", v => ok = v);
            // (A label draws the long dash of a rack's name as a hyphen: the racks are found by the words before it.)
            Check(ok && ButtonHas(RackWords(0)) != null && ButtonHas(RackWords(2)) != null && ButtonHas("NEVER MIND") != null,
                  "pressed: it asks which rack, and NEVER MIND");
            int shelf = -1;
            for (int sh = 0; sh < Junkyard.ShelfNames.Length && shelf < 0; sh++)
                if (Junkyard.OnShelf(S, (Junkyard.Shelf)sh).Count > 0) shelf = sh;
            yield return ClickHas(RackWords(Mathf.Max(0, shelf)), v => ok = v);
            var want = shelf >= 0 ? Junkyard.OnShelf(S, (Junkyard.Shelf)shelf)[0] : null;
            Check(ok && want != null && ButtonHas("HOLD: " + want.label.ToUpperInvariant()) != null, "a rack: its parts, each with grade and price",
                  want != null ? want.label : "none");
            if (want == null) yield break;
            yield return ClickHas("HOLD: " + want.label.ToUpperInvariant(), v => ok = v);
            Check(ok && Junkyard.Held(S) == want && want.heldUntil == S.day + Junkyard.HoldDays && S.money == cash,
                  "a part picked: held until the end of the next day, nothing paid on the phone", LifeRules.LogDate(want.heldUntil));
            Check(TextOnScreen(t => t.Contains("It has your name on it until we close on " + LifeRules.LogDate(want.heldUntil))), "the yard says until when, and that it is cash at the counter");
            Check(ButtonHas("WHAT ARE YOU HOLDING FOR ME?") != null && ButtonHas("LET THE HOLD GO") != null && ButtonHas("HOLD A PART FOR ME") == null,
                  "the number now offers WHAT ARE YOU HOLDING FOR ME? and LET THE HOLD GO (one hold at a time)");
            Check(Junkyard.HoldRefusal(S, S.junkyard.Find(p => p != want)) != null || S.junkyard.Count < 2, "a second hold is refused");

            SetField("pcView", "site");
            SetField("pcPlace", "junkyard");
            SetTab("computer");
            yield return Frames(6);
            Check(TextOnScreen(t => t.StartsWith("HELD FOR YOU: " + want.label)) && TextOnScreen(t => t == "HELD"),
                  "the yard's web page: HELD FOR YOU, and HELD in the part's row");

            var yard = Places.ById("junkyard");
            cash = S.money;
            HomeCalls.TaxiToPlace(S, yard, "junkyard");
            int fare = cash - S.money;
            SetTab("junkyard");
            yield return Frames(6);
            Check(TextOnScreen(t => t.StartsWith("HELD FOR YOU")), "at the yard (by cab, " + MenuKit.Money(fare) + "): the part's row says HELD FOR YOU");
            var spec = CarCatalog.Get(car.specId);
            var q = Junkyard.GetQuote(S, car, spec, want);
            int price = q.available ? q.price : Junkyard.RackKeepPrice(want);
            cash = S.money;
            yield return ClickRow("Btn_yard_" + want.shelf + "_" + want.label);
            Check(S.money == cash - price && !S.junkyard.Contains(want) && Junkyard.Held(S) == null,
                  "collected: paid at the yard, the yard's own price, and it is off the list", MenuKit.Money(cash - S.money) + " of " + MenuKit.Money(price));
            HomeCalls.TaxiVisitOrd = -1;

            // A second hold, left to lapse.
            if (S.junkyard.Count > 0)
            {
                var left = S.junkyard[0];
                Check(Junkyard.Hold(S, left) == null, "a second hold, after the first was collected");
                int pts = Relations.Points(S, "junkyard");
                int until = left.heldUntil, logN = S.calendarLog.Count;
                for (int i = 0; i < 30 && S.day <= until; i++) LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
                bool said = false;
                for (int i = logN; i < S.calendarLog.Count; i++) said |= S.calendarLog[i].Contains("lapsed");
                Check(S.day > until && !Junkyard.IsHeld(S, left) && Junkyard.Held(S) == null && said,
                      "not collected: the day after next it has lapsed, and the diary says so", "day " + S.day + ", held to " + until);
                Check(Relations.Points(S, "junkyard") == pts + Junkyard.HoldLapsePoints, "and the standing with the yard is down " + (-Junkyard.HoldLapsePoints),
                      pts + " -> " + Relations.Points(S, "junkyard"));
            }

            // ---- the swap ----
            HomePcPlayCheck.Section("G2. menu-open: collect a car by arriving in another one");
            OwnedCar other = null;
            foreach (var c in S.cars) if (c != car && !CarWhere.Away(S, c) && !CrashFates.Undrivable(c)) { other = c; break; }
            if (other == null)
            {
                var sp2 = CarCatalog.Get(car.specId);
                other = CarMarket.MakeOwnedCar(S, sp2, 80, 20000f, sp2.price);
                if (!S.cars.Contains(other)) S.cars.Add(other);
                Note("(placed: a second car was put in the garage for the swap)");
            }
            car.faults.Clear();
            car.standAt = "mechanic";   // A waits at the mechanic's, its work done
            S.activeCar = other.id;
            SetField("garageCarId", car.id);
            SetTab("service");
            yield return Frames(5);
            Check(TextOnScreen(t => t.Contains("or drive another car there and swap")), "at home, A at the mechanic's: the page says a cab, or another car and a swap");
            Town.TownReturn.Pending = true;
            Town.TownReturn.VenueName = CarWhere.MechanicName;
            Town.TownReturn.CarId = other.id;
            Note("(placed: the forecourt is set as the door sets it - B driven to " + CarWhere.MechanicName + "; the drive's scene load is not played)");
            SetField("garageCarId", other.id);
            SetTab("service");
            yield return Frames(5);
            string swapName = "Btn_counter_swap_" + car.id;
            Check(Find("Btn_counter_leave") != null && Find(swapName) != null,
                  "at the counter in B: LEAVE IT HERE, CAB HOME and, beside it, DRIVE A HOME / LEAVE B HERE");
            Check(TextOnScreen(t => t.StartsWith("DRIVE ") && t.EndsWith(" HOME")) && TextOnScreen(t => t.StartsWith("LEAVE ") && t.EndsWith(" HERE")),
                  "the button names both cars");
            int presses = -2;
            yield return PadTo(swapName, n => presses = n);
            Check(presses >= 0, "a pad reaches the swap button", presses + " presses");
            cash = S.money;
            if (presses >= 0) yield return Press(GamepadButton.South);
            else { Note("(the pad did not reach it: the pointer presses it instead)"); yield return ClickRow(swapName); }
            yield return Frames(6);
            Check(car.standAt == "" && other.standAt == "mechanic" && S.activeCar == car.id && !Town.TownReturn.Pending && S.money == cash,
                  "pressed (pad A): A is home and the car driven, B stands at " + CarWhere.MechanicName + ", nothing charged",
                  "A at '" + car.standAt + "', B at '" + other.standAt + "'");
            Check(Get<string>("tab") == "garage" && CarWhere.WaitingAt(S, other) && CarWhere.AwayJob(S, other) == null,
                  "MY CARS: B waits there with no job", Get<string>("tab"));
            Check(HomeCalls.TowRefusal(S, other, "") == null, "and B can be fetched later (the tow home is offered; the cab there too)");
            // The other page: standing at the counter with A on the page, having driven B in.
            other.standAt = "";
            car.standAt = "mechanic";
            S.activeCar = other.id;
            Town.TownReturn.Pending = true;
            Town.TownReturn.VenueName = CarWhere.MechanicName;
            Town.TownReturn.CarId = other.id;
            SetField("garageCarId", car.id);
            SetTab("service");
            yield return Frames(5);
            Check(Find(swapName) != null && Find("Btn_counter_collect") == null, "with A on the page: the same swap in place of READY FOR PICKUP");
            yield return ClickRow(swapName);
            Check(car.standAt == "" && other.standAt == "mechanic" && S.activeCar == car.id, "clicked (pointer): swapped");
            other.standAt = "";
            Town.TownReturn.Clear();
            HomeMenu.On = false;
            SetTab("service");
            yield return Frames(5);
            Check(Find(swapName) == null && !TextOnScreen(t => t.StartsWith("PAID IN PERSON")), "LAB homemenu OFF: no swap, the old page");
            HomeMenu.On = true;
            yield return Frames(5);

            // ---- the road to a hidden shop, from the shop's page ----
            HomePcPlayCheck.Section("G4. menu-open: the MECHANIC page's road to a known hidden shop");
            string ns = Relations.NightShiftId;
            if (!Places.IsKnown(S, ns)) Places.Learn(S, ns, "check", quiet: true);
            S.activeCar = car.id;
            car.fuel = 80f;
            SetField("garageCarId", car.id);
            SetTab("service");
            yield return Frames(5);
            Check(TextOnScreen(t => t.Contains(Relations.NightShiftName + ": no sign - drive it there")) && Find("Btn_counter_drive_" + ns) != null,
                  "at home: the page names THE NIGHT SHIFT by road, with DRIVE IT TO THE NIGHT SHIFT");
            Check(Find("Btn_counter_drive_" + Relations.SprayId) == null, "UNIT 9 SPRAY, not known, has no row");
            yield return ClickRow("Btn_counter_drive_" + ns);
            Check(Get<string>("tab") == "drive" && Relations.DriveDest == ns && S.activeCar == car.id, "pressed: the DRIVE page, the destination set", Get<string>("tab") + " / " + Relations.DriveDest);
            Relations.DriveDest = "";
            Relations.On = false;
            SetTab("service");
            yield return Frames(5);
            Check(Find("Btn_counter_drive_" + ns) == null, "LAB relations OFF: no such row");
            Relations.On = true;
            SetTab("main");
            yield return Frames(5);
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
