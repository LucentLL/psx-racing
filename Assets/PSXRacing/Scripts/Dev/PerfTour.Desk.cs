using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing
{
    /// <summary>
    /// THE DESK, THE PHONE AND THE RACE FOOTAGE, SEEN IN THE BUILT GAME, hidden (desk144b-1225): the play checks run in the
    /// editor only, and nobody had seen the three together in an exe.
    ///
    ///   -perftour "home=desk,ring,footphone,footage&amp;hour=Noon&amp;weather=Clear&amp;offscreen=2572x1447"
    ///
    /// desk       the computer switched on for the day (its two boot pictures), the screen, the desk; an event's page, the sign-up by
    ///            phone over it (dialing, the question, the fee, the confirmation), hung up, the desk again
    /// ring       a shop calls while he sits at the desk: it rings in its base, he takes it, it is over
    /// footphone  on foot in the garage at home: the phone out, against a wall, put away
    /// footage    a race recorded and saved the way the game does it, the folder with it, and the file playing twice
    ///
    /// Each place says ONE line: "DESK desk: OK ..." or "FAIL desk: ...". The pictures (tag_desk_*.png and so on) are the whole
    /// window: a run without one draws no camera and no overlay by itself, so the world is drawn first, then every overlay canvas
    /// over it by a camera of its own far from everything. Buttons are pressed through their own onClick; no pad, no pointer, no
    /// focus. Every wait has a limit. The career is the tour's own (UseScratchSave), and the footage goes to the run's folder,
    /// never to the player's.
    /// </summary>
    public partial class PerfTour
    {
        /// <summary>The place cannot go on: the reason.</summary>
        class DeskStop : Exception { public DeskStop(string why) : base(why) { } }

        int deskW, deskH;
        RenderTexture deskRt, deskUi;
        LifeHomeScreen deskMenu;
        OffscreenView deskView;
        bool deskSeeded;
        readonly List<(string name, byte[] px)> deskPics = new List<(string, byte[])>();
        readonly List<string> deskBad = new List<string>(), deskGood = new List<string>();
        const BindingFlags DeskAny = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        static bool IsDeskPlace(string id) => Is148Place(id) || id == "desk" || id == "ring" || id == "footphone" || id == "footage" || id == "callcost" || id == "letters" || id == "striprow" || id == "dyno";

        IEnumerator HomeDesk(string id, int hour, int weather)
        {
            deskW = 2572; deskH = 1447;
            var wh = (offscreenArg ?? "").ToLowerInvariant().Split('x');
            if (wh.Length == 2 && int.TryParse(wh[0], out int ow) && int.TryParse(wh[1], out int oh) && ow >= 320 && oh >= 240) { deskW = ow; deskH = oh; }
            deskBad.Clear(); deskGood.Clear(); deskPics.Clear();
            deskRt = new RenderTexture(deskW, deskH, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourDesk" };
            deskUi = new RenderTexture(deskW, deskH, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourDeskUi" };
            deskRt.Create(); deskUi.Create();
            var sizeWas = MenuKit.ScreenSizeOverride; string tapesWas = Tapes.DirOverride; bool bootsWas = DeskSet.Boots;
            MenuKit.ScreenSizeOverride = new Vector2(deskW, deskH);   // (a page is laid out for the size it is pictured at)
            string tapes = Path.Combine(outDir, "tapes");
            try { Directory.CreateDirectory(tapes); } catch (Exception e) { deskBad.Add("no folder for the footage: " + e.Message); }
            Tapes.DirOverride = tapes;   // (never the player's own footage)
            float t0 = Time.realtimeSinceStartup;
            yield return DeskGuard(Is148Place(id) ? Place148(id) : id == "desk" ? DeskDay() : id == "callcost" ? DeskCost() : id == "letters" ? DeskLetters() : id == "striprow" ? DeskStripRow() : id == "dyno" ? DeskDyno() : id == "ring" ? DeskRing() : id == "footphone" ? DeskFoot(hour, weather) : DeskFootage(hour, weather), id == "footage" ? 1500f : 900f);
            // whatever happened: nothing of this place stays
            DeskViewOff();
            if (PhoneLine.Now != null) PhoneLine.HangUp();
            ShopTalk.Ringing = null;
            if (TapePlayback.Active) { TapePlayback.Eject(); for (float w0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - w0 < 60f && SceneManager.GetActiveScene().buildIndex != 0;) yield return null; }
            if (deskMenu != null && deskMenu.TourStage != null && deskMenu.TourStage.Camera.targetTexture == deskRt) deskMenu.TourStage.Camera.targetTexture = null;
            Time.timeScale = 1f;
            MenuKit.ScreenSizeOverride = sizeWas; Tapes.DirOverride = tapesWas; DeskSet.Boots = bootsWas;
            float took = Time.realtimeSinceStartup - t0;
            foreach (var p in deskPics) { StillPng(p.name, p.px, deskW, deskH, false); yield return null; }
            string pics = deskPics.Count + " pictures " + deskW + "x" + deskH + ", " + took.ToString("0", SCI) + " s";
            deskPics.Clear();
            deskRt.Release(); deskUi.Release(); Destroy(deskRt); Destroy(deskUi);
            if (deskBad.Count == 0) Say("DESK " + id + ": OK " + string.Join("; ", deskGood) + "; " + pics);
            else Say("FAIL " + id + ": " + string.Join("; ", deskBad) + " | fine: " + (deskGood.Count == 0 ? "nothing" : string.Join("; ", deskGood)) + "; " + pics);
        }

        /// <summary>Runs a place step by step: a reason to stop, an error or its time being up ends the place, not the tour.</summary>
        IEnumerator DeskGuard(IEnumerator place, float limit)
        {
            float end = Time.realtimeSinceStartup + limit;
            var at = new Stack<IEnumerator>();
            at.Push(place);
            while (at.Count > 0)
            {
                bool more; object wait = null;
                try
                {
                    if (Time.realtimeSinceStartup > end) throw new DeskStop("not through within " + limit.ToString("0", SCI) + " s");
                    more = at.Peek().MoveNext();
                    if (more) wait = at.Peek().Current;
                }
                catch (DeskStop s) { deskBad.Add(s.Message); yield break; }
                catch (Exception e) { deskBad.Add("threw " + (e.InnerException ?? e)); yield break; }
                if (!more) at.Pop();
                else if (wait is IEnumerator inner) at.Push(inner);
                else yield return wait;
            }
        }

        // ---------------- small things ----------------

        void DeskCheck(bool ok, string what, string got = null) { (ok ? deskGood : deskBad).Add((ok ? "" : "NOT ") + what + (got != null ? " [" + got + "]" : "")); }
        static IEnumerator DeskFrames(int n) { for (int i = 0; i < n; i++) yield return null; }
        /// <summary>Real seconds, and at least so many frames (a slow machine draws few).</summary>
        static IEnumerator DeskSecs(float s, int frames = 12) { float t0 = Time.realtimeSinceStartup; for (int i = 0; i < frames || Time.realtimeSinceStartup - t0 < s; i++) yield return null; }
        static IEnumerator DeskUntil(Func<bool> ok, float seconds, string what)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!ok())
            {
                if (Time.realtimeSinceStartup - t0 > seconds) throw new DeskStop("never: " + what + " (" + seconds.ToString("0", SCI) + " s, page " + (LifeHomeScreen.TourLast ?? "-") + ", call " + (PhoneLine.Now != null ? PhoneLine.Now.step.ToString() : "none") + ", scene " + SceneManager.GetActiveScene().name + ")");
                yield return null;
            }
        }
        static Button DeskFind(string name) => FindObjectsByType<Button>().FirstOrDefault(b => b.name == name && b.isActiveAndEnabled);
        static void DeskPress(string name)
        {
            var b = DeskFind(name);
            if (b == null) throw new DeskStop("no button " + name + " on the page");
            if (!b.IsInteractable()) throw new DeskStop("the button " + name + " is off");
            b.onClick.Invoke();
        }
        static bool DeskTalking => PhoneLine.Now != null && PhoneLine.Now.step == PhoneStep.Talk;

        /// <summary>The tour's career on a good morning in February: money, some name, a second car that the first event takes, no job today.</summary>
        void DeskSeed()
        {
            if (deskSeeded) return;
            deskSeeded = true;
            S.day = 40; S.slotIndex = 1; S.money = 9000; S.health = 100f; S.racingRep = 60f; S.jobFrom = Duty.Ord(400, 0);
            var rookie = Events.ById("rookie");
            var spec = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && CarShell.DefFor(c) != null && (S.ActiveCar == null || c.id != S.ActiveCar.specId) &&
                                                 Events.CarRefusal(rookie, new OwnedCar { specId = c.id, engine = 100f, paint = 100f }) == null);
            var car = CarMarket.MakeOwnedCar(S, spec, 85, 60000f, spec.price);
            if (!S.cars.Contains(car)) S.cars.Add(car);
            car.faults.Clear();
            car.fuel = 95f; car.tires = car.engine = car.coolant = 90f;
            deskCar = car.id;
            Junkyard.RefreshStock(S);
            CarMarket.RefreshListings(S);
            Duty.lastNotice = null; Places.lastHeard = null; ShopTalk.Ringing = null;
            LifeSimManager.Save();
        }
        string deskCar;

        /// <summary>The home screen, loaded afresh.</summary>
        IEnumerator DeskHome()
        {
            RaceHandoff.ClearAll(); RaceHandoff.ClearResult(); TownReturn.Clear();
            Time.timeScale = 1f;
            LifeSimManager.Save();
            deskMenu = null;
            SceneManager.LoadScene(0);
            yield return null; yield return null;
            yield return DeskUntil(() => SceneManager.GetActiveScene().buildIndex == 0 && (deskMenu = FindFirstObjectByType<LifeHomeScreen>()) != null, 90f, "the home screen");
            yield return DeskSecs(0.5f, 30);
        }

        DeviceStage DeskStage => deskMenu != null ? deskMenu.TourStage : null;

        /// <summary>He sits down at the computer.</summary>
        IEnumerator DeskSit()
        {
            deskMenu.TourGo("computer", "desktop", "");
            yield return DeskUntil(() => DeskStage != null, 30f, "the computer on the modelled PC (rows: desk set " + DeskSet.On + ", menu " + HomeMenu.On + ", model " + PcModel.On + ", windows " + PcWindows.On + ")");
            DeskStage.Camera.targetTexture = deskRt;   // (the stage sets its camera and its signs for the picture's size)
            yield return DeskFrames(3);
        }

        IEnumerator DeskLean(bool back)
        {
            deskMenu.TourLean(back);
            yield return DeskFrames(2);
            yield return DeskUntil(() => !DeskStage.Moving && DeskStage.Leaned == back, 10f, back ? "he leans back" : "he bends to the screen");
            yield return DeskSecs(0.4f, 25);
        }

        // ---------------- desk ----------------

        IEnumerator DeskDay()
        {
            DeskSeed();
            DeskSet.Boots = true;
            S.pcBootDay = 0;
            LifeHomeScreen.PcOnline = false;
            yield return DeskHome();
            yield return DeskSit();
            if (!deskMenu.TourBooting) deskBad.Add("the computer does not boot");
            else
            {
                yield return DeskUntil(() => deskMenu.TourBootSeconds >= 0.9f, 20f, "the boot screen begins");
                DeskShot("desk_1_boot_check");
                yield return DeskUntil(() => deskMenu.TourBootPart == 1 && !DeskStage.Moving && deskMenu.TourBootSeconds >= 2.8f, 20f, "the boot screen's second picture");
                DeskShot("desk_2_boot_bar");
                yield return DeskUntil(() => !deskMenu.TourBooting && !DeskStage.Moving, 20f, "the computer is up");
                deskGood.Add("booted");
            }
            yield return DeskSecs(0.5f);
            DeskShot("desk_3_screen");
            yield return DeskLean(true);
            DeskCheck(DeskStage.Room != null && DeskStage.Room.PhoneHome, "the phone in its base");
            DeskShot("desk_4_desk");

            // ---- signed up by phone ----
            var ev = Events.ById("rookie");
            if (Events.SignUpRefusal(S, ev) != null) ev = Events.All.FirstOrDefault(e => !e.street && Events.Visible(S, e) && Events.HasEligibleCar(S, e) && Events.SignUpRefusal(S, e) == null);
            if (ev == null) throw new DeskStop("no event takes him: " + Events.SignUpRefusal(S, Events.ById("rookie")));
            LifeHomeScreen.PcOnline = true;
            yield return DeskLean(false);
            deskMenu.TourGo("computer", "site", "event:" + ev.id);
            yield return DeskSecs(0.6f);
            DeskShot("desk_5_event");
            int cash = S.money;
            DeskPress("Btn_SIGNUP " + ev.id);
            yield return DeskUntil(() => PhoneLine.Now != null && PhoneLine.Now.step == PhoneStep.Dial && deskMenu.TourDialed >= 4, 15f, "he dials");
            DeskShot("desk_6_dials");
            yield return DeskUntil(() => DeskTalking && deskMenu.TourTalk != null, 30f, "somebody answers");
            yield return DeskSecs(0.6f);
            DeskCheck(deskMenu.TourTalk.node == "ev.hello", "the organizer asks for the car", deskMenu.TourTalk.node);
            DeskShot("desk_7_question");
            DeskPress("Btn_talk_1");
            yield return DeskUntil(() => deskMenu.TourTalk != null && deskMenu.TourTalk.node == "ev.fee", 10f, "he says the fee");
            yield return DeskSecs(0.4f);
            DeskShot("desk_8_fee");
            DeskPress("Btn_talk_1");
            yield return DeskUntil(() => deskMenu.TourTalk != null && deskMenu.TourTalk.node == "ev.done", 10f, "he confirms");
            yield return DeskSecs(0.4f);
            DeskShot("desk_9_confirmed");
            DeskPress("Btn_HANG_UP");
            yield return DeskUntil(() => PhoneLine.Now == null && DeskStage != null && DeskStage.Room.PhoneHome, 15f, "hung up, the phone in its base again");
            yield return DeskSecs(0.5f);
            DeskShot("desk_10_signed_up");
            // in the calendar: a race of his in a block to come
            string when = null;
            for (int d = S.day; d < S.day + 60 && when == null; d++)
                for (int k = 0; k < LifeRules.SlotCount && when == null; k++) { var due = Events.RaceAt(S, d, k); if (due.Valid && due.ev == ev) when = "day " + d + ", " + LifeRules.SlotNames[k].ToLowerInvariant(); }
            DeskCheck(Events.ActiveEntry(S, ev) != null && when != null, ev.name + " in the calendar", when ?? "no race of it");
            DeskCheck(S.money == cash - ev.fee, "the fee paid", cash + " to " + S.money);
            yield return DeskLean(true);
            DeskShot("desk_11_desk_after");
        }

        // ---------------- striprow ----------------

        /// <summary>The drag strip switched on by its row on the LAB page, as the player does it: SETTINGS, LAB, the row pressed. Then the track list and the city
        /// map, before and after. The strip itself is not chosen (that loads the city); the row is put back.</summary>
        IEnumerator DeskStripRow()
        {
            DeskSeed(); DeskSet.Boots = false; LifeHomeScreen.PcOnline = true;
            var row = LabSwitches.Find("dragstrip"); if (row == null) throw new DeskStop("no row dragstrip"); bool was = row.chosen;
            IEnumerator Pages(string when)
            {
                yield return DeskHome(); yield return DeskSit(); deskMenu.TourStrip(); yield return DeskSecs(0.8f); DeskShot("striprow_" + when + "_tracks"); int t = StripSaid();
                deskMenu.TourGo("computer", "map", ""); yield return DeskSecs(0.8f); DeskShot("striprow_" + when + "_map"); Say("STRIPROW " + when + ": strip on offer " + DragVisit.InMenu + ", named " + t + " times in the track list, " + StripSaid() + " on the city map");
            }
            yield return Pages("off");
            yield return DeskHome(); deskMenu.TourGo("options", "", ""); yield return DeskSecs(0.5f);
            var set = deskMenu.gameObject.AddComponent<SettingsPanel>(); set.Open(SettingsTab.System); yield return DeskSecs(0.3f);
            LabCatalog.OpenFromSettings(); yield return DeskSecs(0.3f); var lab = set.Sub; if (lab == null) throw new DeskStop("SETTINGS does not open the LAB page");
            string name = "Btn_" + row.name; lab.ShowPage((int)row.group, false); yield return DeskFrames(4); for (int i = 0; i < 30 && DeskFind(name) == null && lab.TurnPage(1, SettingsPanel.PageCursor.First); i++) yield return DeskFrames(3);
            var b = DeskFind(name); if (b == null) throw new DeskStop("the row is on no page of the LAB"); lab.ShowRowHelp(LabCatalog.Help(row)); yield return DeskFrames(3); DeskShot("striprow_lab_1_before");
            DeskPress(name); yield return DeskSecs(0.4f); DeskCheck(row.chosen != was, "pressing the row switches it", LabCatalog.Value(row)); lab.ShowRowHelp(LabCatalog.Help(row)); yield return DeskFrames(3); DeskShot("striprow_lab_2_after");
            lab.Close(); yield return DeskFrames(3); set.Close(); yield return DeskFrames(3); Destroy(set);
            yield return Pages("on"); DeskCheck(DragVisit.InMenu, "the strip is on offer after the row, without a restart of the game");
            if (row.chosen != was) LabSwitches.Set(row, was, false); yield return DeskHome();
        }
        static int StripSaid() { int n = 0; foreach (var t in FindObjectsByType<Text>()) if (t.isActiveAndEnabled && t.text != null && t.text.IndexOf(DragRun.Place, StringComparison.OrdinalIgnoreCase) >= 0) n++; return n; }

        // ---------------- callcost ----------------

        /// <summary>
        /// What a call's pages cost, no picture taken (a picture of this size is itself a long frame): the same call twice, each step
        /// with the longest frame of the twelve after it, beside the usual frame before it; and what the known parts of it took.
        /// </summary>
        IEnumerator DeskCost()
        {
            DeskSeed();
            DeskSet.Boots = false;
            LifeHomeScreen.PcOnline = true;
            yield return DeskHome();
            yield return DeskSit();
            yield return DeskSecs(1.5f, 120);
            if (LifeHomeScreen.OverWarmed != "") { Say("callcost made ready at the desk, ms:" + LifeHomeScreen.OverWarmed); LifeHomeScreen.OverWarmed = ""; }
            int letters = 0;   // (the atlas of the letters laid out anew: every letter on the screen is drawn again)
            void Letters(Font f) { if (f == LifeSim.MenuKit.Font) letters++; }
            Font.textureRebuilt += Letters;
            var parts = new List<Unity.Profiling.ProfilerRecorder>();
            var names = new List<string>();
            var all = new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(all);
            foreach (string want in new[] { "Phone.Page", "Home.Page", "Desk.Paper", "Kit.Label", "Kit.Measure", "Desk.Chrome", "Desk.Floor", "Desk.Window", "Page.Kill", "Page.Head", "Page.Body", "Page.Cut", "Page.Nav", "Phone.Make", "Phone.Open", "Life.Save", "Life.Json", "Life.Disk", "Canvas.SendWillRenderCanvases", "UGUI.Rendering.UpdateBatches", "Canvas.BuildBatch", "GC.Collect", "Font.CacheFontForText", "TextGenerator.Generate", "Camera.Render", "Inl_UniversalRenderPipeline.RenderSingleCameraInternal: Main Camera", "GC Allocated In Frame" })
                foreach (var h in all)
                {
                    if (Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h).Name != want) continue;
                    parts.Add(new Unity.Profiling.ProfilerRecorder(h, 1, Unity.Profiling.ProfilerRecorderOptions.StartImmediately | Unity.Profiling.ProfilerRecorderOptions.WrapAroundWhenCapacityReached | Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame));
                    names.Add(want);
                    break;
                }
            Say("callcost measures: " + string.Join(", ", names));
            var ev = Events.All.Where(e => !e.street && Events.Visible(S, e) && Events.HasEligibleCar(S, e) && Events.SignUpRefusal(S, e) == null).Take(2).ToList();
            if (ev.Count == 0) throw new DeskStop("no event takes him");
            float worst = 0f;
            IEnumerator Step(string what, Action act, Func<bool> there)
            {
                if (!what.EndsWith("dialing")) yield return DeskSecs(what.EndsWith("first page") ? 0.1f : 0.7f, what.EndsWith("first page") ? 5 : 30);
                var quiet = new List<float>();
                for (int i = 0; i < (what.EndsWith("dialing") ? 1 : 20); i++) { yield return null; quiet.Add(Time.unscaledDeltaTime * 1000f); }
                quiet.Sort();
                var most = new double[parts.Count];
                float longest = 0f; string frames = "";
                int was = letters;
                act();
                float t0 = Time.realtimeSinceStartup;
                for (int i = 0; i < 12 || !there(); i++)
                {
                    yield return null;
                    float ms = Time.unscaledDeltaTime * 1000f;
                    if (ms > longest) { longest = ms; for (int k = 0; k < parts.Count; k++) most[k] = parts[k].LastValue; }
                    if (i < 12) frames += " " + ms.ToString("0", SCI);
                    if (Time.realtimeSinceStartup - t0 > 30f) throw new DeskStop("never: " + what);
                }
                if (!what.EndsWith("event page")) worst = Mathf.Max(worst, longest);   // (that is a website, not a page of the call)
                var sheet = LifeSim.MenuKit.Font.material.mainTexture;
                string known = "";
                for (int k = 0; k < parts.Count; k++)
                    if (most[k] > 0) known += "  " + names[k] + " " + (names[k].EndsWith("Frame") ? (most[k] / 1024d).ToString("0", SCI) + " KB" : (most[k] / 1e6d).ToString("0.0", SCI));
                Say("callcost " + what + ": longest frame " + longest.ToString("0.0", SCI) + " ms (usual " + quiet[quiet.Count / 2].ToString("0.0", SCI) + ")" + known + "  letters " + sheet.width + "x" + sheet.height + (letters > was ? ", laid out anew " + (letters - was) + " times" : "") + "  |" + frames);
            }
            for (int round = 0; round < ev.Count; round++)
            {
                var e = ev[round];
                string n = (round + 1) + " ";
                yield return Step(n + "event page", () => deskMenu.TourGo("computer", "site", "event:" + e.id), () => DeskFind("Btn_SIGNUP " + e.id) != null);
                yield return Step(n + "phone up", () => DeskPress("Btn_SIGNUP " + e.id), () => PhoneLine.Now != null && PhoneLine.Now.step >= PhoneStep.Dial);
                yield return Step(n + "dialing", () => { }, () => PhoneLine.Now != null && PhoneLine.Now.step >= PhoneStep.Tone);
                if (LifeHomeScreen.OverWarmed != "") { Say("callcost made ready while it dials, ms:" + LifeHomeScreen.OverWarmed); LifeHomeScreen.OverWarmed = ""; }
                yield return Step(n + "first page", () => PhoneLine.To(PhoneStep.Talk), () => DeskTalking && deskMenu.TourTalk != null);
                for (int i = 0; i < 6 && DeskTalking && DeskFind("Btn_talk_1") != null; i++)
                {
                    string at = deskMenu.TourTalk.node;
                    if (at == "ev.done") break;
                    yield return Step(n + "after " + at, () => DeskPress("Btn_talk_1"), () => deskMenu.TourTalk == null || deskMenu.TourTalk.node != at);
                }
                yield return Step(n + "hung up", () => PhoneLine.HangUp(), () => PhoneLine.Now == null && DeskStage.Room.PhoneHome);
            }
            foreach (var p in parts) p.Dispose();
            Font.textureRebuilt -= Letters;
            DeskCheck(letters == 0, "the letters' sheet is never laid out anew", letters + " times");
            DeskCheck(worst < 20f, "every page of the call under 20 ms", worst.ToString("0.0", SCI) + " ms");
        }

        // ---------------- letters ----------------

        /// <summary>A website and a call over it, to hold beside the same two with the small sheet (PSX_LETTERS=0).</summary>
        IEnumerator DeskLetters()
        {
            DeskSeed();
            DeskSet.Boots = false;
            LifeHomeScreen.PcOnline = true;
            yield return DeskHome();
            yield return DeskSit();
            yield return DeskSecs(1.5f, 60);
            var e = Events.All.First(x => !x.street && Events.Visible(S, x) && Events.HasEligibleCar(S, x) && Events.SignUpRefusal(S, x) == null);
            deskMenu.TourGo("computer", "site", "event:" + e.id);
            yield return DeskUntil(() => DeskFind("Btn_SIGNUP " + e.id) != null, 20f, "the event's page");
            yield return DeskSecs(1f, 10);
            DeskShot("letters_site");
            DeskPress("Btn_SIGNUP " + e.id);
            yield return DeskUntil(() => PhoneLine.Now != null && PhoneLine.Now.step >= PhoneStep.Dial, 20f, "he dials");
            PhoneLine.To(PhoneStep.Talk);
            yield return DeskUntil(() => DeskTalking && deskMenu.TourTalk != null, 20f, "they talk");
            yield return DeskSecs(1f, 10);
            DeskShot("letters_call");
            PhoneLine.HangUp();
            yield return DeskUntil(() => PhoneLine.Now == null, 20f, "he hangs up");
            var sheet = LifeSim.MenuKit.Font.material.mainTexture;
            Say("letters: sheet " + sheet.width + "x" + sheet.height + ", laid out anew " + LifeSim.MenuKit.LettersAnew + " times since the start");
        }

        // ---------------- ring ----------------

        IEnumerator DeskRing()
        {
            DeskSeed();
            var car = S.FindCar(deskCar);
            if (car == null) throw new DeskStop("the second car is gone");
            foreach (var f in new[] { "ball_joint", "alternator" }) { var x = FaultCatalog.MakeById(f, "jpn"); x.cause = FaultCause.Planted; x.hidden = false; x.diagnosed = true; car.faults.Add(x); }
            string no = HomeCalls.Tow(S, car, "mechanic");
            if (no != null) throw new DeskStop("the car will not go to the shop: " + no);
            ShopTalk.Look(S, ShopTalk.StartLook(S, car, Places.ById("mechanic"), false));
            LifeHomeScreen.PcOnline = true;
            yield return DeskHome();
            yield return DeskSit();
            if (deskMenu.TourBooting) yield return DeskUntil(() => !deskMenu.TourBooting && !DeskStage.Moving, 20f, "the computer is up");
            yield return DeskLean(true);
            var m = new PhoneMessage { place = "mechanic", carId = car.id, kind = ShopTalk.MsgEstimate, ord = Duty.NowOrd(S) };
            ShopTalk.Book(S).messages.Clear();
            ShopTalk.Book(S).messages.Add(m);
            ShopTalk.Ringing = m;
            // (its four rings are held until the picture is taken: the first frame with the phone in it can take longer than they last)
            bool Rings() { deskMenu.TourBellHold(); return PhoneLine.Ringing && DeskStage.Room.PhoneRings; }
            yield return DeskUntil(Rings, 60f, "it rings in its base, lit");
            for (int i = 0; i < 3; i++) { Rings(); yield return null; }
            DeskCheck(DeskStage.Room.PhoneHome && PhoneLine.Ringing, "it rings in its base");
            DeskShot("ring_1_rings");
            PhoneLine.Answer();
            yield return DeskUntil(() => DeskTalking && deskMenu.TourTalk != null, 15f, "he has the shop on the phone");
            yield return DeskSecs(0.7f);
            DeskCheck(!DeskStage.Room.PhoneHome && m.heard, "taken, its base stands empty", deskMenu.TourTalk.node);
            DeskShot("ring_2_talk");
            PhoneLine.HangUp();
            yield return DeskUntil(() => PhoneLine.Now == null && DeskStage.Room.PhoneHome && !DeskStage.Room.PhoneRings, 15f, "in its base again, dark");
            yield return DeskSecs(0.4f, 25);
            deskGood.Add("ended, in its base again");
            DeskShot("ring_3_over");
        }

        // ---------------- footphone ----------------

        IEnumerator DeskFoot(int hour, int weather)
        {
            DeskSeed();
            RaceHandoff.ClearAll(); TownReturn.Clear();
            LifeHomeScreen.PendingTab = "garagewalk";   // (MY CARS' own way into the house)
            LifeSimManager.Save();
            SceneManager.LoadScene(0);
            yield return null;
            PhoneInHand hand = null;
            yield return DeskUntil(() =>
            {
                if (RaceHandoff.FreeRoam && SceneManager.GetActiveScene().buildIndex != TownLayout.HomeSceneIndex)   // (as HomeDrive: the hop has filled in the career's own hour)
                {
                    if (hour >= 0) RaceHandoff.TimeOfDayIndex = hour;
                    if (weather >= 0) RaceHandoff.WeatherOverride = weather;
                }
                return SceneManager.GetActiveScene().buildIndex == TownLayout.HomeSceneIndex && ForecourtMode.OnFoot && HomeArrival.Settled &&
                       Camera.main != null && (hand = FindFirstObjectByType<PhoneInHand>()) != null;
            }, 240f, "on foot at home, the phone on him");
            deskMenu = hand.GetComponentInChildren<LifeHomeScreen>();
            var walk = FindFirstObjectByType<FirstPersonWalk>();
            var g = FindFirstObjectByType<GarageWorld>();
            if (deskMenu == null || walk == null || g == null || g.bays == null || g.bays.Length == 0) throw new DeskStop("no garage, no walker or no phone page here");
            DeskViewOn();
            yield return DeskSecs(2f, 60);
            var bay = g.bays[0].position;
            if (!DeskWall(walk, bay, out var at, out var n)) throw new DeskStop("no place against a wall of the garage");
            foreach (var (name, from, look) in new[] { ("footphone_1_garage", at + n * 0.25f, bay - at), ("footphone_2_wall", at, Quaternion.Euler(0f, -55f, 0f) * -n) })
            {
                DeskStand(walk, from, look);
                yield return DeskSecs(0.6f, 20);
                string no = PhoneLine.TakeOut();
                if (no != null) throw new DeskStop("the phone stays in his pocket: " + no);
                yield return DeskUntil(() => deskMenu.TourPhoneUp, 10f, "the phone is out");
                yield return DeskSecs(0.8f, 25);
                DeskCheck(!walk.enabled && DeskFind("Btn_phone_mechanic") != null, name.EndsWith("wall") ? "against a wall too" : "out in the garage, the numbers beside it, he stands still");
                DeskShot(name);
                PhoneLine.HangUp();
                yield return DeskUntil(() => PhoneLine.Now == null && walk.enabled && !deskMenu.TourPhoneUp, 10f, "put away, he walks on");
                yield return DeskSecs(0.5f, 20);
            }
            deskGood.Add("put away, he walks on");
            DeskShot("footphone_3_away");
            DeskNames("the right edge", 0.96f, 0.6f);
            DeskNames("the red post", 0.085f, 0.3f);
            DeskNames("the red plate", 0.085f, 0.62f);
            // the engine hoist (LAB "hoistlook"), from the same place and from in front of it, as it is and as it was
            var mast = GameObject.Find("HoistMast");
            if (mast == null) { DeskCheck(false, "a hoist stands in the garage"); yield break; }
            bool was = HoistLook.On;
            Vector3 foot = mast.transform.position; foot.y = walk.transform.position.y;
            Vector3 back = walk.transform.position, facing = walk.transform.forward;
            var views = new[] { ("back", back, facing), ("front", foot + new Vector3(-1.15f, 0f, -1.75f), new Vector3(1.0f, 0f, 1.35f)), ("near", foot + new Vector3(-0.75f, 0f, -0.35f), new Vector3(0.75f, 0f, 0.12f)) };
            foreach (var (name, from, look) in views)
                for (int i = 1; i >= 0; i--)
                {
                    HoistLook.On = i == 1;
                    walk.enabled = false;
                    DeskStand(walk, from, look);
                    yield return DeskSecs(0.4f, 12);
                    DeskShot("hoist_" + name + (i == 1 ? "_on" : "_off"));
                }
            HoistLook.On = true;
            yield return DeskSecs(0.2f, 6);
            var crane = GameObject.Find("HoistCrane");
            DeskCheck(crane != null && !mast.GetComponent<Renderer>().enabled, "the hoist is a crane", crane != null ? crane.GetComponent<MeshFilter>().sharedMesh.vertexCount + " points" : "none");
            var look2 = mast.GetComponentInParent<HoistLook>();
            DeskCheck(look2 != null && look2.NewFrames.Count > 0, "the house wears the new frames", look2 != null ? look2.Wears : "none");
            if (look2 != null && look2.NewDoors.Count > 0)
            {
                // its front door from outside, the old and the new
                var leaf = look2.NewDoors[0].bounds;
                Vector3 off = leaf.size.x < leaf.size.z ? Vector3.right : Vector3.forward;
                if (Vector3.Dot(off, leaf.center - mast.transform.position) < 0f) off = -off;
                for (int side = 0; side < 2; side++, off = -off)
                    for (int i = 2; i >= 0; i--)   // (on twice: what the leap to the door changes is not the row's)
                    {
                        HoistLook.On = i != 1;
                        walk.enabled = false;
                        DeskStand(walk, new Vector3(leaf.center.x, leaf.min.y, leaf.center.z) + off * 1.0f, -off);
                        yield return DeskSecs(0.4f, 12);
                        DeskShot("door_" + (side + 1) + (i == 1 ? "_off" : i == 2 ? "_on" : "_on_again"));
                    }
            }
            HoistLook.On = false;
            yield return DeskSecs(0.2f, 6);
            DeskCheck(mast.GetComponent<Renderer>().enabled && !crane.activeSelf, "and the boxes again with the row off");
            HoistLook.On = was;
            walk.enabled = true;
        }

        /// <summary>What stands at a point of the picture: every drawn thing whose box the eye's ray meets, nearest first.</summary>
        void DeskNames(string what, float u, float v)
        {
            var ray = Camera.main.ViewportPointToRay(new Vector3(u, v, 0f));
            var hits = new List<(float d, string say)>();
            foreach (var r in FindObjectsByType<Renderer>())
            {
                if (!r.enabled || !r.bounds.IntersectRay(ray, out float d) || d > 12f) continue;
                var mf = r.GetComponent<MeshFilter>();
                float at = d;
                if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable && !r.isPartOfStaticBatch)
                {
                    at = float.MaxValue;
                    var to = r.transform.worldToLocalMatrix;
                    Vector3 o = to.MultiplyPoint3x4(ray.origin), dir = to.MultiplyVector(ray.direction);
                    var vs = mf.sharedMesh.vertices; var ts = mf.sharedMesh.triangles;
                    for (int i = 0; i < ts.Length; i += 3)
                    {
                        Vector3 a = vs[ts[i]], e1 = vs[ts[i + 1]] - a, e2 = vs[ts[i + 2]] - a, p = Vector3.Cross(dir, e2);
                        float det = Vector3.Dot(e1, p);
                        if (Mathf.Abs(det) < 1e-9f) continue;
                        Vector3 s = o - a, q = Vector3.Cross(s, e1);
                        float uu = Vector3.Dot(s, p) / det, vv = Vector3.Dot(dir, q) / det, t = Vector3.Dot(e2, q) / det;
                        if (uu >= 0f && vv >= 0f && uu + vv <= 1f && t > 0f) at = Mathf.Min(at, t);
                    }
                    if (at == float.MaxValue) continue;
                }
                var m = r.sharedMaterial;
                var tex = m != null ? m.mainTexture : null;
                hits.Add((at, at.ToString("0.00") + " m " + (r.transform.parent != null ? r.transform.parent.name + "/" : "") + r.name + " [" + (m != null ? m.name : "-") + ", " + (tex != null ? tex.name + " " + tex.width + "x" + tex.height : "no picture") + "]"));
            }
            hits.Sort((a, b) => a.d.CompareTo(b.d));
            Say("names at " + what + ": " + string.Join(" | ", hits.ConvertAll(h => h.say).GetRange(0, Mathf.Min(6, hits.Count))));
        }

        /// <summary>The nearest place in the garage where he can stand right against a wall, under its roof.</summary>
        static bool DeskWall(FirstPersonWalk walk, Vector3 from, out Vector3 at, out Vector3 normal)
        {
            const int Solid = ~(1 << 2);
            const QueryTriggerInteraction No = QueryTriggerInteraction.Ignore;
            var cc = walk.GetComponent<CharacterController>();
            float gap = cc.radius + cc.skinWidth + 0.005f, best = float.MaxValue;
            at = normal = Vector3.zero;
            foreach (float up in new[] { 1.1f, 0.6f })
                for (int i = 0; i < 24; i++)
                {
                    var hit = Physics.RaycastAll(from + Vector3.up * up, Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward, 9f, Solid, No).Where(x => x.collider != cc && x.collider.GetComponentInParent<CarController>() == null).OrderBy(x => x.distance).FirstOrDefault();
                    if (hit.collider == null || hit.distance >= best) continue;
                    var n = hit.normal; n.y = 0f;
                    if (n.sqrMagnitude < 0.3f) continue;
                    n.Normalize();
                    var p = hit.point + n * gap;
                    var floor = Physics.RaycastAll(p + Vector3.up * 0.1f, Vector3.down, 3f, Solid, No).Where(x => x.collider != cc).OrderBy(x => x.distance).FirstOrDefault();
                    if (floor.collider == null) continue;
                    p.y = floor.point.y;
                    if (new[] { 0.5f, 1.1f, 1.7f }.Any(h => !Physics.Raycast(p + Vector3.up * h, -n, out var w, gap + 0.1f, Solid, No) || Mathf.Abs(w.distance - gap) > 0.06f)) continue;
                    if (Physics.OverlapCapsule(p + Vector3.up * 0.42f, p + Vector3.up * 1.45f, cc.radius, Solid, No).Any(c => c != cc)) continue;
                    if (!Physics.Raycast(p + Vector3.up * 1.7f, Vector3.up, 8f, Solid, No)) continue;
                    best = hit.distance; at = p; normal = n;
                }
            return best < float.MaxValue;
        }

        static void DeskStand(FirstPersonWalk walk, Vector3 at, Vector3 look)
        {
            var cc = walk.GetComponent<CharacterController>();
            cc.enabled = false;
            look.y = 0f;
            walk.transform.SetPositionAndRotation(at + Vector3.up * 0.08f, Quaternion.LookRotation(look, Vector3.up));
            walk.SnapYawToTransform();
            cc.enabled = true;
        }

        // ---------------- footage ----------------

        IEnumerator DeskFootage(int hour, int weather)
        {
            DeskSeed();
            if (!RaceFootage.Up) throw new DeskStop("the race footage is off in this build (its row: " + RaceFootage.On + ")");
            int track = -1;
            foreach (string id in new[] { "GillespieGap", "BlueRidge", "LakeLure", "BlowingRock" })
                if (track < 0 && TrackCatalog.TryIndexOfShipped(id, out int t) && TrackCatalog.SceneShipped(TrackCatalog.SceneIndex(t))) track = t;
            if (track < 0) throw new DeskStop("no mountain stage in this build");
            // ---- a race of his career with four cars, the race driver at his wheel ----
            RaceHandoff.ClearAll(); RaceHandoff.ClearResult();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = track;
            RaceHandoff.CalendarDay = S.day;
            RaceHandoff.TimeOfDayIndex = hour >= 0 ? hour : TimeOfDay.Noon;
            if (weather >= 0) RaceHandoff.WeatherOverride = weather;
            RaceHandoff.TrafficLevel = 0;
            var field = CarCatalog.All.Where(c => !c.IsRaceCar && !c.IsRallyCar && CarShell.DefFor(c) != null).Take(4).ToList();
            if (S.ActiveCar != null) RaceHandoff.CarSpecId = S.ActiveCar.specId;
            RaceHandoff.OpponentSpecIds = string.Join(";", field.Skip(1).Select(c => c.id));
            RaceHandoff.OpponentSkills = "1.0;0.95;0.9";
            int scene = TrackCatalog.SceneIndex(track);
            SceneManager.LoadScene(scene);
            yield return null; yield return null;
            yield return DeskUntil(() => SceneManager.GetActiveScene().buildIndex == scene && RaceManager.Instance != null && RaceManager.Instance.playerCar != null && RaceReplay.Instance != null && TapeOffer.Instance != null,
                                   300f, "the race, its recorder and SAVE FOOTAGE at " + TrackCatalog.At(track).name);
            var rm = RaceManager.Instance; var rp = RaceReplay.Instance; var offer = TapeOffer.Instance;
            var mine = rm.playerCar;
            var input = mine.GetComponent<PlayerCarInput>();
            if (input != null) { input.inputEnabled = false; input.enabled = false; }
            var auto = mine.gameObject.AddComponent<AIDriver>();
            auto.path = rm.path; auto.skill = 0.95f;
            mine.allowReverse = false;
            yield return DeskUnseen(18f, 420f, "18 seconds of the race");
            // (the recorder stops here, as it does past the flag; then the player's own key for it)
            var rec = typeof(RaceReplay).GetField("recording", DeskAny);
            if (rec == null) throw new DeskStop("the recorder has no switch");
            rec.SetValue(rp, false);
            offer.PressForTest();
            yield return DeskUntil(() => offer.SavedTape != null || !string.IsNullOrEmpty(offer.Refusal), 20f, "the footage is saved");
            if (offer.SavedTape == null) throw new DeskStop("not saved: " + offer.Refusal);
            var h = offer.SavedTape;
            deskGood.Add("a race of " + h.cars.Count + " cars saved, " + h.Length);

            // ---- the folder ----
            yield return DeskHome();
            yield return DeskSit();
            if (deskMenu.TourBooting) yield return DeskUntil(() => !deskMenu.TourBooting && !DeskStage.Moving, 20f, "the computer is up");
            if (DeskStage.Leaned) yield return DeskLean(false);
            deskMenu.TourFolder();
            yield return DeskUntil(() => DeskFind("Btn_foot_watch") != null, 15f, "the folder with the file in it");
            yield return DeskSecs(0.8f);
            deskGood.Add("in the folder");
            DeskShot("footage_1_folder");

            // ---- and it plays ----
            DeskPress("Btn_foot_watch");
            yield return DeskUntil(() => TapePlayback.Active && RaceReplay.Playing && Camera.main != null, 300f, "the file plays");
            yield return DeskUnseen(7f, 240f, "seven seconds of it");
            DeskViewOn();
            yield return DeskFrames(3);
            float ta = RaceReplay.Instance.ReplayTime;
            var a = DeskShot("footage_2_plays");
            float p0 = Time.time;
            yield return DeskUntil(() => Time.time - p0 >= 1.5f, 120f, "a moment more of it");
            float tb = RaceReplay.Instance != null ? RaceReplay.Instance.ReplayTime : ta;
            var b = DeskShot("footage_3_plays_on");
            int other = 0;
            for (int i = 0; i < a.Length; i += 3) if (Mathf.Abs(a[i] - b[i]) + Mathf.Abs(a[i + 1] - b[i + 1]) + Mathf.Abs(a[i + 2] - b[i + 2]) > 24) other++;
            float share = other * 300f / a.Length;
            DeskCheck(share > 2f && tb > ta, "it plays on", ta.ToString("0.0", SCI) + " to " + tb.ToString("0.0", SCI) + " s, " + share.ToString("0", SCI) + " % of the picture has changed");
            DeskViewOff();
        }

        /// <summary>So many seconds of the game with nothing drawn: the software renderer takes seconds for one frame of a mountain,
        /// and nobody looks. The cameras stay on (the game asks for them), they only see nothing.</summary>
        IEnumerator DeskUnseen(float game, float limit, string what)
        {
            var masks = new Dictionary<Camera, int>();
            void Blind() { foreach (var c in FindObjectsByType<Camera>()) if (c.enabled && c.cullingMask != 0) { masks[c] = c.cullingMask; c.cullingMask = 0; } }
            float t0 = Time.time, r0 = Time.realtimeSinceStartup;
            int f0 = Time.frameCount;
            while (Time.time - t0 < game && Time.realtimeSinceStartup - r0 < limit) { Blind(); yield return null; }
            foreach (var m in masks) if (m.Key != null && m.Key.cullingMask == 0) m.Key.cullingMask = m.Value;
            yield return DeskFrames(2);
            float took = Time.realtimeSinceStartup - r0;
            if (Time.time - t0 < game) throw new DeskStop("only " + (Time.time - t0).ToString("0.0", SCI) + " of " + what + " in " + took.ToString("0", SCI) + " s, " + (Time.frameCount - f0) + " frames");
            deskGood.Add(what + " in " + took.ToString("0", SCI) + " s");
        }

        // ---------------- the pictures ----------------

        /// <summary>The scene's own camera, drawn every frame at the picture's size.</summary>
        void DeskViewOn()
        {
            DeskViewOff();
            var holder = new GameObject("PerfTourDeskView"); holder.SetActive(false);
            deskView = holder.AddComponent<OffscreenView>(); deskView.cam = Camera.main; deskView.rt = deskRt; deskView.mirrors = false;
            holder.SetActive(true);
        }
        void DeskViewOff() { if (deskView != null) DestroyImmediate(deskView.gameObject); deskView = null; }

        /// <summary>
        /// The window as the player sees it now: the computer's stage or the scene, through the display's own finish, and every overlay
        /// canvas over it. Kept as pixels; the files are written when the place is over (a picture must not cost the boot screen its time).
        /// </summary>
        byte[] DeskShot(string name)
        {
            float r0 = Time.realtimeSinceStartup;
            var stage = DeskStage;
            var outputs = FindObjectsByType<PSXCameraOutput>();
            Texture world = deskRt; RenderTexture finished = null;
            if (stage != null) { stage.Camera.targetTexture = deskRt; stage.RenderNow(); }
            else if (deskView != null && deskView.cam != null)
            {
                var o = outputs.FirstOrDefault(x => x.GetComponent<Camera>() == deskView.cam);
                if (o != null && o.display != null && o.display.material != null)
                {
                    finished = new RenderTexture(deskW, deskH, 0, RenderTextureFormat.Default); finished.Create();
                    Graphics.Blit(deskRt, finished, o.display.material);
                    world = finished;
                }
            }
            else deskBad.Add(name + ": no camera to picture");
            var px = StillRead((RenderTexture)world);
            if (finished != null)
            {
                long sum = 0; for (int i = 0; i < px.Length; i += 997) sum += px[i];
                if (sum == 0) px = StillRead(deskRt);   // (the display's finish needs its own picture: the bare one then)
                finished.Release(); Destroy(finished);
            }
            var back = new Texture2D(deskW, deskH, TextureFormat.RGB24, false);
            back.LoadRawTextureData(px); back.Apply(false);

            var go = new GameObject("DeskPictureCamera");
            go.transform.position = new Vector3(0f, -3000f, 0f);
            var own = go.AddComponent<Camera>();
            own.enabled = false; own.clearFlags = CameraClearFlags.SolidColor; own.backgroundColor = Color.black; own.nearClipPlane = 0.1f; own.farClipPlane = 5f; own.allowHDR = own.allowMSAA = false;
            var data = own.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false; data.renderShadows = false;
            own.targetTexture = deskUi;
            var under = new GameObject("DeskPictureWorld").AddComponent<Canvas>();
            under.renderMode = RenderMode.ScreenSpaceCamera; under.worldCamera = own; under.planeDistance = 2f; under.sortingOrder = -30000;
            var pic = new GameObject("World", typeof(RectTransform)).AddComponent<RawImage>();
            pic.transform.SetParent(under.transform, false);
            pic.texture = back; pic.raycastTarget = false;
            pic.rectTransform.anchorMin = Vector2.zero; pic.rectTransform.anchorMax = Vector2.one; pic.rectTransform.offsetMin = pic.rectTransform.offsetMax = Vector2.zero;

            var shown = outputs.Where(x => x.display != null && x.display.enabled).Select(x => x.display).ToList();
            foreach (var d in shown) d.enabled = false;   // (the scene is behind it already)
            var undo = new List<Action>();
            foreach (var c in FindObjectsByType<Canvas>())
            {
                if (c == under || !c.isRootCanvas || !c.enabled || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                var canvas = c; var sc = c.GetComponent<CanvasScaler>();
                var wc = c.worldCamera; float pd = c.planeDistance, f = c.scaleFactor;
                if (sc != null && sc.enabled)
                {
                    var mode = sc.uiScaleMode; float sf = sc.scaleFactor;
                    f = DeskScale(sc, f);
                    sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; sc.scaleFactor = f;
                    undo.Add(() => { if (sc != null) { sc.uiScaleMode = mode; sc.scaleFactor = sf; } });
                }
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = own; c.planeDistance = 1f; c.scaleFactor = f;
                undo.Add(() => { if (canvas != null) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = wc; canvas.planeDistance = pd; } });
            }
            if (deskMenu != null) deskMenu.TourHandset();
            Canvas.ForceUpdateCanvases();
            Canvas.ForceUpdateCanvases();
            own.Render();
            var all = StillRead(deskUi);
            foreach (var u in undo) u();
            foreach (var d in shown) if (d != null) d.enabled = true;
            own.targetTexture = null;
            DestroyImmediate(under.gameObject); DestroyImmediate(go); Destroy(back);
            Canvas.ForceUpdateCanvases();
            deskPics.Add((name, all));
            if (deskMenu != null) deskMenu.TourBootHold(Time.realtimeSinceStartup - r0);
            return all;
        }

        /// <summary>What a canvas's scaler would give it on a window of the picture's size.</summary>
        float DeskScale(CanvasScaler sc, float now)
        {
            if (sc.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize) return sc.scaleFactor;
            if (sc.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) return now;
            float w = deskW / Mathf.Max(1f, sc.referenceResolution.x), h = deskH / Mathf.Max(1f, sc.referenceResolution.y);
            if (sc.screenMatchMode == CanvasScaler.ScreenMatchMode.Expand) return Mathf.Min(w, h);
            if (sc.screenMatchMode == CanvasScaler.ScreenMatchMode.Shrink) return Mathf.Max(w, h);
            return Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(w, 2f), Mathf.Log(h, 2f), sc.matchWidthOrHeight));
        }
    }
}

