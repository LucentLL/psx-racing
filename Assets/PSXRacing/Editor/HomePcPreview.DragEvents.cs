using System.Collections.Generic;
using System.IO;
using PSXRacing.LifeSim;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DRAG EVENTS' PAGES (dragevent-1230): the board's second sheet, an event's page (open, on its rain date, signed up, in the semifinal), MAIN > EVENTS with its tab, the page of its block, and the ladder
    /// sheet at the strip in every state, at the house menu's four sizes with its reports. -executeMethod PSXRacing.EditorTools.HomePcPreview.CaptureDragEvents (no -quit), PSX_DRAGPAGES_OUT = folder. A career of its own.
    /// </summary>
    public static partial class HomePcPreview
    {
        /// <summary>A club's drag night (dragnight-1230): the house page and the club's page of an own-crew day and of a match, and the club's sheet at the strip in every state. PSX_DRAGPAGES_OUT.</summary>
        public static void CaptureDragNight()
        {
            string outDir = DeskShots.Env("PSX_DRAGPAGES_OUT", Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "dragnight")); Directory.CreateDirectory(outDir); fails = 0; int errors = 0;
            void Count(string s0, string t, LogType k) { if (k != LogType.Log && k != LogType.Warning) errors++; } bool menuWas = HomeMenu.On; Application.logMessageReceived += Count;
            try
            {
                HomeMenu.On = true; var am = Clubs.ById("american"); CarSpec spec = null; foreach (var c in CarCatalog.All) if (spec == null && c != null && am.Fits(c) && !c.IsRaceCar && CarSpec.ToHp(c.hp) > 150) spec = c;
                foreach (bool match in new[] { false, true })
                {
                    LifeSimManager.UseScratchSave("preview.dragnight"); LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex); var s = LifeSimManager.State; s.cars.Clear(); var car = CarMarket.MakeOwnedCar(s, spec, 92, 3000f, spec.price); car.fuel = 95f; s.activeCar = car.id; s.money = 9000; s.playerJob = ""; s.blInvited = false; s.clubs.Clear();
                    s.clubs.Add(new ClubStanding { id = am.id, member = true }); var bo = Clubs.Board(s, am); var me = bo[bo.Count - 1]; bo.RemoveAt(bo.Count - 1); bo.Insert(5, me); int d = 9; while (d < 200 && !(am.RaceOn(d) && Clubs.NightMatch(am, d) == match && Clubs.AtStrip(am, d))) d++;
                    s.day = d; s.slotIndex = am.raceSlot; s.dutyFrom = Duty.Ord(d, 0); Duty.lastNotice = null; LifeSimManager.Save(); string pre = match ? "match_" : "crew_"; Shoot(outDir, pre + "main", "main"); Shoot(outDir, pre + "race", "prerace"); Shoot(outDir, pre + "club", "clubs", new (string, object)[] { ("clubView", am.id) });
                    RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = RaceHandoff.FreeRoam = true; RaceHandoff.CarId = car.id; RaceHandoff.DragClub = am.id; var m = DragMeet.Begin() as DragNight; if (m == null) { Fail("no night"); return; } DebugBenchPreview.ShootLadder(outDir, pre + "sheet_1", m, Sizes);
                    Clubs.NightRun(s, am, m.night, true, 14.932f, 15.104f); m = DragMeet.Begin() as DragNight; DebugBenchPreview.ShootLadder(outDir, pre + "sheet_2", m, Sizes); if (match) continue;
                    m.Pick(Clubs.Board(s, am)[0].alias); DebugBenchPreview.ShootLadder(outDir, pre + "sheet_pick", m, Sizes); Clubs.NightRun(s, am, m.night, false, 15.012f, 13.904f); Clubs.NightRun(s, am, m.night, false, 0f, 15.3f); m = DragMeet.Begin() as DragNight; DebugBenchPreview.ShootLadder(outDir, pre + "sheet_end", m, Sizes);
                }
            }
            catch (System.Exception x) { errors++; Debug.LogError("[DragNightPages] threw " + x); }
            finally { HomeMenu.On = menuWas; MenuKit.ScreenSizeOverride = Vector2.zero; RaceHandoff.ClearAll(); Duty.lastNotice = null; Application.logMessageReceived -= Count; LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
            string end = "[DragNightPages] " + (fails + errors == 0 ? "PASS" : "FAIL") + ": " + fails + " faults, " + errors + " errors; " + outDir; Debug.Log(end); File.WriteAllText(Path.Combine(outDir, "pages.txt"), end); EditorApplication.Exit(fails + errors == 0 ? 0 : 1);
        }

        public static void CaptureDragEvents()
        {
            string outDir = DeskShots.Env("PSX_DRAGPAGES_OUT", Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "dragevents")); Directory.CreateDirectory(outDir); fails = 0; int errors = 0;
            void Count(string s, string t, LogType k) { if (k != LogType.Log && k != LogType.Warning) { errors++; } } bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline; Application.logMessageReceived += Count;
            try
            {
                HomeMenu.On = true; LifeHomeScreen.PcOnline = true; LifeSimManager.UseScratchSave("preview.dragevents"); LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex); var s = LifeSimManager.State; var ev = Events.ById("drag_jpcup"); CarSpec spec = null;
                foreach (var c in CarCatalog.All) if (spec == null && c != null && !c.IsRaceCar && !c.IsRallyCar && CarSpec.ToHp(c.hp) > 150 && Events.RuleRefusal(ev, c, CarSpec.ToHp(c.hp)) == null && Events.RuleRefusal(Events.ById("drag_rookie"), c, CarSpec.ToHp(c.hp)) == null && PSXRacing.OnFoot.CarShell.DefFor(c) != null) spec = c;
                if (!DragVisit.InMenu || spec == null) { Fail("no strip in this project, or no car"); return; }
                s.cars.Clear(); var car = CarMarket.MakeOwnedCar(s, spec, 92, 3000f, spec.price); car.fuel = 95f; s.activeCar = car.id; s.money = 9000; s.racingRep = 12f; s.blInvited = false; Junkyard.RefreshStock(s); CarMarket.RefreshLot(s); Duty.lastNotice = null; Places.lastHeard = null; LifeSimManager.Save();
                (string, object)[] Site(string id, params (string, object)[] more) { var l = new List<(string, object)> { ("pcView", "site"), ("pcPlace", id) }; l.AddRange(more); return l.ToArray(); }

                Shoot(outDir, "board_road", "computer", Site(Places.BoardId)); Shoot(outDir, "board_drag", "computer", Site(Places.BoardId, ("evBoardDrag", true))); Shoot(outDir, "board_drag_page2", "computer", Site(Places.BoardId, ("evBoardDrag", true), ("evCardPage", 1)));
                Shoot(outDir, "event_open", "computer", Site("event:drag_uscup", ("pcFromBoard", true))); Shoot(outDir, "event_rookie", "computer", Site("event:drag_rookie", ("pcFromBoard", true)));
                Shoot(outDir, "main_drag", "events", new (string, object)[] { ("evView", ""), ("evList", "drag") }); Shoot(outDir, "main_event", "events", new (string, object)[] { ("evView", "drag_awdcup") });
                // (an event on its rain date: the calendar is turned to the week before one)
                var rook = Events.ById("drag_rookie"); int wet = -1; for (int k = 0; k < 60 && wet < 0; k++) if (Events.RainDate(rook, k) != null) wet = k; int day0 = s.day;
                if (wet >= 0) { s.day = Events.RaceDay(rook, wet, 0) - 3; Shoot(outDir, "event_rain_date", "computer", Site("event:drag_rookie", ("pcFromBoard", true))); s.day = day0; }

                if (!Events.SignUp(s, rook, out string line)) { Fail("refused: " + line); return; } Duty.lastNotice = null; var e = Events.ActiveEntry(s, rook); Shoot(outDir, "event_signed", "computer", Site("event:drag_rookie", ("pcFromBoard", true))); Shoot(outDir, "board_signed", "computer", Site(Places.BoardId, ("evBoardDrag", true)));
                s.day = Events.RaceDay(rook, e.edition, 0); s.slotIndex = Events.RaceSlot(rook, 0); LifeSimManager.Save(); Shoot(outDir, "event_now", "events", new (string, object)[] { ("evView", "drag_rookie") }); Shoot(outDir, "main_now", "main"); Shoot(outDir, "calendar", "calendar");

                RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = RaceHandoff.FreeRoam = true; RaceHandoff.CarId = car.id; Events.Begin(s, Events.DueNow(s)); RaceHandoff.DragEvent = e.Key; var m = DragMeet.Begin(); if (m == null) { Fail("no event at the strip"); return; }
                void Ladder(string name) => DebugBenchPreview.ShootLadder(outDir, name, m, Sizes);
                Ladder("ladder_1"); string json = JsonUtility.ToJson(e);
                Events.DragRound(s, rook, e, true, 15.482f, 15.731f, car); m = DragMeet.Begin(); Ladder("ladder_2"); string semi = JsonUtility.ToJson(e); Events.SweepInFlight(s); string key = RaceHandoff.DragEvent; RaceHandoff.ClearAll(); Shoot(outDir, "event_semifinal", "events", new (string, object)[] { ("evView", "drag_rookie") });
                RaceHandoff.FromLifeSim = RaceHandoff.FreeRoam = true; RaceHandoff.CarId = car.id; RaceHandoff.DragEvent = key;
                Events.DragRound(s, rook, e, true, 15.402f, 0f, car); m = DragMeet.Begin(); Ladder("ladder_3"); string fin = JsonUtility.ToJson(e);
                Events.DragRound(s, rook, e, true, 15.377f, 15.401f, car); m = DragMeet.Begin(); Ladder("ladder_won"); JsonUtility.FromJsonOverwrite(fin, e); e.closed = false;
                Events.DragRound(s, rook, e, false, 0f, 15.401f, car); m = DragMeet.Begin(); Ladder("ladder_second"); JsonUtility.FromJsonOverwrite(json, e); e.closed = false;
                Events.DragRound(s, rook, e, false, 15.9f, 15.401f, car); m = DragMeet.Begin(); Ladder("ladder_out"); RaceHandoff.ClearAll(); Shoot(outDir, "event_done", "events", new (string, object)[] { ("evView", "drag_rookie") }); Shoot(outDir, "main_results", "events", new (string, object)[] { ("evView", ""), ("evList", "results") });
            }
            catch (System.Exception x) { errors++; Debug.LogError("[DragPages] threw " + x); }
            finally { HomeMenu.On = menuWas; LifeHomeScreen.PcOnline = onlineWas; MenuKit.ScreenSizeOverride = Vector2.zero; RaceHandoff.ClearAll(); Duty.lastNotice = null; Places.lastHeard = null; Application.logMessageReceived -= Count; LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
            string end = "[DragPages] " + (fails + errors == 0 ? "PASS" : "FAIL") + ": the drag events' pages, " + fails + " faults, " + errors + " errors; " + outDir; Debug.Log(end); File.WriteAllText(Path.Combine(outDir, "pages.txt"), end + "\n"); EditorApplication.Exit(fails + errors == 0 ? 0 : 1);
        }
    }
}
