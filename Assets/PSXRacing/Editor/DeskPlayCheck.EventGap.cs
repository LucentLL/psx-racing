using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>THE HOURS BETWEEN THE RACES OF AN EVENT, pressed (life148-1228, EventGap): the trunk packed, SAT NOON at the track after race 1, a
    /// job taped, a job at the bench, home, the night, the road back, the start. PSX_DESKSHOTS_PLAYONLY=gap, started by LifePc148.PlayGap.</summary>
    public partial class DeskPlayRunner
    {
        string Tab => Get<string>("tab");
        IEnumerator Answer(bool yes) { if (Asks) { SkipPrompt.Up.Answer(yes); yield return Frames(5); } }

        IEnumerator GapPlay()
        {
            DontDestroyOnLoad(gameObject);
            if (keys == null) keys = InputSystem.AddDevice<Keyboard>();
            bool was = EventGap.On; EventGap.On = true;
            var e = Saturday();
            var car = S.ActiveCar;
            S.tools.Clear(); S.tools.Add(Toolbox.Lamp); S.tools.Add(Toolbox.Impact); S.evPacked.Clear();
            var plugs = new SparePart { id = "play_plugs", label = "USED PLUG SET", grade = 70, stat = "engine", add = 12, basePrice = 30 };
            S.partsShelf.Clear(); S.partsShelf.Add(plugs); LifeSimManager.Save();
            string key = EventGap.PartKey(plugs);

            DeskShots.Say("-- before race 1: the trunk");
            Call("StartEventRace", Events.DueNow(S)); yield return Frames(6);
            Ok(Tab == "trunk" && e.inFlight < 0, "RACE: the trunk comes up first", Tab);
            EveryButton("the trunk");
            navFrom = Sel();
            yield return PadPress("Btn_TRUNK_" + Toolbox.Lamp);
            Ok(S.evPacked.Contains(Toolbox.Lamp) && Sel() == "Btn_TRUNK_" + Toolbox.Lamp, "A puts the lamp in, and the cursor stays on it", Sel());
            yield return Click(Find("Btn_TRUNK_" + key)); yield return Frames(3);
            Ok(S.evPacked.Contains(key), "a click puts the plugs in");
            yield return TapOn("Btn_TRUNK_" + Toolbox.Lamp); yield return Frames(3);
            Ok(!S.evPacked.Contains(Toolbox.Lamp), "a tap takes the lamp out again");
            yield return TapOn("Btn_TRUNK_" + Toolbox.Lamp); yield return Frames(3);
            yield return Press(GamepadButton.East); yield return Frames(3);
            Ok(Tab != "trunk" && e.packed == 0 && e.inFlight < 0, "B: not going yet, and it will ask again", Tab);
            Set("evView", "rookie"); Go("events"); yield return Frames(6);

            DeskShots.Say("-- SAT NOON, race 1 behind him");
            e.place[0] = 3; e.packed = 1; S.slotIndex = LifeRules.NoonSlot; S.evTrack = e.Key; car.fuel = 90f;
            car.faults.Clear();
            string family = FaultCatalog.FamilyOf(car);
            foreach (var id in new[] { DamageModel.PanelId, DamageModel.BarId, "spark_plugs", "alternator" })
            { var f = FaultCatalog.MakeById(id, family); f.hidden = false; f.diagnosed = true; f.stage = 2f; f.mag = 5f; f.zone1 = DamageModel.ZFront; car.faults.Add(f); }
            for (int i = 0; i < 12; i++) { Workbench.Skill(S, Inspection.Comp.Engine); if (i < S.sysSkill.Count) S.sysSkill[i] = 60f; }
            LifeSimManager.Save();
            Go("main"); yield return Frames(8);
            Ok(Tab == "eventgap" && EventGap.Out(S), "MAIN is a drive away: the hours come up", Tab);
            var phone = Get<UnityEngine.UI.Button>("phoneKeyBtn");
            Ok(phone == null || !phone.gameObject.activeSelf, "no telephone in the paddock");
            foreach (var t in new[] { "phone", "computer", "garage", "events", "calendar" }) { Go(t); yield return Frames(3); Ok(Tab == "eventgap", t + ": not from here", Tab); }
            EveryButton("between the races");
            navFrom = Sel();
            string metal = "Btn_GAP_" + DamageModel.PanelId;
            yield return PadPress(metal);
            Ok(e.plan.Contains(DamageModel.PanelId) && Sel() == metal, "A on the bent metal: it is in the hours, the cursor on it", Sel());
            int ord = Duty.NowOrd(S);
            yield return PadPress("Btn_GAP_WORK"); yield return Answer(true);
            Ok(car.faults.Find(f => f.id == DamageModel.PanelId).patched && !e.plan.Contains(DamageModel.PanelId) && Duty.NowOrd(S) - ord <= 1 && Tab == "eventgap", "hammered clear, still on this page", Clock);
            Ok(Find(metal) == null || !Find(metal).GetComponent<UnityEngine.UI.Button>().interactable, "and it is not offered twice");

            DeskShots.Say("-- the plugs, at the bench there");
            yield return Click(Find("Btn_GAP_spark_plugs")); yield return Frames(3);
            Ok(e.plan.Contains("spark_plugs"), "a click on the plugs");
            Ok(Find("Btn_GAP_alternator") == null || !Find("Btn_GAP_alternator").GetComponent<UnityEngine.UI.Button>().interactable, "the alternator cannot be had here");
            int cash = S.money;
            yield return Click(Find("Btn_GAP_WORK")); yield return Answer(true); yield return Frames(6);
            Ok(Tab == "inspect" && Get<object>("benchRoll") != null && !S.partsShelf.Contains(plugs) && S.money == cash, "WORK: a step at the bench, the plugs out of the trunk", Tab);
            Ok(!TextUp(t => t.Contains("PARTS + TUNING") || t.StartsWith("STORED WHEELS")), "no parts shop and no wheel rack out there");
            EveryButton("the bench at the track");
            yield return Press(GamepadButton.East); yield return Frames(4);
            if (Tab == "inspect") { yield return Press(GamepadButton.East); yield return Frames(4); }
            Ok(Tab == "eventgap", "B: back to the hours", Tab);
            yield return Click(Find("Btn_GAP_LOOK")); yield return Frames(5);
            Ok(Tab == "inspect", "LOOK IT OVER: the bench, nothing picked", Tab);
            yield return Type(Key.Escape); yield return Frames(4);
            Ok(Tab == "eventgap", "ESC: back to the hours", Tab);
            yield return Press(GamepadButton.East); yield return Frames(4);
            Ok(Tab == "options", "B on the hours: the options, not the house", Tab);
            yield return Press(GamepadButton.East); yield return Frames(4);
            Ok(Tab == "eventgap", "and back", Tab);

            DeskShots.Say("-- home, the night, the road back");
            S.day = Events.RaceDay(Events.ById("rookie"), e.edition, 0); S.slotIndex = LifeRules.NoonSlot; car.benchLeft = 0; e.plan.Clear(); LifeSimManager.Save(); Go("eventgap"); yield return Frames(5);
            yield return TapOn("Btn_GAP_HOME"); yield return Frames(4);
            Ok(Find("Btn_GAP_GO") != null && TextUp(t => t == "DRIVE BACK") && TextUp(t => t == "DRIVE HOME"), "a tap on AT HOME: both roads are on the bar");
            EveryButton("weighing up home");
            navFrom = Sel();
            yield return PadPress("Btn_GAP_GO"); yield return Answer(true); yield return Frames(5);
            Ok(!EventGap.Out(S) && S.slotIndex == LifeRules.AfternoonSlot && Tab == "eventgap", "DRIVE HOME: a block later he is there", Clock);
            Ok(phone == null || phone.gameObject.activeSelf, "with his telephone");
            Go("main"); yield return Frames(6);
            Ok(Tab == "main" && TextUp(t => t.Contains("ROOKIE RACE 2 IN ")), "MAIN again, and it says how long there is");
            Set("evView", "rookie"); Go("events"); yield return Frames(6);
            yield return Click(Find("Btn_GAP_OPEN")); yield return Frames(5);
            Ok(Tab == "eventgap", "from the event's page to the hours", Tab);
            S.slotIndex = LifeRules.EveningSlot; LifeSimManager.Save(); Go("eventgap"); yield return Frames(5);
            yield return Click(Find("Btn_GAP_BED")); yield return Frames(3); yield return Answer(true); yield return Frames(4);
            Ok(S.slotIndex == LifeRules.DawnSlot, "to bed in the evening, up at dawn", Clock);
            Go("main"); yield return Frames(6);
            Ok(TextUp(t => t.Contains("LEAVE NOW: ROOKIE RACE 2")), "MAIN says it is time to leave");
            string at = Clock;
            yield return Click(Find("Btn_SLEEP")); yield return Frames(4);
            Ok(Asks && Clock == at, "sleeping on is asked about: the road is now", Clock);
            yield return Answer(false);
            Go("eventgap"); yield return Frames(5);
            yield return Click(Find("Btn_GAP_GO")); yield return Answer(true); yield return Frames(5);
            Ok(EventGap.Out(S) && Events.DueNow(S).Valid && Find("Btn_GAP_RACE") != null, "DRIVE TO THE TRACK: there for the start", Clock);
            EveryButton("at the start");
            car.fuel = 0f; Go("eventgap"); yield return Frames(5);
            yield return Click(Find("Btn_GAP_RACE")); yield return Frames(4);
            Ok(e.inFlight < 0 && Tab == "eventgap", "a dry tank does not start", Tab);
            cash = S.money;
            yield return Click(Find("Btn_GAP_FUEL")); yield return Frames(4);
            Ok(car.fuel >= 99f && S.money < cash, "FILL THE TANK, there", MenuKit.Money(cash - S.money));
            Ok(e.place[1] == Events.Pending, "and race 2 is still his");
            EventGap.On = was;
            screen = FindFirstObjectByType<LifeHomeScreen>();
        }

        /// <summary>
        /// ONE RACE ON A PATCHED PANEL (coordinator, 12-29): SUN DAWN at the track, the bent metal and the crushed bumper bar put
        /// right for one race with the page's own button, race 2 of the ROOKIE CUP started from the page, driven to the flag by
        /// the race check's autopilot, R, and home. The patch is on the car and in the save the whole way, and gone at home, with
        /// the car as bent as it was. (Its own part: a race is minutes.)
        /// </summary>
        IEnumerator GapRacePlay()
        {
            DontDestroyOnLoad(gameObject);
            if (keys == null) keys = InputSystem.AddDevice<Keyboard>();
            hardStop = Time.realtimeSinceStartup + 2400f;
            bool was = EventGap.On; EventGap.On = true;
            var ev = Events.ById("rookie");
            // PSX_GAPRACE_TRACK: another of the race's own tracks first, where the first one's scene is no good in this box
            string first = DeskShots.Env("PSX_GAPRACE_TRACK", "");
            if (first != "") System.Array.Sort(ev.races[1].tracks, (x, y) => (y == first).CompareTo(x == first));
            var e = Saturday();
            var car = S.ActiveCar;
            e.place[0] = 3; e.packed = 1;
            S.day = Events.RaceDay(ev, e.edition, 1); S.slotIndex = LifeRules.DawnSlot; S.lateNightDock = 0f; S.evTrack = e.Key; S.money = 900;
            car.fuel = 95f; car.faults.Clear();
            string family = FaultCatalog.FamilyOf(car);
            foreach (var id in new[] { DamageModel.PanelId, DamageModel.BarId })
            { var f = FaultCatalog.MakeById(id, family); f.hidden = false; f.diagnosed = true; f.stage = 2f; f.mag = 9f; f.zone1 = DamageModel.ZFront; car.faults.Add(f); }
            e.plan.Clear();
            LifeSimManager.Save(); Go("eventgap"); yield return Frames(6);
            float Deep(OwnedCar c)
            {
                var l = new System.Collections.Generic.List<Dent>();
                CrashShape.DentsOf(c, null, 0f, new Vector3(0.86f, 0.5f, 2.05f), l);
                float d = 0f; foreach (var x in l) d += x.depth; return d;
            }
            string Rows() { var l = new System.Collections.Generic.List<string>(); foreach (var f in S.ActiveCar.faults) l.Add(f.id + (f.patched ? " PATCHED" : "") + " " + f.stage.ToString("0.0")); return string.Join(", ", l.ToArray()); }
            int Patched() { int n = 0; foreach (var f in S.ActiveCar.faults) if (f.patched) n++; return n; }
            float bent = Deep(car);
            foreach (var id in new[] { DamageModel.PanelId, DamageModel.BarId })
            {
                yield return Click(Find("Btn_GAP_" + id)); yield return Frames(3);
                yield return Click(Find("Btn_GAP_WORK")); yield return Answer(true); yield return Frames(4);
            }
            float beaten = Deep(car);
            Ok(Patched() == 2, "both patched at the track", Rows());
            Ok(bent > 0f && beaten < bent * 0.95f, "the metal is less deep", bent.ToString("0.000") + " > " + beaten.ToString("0.000"));
            Ok(Events.DueNow(S).Valid && Find("Btn_GAP_RACE") != null, "it is the start", Clock);

            DeskShots.Say("-- race 2, driven");
            yield return Click(Find("Btn_GAP_RACE")); yield return Answer(true);
            RaceManager rm = null;
            float until = Time.realtimeSinceStartup + 300f;
            while (Time.realtimeSinceStartup < until && (rm == null || rm.playerCar == null)) { rm = FindFirstObjectByType<RaceManager>(); yield return null; }
            Ok(rm != null && rm.playerCar != null, "the race's scene is up", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            if (rm == null || rm.playerCar == null) yield break;
            bool dark = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (dark) StartCoroutine(NoCameras());
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            until = Time.realtimeSinceStartup + 300f;
            while (rm != null && rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < until) yield return null;
            Ok(rm.State == RaceManager.RaceState.Racing, "GO", rm.State);
            Ok(Patched() == 2, "patched at the green", Rows());
            var drive = rm.playerCar;
            var input = drive.GetComponent<PlayerCarInput>(); if (input != null) { input.inputEnabled = false; input.enabled = false; }
            var auto = drive.gameObject.AddComponent<AIDriver>(); auto.path = rm.path; auto.skill = 0.85f;
            drive.allowReverse = false;
            // (every frame is 1/60 s of the race, however long a busy machine takes for it)
            Time.captureDeltaTime = 1f / 60f;
            float t0 = Time.time, half = 0f, run = 0f, whole = rm.path.HasEnds ? rm.path.TotalLength : rm.totalLaps * rm.path.TotalLength; int least = 2;
            while (rm != null && rm.State == RaceManager.RaceState.Racing && !rm.PlayerOut && Time.time - t0 < 1200f)
            {
                least = Mathf.Min(least, Patched());
                run += Mathf.Max(0f, drive.forwardSpeed) * Time.deltaTime;
                if (half == 0f && run >= whole * 0.5f) { half = Time.time - t0; Ok(Patched() == 2, "half way, patched", (run / 1000f).ToString("0.0") + " of " + (whole / 1000f).ToString("0.0") + " km, " + half.ToString("0") + " s, " + (drive.forwardSpeed * 3.6f).ToString("0") + " km/h, " + Rows()); }
                if (Time.time - t0 > 60f && run < 100f) { Ok(false, "the car drives", run.ToString("0") + " m in a minute"); break; }
                yield return null;
            }
            Time.captureDeltaTime = 0f;
            Ok(rm != null && rm.State == RaceManager.RaceState.Finished && RaceHandoff.ResultReady, "the flag", (run / 1000f).ToString("0.0") + " km, " + (Time.time - t0).ToString("0") + " s, P" + RaceHandoff.FinishPos + " of " + RaceHandoff.FieldSize + (rm != null && rm.PlayerOut ? ", OUT" : ""));
            Ok(least == 2 && Patched() == 2, "the patch held to the flag, every frame of it", Rows());

            DeskShots.Say("-- and home");
            if (rm == null || rm.State != RaceManager.RaceState.Finished) yield break;
            Application.targetFrameRate = 60;
            yield return new WaitForSecondsRealtime(1f);
            yield return Type(Key.R);
            until = Time.realtimeSinceStartup + 180f; screen = null;
            while (Time.realtimeSinceStartup < until && screen == null) { screen = FindFirstObjectByType<LifeHomeScreen>(); yield return null; }
            Ok(screen != null, "R: home");
            if (screen == null) yield break;
            yield return Frames(30);
            Ok(Patched() == 0, "the patch is gone", Rows());
            Ok(S.ActiveCar.faults.Exists(f => f.id == DamageModel.PanelId) && S.ActiveCar.faults.Exists(f => f.id == DamageModel.BarId), "what was under it is still there");
            float after = Deep(S.ActiveCar);
            Ok(after >= bent * 0.99f, "as deep as before the patch, or deeper by what the race did", bent.ToString("0.000") + " > " + after.ToString("0.000"));
            Ok(S.evEntries.Exists(x => x.Key == e.Key && x.place[1] != Events.Pending) || !S.evEntries.Exists(x => x.Key == e.Key), "race 2 is banked");
            Ok(!EventGap.Out(S), "the cup is over: he is home", Tab + ", " + Clock);
            var saved = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(S));
            Ok(!saved.ActiveCar.faults.Exists(f => f.patched), "nor is it in the save");
            EventGap.On = was;
        }

        /// <summary>With no graphics device nothing can be drawn, and each try is an error in the log.</summary>
        IEnumerator NoCameras()
        {
            while (FindFirstObjectByType<RaceManager>() != null)
            {
                foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.enabled = false;
                yield return new WaitForSecondsRealtime(1f);
            }
        }
    }
}
