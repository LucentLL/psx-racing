using System.Collections.Generic;
using System.IO;
using System.Linq;
using PSXRacing.LifeSim;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>The clubs' roads on their pages (clubs152): the week before, the race day, the result of both forms, all roads, and whose road it is on the pages of a
    /// track. PSX_CLUBS_SAVE = a copy of a real save, for his own club page and his match of July 4. Every size through the overlap probe.</summary>
    public static partial class HomePcPreview
    {
        public static void CaptureClubRoads()
        {
            string outDir = DeskShots.Env("PSX_DRAGPAGES_OUT", Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "clubroads")); Directory.CreateDirectory(outDir); fails = 0; int errors = 0;
            void Count(string t0, string t1, LogType k) { if (k != LogType.Log && k != LogType.Warning) errors++; }
            bool menuWas = HomeMenu.On; Application.logMessageReceived += Count;
            try
            {
                HomeMenu.On = true; var am = Clubs.ById("american");
                CarSpec spec = null; foreach (var c in CarCatalog.All) if (spec == null && c != null && am.Fits(c) && !c.IsRaceCar && c.modelYear < 1999 && CarSpec.ToHp(c.hp) > 200) spec = c;
                (string, object)[] Match(ClubMatch m) => new (string, object)[] { ("matchShown", m), ("matchFrom", "main") };

                // ---- his own career ----
                string file = System.Environment.GetEnvironmentVariable("PSX_CLUBS_SAVE");
                if (!string.IsNullOrEmpty(file) && File.Exists(file))
                {
                    LifeSimManager.UseScratchSave("preview.clubroads"); LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex); var h = LifeSimManager.State; JsonUtility.FromJsonOverwrite(File.ReadAllText(file), h); LifeSimManager.Migrate(h); Clubs.EnsureRoads(h); Duty.lastNotice = null; LifeSimManager.Save();
                    ClubShoot(outDir, "his_club", "club", new (string, object)[] { ("clubView", am.id) }); ClubShoot(outDir, "his_roads", "clubroads"); h.day = 192; h.slotIndex = 2; Clubs.EnsureRoads(h); Duty.lastNotice = null; LifeSimManager.Save(); ClubShoot(outDir, "his_club_jul11", "club", new (string, object)[] { ("clubView", am.id) }); ClubShoot(outDir, "his_roads_jul11", "clubroads");
                    var old = h.clubMatches.Find(m => m.form == Clubs.FormPairs); if (h.clubMatches.Exists(m => !m.done && m.day < h.day)) Fail("a match of a day that is over is still open"); if (old != null) ClubShoot(outDir, "his_jul4", "clubmatch", Match(old)); else Fail("his match of July 4 is not there");
                }

                // ---- a week before, the day, and the result, on a road of either form ----
                foreach (bool team in new[] { false, true })
                    foreach (bool win in new[] { true, false })
                    {
                        LifeSimManager.UseScratchSave("preview.clubroads"); LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex); var s = LifeSimManager.State; s.cars.Clear(); var car = CarMarket.MakeOwnedCar(s, spec, 92, 3000f, spec.price); car.fuel = 95f; s.activeCar = car.id; s.money = 9000; s.playerJob = ""; s.clubs.Clear();
                        s.clubs.Add(new ClubStanding { id = am.id, member = true }); var bo = Clubs.Board(s, am); var me = bo[bo.Count - 1]; bo.RemoveAt(bo.Count - 1); bo.Insert(5, me); s.day = 12; s.dutyFrom = Duty.Ord(12, 0); s.clubRoads.Clear(); s.clubMatches.Clear(); Clubs.EnsureRoads(s);
                        var m = Clubs.MatchOf(s, am, 17); if (m == null) { Fail("no match on day 17"); return; }
                        // (the road of the form that is to be seen; ours when it is to be defended)
                        var road = s.clubRoads.Find(r => (Clubs.FormOn(Clubs.TrackOf(r.road)) == Clubs.FormTeam) == team && (r.club == am.id) == win) ?? s.clubRoads.Find(r => (Clubs.FormOn(Clubs.TrackOf(r.road)) == Clubs.FormTeam) == team);
                        if (!win) road.club = am.id; else if (road.club == am.id) road.club = m.other; m.road = road.road; m.holder = road.club; m.form = Clubs.FormOn(Clubs.TrackOf(road.road)); m.rows.Clear();
                        string pre = (team ? "team_" : "duels_") + (win ? "won_" : "lost_"); Duty.lastNotice = null; LifeSimManager.Save();
                        if (win) { ClubShoot(outDir, pre + "week_main", "main"); ClubShoot(outDir, pre + "week_club", "club", new (string, object)[] { ("clubView", am.id) }); }
                        s.day = 17; s.slotIndex = am.raceSlot; s.dutyFrom = Duty.Ord(17, am.raceSlot); Duty.lastNotice = null; LifeSimManager.Save();
                        if (win) { ClubShoot(outDir, pre + "day_main", "main"); ClubShoot(outDir, pre + "day_race", "prerace"); ClubShoot(outDir, pre + "day_line", "prerace", new (string, object)[] { ("raceFromLine", true) }); }
                        s.trackIndex = Clubs.TrackOf(road.road); if (win) { ClubShoot(outDir, pre + "track", "computer", new (string, object)[] { ("pcView", "win"), ("pcWinKey", "trk:list"), ("trkAt", s.trackIndex) }); ClubShoot(outDir, pre + "records", "records", new (string, object)[] { ("recTrack", TrackCatalog.At(s.trackIndex).id), ("recView", "") }); }
                        Clubs.BeginRace(s, am); Clubs.TakeStart(s, m); int side = Clubs.SideOf(m); if (team) Clubs.FillMatch(m); RaceHandoff.ClearAll();
                        Clubs.RecordRaceResult(s, am, 17, "", win, team ? win ? 2 : 6 : win ? 1 : 2, team ? RowPlaces(m, win ? 2 : 6, win, side) : null); if (!m.done) { Fail("the match is not settled"); return; }
                        m.money = win ? Clubs.FixturePurse : 0; s.dutyFrom = Duty.Ord(17, am.raceSlot + 1); s.slotIndex = Mathf.Min(LifeRules.SlotCount - 1, am.raceSlot + 1); Duty.lastNotice = null; LifeSimManager.Save();
                        m.seen = false; ClubShoot(outDir, pre + "home", "main"); if (!m.seen) Fail("the result did not open by itself"); ClubShoot(outDir, pre + "result", "clubmatch", Match(m)); ClubShoot(outDir, pre + "home_again", "main");
                    }
            }
            catch (System.Exception x) { errors++; Debug.LogError("[ClubRoadPages] threw " + x); }
            finally { HomeMenu.On = menuWas; MenuKit.ScreenSizeOverride = Vector2.zero; RaceHandoff.ClearAll(); Duty.lastNotice = null; Application.logMessageReceived -= Count; LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
            string end = "[ClubRoadPages] " + (fails + errors == 0 ? "PASS" : "FAIL") + ": " + fails + " faults, " + errors + " errors; by keys and pad " + reachedButtons + " controls on " + reachedPages + " pages; " + outDir; Debug.Log(end); File.WriteAllText(Path.Combine(outDir, "pages.txt"), end); EditorApplication.Exit(fails + errors == 0 ? 0 : 1);
        }

        static void ClubShoot(string outDir, string label, string tab, (string, object)[] fields = null) =>
            LifeHomePreview.Shoot(outDir, label, tab, scrollTo: 1f, sizes: Sizes, fields: fields, probe: (screen, where) => { Overlaps(screen, where); Reached(screen, where); });

        /// <summary>Arrow keys and a controller: from the first control, every other one that can be pressed is reached.</summary>
        static void Reached(LifeHomeScreen screen, string where)
        {
            var body = typeof(LifeHomeScreen).GetField("body", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(screen) as RectTransform; if (body == null) return;
            var all = body.root.GetComponentsInChildren<UnityEngine.UI.Selectable>(false).Where(b => b.IsInteractable() && b.navigation.mode != UnityEngine.UI.Navigation.Mode.None && !b.name.StartsWith("Btn_icon_")).ToList(); if (all.Count < 2) return;   // (the home PC keeps the cursor in its open windows)
            var seen = new HashSet<UnityEngine.UI.Selectable> { all[0] }; var todo = new Queue<UnityEngine.UI.Selectable>(seen);
            while (todo.Count > 0) { var b = todo.Dequeue(); foreach (var o in new[] { b.FindSelectableOnDown(), b.FindSelectableOnUp(), b.FindSelectableOnLeft(), b.FindSelectableOnRight() }) if (o != null && seen.Add(o)) todo.Enqueue(o); }
            var missed = all.Where(b => !seen.Contains(b)).Select(b => b.name).ToList(); reachedPages++; reachedButtons += all.Count;
            if (missed.Count > 0) Fail(where + " a pad does not reach " + string.Join(", ", missed));
        }
        static int reachedPages, reachedButtons;

        /// <summary>The seven others' places, in the order of the rows: his mates before the others where the match is won; one of theirs is out.</summary>
        static List<int> RowPlaces(ClubMatch m, int his, bool win, int side)
        {
            var free = Enumerable.Range(1, 2 * side).Where(p => p != his).ToList(); var ours = win ? free.Take(side - 1).ToList() : free.Skip(side).ToList(); var theirs = free.Except(ours).ToList(); var l = new List<int>(); int a = 0, b = 0;
            foreach (var r in m.rows) if (r.a != Blacklist.PlayerKey) l.Add(r.ours ? ours[a++] : theirs[b++]);
            l[l.Count - 1] = 0; return l;
        }
    }
}