namespace PSXRacing.LifeSim
{
    /// <summary>What the measuring run (PerfTour.Desk.cs) reads and presses on the home screen; nothing else calls this.</summary>
    public partial class LifeHomeScreen
    {
        internal static string TourLast { get; private set; }
        internal DeviceStage TourStage => deviceUp ? deviceStage : null;
        internal bool TourBooting => PcBooting;
        internal int TourBootPart => pcBootPart;
        internal float TourBootSeconds => pcBootAt < 0f ? -1f : Time.unscaledTime - pcBootAt;
        /// <summary>A picture took this long: the boot screen waits for it.</summary>
        internal void TourBootHold(float s) { if (pcBootAt >= 0f) pcBootAt += s; }
        internal void TourBellHold() { if (overStep == PhoneStep.Bell) overAt = Time.unscaledTime + 1000f; }   // (ahead: one frame can last longer than the four rings)
        internal Talk TourTalk => talk;
        internal int TourDialed => overDialed;
        internal bool TourPhoneUp => OverUp;
        internal void TourGo(string page, string view, string place) { tab = page; pcView = view; pcPlace = place; TourLast = page + "/" + view + "/" + place; Rebuild(); }
        internal void TourLean(bool back) => PcLean(back);
        internal void TourFolder() => PcOpenOwn("footage");
        /// <summary>The handset as it is now (a run without a window draws no camera by itself).</summary>
        internal void TourHandset() { if (over != null && over.Canvas != null && over.Canvas.gameObject.activeSelf) over.RenderNow(); }
    }
}
