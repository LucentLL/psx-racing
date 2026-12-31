using System.Collections.Generic;
using System.Linq;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>A CLUB'S DRAG NIGHT (dragnight-1230, Clubs.Strip.cs): which Sundays are at the strip, three runs against the crew, the match of five pairs, the career saved between the runs, and the way home.</summary>
    public static partial class LifeSimSelfTest
    {
        static void TestDragNight()
        {
            Line("a club's drag night:"); if (!DragVisit.InMenu) { Line("    (no strip in this project: skipped)"); return; }
            var am = Clubs.ById("american"); Check(Clubs.All.Count(c => c.strip) == 1 && am.strip, "one club has its race day at the strip: the AMERICAN one");
            int dry = 0, wet = 0, own = -1, match = -1, wetDay = -1; var bad = new List<string>();
            for (int d = 1; d < 330; d++)
            {
                if (!am.RaceOn(d)) continue; bool at = Clubs.AtStrip(am, d); var shut = DragWeather.At(d, TimeOfDay.ForSlot(am.raceSlot, d)); if (at != (shut == DragWeather.Shut.No && !Clubs.IsFixtureWeek(d))) bad.Add("day " + d); var road = TrackCatalog.At(Clubs.RaceVenue(am, d));
                if (road.strip != at || !at && !TrackCatalog.Offered(Clubs.RaceVenue(am, d))) bad.Add("road " + d); if (at) { dry++; if (Clubs.NightMatch(am, d)) { if (match < 0 && d > 8) match = d; } else if (own < 0) own = d; } else if (!Clubs.IsFixtureWeek(d)) { wet++; if (wetDay < 0) wetDay = d; }
                for (int k = 1; k < 7; k++) if (d - k >= 1 && !Clubs.IsFixtureWeek(d) && LifeRules.WeekStart(d - k) == LifeRules.WeekStart(d) && Clubs.RaceVenue(am, d - k) != Clubs.RaceVenue(am, d)) bad.Add("asked on day " + (d - k));
            }
            Check(bad.Count == 0 && dry > 10 && wet > 0, "in a week without a match every dry race day is at the strip, every wet one on the club's road, whichever day one asks", dry + " dry, " + wet + " wet " + string.Join(", ", bad.Take(6)));
            var spec = FirstSpec(x => am.Fits(x) && x.modelYear < 1999 && !x.IsRaceCar && CarSpec.ToHp(x.hp) > 140); if (spec == null || own < 0 || match < 0) { Check(false, "a car and two Sundays for it"); return; }

            // ---- an ordinary week: the one above him, then a pick of his, then the next; saved and read again after each ----
            LifeState Member(int day, int rank)
            {
                var x = EvCareer(spec); x.playerJob = ""; x.clubs.Add(new ClubStanding { id = am.id, member = true, from = 0 }); var bo = Clubs.Board(x, am); var me = bo[bo.Count - 1]; bo.RemoveAt(bo.Count - 1); bo.Insert(rank - 1, me); x.day = day; x.slotIndex = am.raceSlot; x.dutyFrom = Duty.Ord(day, 0); return x;
            }
            LifeState Disk(LifeState x) => JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(x));
            var s = Member(own, 8); int money = s.money, at0 = Duty.NowOrd(s), races = s.streetRacesTotal; string above = Clubs.Board(s, am)[6].alias; Check(Clubs.RaceDueNow(s) == am && Clubs.RaceOpponent(s, am, own).alias == above, "due on the day, first the one above him", above);
            var n = Clubs.BeginNight(s, am); Check(n != null && !n.match && n.pick == above && Clubs.NightLive(n) && Duty.RecordFor(s, own, am.raceSlot, Duty.KindRace, am.id)?.outcome == Duty.Done, "signed in: attended, the first man is written down");
            n.on = true; string l1 = Clubs.NightRun(s, am, n, true, 14.9f, 15.1f); s = Disk(s); n = Clubs.NightOf(s, am, own); int r1 = Clubs.PlayerRank(s, am);
            Check(n != null && r1 == 7 && s.money == money + Clubs.RacePurse && n.who.Count == 1 && !n.on && Clubs.RacesDueNow(s).Contains(am), "beat him: his place and " + MenuKit.Money(Clubs.RacePurse) + "; loaded again, the night still has two runs", l1);
            string far = Clubs.Board(s, am)[1].alias; Check(Clubs.CanPick(s, am, n, far) && !Clubs.CanPick(s, am, n, above), "he may pick any of them, once a night"); n.pick = far; string l2 = Clubs.NightRun(s, am, n, true, 14.8f, 14.9f); s = Disk(s); n = Clubs.NightOf(s, am, own);
            Check(Clubs.PlayerRank(s, am) == 7 && s.money == money + Clubs.RacePurse, "beating somebody far above him is a win in the book, not his place, and no second purse", l2);
            string t3 = Clubs.Target(s, am); Check(n.pick == t3, "then the one above him again", n.pick); n.on = true; string l3 = Clubs.SweepNight(s); Check(l3 != null && n.who.Count == 3 && !n.won[2] && !Clubs.NightLive(n) && !Clubs.RacesDueNow(s).Contains(am) && Clubs.PlayerRank(s, am) == 7, "the game closed in the middle of a run: that run is lost, and the night is over after three", l3);
            Check(Duty.RecordFor(s, own, am.raceSlot, Duty.KindRace, am.id)?.result == "WON", "the day stands as won"); var mem = Clubs.Board(s, am).Find(x => x.IsPlayer); Check(mem.wins == 2 && mem.losses == 1, "his record on the board counts all three", mem.wins + "-" + mem.losses);
            void Home(LifeState x) { RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = RaceHandoff.FreeRoam = RaceHandoff.ResultReady = true; RaceHandoff.CarId = x.activeCar; RaceHandoff.FreeRoamPlace = "CHARLOTTE"; RaceHandoff.DragSeat = DragVisit.InLine; RaceHandoff.MetersDriven = 1500f; RaceHandoff.DragClub = am.id; }
            Home(s); string home = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll(); Check(Duty.NowOrd(s) == at0 + 1 && home.Contains("2 OF 3 WON") && s.streetRacesTotal == races + 1, "home: one block of the day, one race in his record, and the diary says so", home);

            s = Member(own, 1); n = Clubs.BeginNight(s, am); string second = Clubs.Board(s, am)[1].alias; Check(n.pick == second, "the first of the board is asked by the second"); Clubs.NightRun(s, am, n, false, 15f, 14.9f); Check(Clubs.PlayerRank(s, am) == 2, "and loses his place to him"); s = Member(own, 10); n = Clubs.BeginNight(s, am); money = s.money;
            Home(s); home = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll(); Check(s.money == money && home.Contains("NO RUNS") && Clubs.PlayerRank(s, am) == 10 && Clubs.MissesInWindow(s, am, own) == 0, "gone home without a run: nothing lost, he was there", home);

            // ---- a match week ----
            s = Member(match, 5); money = s.money; var opp = Clubs.RaceOpponent(s, am, match); n = Clubs.BeginNight(s, am); var pairs = Clubs.StripMatch(s, am, match); var other = Clubs.FixtureOpponent(am, match);
            Check(n.match && opp.club == other && n.pick == opp.alias && pairs.Count == Clubs.MatchPairs && pairs[4].a.you && pairs[4].b.name == n.pick && pairs[4].won < 0 && pairs.Take(4).All(p => p.won >= 0 && !p.a.you), "five pairs against the " + other.name + ", four of them run, his the last", string.Join(", ", pairs.Select(p => p.a.name + "/" + p.b.name)));
            Check(pairs.Select(p => p.b.name).Distinct().Count() == 5 && pairs.Select(p => p.a.name).Distinct().Count() == 5 && pairs.All(p => Mathf.Abs(p.a.dial - p.b.dial) < 6f), "nobody runs twice, and the pairs are set by the cars", string.Join(", ", pairs.Select(p => p.a.dial.ToString("0.0") + "/" + p.b.dial.ToString("0.0"))));
            Clubs.NightRun(s, am, n, true, 15f, 15.2f); s = Disk(s); n = Clubs.NightOf(s, am, match); var after = Clubs.StripMatch(s, am, match); var st = Clubs.MatchStands(after); Check(s.money == money + Clubs.FixturePurse && !Clubs.NightLive(n) && st.us + st.them == 5 && after[4].won == 0 && after.Take(4).Select(p => p.won).SequenceEqual(pairs.Take(4).Select(p => p.won)), "his pair won, " + MenuKit.Money(Clubs.FixturePurse) + ", and the other four are as they were", st.us + " - " + st.them);
            Home(s); home = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll(); while (s.day == match) SkipSpend(s); string news = s.clubNews.FindLast(x => x.Contains(am.shortName + " ") && x.EndsWith(" " + other.shortName)); Check(news != null && news.Contains(am.shortName + " " + st.us + " - " + st.them), "the paper has the same score the next day", news + " / " + home);
            s = Member(match, 5); n = Clubs.BeginNight(s, am); Home(s); home = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll(); Check(n.who.Count == 1 && !n.won[0] && home.Contains("LOST"), "gone home before his pair: it is lost for the club", home);
            s = Member(match, 5); n = Clubs.BeginNight(s, am); Home(s); RaceHandoff.DragRained = true; home = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll(); Check(n.who.Count == 0 && n.over && home.Contains("WEATHER"), "unless the weather has shut the strip", home);
            if (wetDay > 0) { s = Member(wetDay, 5); Check(!TrackCatalog.At(Clubs.RaceVenue(am, wetDay)).strip && Clubs.RaceOpponent(s, am, wetDay).Valid, "a wet Sunday is raced on the road as before", TrackCatalog.At(Clubs.RaceVenue(am, wetDay)).name); }
            var old = JsonUtility.FromJson<LifeState>("{\"day\":5}"); Check(old.clubNight != null && old.clubNight.who != null && Clubs.NightOf(old, am, 5) == null && Clubs.SweepNight(old) == null, "a career from before it has none");
        }
    }
}
