using System.Collections.Generic;
using System.Linq;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CLUBS' ROADS (clubs152, Clubs.Roads.cs): an old career gets its holders once; the draw is announced in time; a match of either form is scored the
    /// same at the finish, at home and in the news, moves the road and his place, and pays; half a year run through leaves every road with one club.
    /// PSX_CLUBS_SAVE = a copy of a real save to go through the same.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>12-31: a Euro member stood on the grid in the body of a '69 pony car. Members drive what looks like the car it is.</summary>
        static void TestClubCars()
        {
            Line("the members' cars:"); string Body(CarSpec x) => CarModelLibrary.KeyFor(x);
            foreach (var c in Clubs.All)
            {
                var right = Clubs.RightCars(c); var who = Clubs.Roster(c); var cars = who.Select(a => Clubs.MemberCar(c, a)).ToList(); var was = who.Select(a => Clubs.FirstCar(c, a)).ToList();
                Line($"    {c.shortName}: {right.Count} of {CarCatalog.All.Count(x => c.Fits(x) && !x.IsRaceCar && !x.IsRallyCar)} cars look right ({right.Count(CarModelLibrary.OwnBody)} in a body of their own), on {right.Select(Body).Distinct().Count()} bodies; {cars.Where((x, i) => x != was[i]).Count()} of {who.Length} members changed; {cars.Distinct().Count()} different cars");
                Line("      " + string.Join("; ", who.Select((a, i) => a + " " + cars[i].name + " (" + Body(cars[i]) + ")" + (cars[i] == was[i] ? "" : ", was " + was[i].name + " (" + Body(was[i]) + ")"))));
                if (right.Count <= 25) Line("      all of them: " + string.Join("; ", right.Select(x => x.name + " (" + Body(x) + ")")));
                Check(right.Count > 0 && cars.All(x => c.Fits(x) && CarModelLibrary.LooksRight(x)), c.name + "'s members drive cars that look right");
                Check(cars.Where((x, i) => x != was[i] && CarModelLibrary.LooksRight(was[i])).Count() == 0 && who.All(a => Clubs.MemberCar(c, a) == Clubs.MemberCar(c, a)), c.name + ": whoever had such a car keeps it");
            }
            // eight on a grid, four of each club: no car twice in one club's four, whatever he drives
            int doubles = 0, asked = 0;
            foreach (var c in Clubs.All) foreach (float dial in new[] { 12f, 13f, 14f, 15f, 16f, 17f, 18f })
            {
                var four = Clubs.FourFor(c, dial).Select(a => Clubs.MemberCar(c, a)).ToList(); asked++; if (four.Count != 4 || four.Distinct().Count() != 4) doubles++;
            }
            Check(doubles == 0, "four of a club on the grid: four different cars", asked + " asked");
            Line("    on their own or a twin's body and still left out: " + string.Join("; ", CarCatalog.All.Where(x => !x.IsRaceCar && !x.IsRallyCar && !CarModelLibrary.IsPlaced(x) && !CarModelLibrary.LooksRight(x)).Select(x => x.name + " (" + Body(x) + ")")));
        }

        static void TestClubRoads()
        {
            TestClubCars();
            Line("the clubs' roads:");
            var am = Clubs.ById("american"); var roads = Clubs.Roads();
            Line("    " + roads.Count + " roads: " + string.Join(", ", roads.Select(r => r.road + " " + (Clubs.FormOn(r.track) == Clubs.FormTeam ? "teams" : "duels"))));
            Check(roads.Count >= 8 && roads.Select(r => r.road).Distinct().Count() == roads.Count && roads.All(r => TrackCatalog.Offered(r.track) && !TrackCatalog.At(r.track).strip && !TrackCatalog.At(r.track).IsDeckRun),
                "every road once, no strip, no deck");
            Check(roads.Exists(r => Clubs.FormOn(r.track) == Clubs.FormTeam) && roads.Exists(r => Clubs.FormOn(r.track) == Clubs.FormDuels) &&
                roads.Where(r => TrackCatalog.At(r.track).IsCityRace).All(r => (Clubs.FormOn(r.track) == Clubs.FormTeam) == (TrackCatalog.At(r.track).RaceMeters >= Clubs.ShortRoadM)) && roads.Where(r => TrackCatalog.At(r.track).IsDragEvent).All(r => Clubs.FormOn(r.track) == Clubs.FormDuels),
                "Charlotte in teams (its quarter and half mile one against one), the mountains and the bridges one against one");
            LifeState Disk(LifeState x) => JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(x));
            string Holders(LifeState x) => string.Join(" ", x.clubRoads.Select(h => h.road + ":" + h.club + ":" + h.since));
            void Whole(LifeState x, string when)
            {
                bool one = roads.All(r => x.clubRoads.Count(h => h.road == r.road) == 1) && x.clubRoads.Count == roads.Count && x.clubRoads.All(h => Clubs.ById(h.club) != null);
                if (!one) Check(false, "every road has exactly one club " + when, Holders(x));
            }
            var spec = FirstSpec(x => am.Fits(x) && x.modelYear < 1999 && !x.IsRaceCar && CarSpec.ToHp(x.hp) > 200);

            // ---- an old career ----
            var s = EvCareer(spec); s.day = 9; s.playerJob = ""; s.clubRoads = new List<ClubRoad>(); s.clubMatches = new List<ClubMatch>();
            s = Disk(s); Clubs.EnsureRoads(s); string was = Holders(s); Whole(s, "after the deal"); s = Disk(s); Clubs.EnsureRoads(s); Clubs.EnsureRoads(s);
            Check(Holders(s) == was && Clubs.All.All(c => Clubs.RoadsOf(s, c).Count > 0), "an old career gets its holders once, and every club has a road",
                string.Join(", ", Clubs.All.Select(c => c.shortName + " " + Clubs.RoadsOf(s, c).Count)));
            Check(!s.clubMatches.Exists(m => m.road != "" && m.day < s.day) && s.clubMatches.Select(m => m.road).Distinct().Count() == s.clubMatches.Count, "no road is at stake twice", string.Join(", ", s.clubMatches.Select(m => m.day + " " + m.club + ">" + m.other + " " + m.road)));

            // ---- his club ----
            LifeState Member(int day, int rank, int seed = 0)
            {
                var x = EvCareer(spec); x.playerJob = ""; x.playerName = "TESTER" + seed; x.clubRoads.Clear(); x.clubMatches.Clear(); x.day = day; x.slotIndex = 0; x.dutyFrom = Duty.Ord(day, 0);
                x.clubs.Add(new ClubStanding { id = am.id, member = true, from = 0 }); var bo = Clubs.Board(x, am); var me = bo[bo.Count - 1]; bo.RemoveAt(bo.Count - 1); bo.Insert(rank - 1, me);
                Clubs.EnsureRoads(x); return x;
            }
            // (what he does not come to in between is not what is tested here)
            void Pass(LifeState x) { SkipSpend(x); foreach (var r in x.dutyLog) if (r.IsMiss) r.outcome = Duty.Done; }
            // (day 10 is the Sunday of an ordinary week: the match is seven days off)
            int late = 0, told = 0, attacked = 0;
            for (int k = 0; k < 40; k++)
                for (int d = 10; d < 17; d++)
                {
                    s = Member(d, 6, k); var q = Clubs.MatchOf(s, am, 17); if (q == null) { late++; continue; }
                    if (!Clubs.Attacks(q)) { attacked++; if (q.day - d < Clubs.NoticeDays) late++; }
                    if (s.mail.Exists(l => l.subject.Contains("CLUB MATCH") && l.body.Contains("Best of three") | l.body.Contains("4 against 4"))) told++;
                }
            Check(late == 0 && told == 280 && attacked > 20, "a match is drawn whenever he comes, told by mail with its form, and his club is never attacked with less than " + Clubs.NoticeDays + " days' notice", told + " told, " + attacked + " attacked, " + late + " late");
            for (int day = 1; day < 200; day++) if (Clubs.IsFixtureWeek(day) && Clubs.AtStrip(am, day)) { Check(false, "no match for a road at the strip", day); break; }

            // ---- one race of the match, won and lost, of both forms ----
            var seen = new HashSet<string>(); int moved = 0, kept = 0;
            for (int k = 0; k < 8; k++)
            {
                s = Member(10, 6, k); var m = Clubs.MatchOf(s, am, 17); while (s.day < 17) Pass(s); while (s.slotIndex < am.raceSlot) Pass(s);
                m = Clubs.MatchOf(s, am, 17); bool win = k % 2 == 0, squad = k % 4 >= 2, going = k >= 4;
                // (a road of the form that is wanted: theirs to go for, ours to defend)
                var at0 = s.clubRoads.Find(h => (Clubs.FormOn(Clubs.TrackOf(h.road)) == Clubs.FormTeam) == squad && (h.club == am.id) != going) ?? s.clubRoads.Find(h => (Clubs.FormOn(Clubs.TrackOf(h.road)) == Clubs.FormTeam) == squad);
                at0.club = going ? m.other : am.id; m.road = at0.road; m.holder = at0.club; m.form = Clubs.FormOn(Clubs.TrackOf(at0.road)); m.rows.Clear();
                string key = m.form + (win ? " won" : " lost") + (Clubs.Attacks(m) ? " going" : " defending"); if (!seen.Add(key)) continue;
                m.pick = k % 3; var line = Clubs.Lineup(s, m); int side = Clubs.SideOf(m), money = s.money, rank = Clubs.PlayerRank(s, am);
                bool team = m.form == Clubs.FormTeam;
                Check(team ? line.Count == 2 * side && line.Count(r => r.ours) == side && line.Select(r => r.a).Distinct().Count() == line.Count
                           : line.Count == 3 && line[m.pick].a == Blacklist.PlayerKey && line.Select(r => r.b).Distinct().Count() == 3 && line.Select(r => r.a).Distinct().Count() == 3,
                    key + ": the drivers", string.Join(", ", line.Select(r => r.a + (r.b != "" ? "/" + r.b : r.ours ? "(us)" : "(them)"))));
                Clubs.BeginRace(s, am); Clubs.TakeStart(s, m); RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = RaceHandoff.ResultReady = RaceHandoff.ClubRace = true; RaceHandoff.CarId = s.activeCar; RaceHandoff.ClubRaceClub = am.id; RaceHandoff.ClubRaceDay = 17;
                RaceHandoff.TrackIndex = Clubs.TrackOf(m.road); RaceHandoff.PurseWin = Clubs.PurseFor(am, 17); RaceHandoff.MetersDriven = 3000f;
                if (team)
                {
                    Clubs.FillMatch(m); var sides = RaceHandoff.ClubSides.Split(';');
                    Check(RaceHandoff.OpponentSpecIds.Split(';').Length == 2 * side - 1 && sides.Count(x => x[0] == 'A') == side - 1 && sides[0][0] == 'B' && sides[1][0] == 'A', key + ": the grid, the two clubs in turn", RaceHandoff.ClubSides);
                    // he first and his mates behind him, or he last and the others in front
                    int at = win ? 2 : 1; var pl = new List<int>(); foreach (var r in m.rows) { if (r.a == Blacklist.PlayerKey) continue; pl.Add(0); }
                    int z = 0, us = win ? 2 : side + 1, th = win ? side + 1 : 1; foreach (var r in m.rows) { if (r.a == Blacklist.PlayerKey) continue; pl[z++] = r.ours ? us++ : th++; }
                    RaceHandoff.FinishPos = win ? 1 : 2 * side; RaceHandoff.ClubPlaces = pl;
                }
                else { RaceHandoff.OpponentSpecIds = CarCatalog.All[0].id; RaceHandoff.FinishPos = win ? 1 : 2; }
                RaceHandoff.FieldSize = team ? 2 * side : 2;
                string sheet = Clubs.FinishSheet(s, RaceHandoff.FinishPos, RaceHandoff.ClubPlaces, RaceHandoff.PurseWin), had = m.holder; int cut0 = Clubs.HoldOf(s, m.road).run;
                string home = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll(); s = Disk(s); m = Clubs.MatchOf(s, am, 17); var hold = Clubs.HoldOf(s, m.road);
                string score = am.shortName + " " + m.us + " - " + m.them; bool match = m.us > m.them, paid = team ? match : win;
                Check(m.done && !m.seen && sheet.StartsWith(score) && home.StartsWith(score) && s.clubNews.Exists(l => l.Contains(score)) && s.calendarLog.Exists(l => l.ToUpperInvariant().Contains(score)), key + ": one score at the finish, at home, in the news and in the calendar", sheet.Replace("\n", " / "));
                Check(hold.club == (match ? am.id : m.other) && (hold.club != had ? hold.since == 17 && m.moved : !m.moved), key + ": the winner has the road", hold.road + " " + had + " > " + hold.club);
                if (m.moved) moved++; else kept++;
                Check(m.to == (win && match ? rank - 1 : !win && !match ? rank + 1 : rank) && Clubs.PlayerRank(s, am) == m.to && s.money == money + (paid ? Clubs.FixturePurse : 0) && m.money == (paid ? Clubs.FixturePurse : 0), key + ": his place and his money", "#" + m.from + " to #" + m.to + ", " + m.money);
                Check(!m.moved || had != am.id || s.mail.Exists(l => l.subject.StartsWith("CLUB: WE LOST")), key + ": a lost road is told by mail");
                int news = s.clubNews.Count(l => l.Contains(score)); while (s.day < 19) Pass(s); Check(s.clubNews.Count(l => l.Contains(score)) == news && Clubs.MatchOf(s, am, 17).us == m.us, key + ": scored once");
            }
            Check(seen.Count == 8 && moved > 0 && kept > 0, "both forms, won and lost, going and defending", string.Join(", ", seen));

            // ---- not there ----
            s = Member(10, 6, 3); while (s.day < 17) Pass(s); while (s.day < 18) SkipSpend(s); var gone = Clubs.MatchOf(s, am, 17);
            Check(gone.done && gone.seen && !gone.taken && gone.rows.Count > 0 && Clubs.Outcome(s, gone, 0, null).Find(r => r.a == Blacklist.PlayerKey).points <= 0 && Clubs.MissesInWindow(s, am, 18) == 1 && s.mail.Exists(l => l.body.StartsWith("You were not there")),
                "a match he does not come to: his race lost, one miss, told by mail", gone.us + " - " + gone.them);

            // ---- both clubs down to one road ----
            s = Member(9, 6, 2); s.clubMatches.Clear(); var opp0 = Clubs.FixtureOpponent(am, 17); s.clubRoads.ForEach(h => h.club = "elite"); s.clubRoads[0].club = am.id; s.clubRoads[1].club = opp0.id; s.mail.Clear(); while (s.day < 10) Pass(s); var none1 = Clubs.MatchOf(s, am, 17); string keep = Holders(s);
            bool said0 = none1 != null && !Clubs.AtStake(none1) && s.mail.Exists(l => l.body.Contains("none is at stake")) && Clubs.MatchWords(s, am, 17).Contains("NO ROAD AT STAKE"); if (none1 != null) { while (s.day < 17) Pass(s); while (s.slotIndex < am.raceSlot) Pass(s); Clubs.BeginRace(s, am); Clubs.TakeStart(s, none1); Clubs.RecordRaceResult(s, am, 17, "", true, 1, none1.form == Clubs.FormTeam ? Enumerable.Range(2, 7).ToList() : null); }
            Check(said0 && none1.done && !none1.moved && Clubs.RoadsOf(s, am).Count == 1 && Clubs.RoadsOf(s, am)[0].road == s.clubRoads[0].road, "both clubs down to one road: a match with none at stake, and it says so", none1 == null ? "no match" : none1.other + " on " + none1.road + ", " + none1.us + " - " + none1.them + "; " + (s.mail.Count > 0 ? s.mail[0].body : ""));

            // ---- the money of a Sunday ----
            s = Member(10, 5, 1); while (s.day < 23) Pass(s); int due = Clubs.RoadsOf(s, am).Sum(h => Clubs.CutOf(h, 24, Clubs.PlayerRank(s, am))); var held = Clubs.RoadsOf(s, am).Count; int m0 = s.money; int fr = s.day; while (s.day < 24) Pass(s);
            Check(s.clubCut == due && (held == 0 || due > 0 && s.calendarLog.Exists(l => l.Contains("your cut"))), "on Sunday the club's roads pay their members", held + " roads, " + MenuKit.Money(due) + " at #" + Clubs.PlayerRank(s, am));
            float all = 0f; for (int r = 1; r <= Clubs.BoardSize; r++) all += Clubs.ShareAt(r); Check(Mathf.Abs(all - 1f) < 0.001f, "the shares add up to the whole cut", string.Join(" ", Enumerable.Range(1, 10).Select(r => Mathf.RoundToInt(5500 * Clubs.RoadCut * Clubs.ShareAt(r)))) + " a road by place");
            var cup = Events.All.FirstOrDefault(e => !e.drag && e.races.Length >= 2 && Clubs.RoadOf(TrackCatalog.At(Events.VenueOf(e, 0))) != "");
            if (cup != null)
            {
                foreach (var h in s.clubRoads) h.club = "euro"; int full = Events.FeeFor(s, cup, out int h0); foreach (var h in s.clubRoads) h.club = am.id; int free = Events.FeeFor(s, cup, out int h1);
                Check(full == cup.fee && h0 == 0 && free < full && h1 > 0, "entry costs less on the club's own roads", cup.name + " " + full + " / " + free + ", " + h1 + " of " + cup.races.Length);
            }

            // ---- half a year by itself, he never comes; and once with him winning every race of his ----
            var settle = typeof(Clubs).GetMethod("Settle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            foreach (int mode in new[] { 0, 1, 2, 3 })
            {
                var mine = new List<string>(); int bare = 0, bareMatches = 0;   // (what holding brings him: roads, the cut a week, his place; how long his club was without a road)
                var most = new Dictionary<string, int>(); var none = new Dictionary<string, int>(); int longest = 0, changes = 0, raced = 0; string end = "";
                for (int seed = 0; seed < 3; seed++)
                {
                    s = Member(10, 6, seed); none.Clear(); int cut = 0, late10 = 0, best = 0, dry = 0;
                    for (int week = 0; week < 30; week++)
                    {
                        string h0 = string.Join(" ", s.clubRoads.Select(h => h.club));
                        for (int d = 0; d < 7; d++)
                        {
                            if (mode > 0 && Clubs.IsMember(s, am) && am.RaceOn(s.day) && Clubs.IsFixtureWeek(s.day))
                            {
                                while (s.slotIndex < am.raceSlot) Pass(s); var m = Clubs.MatchOf(s, am, s.day);
                                if (m != null) { raced++; Clubs.BeginRace(s, am); bool w = mode == 1 || mode == 2 && raced % 4 != 0;
                                    // (the extremes are of the MATCH: his mates win and lose with him)
                                    Clubs.TakeStart(s, m); int us = w ? 1 : Clubs.SideOf(m) + 1, th = w ? Clubs.SideOf(m) + 1 : 1; foreach (var r in m.rows) if (m.form == Clubs.FormTeam) { r.place = r.ours ? us++ : th++; r.points = Clubs.MatchPoints[r.place - 1]; } else r.points = w ? 1 : -1;
                                    settle.Invoke(null, new object[] { s, m, w ? 1 : 8, null, m.rows }); if (!Clubs.AtStake(m)) bareMatches++; if (m.us > m.them != w) Check(false, "the match goes as the test wants it", m.us + " - " + m.them); }
                            }
                            int now = s.day; while (s.day == now) Pass(s);
                            if (LifeRules.WeekCol(s.day) == 0) { cut += s.clubCut; if (week >= 20) late10 += s.clubCut; best = Mathf.Max(best, s.clubCut); }
                        }
                        dry = Clubs.RoadsOf(s, am).Count > 0 ? 0 : dry + 1; bare = Mathf.Max(bare, dry);
                        Whole(s, "in week " + week); if (h0 != string.Join(" ", s.clubRoads.Select(h => h.club))) changes++;
                        foreach (var c in Clubs.All) { int n = Clubs.RoadsOf(s, c).Count; if (!most.ContainsKey(c.id) || most[c.id] < n) most[c.id] = n; none[c.id] = n > 0 ? 0 : (none.TryGetValue(c.id, out int z) ? z : 0) + 1; longest = Mathf.Max(longest, none[c.id]); }
                    }
                    mine.Add(Clubs.RoadsOf(s, am).Count + " roads, $" + cut / 30 + " a week (last ten $" + late10 / 10 + ", best $" + best + "), #" + Clubs.PlayerRank(s, am));
                    end += " [" + string.Join(" ", Clubs.All.Select(c => Clubs.RoadsOf(s, c).Count)) + "]";
                }
                Line("    his club: " + string.Join("; ", mine) + "; longest without a road " + bare + " weeks; matches with no road at stake " + bareMatches + " of " + raced);
                Check(most.Values.Max() <= roads.Count * 2 / 3 && longest == 0 && changes > 10, new[] { "30 weeks three times, he never comes", "the same, his club wins every match he drives", "the same, it loses one in four", "the same, it loses every one" }[mode] + ": every road one club, no club with nearly all, none without",
                    "most at once " + string.Join(" ", Clubs.All.Select(c => c.shortName + " " + most[c.id])) + ", longest without a road " + longest + " weeks, " + changes + " weeks with a change, he raced " + raced + "; at the end" + end);
            }

            // ---- a real save, a copy of it ----
            string file = System.Environment.GetEnvironmentVariable("PSX_CLUBS_SAVE");
            if (string.IsNullOrEmpty(file) || !System.IO.File.Exists(file)) { Line("    (no real save named: skipped)"); return; }
            s = JsonUtility.FromJson<LifeState>(System.IO.File.ReadAllText(file)); LifeSimManager.Migrate(s); int day0 = s.day; Clubs.EnsureRoads(s); Whole(s, "in the real save"); was = Holders(s); s = Disk(s); LifeSimManager.Migrate(s); Clubs.EnsureRoads(s);
            var old = s.clubMatches.Find(m => m.form == Clubs.FormPairs); string his = string.Join(" | ", Clubs.Mine(s).Select(c => c.shortName + " #" + Clubs.PlayerRank(s, c) + " " + Clubs.RoadsOf(s, c).Count + " roads, " + Clubs.MatchWords(s, c, s.day + 7)));
            Check(Holders(s) == was && s.day == day0, "the real save: holders dealt once", his + " | " + was);
            Check(old != null && old.rows.Count == 10 && old.us + old.them == 10, "its old match is there pair by pair", old == null ? "none" : LifeRules.LogDate(old.day) + " " + old.us + " - " + old.them);
            for (int d = 0; d < 70; d++) { int now = s.day; while (s.day == now) Pass(s); Whole(s, "on day " + s.day); }
            // a jump over days, as the debug tools set the date: nothing of a day that is over stands open
            var jump = Disk(s); LifeSimManager.Migrate(jump); int open0 = jump.clubMatches.Count(m => !m.done); jump.day += 9; Clubs.EnsureRoads(jump); Whole(jump, "after a jump over nine days");
            Check(open0 > 0 && !jump.clubMatches.Exists(m => !m.done && m.day < jump.day), "a jump over nine days leaves no old match open", open0 + " open before, " + jump.clubMatches.Count(m => !m.done) + " after");
            Check(!s.clubMatches.Exists(m => !m.done && m.day < s.day), "ten weeks day by day leave no old match open", s.clubMatches.Count + " kept");
            Check(true, "ten weeks on", string.Join(", ", Clubs.All.Select(c => c.shortName + " " + Clubs.RoadsOf(s, c).Count)) + "; news: " + string.Join(" / ", s.clubNews.Skip(Mathf.Max(0, s.clubNews.Count - 5))));
        }
    }
}
