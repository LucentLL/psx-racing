using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// TRACK RECORDS (v35, owner 2026-12-23). The rules of LifeSim.TrackRecords (classes, the rivals' month, places, the
    /// month's pay, the record's bonus, the farming guards, the save step) need no engine: tools/records-check.ps1 compiles
    /// this file against a small program and runs <see cref="RunTrackRecordRules"/> outside Unity.
    /// <see cref="RunTrackRecordTests"/> adds what does need it: the venues, the real apply-back and calendar, the quit.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>The parts that run without the engine.</summary>
        internal static void RunTrackRecordRules()
        {
            Guard(nameof(TestRecordTable), TestRecordTable);
            Guard(nameof(TestRecordClasses), TestRecordClasses);
            Guard(nameof(TestRecordPosts), TestRecordPosts);
            Guard(nameof(TestRecordPlaces), TestRecordPlaces);
            Guard(nameof(TestRecordMonthTurn), TestRecordMonthTurn);
            Guard(nameof(TestRecordFarming), TestRecordFarming);
            Guard(nameof(TestRecordTold), TestRecordTold);
            Guard(nameof(TestRecordVerdict), TestRecordVerdict);
            Guard(nameof(TestRecordMigration), TestRecordMigration);
            Guard(nameof(TestRecordRun), TestRecordRun);
        }

        /// <summary>A bare career on a day: no engine call in it (SeedNewGame rolls a market).</summary>
        static LifeState RecCareer(int day, int money = 1000)
        {
            var s = new LifeState { day = day, money = money, streetRep = 10f };
            TrackRecords.Tick(s);   // the month begins
            return s;
        }

        static RecTime RecRun(int day, int ms, string car = "Test Car") => new RecTime { ms = ms, day = day, car = car, s1 = ms / 4, s2 = ms / 2, s3 = ms * 3 / 4, hp = 200 };

        const string RecT = "BlueRidge", RecU = "ChimneyRock";
        static int RecJune => LifeRules.NewGameDay;

        /// <summary>Through the calendar a day at a time, as the rollover does.</summary>
        static void RecDays(LifeState s, int toDay) { while (s.day < toDay) { s.day++; TrackRecords.Tick(s); } }

        static void TestRecordTable()
        {
            Line("track records - the table of times (TrackPars):");
            var bad = new List<string>();
            foreach (var r in TrackPars.All)
            {
                if (r.tenths == null || r.tenths.Length != TrackPars.Drivers.Length) { bad.Add(r.id + " times"); continue; }
                if (r.splits == null || r.splits.Length != TrackRecords.Classes * 3) { bad.Add(r.id + " splits"); continue; }
                for (int c = 0; c < TrackRecords.Classes; c++)
                    if (!(0 < r.splits[c * 3] && r.splits[c * 3] < r.splits[c * 3 + 1] && r.splits[c * 3 + 1] < r.splits[c * 3 + 2] && r.splits[c * 3 + 2] < 1000)) bad.Add(r.id + " split order");
                for (int i = 0; i < r.tenths.Length; i++)
                {
                    double mph = r.meters / (r.tenths[i] / 10.0) * 2.23694;
                    if (mph < 18 || mph > 190) bad.Add(r.id + " " + TrackPars.Drivers[i].alias + " " + mph.ToString("0") + " mph");
                }
                int best(int cls) => Enumerable.Range(0, r.tenths.Length).Where(i => TrackPars.Drivers[i].cls == cls).Min(i => r.tenths[i]);
                double near = r.id.StartsWith("DeckRun") ? 1.01 : 1.0;   // a parking deck has no room for more power: OPEN may only be as quick as SUPER
                for (int c = 1; c < TrackRecords.Classes; c++)
                    if (best(TrackRecords.ClassOrder[c]) >= best(TrackRecords.ClassOrder[c - 1]) * (c == 3 ? near : 1.0)) bad.Add(r.id + " " + TrackRecords.ClassNames[TrackRecords.ClassOrder[c]] + " no quicker");
            }
            Check(bad.Count == 0, TrackPars.All.Length + " tracks: " + TrackPars.Drivers.Length + " times each at a believable speed, splits in order, STREET, SPORT, SUPER, OPEN each quicker than the last (on a deck OPEN is level with SUPER)",
                  string.Join(", ", bad.Take(8)));
            for (int c = 0; c < TrackRecords.Classes; c++)
                Check(TrackPars.Drivers.Count(d => d.cls == c) == 4, "four rivals run " + TrackRecords.ClassNames[c]);
            var prizes = TrackPars.All.Select(r => TrackRecords.PrizeFor(r.id)).ToList();
            Check(prizes.All(p => p >= 75 && p <= 850 && p % 25 == 0), "every track's prize is $75 to $850, in steps of $25",
                  prizes.Min() + " to " + prizes.Max() + ", middle " + prizes.OrderBy(p => p).ElementAt(prizes.Count / 2));
            Check(TrackPars.All.All(r => TrackRecords.BonusFor(r.id) <= TrackRecords.PrizeFor(r.id)), "the record's bonus is never more than a month's prize");
        }

        static void TestRecordClasses()
        {
            Line("track records - the classes:");
            Check(TrackRecords.ClassOf(13.0f) == TrackRecords.Street && TrackRecords.ClassOf(12.99f) == TrackRecords.Sport &&
                  TrackRecords.ClassOf(9.0f) == TrackRecords.Sport && TrackRecords.ClassOf(8.99f) == TrackRecords.Super &&
                  TrackRecords.ClassOf(6.0f) == TrackRecords.Super && TrackRecords.ClassOf(5.99f) == TrackRecords.Open, "13 and up is STREET, 9 to 13 SPORT, 6 to 9 SUPER, under 6 OPEN");
            var bad = new List<string>();
            foreach (var d in TrackPars.Drivers)
            {
                var spec = CarCatalog.Get(d.car);
                if (spec == null) { bad.Add(d.alias + " has no car " + d.car); continue; }
                var car = RecCar(spec, d.power, d.weight, d.brakes, d.suspension, d.tires);
                int cls = TrackRecords.ClassOf(car, spec);
                if (cls != d.cls) bad.Add(d.alias + " " + TrackRecords.LbPerHp(car, spec).ToString("0.00") + " lb/hp is " + TrackRecords.ClassNames[cls]);
            }
            Check(bad.Count == 0, "every rival's car, as he built it, belongs to the class he runs in", string.Join(", ", bad));
            var plain = CarCatalog.Get("honda_civic_type_r__ek___98");
            var a = RecCar(plain, 0, 0, 0, 0, 0);
            var b = RecCar(plain, 0, 0, 4, 4, 4);
            Check(Mathf.Approximately(TrackRecords.LbPerHp(a, plain), TrackRecords.LbPerHp(b, plain)), "tires, brakes and suspension never move a car's class");
            var c = RecCar(plain, 4, 4, 0, 0, 0);
            int Rung(OwnedCar x) => System.Array.IndexOf(TrackRecords.ClassOrder, TrackRecords.ClassOf(x, plain));
            Check(Rung(c) > Rung(a), "power and weight do", TrackRecords.LbPerHp(c, plain).ToString("0.0") + " lb/hp");
            var blown = RecCar(plain, 0, 0, 0, 0, 0);
            blown.supercharged = true;
            Check(TrackRecords.HpOf(blown, plain) > TrackRecords.HpOf(a, plain), "a blower counts as power");
            var race = CarCatalog.All.FirstOrDefault(x => x.IsRaceCar);
            Check(race == null || TrackRecords.ClassOf(RecCar(race, 0, 0, 0, 0, 0), race) == TrackRecords.Open, "a race car runs OPEN whatever it weighs");
        }

        static OwnedCar RecCar(CarSpec spec, int power, int weight, int brakes, int susp, int tires) => new OwnedCar
        { id = "rec", specId = spec.id, displayName = spec.name, upPower = power, upWeight = weight, upBrakes = brakes, upSuspension = susp, upTires = tires, fuel = 100f };

        static void TestRecordPosts()
        {
            Line("track records - the rivals' month:");
            int month = TrackRecords.MonthKey(RecJune);
            Check(TrackRecords.MonthName(month) == "JUNE" && TrackRecords.FirstDay(month) == RecJune && TrackRecords.LastDay(month) == RecJune + 29 &&
                  TrackRecords.FirstDay(month + 7) == LifeRules.DayNumber(new DateTime(2000, 1, 1)), "June has 30 days, and seven months on is January");
            var bad = new List<string>();
            int boards = 0, moves = 0, few = 9, many = 0;
            for (int m = month; m < month + 12; m++)
                foreach (var r in TrackPars.All)
                    for (int c = 0; c < TrackRecords.Classes; c++)
                    {
                        var p = TrackRecords.Posts(r.id, c, m);
                        var again = TrackRecords.Posts(r.id, c, m);
                        if (p.Count != again.Count || p.Where((x, i) => x.ms != again[i].ms || x.day != again[i].day || x.name != again[i].name).Any()) { bad.Add(r.id + " not the same twice"); continue; }
                        int who = p.Select(x => x.name).Distinct().Count();
                        few = Math.Min(few, who); many = Math.Max(many, who);
                        if (p.Any(x => x.day < TrackRecords.FirstDay(m) + 1 || x.day > TrackRecords.FirstDay(m) + 26)) bad.Add(r.id + " posts outside the 2nd to the 27th");
                        foreach (var g in p.GroupBy(x => x.name)) if (g.Count() > 1 && g.Last().ms >= g.First().ms) bad.Add(r.id + " " + g.Key + " comes back slower");
                        int rec = TrackRecords.SeedRecord(r.id, c).ms;
                        if (p.Min(x => x.ms) <= rec) bad.Add(r.id + " a month's time under the track record");
                        boards++;
                        int lead = int.MaxValue, led = 0;
                        foreach (var x in p) if (x.ms < lead) { lead = x.ms; led++; }
                        if (led > 1) moves++;
                    }
            Check(bad.Count == 0, "a year of boards: the same every time they are read, between the 2nd and the 27th, a rival only comes back faster, none under the track record",
                  string.Join(", ", bad.Distinct().Take(6)));
            Check(few >= 2 && many == 4, "two to four rivals on a board", few + " to " + many);
            Check(moves > boards * 0.7, "on most boards the lead changes during the month", moves + " of " + boards);
            var x1 = TrackRecords.Posts(RecT, 1, month).Select(x => x.ms).ToList();
            var x2 = TrackRecords.Posts(RecT, 1, month + 1).Select(x => x.ms).ToList();
            Check(!x1.SequenceEqual(x2), "next month is another month");
        }

        static void TestRecordPlaces()
        {
            Line("track records - a run and its places:");
            var s = RecCareer(RecJune);
            int m = TrackRecords.MonthKey(s.day);
            Check(TrackRecords.Board(s, RecT, 1).Count == 0, "on the 1st the board is empty");
            var beat = TrackRecords.ToBeat(s, RecT, 1, out string what);
            Check(!beat.player && what == "TRACK RECORD", "with nobody on it, the time to beat is the track record", beat.name + " " + TrackRecords.Clock(beat.ms));
            RecDays(s, TrackRecords.FirstDay(m) + 14);
            var board = TrackRecords.Board(s, RecT, 1);
            beat = TrackRecords.ToBeat(s, RecT, 1, out what);
            Check(board.Count >= 2 && beat.name == board[0].name && what == "THIS MONTH", "in the middle of it, the leader's", beat.name + " " + TrackRecords.Clock(beat.ms));
            Check(board.Zip(board.Skip(1), (a, b) => a.ms <= b.ms).All(x => x), "fastest first");
            var slow = TrackRecords.Submit(s, RecT, 1, RecRun(s.day, board[board.Count - 1].ms + 5000), true, null);
            Check(slow.place == board.Count + 1 && slow.gapMs == board[board.Count - 1].ms + 5000 - board[0].ms && slow.bonus == 0 && slow.other == board[0].name,
                  "a slow run is last, and says how far off the leader", TrackRecords.Ordinal(slow.place) + ", +" + TrackRecords.Gap(slow.gapMs));
            var off = TrackRecords.Submit(s, RecT, 1, RecRun(s.day, board[0].ms - 5000), false, "PUT BACK ON THE ROAD");
            Check(!off.clean && TrackRecords.Mine(s, RecT, 1).best.ms == board[board.Count - 1].ms + 5000, "a run that was not clean changes nothing");
            var win = TrackRecords.Submit(s, RecT, 1, RecRun(s.day, board[0].ms - 10), true, null);
            Check(win.place == 1 && win.gapMs == -10 && !win.record, "ten thousandths under the leader leads the month, and is no track record");
            var worse = TrackRecords.Submit(s, RecT, 1, RecRun(s.day, board[0].ms + 3000), true, null);
            Check(worse.place == 1 && !worse.monthBest && TrackRecords.Mine(s, RecT, 1).best.ms == board[0].ms - 10, "a slower run later does not lose the place");
            Check(TrackRecords.Board(s, RecT, 0).All(r => !r.player) && TrackRecords.Board(s, RecU, 1).All(r => !r.player), "the time stands on its own track and class only");
            int seed = TrackRecords.SeedRecord(RecT, 1).ms, money = s.money;
            float rep = s.streetRep;
            var rec = TrackRecords.Submit(s, RecT, 1, RecRun(s.day, seed - 10), true, null);
            Check(rec.record && rec.bonus == TrackRecords.BonusFor(RecT) && s.money == money + rec.bonus && Mathf.Approximately(s.streetRep, rep + TrackRecords.RecordRep) &&
                  TrackRecords.Record(s, RecT, 1).player, "under the track record: the bonus and the rep at once, and the record is the player's", MenuKit.Money(rec.bonus));
        }

        static void TestRecordMonthTurn()
        {
            Line("track records - the month turns:");
            var s = RecCareer(RecJune);
            int m = TrackRecords.MonthKey(s.day), last = TrackRecords.LastDay(m);
            RecDays(s, last);
            int lead = TrackRecords.Board(s, RecT, 0)[0].ms, lead2 = TrackRecords.Board(s, RecU, 0)[0].ms;
            TrackRecords.Submit(s, RecT, 0, RecRun(s.day, lead - 20), true, null);
            TrackRecords.Submit(s, RecU, 0, RecRun(s.day, lead2 + 900), true, null);
            int money = s.money;
            float rep = s.streetRep;
            RecDays(s, last + 1);
            int prize = TrackRecords.PrizeFor(RecT);
            Check(s.money == money + prize && Mathf.Approximately(s.streetRep, rep + TrackRecords.MonthRep), "on the 1st the held board pays, once; second place pays nothing", MenuKit.Money(s.money - money));
            Check(TrackRecords.ResultWaiting(s) && s.recResultsMonth == m && s.recResults.Count == 2 && s.recResults[0].place == 1 && s.recResults[0].prize == prize && s.recResults[1].prize == 0,
                  "the result waits for the player, the paid board first");
            Check(s.mail.Count > 0 && s.mail[s.mail.Count - 1].subject.StartsWith("JUNE TRACK TIMES"), "and a letter says it", s.mail.Count > 0 ? s.mail[s.mail.Count - 1].subject : "none");
            Check(TrackRecords.Board(s, RecT, 0).Count == 0 && TrackRecords.Mine(s, RecT, 0).all.Has, "the board is empty again; the player's own best keeps");
            money = s.money;
            RecDays(s, last + 45);
            Check(s.money == money, "the next month pays nothing for a time of the last one");

            // several months at once (a long sleep, a debug jump), and a career that ran nothing
            var j = RecCareer(RecJune);
            RecDays(j, last);
            TrackRecords.Submit(j, RecT, 0, RecRun(j.day, lead - 20), true, null);
            money = j.money;
            j.day = last + 100;
            TrackRecords.Tick(j);
            Check(j.money == money + prize, "three months skipped in one step still pay the one held board once", MenuKit.Money(j.money - money));
            var idle = RecCareer(RecJune);
            int kept = idle.money;
            RecDays(idle, last + 1);
            Check(idle.money == kept && idle.recResults.Count == 0 && !TrackRecords.ResultWaiting(idle), "a player who ran nothing is paid nothing and shown no result");

            // a rival takes a time back
            bool told = false;
            foreach (var r in TrackPars.All)
            {
                var posts = TrackRecords.Posts(r.id, 1, m);
                int run = posts[0].ms;
                foreach (var p in posts) if (p.day <= RecJune + 13) run = Math.Min(run, p.ms);
                var late = posts.FirstOrDefault(p => p.day > RecJune + 13 && p.ms < run - 1);
                if (late == null) continue;
                var c = RecCareer(RecJune);
                RecDays(c, RecJune + 13);
                TrackRecords.Submit(c, r.id, 1, RecRun(c.day, run - 1), true, null);
                RecDays(c, late.day - 1);
                int before = c.mail.Count;
                RecDays(c, late.day);
                told = c.mail.Count == before + 1 && c.mail[before].subject.Contains("TOOK YOUR TIME");
                Check(told, "the day a rival goes faster, the player hears of it", c.mail.Count > before ? c.mail[before].subject : "no letter on " + r.id);
                break;
            }
            // the last night of a month
            var n = RecCareer(RecJune);
            RecDays(n, last);
            TrackRecords.Submit(n, RecT, 0, RecRun(last, lead - 20), true, null);
            money = n.money;
            n.day++;
            TrackRecords.Tick(n);
            Check(n.money == money + prize, "a run on the last night of the month counts for that month");
            Duty.lastNotice = null;
        }

        static void TestRecordFarming()
        {
            Line("track records - what cannot be farmed:");
            var s = RecCareer(RecJune);
            int seed = TrackRecords.SeedRecord(RecT, 1).ms;
            int money = s.money;
            TrackRecords.Submit(s, RecT, 1, RecRun(s.day, seed - 100), true, null);
            int first = s.money - money;
            float rep = s.streetRep;
            for (int i = 2; i < 40; i++) TrackRecords.Submit(s, RecT, 1, RecRun(s.day, seed - 100 * i), true, null);
            Check(first == TrackRecords.BonusFor(RecT) && s.money == money + first && Mathf.Approximately(rep, s.streetRep), "lowering one's own record a tenth at a time pays nothing more", MenuKit.Money(first));
            // every board of every class led in one month
            var all = RecCareer(RecJune);
            int m = TrackRecords.MonthKey(all.day);
            RecDays(all, TrackRecords.LastDay(m));
            foreach (var r in TrackPars.All)
                for (int c = 0; c < TrackRecords.Classes; c++)
                    TrackRecords.Submit(all, r.id, c, RecRun(all.day, TrackRecords.Board(all, r.id, c)[0].ms - 5), true, null);
            money = all.money;
            rep = all.streetRep;
            RecDays(all, TrackRecords.LastDay(m) + 1);
            int top = TrackPars.All.Select(r => TrackRecords.PrizeFor(r.id)).OrderByDescending(p => p).Take(1).First() * TrackRecords.PaidBoards;
            Check(all.money - money <= top && all.recResults.Count(r => r.prize > 0) == TrackRecords.PaidBoards && all.recResults.Count(r => r.place == 1) == TrackPars.All.Length * TrackRecords.Classes,
                  "holding every board there is pays the best five", MenuKit.Money(all.money - money) + " for " + all.recResults.Count + " boards");
            Check(all.streetRep - rep <= TrackRecords.PaidBoards * TrackRecords.MonthRep + 0.01f, "and the rep of five");
            Duty.lastNotice = null;
        }

        /// <summary>The boards are said once in a career, and a month without a run is a line in the diary.</summary>
        static void TestRecordTold()
        {
            Line("track records - the player is told once:");
            int first = TrackRecords.LastDay(TrackRecords.MonthKey(RecJune)) + 1;
            int Told(LifeState l) => l.mail.Count(x => x.subject.StartsWith("TRACK TIMES:"));
            var s = RecCareer(RecJune);
            RecDays(s, RecJune + 3);
            Check(Told(s) == 0, "nothing before his first race in the first month");
            s.lastAnyRaceDay = s.day;
            RecDays(s, s.day + 1);
            Check(Told(s) == 1 && s.mail[s.mail.Count - 1].body.Contains("SOLO RUN FOR A TIME"), "the morning after his first race there is the letter", s.mail[s.mail.Count - 1].subject);
            int lines = s.calendarLog.Count;
            RecDays(s, first + 62);
            Check(Told(s) == 1 && s.mail.Count == 1 && s.calendarLog.Count == lines && !TrackRecords.ResultWaiting(s), "and never again: two more 1sts say nothing to somebody who has not run");
            // the calendar: the 1st says what the boards he leads would pay
            var led = RecCareer(RecJune + 14);
            Check(TrackRecords.CalendarNote(led, first) == null, "the calendar's 1st says nothing with no board led");
            TrackRecords.Submit(led, RecT, 0, RecRun(led.day, TrackRecords.Board(led, RecT, 0)[0].ms - 40), true, null);
            Check((TrackRecords.CalendarNote(led, first) ?? "").Contains(MenuKit.Money(TrackRecords.PrizeFor(RecT))) && TrackRecords.CalendarNote(led, first - 1) == null &&
                  TrackRecords.CalendarNote(led, first + 30) == null, "and on the next 1st only, what a led board pays", TrackRecords.CalendarNote(led, first));
            var idle = RecCareer(RecJune);
            RecDays(idle, first);
            Check(Told(idle) == 1, "with no race at all it comes on the first 1st");
            var ran = RecCareer(RecJune);
            ran.lastAnyRaceDay = ran.day;
            TrackRecords.Submit(ran, RecT, 0, RecRun(ran.day, TrackRecords.SeedRecord(RecT, 0).ms + 60000), true, null);
            RecDays(ran, first);
            Check(!ran.mail.Any(x => x.body.Contains("SOLO RUN FOR A TIME")), "somebody who has a time needs no letter");
            int mail = ran.mail.Count, log = ran.calendarLog.Count;
            ran.recResultsSeen = true;
            RecDays(ran, TrackRecords.LastDay(TrackRecords.MonthKey(ran.day)) + 1);
            Check(ran.mail.Count == mail && ran.calendarLog.Count == log + 1 && !TrackRecords.ResultWaiting(ran), "his next month without a run is one line in the diary",
                  ran.calendarLog[ran.calendarLog.Count - 1]);
            Duty.lastNotice = null;
        }

        /// <summary>What the finish sheet says is what the board at home says.</summary>
        static void TestRecordVerdict()
        {
            Line("track records - the finish sheet and the board agree:");
            var bad = new List<string>();
            int n = 0;
            foreach (var r in TrackPars.All)
                for (int c = 0; c < TrackRecords.Classes; c++)
                {
                    var s = RecCareer(RecJune + 20);
                    int rec = TrackRecords.SeedRecord(r.id, c).ms;
                    // slow, slower, up the board, past the record and past his own
                    foreach (int ms in new[] { (int)(rec * 1.2), (int)(rec * 1.3), (int)(rec * 1.045), (int)(rec * 1.02), rec - 40, rec - 20, rec - 90 })
                    {
                        string said = TrackRecords.Verdict(s, r.id, c, ms);
                        var o = TrackRecords.Submit(s, r.id, c, RecRun(s.day, ms), true, null);
                        string want = o.record ? "TRACK RECORD" : o.bettered ? "YOUR RECORD, FASTER" : o.monthBest ? TrackRecords.Ordinal(o.place).ToUpperInvariant() + " THIS MONTH" : "NOT YOUR BEST THIS MONTH";
                        n++;
                        if (said != want && bad.Count < 4) bad.Add(r.id + "|" + c + " " + ms + ": " + said + " / " + want);
                    }
                }
            Check(bad.Count == 0, n + " runs: the same place on the road and at home", string.Join("; ", bad));
            Check(TrackRecords.Verdict(null, RecT, 0, 100000) == "" && TrackRecords.Verdict(RecCareer(RecJune), RecT, 0, 0) == "", "no career or no time says nothing");
        }

        static void TestRecordMigration()
        {
            Line("track records - the v35 save step:");
            var old = new LifeState { day = RecJune + 40, saveVersion = 34 };
            old.recBoards = null; old.recResults = null;
            LifeSimManager.MigrateToTrackRecords(old);
            Check(old.saveVersion == 35 && old.recBoards != null && old.recBoards.Count == 0 && old.recMonth == TrackRecords.MonthKey(old.day) && old.recDay == old.day && !TrackRecords.ResultWaiting(old),
                  "an old career gets empty boards, and its month begins the day it is found");
            int run = TrackRecords.SeedRecord(RecT, 2).ms + 50000;
            TrackRecords.Submit(old, RecT, 2, RecRun(old.day, run), true, null);
            old.saveVersion = 34;
            LifeSimManager.MigrateToTrackRecords(old);
            Check(old.recBoards.Count == 1 && old.recBoards[0].best.ms == run, "a second run of the step keeps what is there");
            LifeSimManager.MigrateToTrackRecords(null);
            // the three classes of v35 (PC138 to PC142) are in his save as numbers: 2 was OPEN, and is OPEN
            var v35 = new LifeState { saveVersion = 35, day = old.day, recMonth = old.recMonth, recDay = old.day };
            v35.recBoards.Add(new TrackBoard { key = RecT + "|2", month = old.recMonth, best = new RecTime { ms = 100000, day = old.day }, all = new RecTime { ms = 99000, day = old.day } });
            Check(TrackRecords.ClassNames[TrackRecords.ClassIn(v35.recBoards[0].key)] == "OPEN" && TrackRecords.Record(v35, RecT, TrackRecords.Open).ms == 99000 &&
                  TrackRecords.Record(v35, RecT, TrackRecords.Super).ms == TrackRecords.SeedRecord(RecT, TrackRecords.Super).ms &&
                  TrackRecords.ClassOf(4f) == TrackRecords.Open && TrackRecords.ClassIn(TrackRecords.Key(RecT, TrackRecords.ClassOf(4f))) == 2,
                  "an OPEN time from a v35 save is still OPEN, and SUPER starts empty", TrackRecords.ClassNames[2]);
            int pay = v35.money;
            v35.recBoards[0].bonusPaid = true;
            v35.recBoards[0].all.ms = TrackRecords.SeedRecord(RecT, TrackRecords.Open).ms + 4000;   // his record from before the rivals got quicker
            bool lost = !TrackRecords.Record(v35, RecT, TrackRecords.Open).player;
            var again = TrackRecords.Submit(v35, RecT, TrackRecords.Open, RecRun(old.day, TrackRecords.SeedRecord(RecT, TrackRecords.Open).ms - 100), true, null);
            Check(lost && again.record && v35.money == pay + TrackRecords.BonusFor(RecT), "a record a quicker rival took over in a new version pays again when he takes it back", MenuKit.Money(v35.money - pay));
            Check(TrackRecords.ClassOrder.Length == TrackRecords.Classes && TrackRecords.ClassOrder.Distinct().Count() == TrackRecords.Classes && TrackRecords.ClassOrder[3] == TrackRecords.Open,
                  "every class has its tab, OPEN last");
            Check(new LifeState().saveVersion >= 35, "a new career is born at the current version");
            // on the last day of a month, before the first tick
            var late = new LifeState { day = TrackRecords.LastDay(TrackRecords.MonthKey(RecJune)) };
            int lead = TrackRecords.Board(late, RecT, 0)[0].ms;
            TrackRecords.Submit(late, RecT, 0, RecRun(late.day, lead - 5), true, null);
            int money = late.money;
            late.day++;
            TrackRecords.Tick(late);
            Check(late.money == money + TrackRecords.PrizeFor(RecT), "a first run on the last of the month is still settled");
            Duty.lastNotice = null;
        }

        static void TestRecordRun()
        {
            Line("track records - a clean run, the clock on the page:");
            float a = 0f;
            for (int i = 0; i < 2000; i++) a = SoloRun.Missing(a, 1.12f, 1f);   // a whole course on the inside of the road
            Check(a < SoloRun.ShortcutM, "a racing line 12 % shorter than the middle of the road is clean over 2 km", a.ToString("0.0") + " m missing");
            a = 0f;
            for (int i = 0; i < 25; i++) a = SoloRun.Missing(a, 2f, 1f);        // the inside of a hairpin, 25 m
            Check(a < SoloRun.ShortcutM, "a hairpin's apex is clean", a.ToString("0.0") + " m");
            for (int i = 0; i < 20; i++) a = SoloRun.Missing(a, 9f, 1f);        // 180 m of road for 20 m of grass
            Check(a > SoloRun.ShortcutM, "from one leg of a switchback to the next is not", a.ToString("0.0") + " m");
            Check(!SoloRun.IsCrash(35.8f * Mathf.Sin(4f * Mathf.Deg2Rad)) && SoloRun.IsCrash(35.8f * Mathf.Sin(9f * Mathf.Deg2Rad)) && SoloRun.IsCrash(12f) && !SoloRun.IsCrash(1.5f),
                  "a rail rubbed at 80 mph is no crash, one driven into is, a tap is not");
            Check(SoloRun.RoadMark("DRY") == "" && SoloRun.RoadMark("DAMP") == "" && SoloRun.RoadMark("WET") == "WET" && SoloRun.RoadMark("SNOW") == "SNOW", "only a road that costs grip is marked");
            Check(TrackRecords.Clock(161204) == "2:41.20" && TrackRecords.Clock(59999) == "0:59.99" && TrackRecords.Clock(0) == "-:--.--" && TrackRecords.Gap(-840) == "0.84" && TrackRecords.Gap(62100) == "1:02.10",
                  "2:41.20, 0:59.99, a gap of 0.84", TrackRecords.Clock(161204) + " " + TrackRecords.Clock(59999) + " " + TrackRecords.Gap(-840));
            Check(TrackRecords.TrackOf("CltC1|2") == "CltC1" && TrackRecords.ClassIn("CltC1|2") == 2, "a board's key reads back");
        }

        // ================= what needs the engine =================

        static void RunTrackRecordTests()
        {
            RunTrackRecordRules();
            Guard(nameof(TestRecordVenues), TestRecordVenues);
            Guard(nameof(TestRecordApply), TestRecordApply);
            Guard(nameof(TestRecordMonthOnDisk), TestRecordMonthOnDisk);
            Guard(nameof(TestRecordReverse), TestRecordReverse);
            Guard(nameof(TestRecordNames), TestRecordNames);
            RaceHandoff.ClearAll();
            Duty.lastNotice = null;
        }

        static void TestRecordVenues()
        {
            Line("track records - every track the career can race has a board:");
            var missing = new List<string>();
            var length = new List<string>();
            foreach (var t in Enumerable.Range(0, TrackCatalog.Count).Select(TrackCatalog.At))
            {
                if (t == null || t.IsRoam || !TrackCatalog.Offered(t)) continue;
                if (!TrackRecords.HasBoard(t.id)) { missing.Add(t.id); continue; }
                float m = t.RaceMeters;
                if (m > 100f && Mathf.Abs(TrackRecords.Meters(t.id) / m - 1f) > 0.06f) length.Add(t.id + " " + TrackRecords.Meters(t.id) + " m, the catalog " + m.ToString("0"));
            }
            Check(missing.Count == 0, "no track without one (run tools/bake_track_pars.py after a new track)", string.Join(", ", missing));
            Check(length.Count == 0, "the times are for the length the catalog races (within 6 %)", string.Join(", ", length.Take(6)));
            var rows = TrackPars.All.Where(r => !TrackCatalog.TryIndexOf(r.id, out _)).Select(r => r.id).ToList();
            Check(rows.Count == 0, "and no board for a track that is not there", string.Join(", ", rows));
            var cars = new List<string>();
            foreach (var d in TrackPars.Drivers)
            {
                var rival = Blacklist.Rivals.FirstOrDefault(r => r.alias == d.alias);
                if (rival == null) continue;   // (RHONDA and STEFAN are the clubs')
                var spec = Blacklist.ResolveCar(rival);
                if (spec == null || spec.id != d.car) cars.Add(d.alias + " drives " + (spec != null ? spec.id : "nothing") + ", his times are a " + d.car + "'s");
            }
            Check(cars.Count == 0, "a blacklist rival's times are his own car's", string.Join(", ", cars));
        }

        /// <summary>A solo run through the real apply-back, block, quit and month.</summary>
        static void TestRecordApply()
        {
            Line("track records - through the race's apply-back:");
            var spec = FirstSpec(c => c.id == "honda_civic_type_r__ek___98");
            var s = EvCareer(spec);
            s.day = RecJune + 14;
            s.slotIndex = 0;
            TrackRecords.Tick(s);
            TrackCatalog.TryIndexOf(RecT, out int venue);
            string Run(int ms, bool clean, string why = null)
            {
                RaceHandoff.ClearAll();
                RaceHandoff.FromLifeSim = true;
                RaceHandoff.CarId = s.activeCar;
                RaceHandoff.TrackIndex = venue;
                RaceHandoff.Solo = RaceHandoff.RecordRun = true;
                RaceHandoff.RunClass = TrackRecords.ClassOf(s.ActiveCar);
                RaceHandoff.RunClean = clean;
                RaceHandoff.RunWhy = why;
                RaceHandoff.FinishPos = RaceHandoff.FieldSize = 1;
                RaceHandoff.RaceTimeSeconds = ms / 1000f;
                RaceHandoff.ResultReady = true;
                string sum = LifeRules.ApplyRaceResult(s);
                RaceHandoff.ClearAll();
                return sum;
            }
            int cls = TrackRecords.ClassOf(s.ActiveCar);
            int lead = TrackRecords.Board(s, RecT, cls)[0].ms, money = s.money, races = s.streetRacesTotal, slot = s.slotIndex, raceDay = s.lastRaceDay;
            string said = Run(lead - 20, true);
            Check(TrackRecords.Last != null && TrackRecords.Last.place == 1 && Math.Abs(TrackRecords.Last.ms - (lead - 20)) <= 1, "the time is on the board", said);
            Check(s.money == money && s.streetRacesTotal == races && s.lastRaceDay == raceDay, "no purse, no race counted, the day's purse race still to come");
            Check(s.slotIndex == slot + 1 || s.day == RecJune + 15, "and it cost its block");
            foreach (var why in new[] { "PUT BACK ON THE ROAD", "CRASHED", "PART OF THE ROAD WAS LEFT OUT", null })
            {
                money = s.money;
                float rep = s.streetRep;
                said = Run(lead - 2000, false, why);
                Check(!TrackRecords.Last.clean && TrackRecords.Mine(s, RecT, cls).best.ms >= lead - 21 && TrackRecords.Mine(s, RecT, cls).all.ms >= lead - 21 &&
                      TrackRecords.Board(s, RecT, cls)[0].ms >= lead - 21 && s.money == money && s.streetRep == rep && said.Contains("does not count"),
                      "not counted, not paid: " + (why ?? "no reason given"), said);
            }

            string json = JsonUtility.ToJson(s);
            var back = JsonUtility.FromJson<LifeState>(json);
            Check(back.recBoards.Count == 1 && back.recBoards[0].best.ms == TrackRecords.Mine(s, RecT, cls).best.ms && back.recBoards[0].key == TrackRecords.Key(RecT, cls) && back.recMonth == s.recMonth, "the boards survive the save");
            var v34 = JsonUtility.FromJson<LifeState>("{\"saveVersion\":34,\"day\":" + (RecJune + 3) + "}");
            v34.cars = new List<OwnedCar>();
            LifeSimManager.Migrate(v34);
            Check(v34.saveVersion == new LifeState().saveVersion && v34.recBoards != null && v34.recMonth == TrackRecords.MonthKey(v34.day), "a v34 save loads and its month begins");

            // the real clock over a month's end
            int month = TrackRecords.MonthKey(s.day), guard = 0;
            TrackRecords.Submit(s, RecT, cls, RecRun(s.day, TrackRecords.Mine(s, RecT, cls).best.ms - 9000), true, null);   // (well clear of every rival: this board is his)
            int held = TrackRecords.Standing(s, month, TrackRecords.LastDay(month)).Sum(r => r.prize);
            while (TrackRecords.MonthKey(s.day) == month && guard++ < 400) LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
            Check(TrackRecords.ResultWaiting(s) && held == TrackRecords.PrizeFor(RecT) && s.recResults.Sum(r => r.prize) == held && s.calendarLog.Any(l => l.Contains("track times")), "the calendar itself settles the month", MenuKit.Money(held));
            bool on = TrackRecords.On;
            TrackRecords.On = false;
            Check(!TrackRecords.ResultWaiting(s), "PSX_RECORDS=0 shows nothing");
            TrackRecords.On = on;
        }

        /// <summary>A month's end over the save on disk: loaded before it, slept past, loaded again after it, and one with no run.</summary>
        static void TestRecordMonthOnDisk()
        {
            Line("track records - the month's end pays once, whatever happens to the save:");
            LifeSimManager.UseScratchSave("selftest.records");   // never on the player's own key
            try
            {
                LifeSimManager.StartNewGame("Records Check", 24, LifeRules.DefaultJobIndex);
                LifeState S() => LifeSimManager.State;
                var s = S();
                s.money = 5000;
                s.day = RecJune + 20;
                TrackRecords.Tick(s);
                int cls = 0, lead = TrackRecords.ToBeat(s, RecT, cls, out _).ms, prize = TrackRecords.PrizeFor(RecT);
                TrackRecords.Submit(s, RecT, cls, RecRun(s.day, lead - 500), true, null);
                LifeSimManager.Save();
                LifeSimManager.Reload();
                Check(!ReferenceEquals(S(), s) && TrackRecords.Mine(S(), RecT, cls) != null, "saved and loaded with the time on the board");
                s = S();
                int July = TrackRecords.MonthKey(s.day) + 1;
                int letters = 0, results = 0, guard = 0, nights = 0;
                // sleeping: the days pass by the game's own rollover, with a load after every one
                while (TrackRecords.MonthKey(S().day) < July + 1 && guard++ < 400)
                {
                    int day = S().day;
                    var had = new HashSet<string>(S().mail.Select(m => m.day + m.subject));
                    S().health = 100f;
                    LifeRules.Sleep(S());
                    letters += S().mail.Count(m => m.subject.Contains("TRACK TIMES") && !had.Contains(m.day + m.subject));
                    if (TrackRecords.ResultWaiting(S())) { results++; S().recResultsSeen = true; }
                    if (S().day == day) continue;
                    nights++;
                    LifeSimManager.Save();
                    LifeSimManager.Reload();
                }
                Check(letters == 1 && results == 1 && nights > 35, "six weeks slept through, a load every morning: one result, one letter", letters + " letter, " + results + " result in " + nights + " nights");
                Check(S().recResults.Count == 1 && S().recResults[0].prize == prize && S().recResults[0].place == 1, "and it was the held board's", MenuKit.Money(prize));

                // the pay itself, with nothing else moving the money
                s = S();
                s.recResults.Clear(); s.recResultsSeen = true;
                TrackRecords.Submit(s, RecT, cls, RecRun(s.day, lead - 900), true, null);
                int month = TrackRecords.MonthKey(s.day), m0 = s.money;
                s.day = TrackRecords.FirstDay(month + 1);
                TrackRecords.Tick(s);
                int once = s.money - m0;
                LifeSimManager.Save(); LifeSimManager.Reload(); s = S();
                TrackRecords.Tick(s); TrackRecords.Tick(s);
                s.day += 3; TrackRecords.Tick(s);
                Check(once == prize && s.money == m0 + prize, "paid once, and a load and more days pay nothing more", MenuKit.Money(once));

                // a month with no run at all
                s.recBoards.Clear(); s.recResults.Clear(); s.recResultsSeen = true;
                m0 = s.money; int mail0 = s.mail.Count; float rep0 = s.streetRep;
                s.day = TrackRecords.FirstDay(TrackRecords.MonthKey(s.day) + 1);
                TrackRecords.Tick(s);
                Check(s.money == m0 && s.mail.Count == mail0 && s.streetRep == rep0 && !TrackRecords.ResultWaiting(s), "a month without a run: no money, no letter, no page");

                // an older save as it stands on a disk: none of the new fields in it
                string json = System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(s), "\"rec(Boards|Results)\":\\[[^\\]]*\\],?|\"rec(Month|Day|ResultsMonth)\":-?\\d+,?|\"recResultsSeen\":(true|false),?", "")
                                  .Replace(",}", "}").Replace("\"saveVersion\":" + s.saveVersion, "\"saveVersion\":34");
                var old = JsonUtility.FromJson<LifeState>(json);
                Check(!json.Contains("recBoards") && old != null && old.day == s.day && old.cars.Count == s.cars.Count, "an old save without the fields reads", old != null ? "v" + old.saveVersion : "null");
                LifeSimManager.Migrate(old);
                TrackRecords.Tick(old);
                Check(old.saveVersion == new LifeState().saveVersion && old.recBoards.Count == 0 && !TrackRecords.ResultWaiting(old) && old.money == s.money, "comes up to date, with empty boards and nothing paid", "v" + old.saveVersion);
                var ran = TrackRecords.Submit(old, RecT, cls, RecRun(old.day, lead + 9000), true, null);
                Check(ran.clean && ran.place > 0 && old.recBoards.Count == 1, "and its first run goes on the board");
            }
            finally { LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
        }

        /// <summary>The same road the other way is another board; neither touches the other.</summary>
        static void TestRecordReverse()
        {
            Line("track records - both ways along the same road:");
            var pairs = TrackPars.All.Where(r => TrackPars.All.Any(q => q.id == r.id + "Rev")).Select(r => r.id).ToList();
            var s = RecCareer(RecJune + 14);
            var bad = new List<string>();
            foreach (var id in pairs)
            {
                int a = TrackRecords.Record(s, id, 1).ms, b = TrackRecords.Record(s, id + "Rev", 1).ms;
                TrackRecords.Submit(s, id, 1, RecRun(s.day, a - 1000), true, null);
                TrackRecords.Submit(s, id + "Rev", 1, RecRun(s.day, b - 2000), true, null);
                TrackRecords.Submit(s, id, 1, RecRun(s.day, a + 5000), true, null);
                if (TrackRecords.Mine(s, id, 1).best.ms != a - 1000 || TrackRecords.Mine(s, id + "Rev", 1).best.ms != b - 2000 ||
                    TrackRecords.Record(s, id, 1).ms != a - 1000 || TrackRecords.Record(s, id + "Rev", 1).ms != b - 2000) bad.Add(id);
            }
            Check(pairs.Count >= 10 && bad.Count == 0 && s.recBoards.Count == pairs.Count * 2, "a time each way on " + pairs.Count + " roads: two boards each, both kept, a slower run loses nothing", string.Join(", ", bad));
            var names = pairs.Select(id => TrackRecords.TrackName(TrackRecords.Key(id, 0)) == TrackRecords.TrackName(TrackRecords.Key(id + "Rev", 0)) ? id : null).Where(x => x != null).ToList();
            Check(names.Count == 0, "and they are told apart by name", string.Join(", ", names));
        }

        /// <summary>What this adds to the screen carries no maker's name; the cars are the catalog's and follow it.</summary>
        static void TestRecordNames()
        {
            Line("track records - the names on the boards:");
            var makers = new HashSet<string>(CarCatalog.All.Select(c => c.name.Split(' ')[0].ToUpperInvariant()).Where(w => w.Length > 2));
            var words = TrackPars.Drivers.Select(d => d.alias).Concat(TrackRecords.ClassNames).Concat(TrackPars.All.Select(r => TrackRecords.TrackName(r.id + "|0")));
            var hits = words.Where(w => w.ToUpperInvariant().Split(' ').Any(makers.Contains)).ToList();
            Check(makers.Count > 20 && hits.Count == 0, "no driver, class or track is named after a maker (" + makers.Count + " makers)", string.Join(", ", hits));
            var spec = CarCatalog.Get(TrackPars.Drivers[0].car);
            string was = spec.name;
            var s = RecCareer(RecJune + 14);
            TrackRecords.Submit(s, RecT, 0, RecRun(s.day, 100000, spec.id), true, null);
            spec.name = "Renamed Coupe `98";
            try
            {
                string row = TrackRecords.Board(s, RecT, 0)[0].car;
                Check(row == spec.name && TrackRecords.CarLabel(spec.id) == spec.name, "a car renamed in the catalog is renamed on the boards, old times too", row);
            }
            finally { spec.name = was; }
            Check(TrackRecords.CarLabel("a_car_that_left__99") == "" && TrackRecords.CarLabel("Test Car") == "Test Car", "a car no longer in the catalog shows no id");
            // (every year is written 199X: a record's date must not read as one still to come)
            string old = TrackRecords.DateWord(-100, RecJune), mine = TrackRecords.DateWord(RecJune, RecJune + 3), later = TrackRecords.DateWord(RecJune, RecJune + 365), two = TrackRecords.DateWord(-100, RecJune + 365);
            Check(old.EndsWith(" LAST YEAR") && mine == LifeRules.LogDate(RecJune) && later == mine + " LAST YEAR" && two.EndsWith(", 2 YEARS AGO"), "a record's date says which year it was", old + " / " + mine + " / " + later + " / " + two);
        }
    }
}
