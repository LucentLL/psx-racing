using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.LifeSim;
using PSXRacing.Props;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DESKTOP PLAYED (desktop-1224), after DeskShots in the same silent run and on the same career of its own: with a pad
    /// (real presses of a virtual one) TRACK FILES opened, a road picked, a race written in and struck out, a window moved by
    /// the stick, put away, brought back, closed; with a pointer a window raised, dragged, sized, minimised and closed; the
    /// LAB row flipped under the page; and on the modelled CRT the drag's own point against the picture's.
    /// </summary>
    public static class DeskPlayCheck
    {
        static bool onWas, homeWas, modelWas;
        static bool optionsWas; static EnterPlayModeOptions optWas;
        public static void Begin()
        {
            onWas = PcWindows.On; homeWas = HomeMenu.On; modelWas = PcModel.On;
            optionsWas = EditorSettings.enterPlayModeOptionsEnabled; optWas = EditorSettings.enterPlayModeOptions;
            PcWindows.On = true; HomeMenu.On = true; PcModel.On = false;
            LifeHomeScreen.PcOnline = true; LifeHomeScreen.PcNight = false;
            var s = DeskShots.Career();
            s.jobFrom = Duty.Ord(400, 0);
            Duty.lastNotice = null; Places.lastHeard = null;
            LifeSimManager.Save();
            RaceHandoff.ClearAll();
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("DeskPlayRunner").AddComponent<DeskPlayRunner>();
        }

        internal static void End()
        {
            PcWindows.On = onWas; HomeMenu.On = homeWas; PcModel.On = modelWas;
            EditorSettings.enterPlayModeOptionsEnabled = optionsWas; EditorSettings.enterPlayModeOptions = optWas;
            DeskShots.Say((DeskShots.faults == 0 ? "ALL OK" : DeskShots.faults + " FAULTS IN ALL") + "  DONE " + DateTime.Now.ToString("HH:mm:ss"));
            // PSX_DESKSHOTS_THEN_PICS = 1: the roads' pictures in the same run (one editor start for both)
            if (DeskShots.Env("PSX_DESKSHOTS_THEN_PICS", "0") == "1" && EditorApplication.isPlaying)
            {
                EditorApplication.playModeStateChanged += Then;
                EditorApplication.ExitPlaymode();
                return;
            }
            EditorApplication.Exit(DeskShots.faults == 0 ? 0 : 1);
        }

        static void Then(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= Then;
            EditorApplication.delayCall += TrackPicShots.RunAll;
        }
    }

    public partial class DeskPlayRunner : MonoBehaviour
    {
        const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static LifeState S => LifeSimManager.State;
        Gamepad pad;
        LifeHomeScreen screen;
        float hardStop;

        static void Ok(bool ok, string what, object got = null)
        {
            string s = what + (got != null ? "  [" + got + "]" : "");
            if (ok) DeskShots.Say("  ok    " + s); else DeskShots.Fault(s);
        }
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        T Get<T>(string name) => (T)typeof(LifeHomeScreen).GetField(name, Inst).GetValue(screen);
        object Call(string name, params object[] a) => typeof(LifeHomeScreen).GetMethod(name, Inst).Invoke(screen, a);
        void Set(string name, object v) => typeof(LifeHomeScreen).GetField(name, Inst).SetValue(screen, v);
        static string Sel() { var es = EventSystem.current; var g = es != null ? es.currentSelectedGameObject : null; return g != null ? g.name : ""; }
        static GameObject Find(string name)
        {
            foreach (var t in FindObjectsByType<RectTransform>()) if (t.gameObject.activeInHierarchy && t.gameObject.name == name) return t.gameObject;
            return null;
        }
        static GameObject FindIn(string root, string name)
        {
            var r = Find(root);
            if (r == null) return null;
            foreach (var t in r.GetComponentsInChildren<RectTransform>()) if (t.name == name) return t.gameObject;
            return null;
        }
        /// <summary>The windows drawn, back to front.</summary>
        string Up()
        {
            var body = Get<RectTransform>("body");
            var l = new List<string>();
            foreach (Transform t in body) if (t.gameObject.activeInHierarchy && t.name.StartsWith("PcWin_")) l.Add(t.name.Substring(6));
            return string.Join(" ", l.ToArray());
        }
        static string Dash(string s) => s.Replace('\u2014', '-');   // (the menu's type prints a long dash as a short one)
        static bool TextUp(Func<string, bool> test) => FindObjectsByType<Text>().Any(t => t.isActiveAndEnabled && t.text != null && test(t.text));

        IEnumerator Press(GamepadButton b)
        {
            if (byKeys) { yield return Type(KeyFor(b)); yield break; }
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b));
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(4);
        }

        /// <summary>The cursor walked to a control with the cross, as a player would: the presses it took, or -1.</summary>
        /// <summary>The shortest way over the links the page gives its controls, then the real presses along it.</summary>
        IEnumerator PadTo(string name, Action<int> done)
        {
            int n = 0;
            for (int tries = 0; tries < 3; tries++)
            {
                if (Sel() == name) { done(n); yield break; }
                var from = EventSystem.current.currentSelectedGameObject != null ? EventSystem.current.currentSelectedGameObject.GetComponent<Selectable>() : null;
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
                foreach (var by in way) { yield return Press(by); n++; }
            }
            done(Sel() == name ? n : -1);
        }

        /// <summary>To a control and A on it.</summary>
        IEnumerator PadPress(string name)
        {
            int n = -2;
            yield return PadTo(name, v => n = v);
            Ok(n >= 0, "the pad reaches " + name, n >= 0 ? n + " presses" : "it stands on " + Sel() + ", from " + navFrom);
            if (n >= 0) yield return Press(GamepadButton.South);
            yield return Frames(4);
            navFrom = Sel();
        }
        string navFrom = "";

        /// <summary>Every live button that is not behind a window: on the pad's way from the cursor, and hit at its middle.</summary>
        void EveryButton(string page)
        {
            Canvas.ForceUpdateCanvases();
            var all = FindObjectsByType<Button>().Where(b => b.isActiveAndEnabled && b.IsInteractable() && b.transform.IsChildOf(screen.transform)).ToList();
            var from = EventSystem.current.currentSelectedGameObject != null ? EventSystem.current.currentSelectedGameObject.GetComponent<Selectable>() : null;
            var seen = new HashSet<Selectable>();
            if (from != null)
            {
                var line = new Queue<Selectable>(); line.Enqueue(from); seen.Add(from);
                while (line.Count > 0)
                {
                    var s = line.Dequeue();
                    foreach (var to in new[] { s.FindSelectableOnUp(), s.FindSelectableOnDown(), s.FindSelectableOnLeft(), s.FindSelectableOnRight() })
                        if (to != null && to.IsActive() && to.IsInteractable() && seen.Add(to)) line.Enqueue(to);
                }
            }
            var front = Find("Btn_X");   // (its window is the front one; a button under it is behind)
            var noPad = new List<string>(); var noHit = new List<string>(); int hits = 0;
            foreach (var b in all)
            {
                var hit = Hit(At(b.gameObject), out _);
                var h = hit != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) : null;
                bool on = h != null && (h == b.gameObject || h.transform.IsChildOf(b.transform));
                if (!on)
                {
                    bool mine = false;   // of the front window: then something lies over it
                    for (var up = b.transform.parent; up != null; up = up.parent) if (up.name.StartsWith("PcWin_") && Up().EndsWith(up.name.Substring(6))) mine = true;
                    if (mine) noHit.Add(b.name + " under " + (hit != null ? hit.name : "nothing"));
                    continue;
                }
                hits++;
                // (the desktop's icons are no stops while a window is in front: START, on Y, has every one of them)
                if (b.navigation.mode != Navigation.Mode.None && !seen.Contains(b) && !(front != null && b.name.StartsWith("Btn_icon_"))) noPad.Add(b.name);
            }
            Ok(front == null || (noPad.Count == 0 && noHit.Count == 0), page + ": " + hits + " buttons",
                (noPad.Count > 0 ? "the pad does not reach " + string.Join(", ", noPad.Take(8).ToArray()) + " " : "") + (noHit.Count > 0 ? "covered: " + string.Join(", ", noHit.Take(8).ToArray()) : ""));
        }

        /// <summary>A notice: open by itself on a free corner, a sign as soon as a window stands there, read with pad and mouse,
        /// and told by the house when the player leaves.</summary>
        IEnumerator Notices()
        {
            DeskShots.Say("-- notices");
            Call("PcShutDown"); yield return Frames(4);
            Set("tab", "computer"); Call("Rebuild"); yield return Frames(4);
            string was = Sel();
            Call("Toast", "CHECK ONE: on the empty desk."); yield return Frames(8);
            Ok(Find("PcNote") != null && Find("Btn_note") != null, "the corner is free: it opens by itself, its sign beside the phone");
            Ok(Sel() == was, "it does not take the cursor", was + " -> " + Sel());
            Call("OpenSite", Places.ById("dealer")); yield return Frames(8);
            Ok(Up() == "site:dealer" && Find("PcNote") == null && Find("Btn_note") != null, "a window comes there: the notice gives way and waits as a sign", Up());
            was = Sel();
            yield return new WaitForSecondsRealtime(5f);
            Ok(Find("PcNote") == null && Find("Btn_note") != null && Sel() == was, "five seconds on it still waits, the cursor where it was", Sel());
            int n = -1;
            yield return PadTo("Btn_note", v => n = v); yield return Frames(6);
            Ok(n >= 0 && Find("PcNote") != null && Sel() == "Btn_note", "the pad's cursor on the sign opens it", n + " presses, on " + Sel());
            n = -1;
            yield return PadTo("Btn_task_site:dealer", v => n = v); yield return Frames(6);
            Ok(n >= 0 && Find("PcNote") == null && Find("Btn_note") == null && Sel() == "Btn_task_site:dealer", "the cursor moves on: read, the sign is gone, the cursor stays", Sel());
            Call("Toast", "CHECK TWO: by the mouse."); yield return Frames(8);
            yield return Click(Find("Btn_note")); yield return Frames(4);
            Ok(Find("PcNote") != null, "a click on the sign opens it");
            yield return Click(Find("Btn_notice_x")); yield return Frames(4);
            Ok(Find("PcNote") == null && Find("Btn_note") == null && Up() == "site:dealer", "a click on its X: gone, the window as it was", Up());
            Call("Toast", "CHECK THREE: then the desk is cleared."); yield return Frames(8);
            Call("PcShowDesk"); yield return Frames(8);
            Ok(Find("PcNote") != null, "the windows put away: it opens by itself");
            yield return new WaitForSecondsRealtime(5f); yield return Frames(4);
            Ok(Find("PcNote") == null && Find("Btn_note") == null, "its time is up: window and sign are gone");
            Call("OpenSite", Places.ById("dealer")); yield return Frames(8);
            Call("Toast", "CHECK FOUR: not read at the computer."); yield return Frames(8);
            Call("PcShutDown"); yield return Frames(6);
            Ok(Get<string>("tab") == "main" && TextUp(t => t.StartsWith("CHECK FOUR")), "the player leaves without reading it: the house tells it", Get<string>("tab"));
            Set("tab", "computer"); Call("Rebuild"); yield return Frames(8);
            Ok(GameObject.Find("Toast") == null && Find("Btn_note") != null, "straight back to the computer: the house's message box is a notice of the desk now");
            Call("PcNoteRead"); yield return Frames(6);
        }

        /// <summary>desk144-1225: KOL, its address list, the way back, the dial-up nobody can skip, the boot screen once a day.</summary>
        IEnumerator Online()
        {
            DeskShots.Say("-- KOL");
            Call("PcShutDown"); yield return Frames(4);
            Set("tab", "computer"); Call("Rebuild"); yield return Frames(4);
            foreach (string gone in new[] { "Btn_icon_map", "Btn_icon_events", "Btn_icon_ranks", "Btn_icon_herald" }) Ok(Find(gone) == null, "no icon for a site: " + gone);
            navFrom = Sel();
            yield return PadPress("Btn_icon_web");
            Ok(Up() == "web", "the web program opens its start page", Up());
            yield return PadPress("Btn_address");
            Ok(Find("PcAddrPanel") != null && Sel().StartsWith("Btn_addr_"), "A on the address: the list, the cursor in it", Sel());
            yield return Press(GamepadButton.East);
            Ok(Find("PcAddrPanel") == null && Up() == "web", "B puts the list away, the page stays", Up());
            yield return PadPress("Btn_address");
            yield return PadPress("Btn_addr_junkyard");
            Ok(Up() == "site:junkyard", "an address opens in the same window", Up());
            yield return PadPress("Btn_address");
            yield return PadPress("Btn_addr_ranks");
            Ok(Up() == "ranks", "and another", Up());
            yield return PadPress("Btn_< BACK");
            Ok(Up() == "site:junkyard", "the arrow: the page before", Up());
            yield return Press(GamepadButton.East);
            Ok(Up() == "web", "B: the one before that", Up());
            Ok(S.pcVisited.Count >= 3 && S.pcVisited[0] == "web" && S.pcVisited[1] == "junkyard" && S.pcVisited[2] == "ranks", "the list keeps the last used first", string.Join(" ", S.pcVisited.ToArray()));
            yield return Click(Find("Btn_address"));
            yield return Click(Find("Btn_addr_dealer"));
            Ok(Up() == "site:dealer", "the same with a pointer", Up());
            yield return Click(Find("Btn_address"));
            yield return Click(Find("PcAddrAway"), 0.02f, 0.02f);
            Ok(Find("PcAddrPanel") == null && Up() == "site:dealer", "a press beside the list puts it away", Up());

            DeskShots.Say("-- the dial-up: nothing skips it");
            Call("PcShutDown"); yield return Frames(4);
            LifeHomeScreen.PcOnline = false;
            Set("tab", "computer"); Call("Rebuild"); yield return Frames(4);
            Call("PcGoWeb"); yield return Frames(3);
            float t0 = Time.realtimeSinceStartup;
            Ok(TextUp(t => t == "Connect To " + KolNet.Name) && !TextUp(t => t.StartsWith("SKIP")), "it dials, no SKIP on it");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Press(GamepadButton.South);
            yield return Press(GamepadButton.Start);
            Ok(!LifeHomeScreen.PcOnline && TextUp(t => t == "Connect To " + KolNet.Name), "A and START while it dials: it goes on dialing");
            while (!LifeHomeScreen.PcOnline && Time.realtimeSinceStartup - t0 < 8f) yield return null;
            float took = Time.realtimeSinceStartup - t0;
            yield return Frames(4);
            Ok(LifeHomeScreen.PcOnline && took > 3.4f && took < 4.6f && Up() == "web", "on line by itself", took.ToString("0.0") + " s, " + Up());

            DeskShots.Say("-- the boot screen");
            Call("PcShutDown"); yield return Frames(4);
            DeskSet.Boots = true;
            S.pcBootDay = 0;
            Set("tab", "computer"); Call("Rebuild"); yield return Frames(3);
            t0 = Time.realtimeSinceStartup;
            Ok(Find("PcBoot") != null && Find("PcTaskbar") == null && FindObjectsByType<Button>().Count(b => b.transform.IsChildOf(Get<RectTransform>("body"))) == 0, "the first time today it boots, with nothing to press");
            yield return Press(GamepadButton.North);
            Ok(Find("PcStartMenu") == null && Find("PcBoot") != null, "Y opens no menu while it boots");
            while (Find("PcBoot") != null && Time.realtimeSinceStartup - t0 < 8f) yield return null;
            took = Time.realtimeSinceStartup - t0;
            yield return Frames(3);
            Ok(took > 3f && took < 6.5f && Find("Btn_icon_mine") != null && S.pcBootDay == S.day, "then the desk", took.ToString("0.0") + " s");   // (3.9 by the clock; a full PC draws few frames)
            Go("main"); yield return Frames(3);
            Go("computer"); yield return Frames(3);
            Ok(Find("PcBoot") == null && Find("Btn_icon_mine") != null, "the same day again: the desk at once");
            S.pcBootDay = S.day - 1;
            Call("Rebuild"); yield return Frames(3);
            Ok(Find("PcBoot") != null, "the next day it boots again");
            yield return Press(GamepadButton.East);
            Ok(Get<string>("tab") == "main", "B while it boots: the house", Get<string>("tab"));
            DeskSet.Boots = false;
            Set("tab", "computer"); Call("Rebuild"); yield return Frames(4);
        }

        /// <summary>desk144-1225: B leans back; each thing on the desk is reached with the pad, pressed with A, a click and a tap; the mail is read; the phone goes to the hand and back.</summary>
        IEnumerator Desk(Devices.DeviceStage stage)
        {
            DeskShots.Say("-- the desk: he leans back and picks what stands on it");
            string W(string id) => "Btn_desk_" + id;
            IEnumerator Still() { yield return null; for (int i = 0; i < 400 && stage.Moving; i++) yield return null; yield return Frames(4); }
            yield return Press(GamepadButton.East);
            yield return Still();
            Ok(Get<string>("tab") == "computer" && stage.Leaned && Sel() == W("pc"), "B on the bare desktop: he leans back, the cursor on the computer", Sel());
            Picture(stage, "play_desk");
            yield return Press(GamepadButton.North);
            Ok(Find("PcStartMenu") == null, "leaned back, Y opens nothing on the screen");
            foreach (string id in new[] { "printer", "mail", "phone", "cds", "pc" })
            {
                int n = -1;
                yield return PadTo(W(id), v => n = v);
                Ok(n >= 0, "the pad reaches " + id, n >= 0 ? n + " presses" : "it stands on " + Sel());
            }
            yield return Press(GamepadButton.South);
            yield return Still();
            Ok(!stage.Leaned && Find("Btn_icon_mine") != null && Sel().StartsWith("Btn_icon_"), "A on the computer: he bends to the screen, the cursor on an icon", Sel());
            yield return Press(GamepadButton.East);
            yield return Still();

            int unread = HomeMail.Unread(S);
            navFrom = Sel();
            yield return PadPress(W("mail"));
            Ok(Get<string>("tab") == "mail" && HomeMail.Unread(S) == unread - 1, "A on the mail: the newest letter is open and read", unread + " -> " + HomeMail.Unread(S));
            var first = Get<MailItem>("mailOpen");
            int seen = HomeMail.Unread(S);
            yield return PadPress("Btn_mail_1");
            Ok(Get<MailItem>("mailOpen") != first && HomeMail.All(S)[1].read, "the next letter", HomeMail.Unread(S) + " not read");
            EveryButton("the mail");
            yield return Press(GamepadButton.East);
            yield return Still();
            Ok(Get<string>("tab") == "computer" && stage.Leaned, "B: back at the desk, leaned back as he was", Get<string>("tab"));
            yield return Click(Find(W("mail")));
            Ok(Get<string>("tab") == "mail", "a click on the mail");
            if (Find("Btn_mail_all") != null) { yield return Click(Find("Btn_mail_all")); Ok(HomeMail.Unread(S) == 0, "MARK ALL AS READ", HomeMail.Unread(S)); }
            yield return Click(Find("Btn_mail_back"));
            yield return Still();
            Ok(stage.Leaned, "a click on DESK: the desk");

            yield return Click(Find(W("printer")));
            yield return Still();
            Ok(!stage.Leaned && Up() == "mine", "a click on the printer: the printed pages on the screen", Up());
            yield return Press(GamepadButton.East);
            yield return Press(GamepadButton.East);
            yield return Still();
            Ok(stage.Leaned, "B closes them, B again leans back");
            yield return Tap(At(Find(W("cds"))));
            yield return Still();
            Ok(!stage.Leaned && Up() == "cds" || stage.Leaned && Find("PcNote") != null || GameObject.Find("Toast") != null, "a tap on the discs: their window, or a word that there are none", Up());
            while (Up() != "") { int was = Up().Length; yield return Press(GamepadButton.East); if (Up().Length == was) break; }
            if (!stage.Leaned) { yield return Press(GamepadButton.East); yield return Still(); }

            bool overWas = PhoneLine.On;
            PhoneLine.On = true;
            yield return Click(Find(W("phone")));
            yield return new WaitForSecondsRealtime(0.8f);
            Ok(PhoneLine.InHand, "a click on the phone: it is in his hand", PhoneLine.Now != null ? PhoneLine.Now.step.ToString() : "nothing");
            Ok(stage.Room != null && !stage.Room.PhoneHome, "its base stands empty");
            string page = Get<string>("tab");
            PhoneLine.HangUp();
            // (one phone: it goes down out of the hand first, in 6 capped steps; counted in frames, a full PC draws one or two a second)
            int hungAt = Time.frameCount;
            float hung = Time.realtimeSinceStartup;
            while (!stage.Room.PhoneHome && Time.frameCount - hungAt < 40 && Time.realtimeSinceStartup - hung < 120f) yield return null;
            string took = (Time.frameCount - hungAt) + " frames, " + (Time.realtimeSinceStartup - hung).ToString("0.0") + " s";
            yield return Frames(2);
            Ok(!PhoneLine.Busy && stage.Room.PhoneHome && Get<string>("tab") == page && stage.Leaned, "hung up: it is in its base again, the desk as it was", took + ", " + Get<string>("tab") + ", busy " + PhoneLine.Busy + ", home " + stage.Room.PhoneHome + ", leaned " + stage.Leaned);
            string no = PhoneLine.RingHere("tow");
            int rang = Time.frameCount;
            while (!stage.Room.PhoneRings && Time.frameCount - rang < 20) yield return null;   // (not a fixed number of frames: four rings end by the clock)
            Ok(no == null && PhoneLine.Ringing && stage.Room.PhoneRings, "somebody rings: the phone on the desk is lit", (no ?? PhoneLine.Now?.step.ToString()) + ", " + (Time.frameCount - rang) + " frames");
            PhoneLine.HangUp();
            yield return Frames(8);
            Ok(!stage.Room.PhoneRings, "and dark again");
            PhoneLine.On = overWas;

            // from the page on the screen, beside the monitor
            yield return PadPress(W("pc"));
            yield return Still();
            var key = Find(W("phone")) ?? Find("Btn_device_phone");
            Ok(key != null, "the phone can be pressed from the page too", (stage.Room.PhoneWhole ? "it stands beside the monitor" : "its small key") + ", window " + Screen.width + "x" + Screen.height);
            var hit = key != null ? Hit(At(key), out _) : null;
            Ok(hit != null && (hit == key || hit.transform.IsChildOf(key.transform)), "a click there lands on it", hit != null ? hit.name : "nothing");
            yield return Press(GamepadButton.East);
            yield return Still();
            Ok(stage.Leaned, "B: the desk; the next B is the house");
        }

        static Vector2 At(GameObject go, float fx = 0.5f, float fy = 0.5f)
        {
            Canvas.ForceUpdateCanvases();
            var c = new Vector3[4];
            ((RectTransform)go.transform).GetWorldCorners(c);
            return RectTransformUtility.WorldToScreenPoint(null, new Vector3(Mathf.Lerp(c[0].x, c[2].x, fx), Mathf.Lerp(c[0].y, c[2].y, fy), 0f));
        }

        static GameObject Hit(Vector2 px, out PointerEventData e)
        {
            e = new PointerEventData(EventSystem.current) { position = px, pressPosition = px, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(e, hits);
            return hits.Count > 0 ? hits[0].gameObject : null;
        }

        IEnumerator Click(GameObject go, float fx = 0.5f, float fy = 0.5f)
        {
            if (go == null) { Ok(false, "a control to click is there"); yield break; }
            string name = go.name;
            var hit = Hit(At(go, fx, fy), out var e);
            var h = hit != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) : null;
            Ok(h != null && (h == go || h.transform.IsChildOf(go.transform)), "a click on " + name + " lands on it", hit != null ? hit.name : "nothing");
            if (h != null) ExecuteEvents.Execute(h, e, ExecuteEvents.pointerClickHandler);
            yield return Frames(4);
        }

        IEnumerator Drag(GameObject go, float fx, float fy, Vector2 by)
        {
            var hit = Hit(At(go, fx, fy), out var e);
            var h = hit != null ? ExecuteEvents.GetEventHandler<IDragHandler>(hit) : null;
            Ok(h != null, "a drag on " + go.name + " has a handle", hit != null ? hit.name : "nothing");
            if (h == null) yield break;
            ExecuteEvents.Execute(h, e, ExecuteEvents.beginDragHandler);
            for (int i = 1; i <= 6; i++)
            {
                e.position = e.pressPosition + by * (i / 6f);
                e.dragging = true;
                ExecuteEvents.Execute(h, e, ExecuteEvents.dragHandler);
                yield return null;
            }
            ExecuteEvents.Execute(h, e, ExecuteEvents.endDragHandler);
            yield return Frames(4);
        }

        Rect Frame(string key)
        {
            var w = FindIn("PcWin_" + key, "PcWindow");
            if (w == null) return default;
            var rt = (RectTransform)w.transform;
            var root = (RectTransform)rt.parent;
            return new Rect(rt.anchoredPosition + root.anchoredPosition, rt.sizeDelta);
        }

        Mouse mouse;
        Touchscreen touch;
        InputSettings.EditorInputBehaviorInPlayMode behaviourWas;
        InputSettings.BackgroundBehavior backgroundWas;
        bool held;

        /// <summary>The place of a control of a window (null = anywhere) on the player's window, through the CRT's glass.</summary>
        Vector2 OnGlass(string win, string name, float fx)
        {
            var go = win != null ? FindIn("PcWin_" + win, name) : Find(name);
            var stage = Get<Devices.DeviceStage>("deviceStage");
            if (go == null || stage == null) { Ok(false, name + " is there"); return default; }
            Canvas.ForceUpdateCanvases(); Physics.SyncTransforms();
            var c = new Vector3[4];
            ((RectTransform)go.transform).GetWorldCorners(c);
            Vector3 fp = stage.Device.FeedCamera.WorldToScreenPoint(new Vector3(Mathf.Lerp(c[0].x, c[2].x, fx), (c[0].y + c[2].y) * 0.5f, c[0].z));
            var f = stage.Device.FeedPixels;
            stage.UvToScreen(new Vector2(fp.x / f.x, fp.y / f.y), out var px);
            return px;
        }

        /// <summary>The corner of a control that lies farthest out on the glass, a little inside it: there the curve is strongest. Said how far out (1 = the picture's corner).</summary>
        Vector2 OnRim(string win, string name)
        {
            var go = win != null ? FindIn("PcWin_" + win, name) : Find(name);
            var stage = Get<Devices.DeviceStage>("deviceStage");
            if (go == null || stage == null) { Ok(false, name + " is there"); return default; }
            Canvas.ForceUpdateCanvases(); Physics.SyncTransforms();
            var c = new Vector3[4];
            ((RectTransform)go.transform).GetWorldCorners(c);
            var f = stage.Device.FeedPixels;
            Vector2 best = default; float far = -1f;
            foreach (float fx in new[] { 0.06f, 0.94f }) foreach (float fy in new[] { 0.12f, 0.88f })
            {
                Vector3 fp = stage.Device.FeedCamera.WorldToScreenPoint(new Vector3(Mathf.Lerp(c[0].x, c[2].x, fx), Mathf.Lerp(c[0].y, c[2].y, fy), c[0].z));
                var uv = new Vector2(fp.x / f.x, fp.y / f.y);
                float d = Mathf.Max(Mathf.Abs(uv.x - 0.5f), Mathf.Abs(uv.y - 0.5f)) * 2f + 0.001f * (Mathf.Abs(uv.x - 0.5f) + Mathf.Abs(uv.y - 0.5f));
                if (d > far) { far = d; best = uv; }
            }
            Ok(stage.UvToScreen(best, out var px), "the outer corner of " + name + " is on the glass", "at " + (best * 100f).ToString("0") + " percent of the picture");
            return px;
        }

        IEnumerator Point(bool finger, Vector2 px)
        {
            if (finger) { yield return Tap(px); yield break; }
            InputSystem.QueueStateEvent(mouse, new MouseState { position = px }); yield return Frames(2);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = px }.WithButton(MouseButton.Left, true)); yield return Frames(2);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = px }); yield return Frames(5);
        }

        /// <summary>RACE FOOTAGE and the CDs on the modelled monitor, once by finger and once by mouse, every button at its outermost corner, the window as large as the
        /// screen: does the press land on what is drawn there, through the curved glass? Nothing is burned or sent.</summary>
        IEnumerator OnTheGlass(Devices.DeviceStage stage)
        {
            string clean = JsonUtility.ToJson(S);
            bool footWas = RaceFootage.On;
            RaceFootage.On = true;
            FootageShots.ForPlay(S);
            Set("shelfCache", null); Call("DeskFresh");
            Call("Rebuild"); yield return Frames(5);
            int discs = S.discs.Count, money = S.money;
            foreach (bool finger in new[] { true, false })
            {
                string by = finger ? "a tap" : "a click";
                DeskShots.Say("-- the footage pages through the curved glass: " + by + " at each button's outermost corner");
                yield return Point(finger, OnRim(null, "Btn_icon_footage"));
                Ok(Up() == "footage", by + " on Race Footage opens the folder", Up());
                float w0 = Frame("footage").width;
                yield return Point(finger, OnRim("footage", "Btn_max"));
                Ok(Frame("footage").width >= Get<Rect>("pcDeskR").width - 2f, by + " makes it as large as the screen", Frame("footage").width);
                yield return Point(finger, OnRim("footage", "Btn_foot_mess"));
                Ok(Get<string>("tapeSel") == "mess", by + " on the third file", Get<string>("tapeSel"));
                yield return Point(finger, OnRim("footage", "Btn_foot_good"));
                Ok(Get<string>("tapeSel") == "good", by + " on the first file", Get<string>("tapeSel"));
                Picture(stage, finger ? "play_foot_finger" : "play_foot_mouse");
                yield return Point(finger, OnRim("footage", "Btn_foot_older"));
                Ok(Get<int>("footPage") == 1, by + " on OLDER: the second page", Get<int>("footPage"));
                yield return Point(finger, OnRim("footage", "Btn_foot_newer"));
                Ok(Get<int>("footPage") == 0, by + " on NEWER: the first again", Get<int>("footPage"));
                yield return Point(finger, OnRim("footage", "Btn_foot_way"));
                Ok(Get<bool>("footChoose") && Find("Btn_foot_burn") != null, by + " on CD OR MAGAZINE: the choice");
                Picture(stage, finger ? "play_choice_finger" : "play_choice_mouse");
                yield return Point(finger, OnRim("footage", "Btn_foot_back"));
                Ok(!Get<bool>("footChoose") && Find("Btn_foot_way") != null && Up() == "footage", by + " on BACK TO THE FOLDER", Up());
                yield return Point(finger, OnRim("footage", "Btn_max"));
                Ok(Mathf.Abs(Frame("footage").width - w0) < 2f, by + " makes it as large as before", Frame("footage").width);
                yield return Point(finger, OnRim("footage", "Btn_X"));
                Ok(Up() == "", by + " on its X", Up());

                // the discs: from their stack on the desk
                yield return Press(GamepadButton.East);
                yield return null; for (int i = 0; i < 400 && stage.Moving; i++) yield return null;
                yield return Frames(4);
                yield return Point(finger, At(Find("Btn_desk_cds")));
                yield return null; for (int i = 0; i < 400 && stage.Moving; i++) yield return null;
                yield return Frames(4);
                Ok(!stage.Leaned && Up() == "cds", by + " on the stack of discs: the CDs' window", Up());
                yield return Point(finger, OnRim("cds", "Btn_max"));
                yield return Point(finger, OnRim("cds", "Btn_foot_older"));
                Ok(Get<int>("discPage") == 1, by + " turns its page", Get<int>("discPage"));
                yield return Point(finger, OnRim("cds", "Btn_foot_newer"));
                Ok(Get<int>("discPage") == 0, by + " turns it back", Get<int>("discPage"));
                yield return Point(finger, OnRim("cds", "Btn_X"));
                Ok(Up() == "", by + " on its X", Up());
                // the corners of the screen itself
                var start = OnRim(null, "PcStart");
                yield return Point(finger, start);
                Ok(Find("PcStartMenu") != null, by + " on START, the screen's lower left corner");
                yield return Point(finger, start);
                Ok(Find("PcStartMenu") == null, by + " closes it");
            }
            Ok(S.discs.Count == discs && S.money == money, "nothing was burned, sent or sold", S.discs.Count + " discs");
            RaceFootage.On = footWas;
            JsonUtility.FromJsonOverwrite(clean, S);
            FootageShots.Done();
            Set("shelfCache", null); Set("tapeSel", ""); Set("footPage", 0); Set("discPage", 0); Call("DeskFresh");
            Call("Rebuild"); yield return Frames(5);
        }

        IEnumerator Tap(Vector2 px)
        {
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Began, position = px });
            yield return Frames(2);
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = px });
            yield return Frames(5);
        }

        /// <summary>The devices' own events: pressed at one place, moved in steps, let go at another.</summary>
        IEnumerator PointerDrag(bool finger, Vector2 from, Vector2 to)
        {
            void Ev(Vector2 p, int k)   // 0 down, 1 moved, 2 up
            {
                if (finger) InputSystem.QueueStateEvent(touch, new TouchState { touchId = 9, phase = k == 0 ? UnityEngine.InputSystem.TouchPhase.Began : k == 1 ? UnityEngine.InputSystem.TouchPhase.Moved : UnityEngine.InputSystem.TouchPhase.Ended, position = p });
                else InputSystem.QueueStateEvent(mouse, k == 2 ? new MouseState { position = p } : new MouseState { position = p }.WithButton(MouseButton.Left, true));
            }
            if (!finger) { InputSystem.QueueStateEvent(mouse, new MouseState { position = from }); yield return Frames(2); }
            Ev(from, 0);
            yield return Frames(2);
            for (int i = 1; i <= 10; i++) { Ev(Vector2.Lerp(from, to, i / 10f), 1); yield return null; }
            yield return Frames(2);
            Ev(to, 2);
            yield return Frames(5);
        }

        /// <summary>The page as it is being played, on the modelled PC, at the owner's two window sizes.</summary>
        void Picture(Devices.DeviceStage stage, string name)
        {
            if (DeskShots.Blind) { DeskShots.Check(screen, name); return; }
            foreach (var (w, h) in new[] { (1920, 1080), (2572, 1447) })
            {
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                var was = stage.Camera.targetTexture;
                stage.Camera.targetTexture = rt;
                stage.RenderNow();
                DeskShots.Save(rt, System.IO.Path.Combine(DeskShots.OutDir, name + "_" + w + "x" + h + ".png"));
                stage.Camera.targetTexture = was;
                rt.Release();
                Destroy(rt);
            }
            // (no render here without a target of its own: a batch editor has no window to draw to and dies in the driver)
            // The camera stood for a 16:9 picture: back to this window's own place before the next press is aimed (2026-12-25: three presses
            // right after a picture missed, every other one landed).
            foreach (string m in new[] { "Frame", "Snap" }) typeof(Devices.DeviceStage).GetMethod(m, Inst).Invoke(stage, null);
            Physics.SyncTransforms();
            Canvas.ForceUpdateCanvases();
            DeskShots.Check(screen, name);
        }

        void Update()
        {
            if (hardStop > 0f && Time.realtimeSinceStartup > hardStop) { hardStop = 0f; Ok(false, "the check ends inside its time"); End(); }
        }

        void End()
        {
            if (held)
            {
                InputSystem.settings.editorInputBehaviorInPlayMode = behaviourWas;
                InputSystem.settings.backgroundBehavior = backgroundWas;
            }
            foreach (var d in new InputDevice[] { pad, mouse, touch }) if (d != null) try { InputSystem.RemoveDevice(d); } catch { }
            DeskPlayCheck.End();
        }

        IEnumerator Start()
        {
            hardStop = Time.realtimeSinceStartup + (DeskSet.On ? 840f : 240f);
            var body = Body();
            while (true)
            {
                object cur = null; bool more;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (Exception ex) { more = false; Ok(false, "PLAY THREW " + ex); }
                if (!more) break;
                yield return cur;
            }
            End();
        }

        void Go(string tab) { typeof(LifeHomeScreen).GetField("tab", Inst).SetValue(screen, tab); Call("Rebuild"); }

        IEnumerator Body()
        {
            DeskShots.Say("PLAYED: " + Screen.width + "x" + Screen.height);
            yield return Frames(30);
            screen = FindFirstObjectByType<LifeHomeScreen>();
            Ok(screen != null, "the home screen is up");
            if (screen == null) yield break;
            // (a hidden batch run has no focus to give: for this run every device's input goes to the game)
            behaviourWas = InputSystem.settings.editorInputBehaviorInPlayMode;
            backgroundWas = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            held = true;
            pad = InputSystem.AddDevice<Gamepad>();
            mouse = InputSystem.AddDevice<Mouse>();
            touch = InputSystem.AddDevice<Touchscreen>();
            yield return Frames(5);
            string only = DeskShots.Env("PSX_DESKSHOTS_PLAYONLY", "");   // "footage", "dyno", "dynoshop", "desk", with a comma: only these parts
            if (RaceFootage.Up && only.Contains("footage")) yield return Footage();   // DeskPlayCheck.Footage.cs
            if (Dyno.Up && Array.IndexOf(only.Split(','), "dyno") >= 0) yield return DynoFolder();   // DeskPlayCheck.Dyno.cs
            if (Dyno.Up && only.Contains("dynoshop")) yield return DynoShopPlay();   // DeskPlayCheck.DynoShop.cs
            if (only == "skip") yield return Skip();   // DeskPlayCheck.SkipAsk.cs
            if (only == "body") yield return BodyWork();   // DeskPlayCheck.BodyWork.cs
            if (only == "gap") yield return GapPlay();   // DeskPlayCheck.EventGap.cs
            if (only == "gaprace") yield return GapRacePlay();
            if (only == "arcade") yield return ArcadeLists();   // DeskPlayCheck.Arcade.cs
            if (only == "hoist") yield return HoistPlay();   // DeskPlayCheck.Hoist.cs
            if (only == "invite") yield return Invite();   // DeskPlayCheck.Invite.cs
            if (only == "garage") yield return GaragePlay();   // DeskPlayCheck.Garage.cs
            if (only == "raised") yield return RaisedPlay();   // DeskPlayCheck.Raised.cs
            if (only == "raisedtimes") { yield return RoomFirst(); yield return GaragePlay(); yield return RoomTimes(); }
            if (DeskSet.On && only.Contains("desk"))
            {
                Call("PcShutDown");
                yield return Frames(4);
                Go("computer");
                PcModel.On = true;
                for (int i = 0; i < 240 && !Get<bool>("deviceUp"); i++) yield return null;
                yield return new WaitForSecondsRealtime(2.5f);
                Ok(Get<bool>("deviceUp") && Up() == "", "the computer is on the modelled PC, nothing open", Up());
                yield return Desk(Get<Devices.DeviceStage>("deviceStage"));
                yield return Press(GamepadButton.East);
                Ok(Get<string>("tab") == "main", "B again: the house", Get<string>("tab"));
            }
            if (only != "") yield break;
            int index0 = S.trackIndex;

            DeskShots.Say("-- a pad: Track Files");
            Go("computer");
            yield return Frames(6);
            Ok(Find("Btn_icon_mine") != null && Find("Btn_icon_tracks") != null && Find("Btn_icon_bin") != null && Find("PcTaskbar") != null, "the desktop: My Machine, Track Files, the Scrap Bin, the task bar");
            navFrom = Sel();
            yield return PadPress("Btn_icon_tracks");
            Ok(Up() == "trk:pic trk:map trk:slip trk:list", "Track Files opens its four windows", Up());
            Ok(Sel().StartsWith("Btn_trk_"), "the cursor stands on a road of the list", Sel());
            string before = Sel();
            yield return Press(GamepadButton.DpadDown);
            string next = Sel();
            Ok(next != before && next.StartsWith("Btn_trk_"), "down: the next road", next);
            yield return Press(GamepadButton.South);
            yield return Frames(4);
            string id = next.StartsWith("Btn_trk_") ? next.Substring(8) : "";
            int picked = TrackCatalog.IndexOf(id);
            Ok(picked >= 0 && TextUp(t => Dash(t).Replace("Picture:  ", "") == Dash(TrackCatalog.At(picked).name)), "A: its picture and its shape", id);
            Ok(S.trackIndex == index0, "looking at a road changes nothing in the career");
            Ok(Sel() == next, "the cursor stays on the road", Sel());
            foreach (int k in new[] { 1, 2, 3, 4, 0 })   // (the kind that is open is no stop of the pad)
            {
                navFrom = Sel();
                yield return PadPress("Btn_trkkind_" + k);
                int rows = FindObjectsByType<Button>().Count(b => b.name.StartsWith("Btn_trk_") && TrackCatalog.At(TrackCatalog.IndexOf(b.name.Substring(8))).id == b.name.Substring(8));
                DeskShots.Say("        kind " + k + ": " + rows + " roads");
                Ok(rows > 0 || k == 2, "kind " + k + " has roads", rows);
            }
            navFrom = Sel();
            string traffic = "";
            var tb = Find("Btn_trk_traffic");
            if (tb != null) traffic = string.Join("|", tb.GetComponentsInChildren<Text>().Select(t => t.text).ToArray());
            yield return PadPress("Btn_trk_" + id);
            foreach (string b in new[] { "Btn_trk_way", "Btn_trk_time", "Btn_trk_traffic" })
            {
                var g = Find(b);
                bool can = g != null && g.GetComponent<Button>().interactable;
                string was = g != null ? string.Join("|", g.GetComponentsInChildren<Text>().Select(t => t.text).ToArray()) : "";
                if (!can) { DeskShots.Say("        " + b + " cannot be pressed here: " + was); continue; }
                yield return PadPress(b);
                g = Find(b);
                string now = g != null ? string.Join("|", g.GetComponentsInChildren<Text>().Select(t => t.text).ToArray()) : "";
                Ok(now != was, b + " steps", was + " -> " + now);
            }
            yield return PadPress("Btn_trk_book");
            var bk = LifeRules.BookingAt(S, S.day, S.slotIndex);
            Ok(bk != null && Find("Btn_trk_go") != null && Sel() == "Btn_trk_go", "the race is in the diary, the cursor on GO TO THE RACE", bk != null ? TrackCatalog.At(bk.trackIndex).id + ", on " + Sel() : "no booking");
            yield return Press(GamepadButton.South);
            yield return Frames(4);
            Ok(Get<string>("tab") == "prerace", "A: the race page", Get<string>("tab"));
            Go("computer");
            yield return Frames(4);
            Ok(Up() == "trk:pic trk:map trk:slip trk:list", "back at the computer: its windows as they were", Up());
            yield return PadPress("Btn_trk_strike");
            Ok(LifeRules.BookingAt(S, S.day, S.slotIndex) == null && Find("Btn_trk_book") != null, "struck out again");

            DeskShots.Say("-- a pad: windows");
            yield return Press(GamepadButton.North);
            Ok(Find("PcStartMenu") != null && Sel().StartsWith("Btn_start_"), "Y: START, the cursor in it", Sel());
            yield return PadPress("Btn_start_mine");
            Ok(Up().EndsWith(" mine"), "My Machine over Track Files", Up());
            var f0 = Frame("mine");
            InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = new Vector2(-1f, 0f) });
            yield return new WaitForSecondsRealtime(0.25f);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(5);
            var f1 = Frame("mine");
            Ok(f1.x < f0.x - 5f, "the right stick moves the window", f0.x.ToString("0") + " -> " + f1.x.ToString("0"));
            yield return Press(GamepadButton.RightShoulder);
            Ok(Up().EndsWith("trk:list"), "RB: Track Files in front", Up());
            yield return Press(GamepadButton.LeftShoulder);
            Ok(Up().EndsWith("mine"), "LB: My Machine in front", Up());
            yield return PadPress("Btn_paper_1");
            yield return PadPress("Btn_paper_0");
            yield return PadPress("Btn_sheet_0");
            Ok(Up().Contains("sheet:"), "a printed page opens in its own window", Up());
            int prints = S.prints.Count, thrown = S.binned.Count;
            yield return PadPress("Btn_sheet_bin");
            Ok(S.prints.Count == prints - 1 && S.binned.Count == thrown + 1 && !Up().Contains("sheet:"), "THROW AWAY: it is in the bin, its window closed", S.prints.Count + " kept, " + S.binned.Count + " thrown");
            yield return PadPress("Btn_min");
            Ok(!Up().Contains("mine") && Find("Btn_task_mine") != null, "put away: its button stays on the task bar", Up());
            yield return PadPress("Btn_task_mine");
            Ok(Up().EndsWith("mine"), "its button brings it back", Up());
            yield return Press(GamepadButton.East);
            Ok(!Up().Contains("mine") && Up().EndsWith("trk:list"), "B closes it", Up());
            yield return Press(GamepadButton.East);
            Ok(Up() == "" && Sel().StartsWith("Btn_icon_"), "B closes Track Files: the bare desk, the cursor on an icon", Sel());
            yield return PadPress("Btn_icon_bin");
            yield return PadPress("Btn_binned_0");
            Ok(S.prints.Count == prints, "a page put back from the bin", S.prints.Count);
            yield return PadPress("Btn_bin_empty");
            Ok(S.binned.Count > 0, "EMPTY asks once more", S.binned.Count);
            yield return PadPress("Btn_bin_empty");
            Ok(S.binned.Count == 0, "the bin is empty", S.binned.Count);
            yield return Press(GamepadButton.East);
            yield return Press(GamepadButton.East);
            Ok(Get<string>("tab") == "main", "B on the bare desk: the house", Get<string>("tab"));

            DeskShots.Say("-- the house: BOOK A RACE");
            var book = FindObjectsByType<Text>().FirstOrDefault(t => t.isActiveAndEnabled && t.text == "BOOK A RACE");
            var bb = book != null ? book.GetComponentInParent<Button>() : null;
            Ok(bb != null, "BOOK A RACE is on the main page");
            if (bb != null) { bb.onClick.Invoke(); yield return Frames(5); }
            Ok(Get<string>("tab") == "computer" && Up().EndsWith("trk:list"), "it opens Track Files on the computer", Get<string>("tab") + " " + Up());

            DeskShots.Say("-- a pointer");
            yield return Click(Find("Btn_X"));
            Ok(Up() == "", "X on the list closes the program", Up());
            if (DeskSet.On)
            {
                yield return Click(Find("Btn_icon_web"));
                Ok(Up() == "web", "a click on KOL", Up());
                yield return Click(Find("Btn_web_map"));
            }
            else yield return Click(Find("Btn_icon_map"));
            Ok(Up() == "map", "a click on City Map", Up());
            yield return Click(Find("PcStart"));
            yield return Click(Find("Btn_start_bin"));
            Ok(Up() == "map bin", "Scrap Bin from START, over the map", Up());
            f0 = Frame("bin");
            yield return Drag(FindIn("PcWin_bin", "PcTitleBar"), 0.4f, 0.5f, new Vector2(-60f, 40f));
            f1 = Frame("bin");
            Ok((f1.position - f0.position).magnitude > 10f, "its title bar drags it", f0.position + " -> " + f1.position);
            yield return Drag(FindIn("PcWin_bin", "PcTitleBar"), 0.4f, 0.5f, new Vector2(4000f, -4000f));
            var desk = Get<Rect>("pcDeskR");
            f1 = Frame("bin");
            Ok(f1.xMin >= desk.x - 1f && f1.xMin + f1.width <= desk.x + desk.width + 1f && f1.y - f1.height >= desk.y - desk.height - 1f, "dragged at a corner it stays on the desk whole", f1.x + "," + f1.y);
            yield return Click(FindIn("PcWin_map", "PcCatch"), 0.03f, 0.95f);
            Ok(Up().EndsWith("map"), "a click on the window behind raises it", Up());
            yield return Click(FindIn("PcWin_map", "Btn_max"));
            f1 = Frame("map");
            Ok(Mathf.Abs(f1.width - desk.width) < 2f, "full size", f1.width + " of " + desk.width);
            yield return Click(FindIn("PcWin_map", "Btn_max"));
            Ok(Frame("map").width < desk.width - 2f || Mathf.Abs(f0.width - desk.width) < 2f, "and back", Frame("map").width);
            yield return Click(FindIn("PcWin_map", "Btn_min"));
            Ok(!Up().Contains("map"), "put away", Up());
            yield return Click(Find("Btn_task_map"));
            Ok(Up().EndsWith("map"), "back from the task bar", Up());

            if (DeskSet.On) yield return Online();

            DeskShots.Say("-- every button of every page: the pad's links lead to it, a click or a tap at its middle lands on it");
            foreach (var place in Places.All)
            {
                if (place.id == "home") continue;
                Call("PcShutDown"); Set("tab", "computer"); Call("Rebuild");
                yield return Frames(3);
                try { Call("OpenSite", place); } catch (Exception e) { DeskShots.Say("        " + place.id + " has no page: " + (e.InnerException ?? e).GetType().Name); continue; }
                yield return Frames(6);
                EveryButton(place.id);
            }
            foreach (string own in new[] { "mine", "bin", "tracks", "web", "map", "ranks", "events", "herald" })
            {
                Call("PcShutDown"); Set("tab", "computer"); Call("Rebuild");
                yield return Frames(3);
                if (own == "mine" || own == "bin") Call("PcOpenOwn", own); else { var ib = Find("Btn_icon_" + own); if (ib == null) continue; ib.GetComponent<Button>().onClick.Invoke(); }
                Call("Rebuild");
                yield return Frames(6);
                EveryButton(own);
            }
            Call("PcShutDown"); Set("tab", "computer"); Call("Rebuild");
            yield return Frames(4);

            DeskShots.Say("-- the LAB row under the page");
            PcWindows.On = false;
            yield return Frames(6);
            Ok(Up() == "" && Find("Btn_icon_mine") == null && Find("PcTaskbar") != null, "OFF: the computer as PC140 had it", Up());
            PcWindows.On = true;
            yield return Frames(6);
            Ok(Find("Btn_icon_mine") != null, "ON: the desktop again");
            yield return Notices();

            DeskShots.Say("-- on the modelled CRT");
            Call("PcShutDown");   // (the windows the pointer's part left open)
            yield return Frames(4);
            Ok(Up() == "", "SHUT DOWN closed every window", Up());
            Set("tab", "computer");
            Call("Rebuild");
            yield return Frames(4);
            Call("PcOpenOwn", "mine");
            PcModel.On = true;
            for (int i = 0; i < 240 && !Get<bool>("deviceUp"); i++) yield return null;
            yield return new WaitForSecondsRealtime(2.5f);
            Ok(Get<bool>("deviceUp"), "the computer is on the modelled PC");
            var stage = Get<Devices.DeviceStage>("deviceStage");
            var bar = FindIn("PcWin_mine", "PcTitleBar");
            if (stage != null && bar != null)
            {
                Canvas.ForceUpdateCanvases(); Physics.SyncTransforms();
                var c = new Vector3[4];
                var brt = (RectTransform)bar.transform;
                brt.GetWorldCorners(c);
                Vector3 fp = stage.Device.FeedCamera.WorldToScreenPoint((c[0] + c[2]) * 0.5f);
                var px = stage.Device.FeedPixels;
                Ok(stage.UvToScreen(new Vector2(fp.x / px.x, fp.y / px.y), out var on), "the title bar is on the glass", on);
                var a = new object[] { on, null };
                bool got = (bool)Call("PcPoint", a);
                var u = got ? (Vector2)a[1] : default;
                Vector2 want = brt.anchoredPosition + new Vector2(brt.sizeDelta.x * 0.5f, -brt.sizeDelta.y * 0.5f);
                Ok(got && (u - want).magnitude < 4f, "the pointer's place on the desk through the glass", u + " against " + want);
            }
            // two windows on the CRT, the front one dragged with the mouse, then with a finger; the pictures are of the played page
            Call("PcOpenOwn", "bin");
            yield return Frames(5);
            Ok(Up() == "mine bin", "two windows on the CRT", Up());
            Picture(stage, "play_two_before_drag");
            f0 = Frame("bin");
            yield return PointerDrag(false, OnGlass("bin", "PcTitleBar", 0.35f), OnGlass("bin", "PcTitleBar", 0.35f) + new Vector2(-70f, 60f));
            f1 = Frame("bin");
            Ok((f1.position - f0.position).magnitude > 20f, "the mouse drags the front window through the glass", f0.position + " -> " + f1.position);
            Picture(stage, "play_two_dragged");
            yield return PointerDrag(true, OnGlass("bin", "PcTitleBar", 0.35f), OnGlass("bin", "PcTitleBar", 0.35f) + new Vector2(90f, -20f));
            var f2 = Frame("bin");
            Ok((f2.position - f1.position).magnitude > 20f, "a finger drags it", f1.position + " -> " + f2.position);
            yield return Tap(OnGlass("mine", "PcTitleBar", 0.1f));
            Ok(Up() == "bin mine", "a tap on the window behind raises it", Up());
            yield return Tap(OnGlass("mine", "Btn_min", 0.5f));
            Ok(Up() == "bin", "a tap on its bar's first button puts it away", Up());
            yield return Tap(OnGlass(null, "Btn_task_mine", 0.5f));
            Ok(Up() == "bin mine", "a tap on the task bar brings it back", Up());
            yield return Tap(OnGlass("mine", "Btn_X", 0.5f));
            yield return Tap(OnGlass("bin", "Btn_X", 0.5f));
            Ok(Up() == "", "taps on X close both", Up());
            yield return Tap(OnGlass(null, "Btn_icon_tracks", 0.5f));
            Ok(Up().EndsWith("trk:list"), "a tap on Track Files", Up());
            yield return Tap(OnGlass("trk:list", "Btn_trkkind_3", 0.5f));
            yield return Tap(OnGlass("trk:list", "Btn_trk_UptownLoop", 0.5f));
            Ok(TextUp(t => Dash(t) == "Picture:  " + Dash(TrackCatalog.At(TrackCatalog.IndexOf("UptownLoop")).name)), "a tap on CITY and on a road: its picture");
            Picture(stage, "play_tracks_tapped");
            Call("Toast", "CHECK: a notice while Track Files is open.");
            yield return Frames(8);
            Ok(Find("PcNote") == null && Find("Btn_note") != null, "a notice waits as a sign in the task bar, over no window", Up());
            Picture(stage, "play_note_waits");
            yield return Tap(OnGlass(null, "Btn_note", 0.5f));
            yield return Frames(4);
            Ok(Find("PcNote") != null, "a tap on the sign opens it");
            Picture(stage, "play_note_open");
            yield return Tap(OnGlass(null, "Btn_notice_x", 0.5f));
            yield return Frames(4);
            Ok(Find("PcNote") == null && Find("Btn_note") == null, "a tap on its X: window and sign are gone");
            float yaw0 = (float)typeof(LifeHomeScreen).GetField("trkYaw", Inst | BindingFlags.Static).GetValue(null);
            yield return PointerDrag(true, OnGlass("trk:map", "TrkShape", 0.2f), OnGlass("trk:map", "TrkShape", 0.8f));
            float yaw1 = (float)typeof(LifeHomeScreen).GetField("trkYaw", Inst | BindingFlags.Static).GetValue(null);
            Ok(Mathf.Abs(Mathf.DeltaAngle(yaw0, yaw1)) > 15f, "a finger turns the road's shape", yaw0.ToString("0") + " -> " + yaw1.ToString("0"));
            yield return Press(GamepadButton.East);
            Ok(Up() == "", "B closes the window there too", Up());
            if (DeskSet.On) yield return OnTheGlass(stage);
            if (DeskSet.On) yield return Desk(stage);
            yield return Press(GamepadButton.East);
            Ok(Get<string>("tab") == "main", "B again: the house", Get<string>("tab"));
        }
    }
}
