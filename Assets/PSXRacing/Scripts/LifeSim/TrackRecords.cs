using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>One time on a board (0 ms = none).</summary>
    [Serializable]
    public class RecTime
    {
        public int ms;
        /// <summary>The clock at a quarter, half and three quarters of the distance, ms.</summary>
        public int s1, s2, s3;
        public int day;
        /// <summary>The catalog id, never the name: a car renamed later is renamed on the boards too (TrackRecords.CarLabel).</summary>
        public string car = "";
        /// <summary>Power as built, for the line under the time.</summary>
        public int hp;
        /// <summary>"" on a dry road, else WET / SNOW / ICE...: shown beside the time.</summary>
        public string road = "";
        public bool Has => ms > 0;
        public int[] Splits => new[] { s1, s2, s3 };
    }

    /// <summary>What the PLAYER has done on one track in one class. The rivals' times are never saved: they
    /// come out of the month and the track (<see cref="TrackRecords.Posts"/>).</summary>
    [Serializable]
    public class TrackBoard
    {
        /// <summary>"trackId|class" - the id, never an index (the catalog grows).</summary>
        public string key = "";
        /// <summary>The month <see cref="best"/> belongs to (<see cref="TrackRecords.MonthKey"/>).</summary>
        public int month;
        public RecTime best = new RecTime();
        /// <summary>The player's fastest ever here; the track record when it is under the rival's.</summary>
        public RecTime all = new RecTime();
        /// <summary>The record's one-time bonus has been paid.</summary>
        public bool bonusPaid;
    }

    /// <summary>One line of a month's result.</summary>
    [Serializable]
    public class BoardResult
    {
        public string key = "";
        public int place, ms, prize;
        /// <summary>The nearest other driver: behind a winner, or the winner himself.</summary>
        public string other = "";
        public int otherMs;
        public string car = "";
    }

    /// <summary>
    /// TRACK RECORDS (v35, owner 2026-12-23: "racers can run a track solo for a fast time. Maybe once a month, the
    /// fastest time for each track gets a reward ... There can also be an All-Time record for each track").
    ///
    /// A SOLO RUN is one car on the road: no rivals, no traffic, the race's own distance from a standing start. It costs
    /// what any drive costs (a block, fuel, tires, wear, damage) and pays nothing by itself. Its time goes on two boards:
    ///   * THE MONTH: every track has a board per class; the named rivals post on their own days, and on the 1st the
    ///     holder is paid and the board starts empty;
    ///   * THE TRACK RECORD: a rival's from before the career began, until it is beaten; then the player's, with his car
    ///     and the date, and nobody takes it back.
    ///
    /// FOUR CLASSES by pounds per horsepower AS BUILT, because one open board would only ever ask for the most
    /// powerful car. Tires, brakes, suspension and gearing do not move a car's class, power and weight do: so a car is
    /// tuned FOR the track inside its class.
    ///
    /// Everything here is arithmetic on the save (no scene, no clock of the machine, no UnityEngine.Random), so it is
    /// tested outside the game too. The rivals' times come from TrackPars (tools/bake_track_pars.py).
    /// </summary>
    public static class TrackRecords
    {
        /// <summary>PSX_RECORDS=0: no boards, no solo run; the save's records keep.</summary>
        public static bool On = Environment.GetEnvironmentVariable("PSX_RECORDS") != "0";

        // ================= classes =================
        /// <summary>THE NUMBERS ARE IN THE SAVE ("trackId|2"): never renumber, a new class goes on the end. OPEN has been 2 since
        /// v35, so SUPER, which came later, is 3; on the screen they stand in <see cref="ClassOrder"/>.</summary>
        public const int Street = 0, Sport = 1, Open = 2, Super = 3, Classes = 4;
        /// <summary>The classes from the slowest to the quickest: the tabs, and anything else that lists them.</summary>
        public static readonly int[] ClassOrder = { Street, Sport, Super, Open };
        public static readonly string[] ClassNames = { "STREET", "SPORT", "OPEN", "SUPER" };
        /// <summary>Pounds per horsepower: this much and over is STREET, then SPORT, then SUPER down to the last of them;
        /// under that, and every race car, is OPEN. The same numbers are in tools/bake_track_pars.py. (Until
        /// 12-25 OPEN was everything under 9: a fully built car at 3 to 5 lb/hp ran 8 to 19 % under its rivals. A time
        /// from then stays on the OPEN board, whatever its car: nothing in a save is renamed.)</summary>
        public const float StreetLbPerHp = 13f, SportLbPerHp = 9f, SuperLbPerHp = 6f;
        public static readonly string[] ClassRules = { "13 LB PER HP AND UP", "9 TO 13 LB PER HP", "UNDER 6 LB PER HP", "6 TO 9 LB PER HP" };
        /// <summary>The same for a narrow button.</summary>
        public static readonly string[] ClassRulesShort = { "13+ LB/HP", "9-13 LB/HP", "UNDER 6", "6-9 LB/HP" };
        /// <summary>A blower is not in the car's quoted power (it adds 30 % low down, 15 % at the top).</summary>
        const float BlowerHp = 1.15f;

        public static float LbPerHp(int hp, int kg) => hp > 0 ? kg * 2.20462f / hp : 99f;
        public static int ClassOf(float lbPerHp) => lbPerHp >= StreetLbPerHp ? Street : lbPerHp >= SportLbPerHp ? Sport : lbPerHp >= SuperLbPerHp ? Super : Open;

        public static int HpOf(OwnedCar car, CarSpec spec)
        {
            if (spec == null) return 0;
            int hp = CarSpec.ToHp(Upgrades.EffectiveHp(car, spec));
            return car != null && car.supercharged && !car.turbo && !spec.IsBuiltToTune ? Mathf.RoundToInt(hp * BlowerHp) : hp;
        }

        public static float LbPerHp(OwnedCar car, CarSpec spec) => LbPerHp(HpOf(car, spec), Upgrades.EffectiveKg(car, spec));

        /// <summary>The board this car runs for, as it stands today.</summary>
        public static int ClassOf(OwnedCar car, CarSpec spec) =>
            spec == null ? Street : spec.IsRaceCar ? Open : ClassOf(LbPerHp(car, spec));

        public static int ClassOf(OwnedCar car) => ClassOf(car, car != null ? CarCatalog.Get(car.specId) : null);

        // ================= keys, months, clocks =================
        public static string Key(string trackId, int cls) => trackId + "|" + cls;
        public static string TrackOf(string key) { int i = (key ?? "").LastIndexOf('|'); return i > 0 ? key.Substring(0, i) : key; }
        public static int ClassIn(string key)
        {
            int i = (key ?? "").LastIndexOf('|');
            return i > 0 && int.TryParse(key.Substring(i + 1), out int c) ? Mathf.Clamp(c, 0, Classes - 1) : 0;
        }

        /// <summary>Months counted from year 0, so next month is always + 1.</summary>
        public static int MonthKey(int day) { var d = LifeRules.DateOf(day); return d.Year * 12 + d.Month - 1; }
        static DateTime FirstOf(int month) => new DateTime(month / 12, month % 12 + 1, 1);
        public static int FirstDay(int month) => LifeRules.DayNumber(FirstOf(month));
        public static int LastDay(int month) => FirstDay(month + 1) - 1;
        public static string MonthName(int month) => LifeRules.MonthNames[month % 12];
        /// <summary>Days still to run on, today included.</summary>
        public static int DaysLeft(int day) => LastDay(MonthKey(day)) - day + 1;

        /// <summary>2:41.20 - hundredths, cut and not rounded, as a stopwatch reads.</summary>
        public static string Clock(int ms)
        {
            if (ms <= 0) return "-:--.--";
            int c = ms / 10;
            return (c / 6000) + ":" + (c / 100 % 60).ToString("00") + "." + (c % 100).ToString("00");
        }

        /// <summary>0.84 or 1:02.10, always positive.</summary>
        public static string Gap(int ms)
        {
            int c = Math.Abs(ms) / 10;
            return c < 6000 ? (c / 100) + "." + (c % 100).ToString("00") : Clock(Math.Abs(ms));
        }

        // ================= the rivals =================
        static Dictionary<string, TrackPars.Row> rows;
        public static bool HasBoard(string trackId) => TryRow(trackId, out _);
        static bool TryRow(string trackId, out TrackPars.Row row)
        {
            if (rows == null)
            {
                rows = new Dictionary<string, TrackPars.Row>();
                foreach (var r in TrackPars.All) rows[r.id] = r;
            }
            return rows.TryGetValue(trackId ?? "", out row);
        }

        public static int Meters(string trackId) => TryRow(trackId, out var r) ? r.meters : 0;

        /// <summary>What this rival's car does here with nothing gone wrong, ms.</summary>
        public static int PaceMs(string trackId, int rival) => TryRow(trackId, out var r) ? r.tenths[rival] * 100 : 0;

        /// <summary>One line on a board.</summary>
        public class Row
        {
            public bool player;
            public string name, car, road = "";
            public int ms, day;
            public int[] splits;
        }

        /// <summary>FNV-1a: the same on every machine and in every build (string.GetHashCode is neither).</summary>
        static int Seed(string s)
        {
            uint h = 2166136261u;
            foreach (char c in s) { h ^= c; h *= 16777619u; }
            return (int)(h & 0x7fffffff);
        }

        static int[] SplitsAt(TrackPars.Row r, int cls, int ms)
        {
            var o = new int[3];
            for (int i = 0; i < 3; i++) o[i] = (int)((long)ms * r.splits[cls * 3 + i] / 1000);
            return o;
        }

        static string CarName(int rival) => CarLabel(TrackPars.Drivers[rival].car);

        /// <summary>What a board calls a car: the catalog's name for its id today; words that are no id stay as they are.</summary>
        public static string CarLabel(string car)
        {
            if (string.IsNullOrEmpty(car)) return "";
            var spec = CarCatalog.Get(car);
            return spec != null ? spec.name : car.IndexOf('_') >= 0 ? "" : car;
        }

        // How far a rival's posted time stands over his car's best here (share of the time): an early one, set in the
        // first days, and a better one later in the month.
        const double EarlyOver = 0.030, EarlySpread = 0.015, LateOver = 0.012, LateSpread = 0.020;
        const double Shows = 0.75, ComesBack = 0.80;
        /// <summary>Somebody this near the class's quickest car here runs every month: a strip is not left to the one car
        /// that cannot put its power down, a second and a half slower than last month's leader.</summary>
        const double NearBest = 1.04;
        const int EarlyFrom = 2, EarlyTo = 12, LateFrom = 13, LateTo = 27;

        /// <summary>
        /// Every time the rivals post on this board in this month, in the order they post them. Three of the class's
        /// four on average, two at least; the first by the 12th, most come back with a better one by the 27th. The last
        /// days are quiet: whoever holds the board then can be beaten only by the player.
        /// </summary>
        public static List<Row> Posts(string trackId, int cls, int month)
        {
            var list = new List<Row>();
            if (!TryRow(trackId, out var row)) return list;
            var rng = new System.Random(Seed(month + "|" + trackId + "|" + cls));
            int first = FirstDay(month);
            var who = new List<int>();
            for (int i = 0; i < TrackPars.Drivers.Length; i++) if (TrackPars.Drivers[i].cls == cls) who.Add(i);
            var luck = new double[who.Count];
            for (int i = 0; i < luck.Length; i++) luck[i] = rng.NextDouble();
            var order = new List<double>(luck);
            order.Sort();
            double cut = Math.Max(Shows, order.Count > 1 ? order[1] : 1.0);
            int quick = int.MaxValue, sure = -1;
            foreach (int i in who) quick = Math.Min(quick, PaceMs(trackId, i));
            for (int i = 0; i < who.Count; i++)
                if (PaceMs(trackId, who[i]) <= quick * NearBest && (sure < 0 || luck[i] < luck[sure])) sure = i;
            for (int i = 0; i < who.Count; i++)
            {
                // (the same draws whether he comes or not, so one rival's month never moves another's)
                int d1 = rng.Next(EarlyFrom, EarlyTo + 1), d2 = rng.Next(LateFrom, LateTo + 1);
                double a = EarlyOver + EarlySpread * rng.NextDouble(), b = LateOver + LateSpread * rng.NextDouble();
                bool back = rng.NextDouble() < ComesBack;
                int c1 = rng.Next(100), c2 = rng.Next(100);
                if (luck[i] > cut && i != sure) continue;
                int pace = PaceMs(trackId, who[i]);
                int early = (int)(pace * (1.0 + a)) + c1, late = (int)(pace * (1.0 + b)) + c2;
                void Post(int dom, int ms) =>
                    list.Add(new Row { name = TrackPars.Drivers[who[i]].alias, car = CarName(who[i]), ms = ms, day = first + dom - 1,
                                       splits = SplitsAt(row, cls, ms) });
                Post(d1, early);
                if (back && late < early) Post(d2, late);
            }
            list.Sort((x, y) => x.day != y.day ? x.day.CompareTo(y.day) : x.ms.CompareTo(y.ms));
            return list;
        }

        /// <summary>How far under the class's best car the standing track record is.</summary>
        const double RecordUnder = 0.985;

        /// <summary>The track record as the career finds it: the class's quickest rival here, on a day nobody
        /// matched since. Its date is a day of the year before the career began (day = -(day of that year)).</summary>
        public static Row SeedRecord(string trackId, int cls)
        {
            if (!TryRow(trackId, out var row)) return null;
            int best = -1;
            for (int i = 0; i < TrackPars.Drivers.Length; i++)
                if (TrackPars.Drivers[i].cls == cls && (best < 0 || row.tenths[i] < row.tenths[best])) best = i;
            var rng = new System.Random(Seed("record|" + trackId + "|" + cls));
            int ms = (int)(row.tenths[best] * 100 * RecordUnder) + rng.Next(100);
            return new Row { name = TrackPars.Drivers[best].alias, car = CarName(best), ms = ms, day = -rng.Next(60, 330),
                             splits = SplitsAt(row, cls, ms) };
        }

        /// <summary>When a record was set, seen from today: "APR 14", "APR 14 LAST YEAR", "APR 14, 2 YEARS AGO". (Every year
        /// is written 199X, so the date alone read as one still to come.) A seeded record's day is negative: the year before
        /// the career.</summary>
        public static string DateWord(int day, int today)
        {
            var d = day > 0 ? LifeRules.DateOf(day) : new DateTime(LifeRules.YearOf(1) - 1, 1, 1).AddDays(-day);
            int ago = LifeRules.YearOf(today) - d.Year;
            return LifeRules.MonthShort[d.Month - 1] + " " + d.Day + (ago <= 0 ? "" : ago == 1 ? " LAST YEAR" : ", " + ago + " YEARS AGO");
        }

        // ================= the boards =================
        static void Ensure(LifeState s)
        {
            if (s.recBoards == null) s.recBoards = new List<TrackBoard>();
            if (s.recResults == null) s.recResults = new List<BoardResult>();
        }

        public static TrackBoard Mine(LifeState s, string trackId, int cls)
        {
            if (s == null || s.recBoards == null) return null;
            string key = Key(trackId, cls);
            return s.recBoards.Find(b => b != null && b.key == key);
        }

        static Row PlayerRow(RecTime t) => new Row { player = true, name = "YOU", car = CarLabel(t.car), ms = t.ms, day = t.day, road = t.road ?? "", splits = t.Splits };

        /// <summary>The month's board as it stands on a day: each driver's best, fastest first. On a dead heat the
        /// one who set it first is ahead.</summary>
        public static List<Row> Board(LifeState s, string trackId, int cls, int month, int throughDay)
        {
            var list = new List<Row>();
            foreach (var p in Posts(trackId, cls, month))
            {
                if (p.day > throughDay) continue;
                int i = list.FindIndex(r => r.name == p.name);
                if (i < 0) list.Add(p);
                else if (p.ms < list[i].ms) list[i] = p;
            }
            var mine = Mine(s, trackId, cls);
            if (mine != null && mine.month == month && mine.best != null && mine.best.Has) list.Add(PlayerRow(mine.best));
            list.Sort((a, b) => a.ms != b.ms ? a.ms.CompareTo(b.ms) : a.day != b.day ? a.day.CompareTo(b.day) : a.player.CompareTo(b.player));
            return list;
        }

        public static List<Row> Board(LifeState s, string trackId, int cls) => Board(s, trackId, cls, MonthKey(s.day), s.day);

        /// <summary>The track record: the rival's, or the player's once it is under it.</summary>
        public static Row Record(LifeState s, string trackId, int cls)
        {
            var seed = SeedRecord(trackId, cls);
            var mine = Mine(s, trackId, cls);
            return seed != null && mine != null && mine.all != null && mine.all.Has && mine.all.ms < seed.ms ? PlayerRow(mine.all) : seed;
        }

        /// <summary>What a run now is up against: the month's leader; with the board empty or the player's own, the
        /// track record; and when that is his as well, his own best.</summary>
        public static Row ToBeat(LifeState s, string trackId, int cls, out string what)
        {
            var board = Board(s, trackId, cls);
            what = "THIS MONTH";
            if (board.Count > 0 && !board[0].player) return board[0];
            what = "TRACK RECORD";
            var rec = Record(s, trackId, cls);
            if (rec != null && rec.player) what = "YOUR RECORD";
            return rec;
        }

        // ================= money =================
        /// <summary>At the month's end only the player's best-paying boards pay, this many of them: there are
        /// 62 tracks and four classes, and the rest are for the name.</summary>
        public const int PaidBoards = 5;
        public const int MonthRep = 2, RecordRep = 3;

        /// <summary>What a month's board pays: by how long a SPORT car needs, and more for a road that never runs
        /// straight. A quarter mile $100, Chimney Rock $400, the long mountain roads $550 to $800.</summary>
        public static int PrizeFor(string trackId)
        {
            if (!TryRow(trackId, out var row)) return 0;
            int best = int.MaxValue;
            for (int i = 0; i < TrackPars.Drivers.Length; i++) if (TrackPars.Drivers[i].cls == Sport) best = Math.Min(best, row.tenths[i]);
            double twist = row.meters > 0 ? Math.Min(1.0, row.turnDeg / (row.meters / 1000.0) / 500.0) : 0.0;
            return 25 * (int)Math.Round((75.0 + 1.2 * best / 10.0 * (1.0 + 0.5 * twist)) / 25.0, MidpointRounding.AwayFromZero);
        }

        /// <summary>The bonus for taking a track record off a rival: half a month's prize, once per board and never
        /// for bettering one's own.</summary>
        public static int BonusFor(string trackId) => 25 * (int)Math.Round(PrizeFor(trackId) / 50.0, MidpointRounding.AwayFromZero);

        /// <summary>A board the player holds this month and what it would pay, best first; the ones past
        /// <see cref="PaidBoards"/> pay nothing.</summary>
        public static List<BoardResult> Standing(LifeState s, int month, int throughDay)
        {
            var list = new List<BoardResult>();
            if (s == null || s.recBoards == null) return list;
            foreach (var b in s.recBoards)
            {
                if (b == null || b.month != month || b.best == null || !b.best.Has) continue;
                string track = TrackOf(b.key);
                if (!HasBoard(track)) continue;
                var board = Board(s, track, ClassIn(b.key), month, throughDay);
                int at = board.FindIndex(r => r.player);
                var other = at > 0 ? board[0] : board.Count > 1 ? board[1] : null;
                list.Add(new BoardResult { key = b.key, place = at + 1, ms = b.best.ms, car = b.best.car, prize = at == 0 ? PrizeFor(track) : 0,
                                           other = other != null ? other.name : "", otherMs = other != null ? other.ms : 0 });
            }
            list.Sort((x, y) => x.prize != y.prize ? y.prize.CompareTo(x.prize) : x.place != y.place ? x.place.CompareTo(y.place) :
                                string.CompareOrdinal(x.key, y.key));
            for (int i = PaidBoards; i < list.Count; i++) list[i].prize = 0;
            return list;
        }

        // ================= a run =================
        /// <summary>What the last run did, for the page the player comes home to. Not saved.</summary>
        public class Outcome
        {
            public string key;
            public int ms, place, bonus, gapMs;
            public bool clean, first, monthBest, ownBest, record, bettered;
            /// <summary>Why it does not count.</summary>
            public string why = "";
            public string road = "";
            /// <summary>Who <see cref="gapMs"/> is to: the leader he is behind (over 0) or the next one down (under 0).</summary>
            public string other = "";
        }

        public static Outcome Last;

        /// <summary>
        /// A finished solo run goes on its boards. A run that was not clean is reported and counts for nothing. The
        /// record's bonus is paid here and now; the month's prize on the 1st.
        /// </summary>
        public static Outcome Submit(LifeState s, string trackId, int cls, RecTime run, bool clean, string why)
        {
            var o = new Outcome { key = Key(trackId, cls), ms = run.ms, clean = clean && run.ms > 0, why = why ?? "", road = run.road ?? "" };
            Last = o;
            if (s == null || !HasBoard(trackId) || !o.clean) return o;
            Ensure(s);
            int month = MonthKey(run.day);
            if (s.recMonth == 0) { s.recMonth = month; s.recDay = run.day; }
            var b = Mine(s, trackId, cls);
            if (b == null) { b = new TrackBoard { key = o.key }; s.recBoards.Add(b); }
            if (b.month != month || b.best == null || !b.best.Has) { b.month = month; b.best = new RecTime(); o.first = true; }
            var before = Record(s, trackId, cls);
            if (!b.best.Has || run.ms < b.best.ms) { o.monthBest = true; b.best = Copy(run); }
            if (b.all == null || !b.all.Has || run.ms < b.all.ms)
            {
                o.ownBest = true;
                b.all = Copy(run);
                if (run.ms < before.ms)
                {
                    if (before.player) o.bettered = true;
                    else
                    {
                        // from here on it is his, so this pays once - and once more only if a new version of the
                        // game brought a quicker rival, whose record it then was again
                        o.record = true;
                        b.bonusPaid = true;
                        o.bonus = BonusFor(trackId);
                        s.money += o.bonus;
                        s.streetRep = Mathf.Min(100f, s.streetRep + RecordRep);
                    }
                }
            }
            var board = Board(s, trackId, cls, month, run.day);
            int at = board.FindIndex(r => r.player);
            o.place = at + 1;
            var other = at > 0 ? board[0] : board.Count > 1 ? board[1] : null;
            if (other != null) { o.other = other.name; o.gapMs = board[at].ms - other.ms; }
            return o;
        }

        /// <summary>What a clean time of today would be on this board, in the words of the finish sheet. Read only:
        /// <see cref="Submit"/> puts it there once the car is home.</summary>
        public static string Verdict(LifeState s, string trackId, int cls, int ms)
        {
            if (s == null || ms <= 0 || !HasBoard(trackId)) return "";
            var rec = Record(s, trackId, cls);
            if (rec != null && ms < rec.ms) return rec.player ? "YOUR RECORD, FASTER" : "TRACK RECORD";
            int faster = 0;
            foreach (var r in Board(s, trackId, cls))
            {
                if (r.player) { if (r.ms <= ms) return "NOT YOUR BEST THIS MONTH"; }
                else if (r.ms <= ms) faster++;
            }
            return Ordinal(faster + 1).ToUpperInvariant() + " THIS MONTH";
        }

        static RecTime Copy(RecTime t) => new RecTime { ms = t.ms, s1 = t.s1, s2 = t.s2, s3 = t.s3, day = t.day, car = t.car, hp = t.hp, road = t.road };

        /// <summary>The finished run in the race's mailbox, onto the boards; the line the player reads on the way
        /// home. Called before the block is spent: a NIGHT run on the last of the month counts for that month.</summary>
        public static string Bank(LifeState s, OwnedCar car)
        {
            var t = TrackCatalog.At(RaceHandoff.TrackIndex);
            if (t == null) return "solo run";
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            var sp = RaceHandoff.RunSplits;
            var run = new RecTime
            {
                ms = Mathf.RoundToInt(RaceHandoff.RaceTimeSeconds * 1000f), day = s.day,
                s1 = sp != null && sp.Length > 0 ? sp[0] : 0, s2 = sp != null && sp.Length > 1 ? sp[1] : 0, s3 = sp != null && sp.Length > 2 ? sp[2] : 0,
                car = spec != null ? spec.id : car != null ? car.displayName : "", hp = HpOf(car, spec), road = RaceHandoff.RunRoad ?? "",
            };
            var o = Submit(s, t.id, RaceHandoff.RunClass, run, RaceHandoff.RunClean, RaceHandoff.RunWhy);
            string head = "solo run, " + t.name + " " + Clock(o.ms);
            if (!o.clean) return head + " - does not count: " + (o.why.Length > 0 ? o.why.ToLowerInvariant() : "no time");
            return head + (o.record ? " - TRACK RECORD" : o.place == 1 ? " - fastest this month" : " - " + Ordinal(o.place) + " this month") +
                   (o.bonus > 0 ? " - won " + MenuKit.Money(o.bonus) : "");
        }

        public static string Ordinal(int n) => n == 1 ? "1st" : n == 2 ? "2nd" : n == 3 ? "3rd" : n + "th";

        // ================= the calendar =================
        /// <summary>
        /// Once a day, after the date has moved: a month that has ended is settled (paid once, however many days or
        /// months were skipped), and a board the player was leading that a rival took today is said.
        /// </summary>
        public static void Tick(LifeState s)
        {
            if (!On || s == null) return;
            Ensure(s);
            int now = MonthKey(s.day);
            Tell(s, now);
            if (s.recMonth == 0) { s.recMonth = now; s.recDay = s.day; return; }
            if (now > s.recMonth)
            {
                for (int m = s.recMonth; m < now; m++) Settle(s, m);
                s.recMonth = now;
            }
            else if (s.day > s.recDay) Beaten(s, now, Math.Max(s.recDay, FirstDay(now)));
            s.recDay = s.day;
        }

        /// <summary>
        /// The boards are said once in a career: the morning after his first race, or on the first 1st of a month,
        /// to somebody who has no time on any. (recResultsMonth, 0 until a month has been settled for him, is the
        /// mark that it was said: no field of its own, so no save step.)
        /// </summary>
        static void Tell(LifeState s, int now)
        {
            if (s.recResultsMonth != 0 || s.recBoards.Count > 0) return;
            if (s.lastAnyRaceDay <= 0 && s.lastRaceDay <= 0 && (s.recMonth == 0 || s.recMonth == now)) return;
            s.recResultsMonth = now;
            int low = int.MaxValue, high = 0;
            foreach (var r in TrackPars.All) { int p = PrizeFor(r.id); low = Math.Min(low, p); high = Math.Max(high, p); }
            Notice(s, "TRACK TIMES: RUN ALONE, BE FASTEST, GET PAID",
                   "Every track can be run alone against the clock. Pick a track on the race page, then SOLO RUN FOR A TIME.\n" +
                   "Each track keeps a board for each class of car. Whoever is fastest when the month ends is paid on the 1st: " +
                   MenuKit.Money(low) + " for a quarter mile, up to " + MenuKit.Money(high) + " for a long mountain road.\n" +
                   "The track record stands until somebody beats it. Take it once and it pays too.\n" +
                   "A time counts when you drive the whole road with no crash and no reset. A run takes the block, like a race.");
        }

        static void Settle(LifeState s, int month)
        {
            var list = Standing(s, month, LastDay(month));
            foreach (var b in s.recBoards) if (b != null && b.month == month) { b.month = 0; b.best = new RecTime(); }
            if (list.Count == 0)
            {
                // he ran nothing this month: a line in the diary for somebody who has times, no letter and no page
                if (s.recBoards.Exists(b => b != null && b.all != null && b.all.Has))
                    s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, FirstDay(month + 1))) + ": " + MonthName(month).Substring(0, 1) +
                                      MonthName(month).Substring(1).ToLowerInvariant() + "'s track times are closed, none of them yours. The boards are empty again.");
                return;
            }
            int held = 0, paid = 0, sum = 0;
            foreach (var r in list) { if (r.place == 1) held++; if (r.prize > 0) { paid++; sum += r.prize; } }
            s.money += sum;
            s.streetRep = Mathf.Min(100f, s.streetRep + paid * MonthRep);
            s.recResults = list;
            s.recResultsMonth = month;
            s.recResultsSeen = false;
            string subject = MonthName(month) + " TRACK TIMES: " + (held == 0 ? "NO BOARD HELD" : held + (held == 1 ? " BOARD" : " BOARDS") + " HELD, " + MenuKit.Money(sum));
            var body = new System.Text.StringBuilder();
            for (int i = 0; i < list.Count && i < 12; i++)
            {
                var r = list[i];
                body.Append(i > 0 ? "\n" : "").Append(TrackName(r.key)).Append(", ").Append(ClassNames[ClassIn(r.key)]).Append(": ")
                    .Append(Clock(r.ms)).Append(", ").Append(Ordinal(r.place)).Append(r.prize > 0 ? ", " + MenuKit.Money(r.prize) : "").Append('.');
            }
            if (list.Count > 12) body.Append("\nAnd ").Append(list.Count - 12).Append(" more.");
            body.Append("\nThe boards are empty again: a new month, a new prize.");
            Notice(s, subject, body.ToString());
        }

        /// <summary>The boards the player led when last looked at and does not lead now.</summary>
        static void Beaten(LifeState s, int month, int before)
        {
            string one = null, line = null;
            int n = 0;
            foreach (var b in s.recBoards)
            {
                if (b == null || b.month != month || b.best == null || !b.best.Has) continue;
                string track = TrackOf(b.key);
                int cls = ClassIn(b.key);
                var was = Board(s, track, cls, month, before);
                var now = Board(s, track, cls, month, s.day);
                if (was.Count == 0 || now.Count == 0 || !was[0].player || now[0].player) continue;
                n++;
                one = one ?? now[0].name + " TOOK YOUR TIME: " + TrackName(b.key).ToUpperInvariant();
                line = (line == null ? "" : line + "\n") + TrackName(b.key) + ", " + ClassNames[cls] + ": " + now[0].name + " ran " +
                       Clock(now[0].ms) + " in a " + now[0].car + ", " + Gap(now[0].ms - b.best.ms) + " under yours.";
            }
            if (n == 0) return;
            Notice(s, n == 1 ? one : "YOUR TIMES WERE BEATEN ON " + n + " TRACKS",
                   line + "\nThe board pays its holder on the 1st: " + DaysLeft(s.day) + " days to take it back.");
        }

        public static string TrackName(string key) => NameOf(TrackOf(key));
        /// <summary>A track's name by its id. (A delegate only so that tools/records-check.ps1 can run without the
        /// catalog, which reads its routes through Resources.)</summary>
        public static Func<string, string> NameOf = id => TrackCatalog.TryIndexOf(id, out int i) ? TrackCatalog.At(i).name : id;

        /// <summary>Mail, the diary and the pager at once (the events' and the duties' shape).</summary>
        static void Notice(LifeState s, string subject, string body)
        {
            if (s.mail == null) s.mail = new List<MailItem>();
            s.mail.Add(new MailItem { day = s.day, subject = subject, body = body, read = false, expiresDay = s.day + 14 });
            s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": " + PhoneTalk.Sentence(subject));
            Duty.lastNotice = string.IsNullOrEmpty(Duty.lastNotice) ? subject : Duty.lastNotice + "  ·  " + subject;
        }

        /// <summary>The calendar's line on a 1st still to come: what the boards of the month before it would pay as they stand.
        /// Null on any other day, and with nothing led.</summary>
        public static string CalendarNote(LifeState s, int day)
        {
            if (!On || s == null || s.recBoards == null || s.recBoards.Count == 0 || day != LastDay(MonthKey(s.day)) + 1) return null;
            int held = 0, sum = 0;
            foreach (var r in Standing(s, MonthKey(s.day), s.day)) { if (r.place == 1) held++; sum += r.prize; }
            return held == 0 ? null : "TRACK TIMES PAY: " + held + (held == 1 ? " BOARD, " : " BOARDS, ") + MenuKit.Money(sum);
        }

        /// <summary>A month's result the player has not been shown.</summary>
        public static bool ResultWaiting(LifeState s) => On && s != null && !s.recResultsSeen && s.recResults != null && s.recResults.Count > 0;
    }
}
