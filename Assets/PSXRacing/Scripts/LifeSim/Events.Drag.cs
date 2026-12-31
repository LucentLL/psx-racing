using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// DRAG EVENTS (dragevent-1230; the owner, 2026-12-30: "It would be nice to see drag racing events included. They can have same categories.").
    /// Every cup of the board whose rule is about the car has its day at the strip, with that rule, that field and half the entry: eight cars, two at a
    /// time, the loser is out (<see cref="DragLadder"/>). It is an event like any other: signed up for, in the calendar, on the board and on the phone;
    /// one race, one block. No drags for the CAROLINA OPEN (it has no rule about the car), nor for the street's events: they are raced on public roads at
    /// night, and this is a sanctioned strip.
    ///
    /// NOT IN THE RAIN: no strip runs on a wet track, so a running whose day will be wet has its rain date instead: the other day of the weekend, or the
    /// weekend after. The date is known before anybody signs up (the forecast of this game never changes its mind), and the board says that it is one.
    /// </summary>
    public static partial class Events
    {
        static EventDef[] WithDrags(EventDef[] cups)
        {
            var all = new List<EventDef>(cups);
            void Add(string cup, string name, string shortName, int phase, int dow, int slot, string blurb)
            {
                var c = System.Array.Find(cups, x => x.id == cup); int first = c.prizes[0];
                all.Add(new EventDef
                {
                    id = "drag_" + cup, name = name, shortName = shortName, mono = c.mono, color = Color.Lerp(c.color, new Color(0.10f, 0.10f, 0.12f, 1f), 0.30f), blurb = blurb, drag = true,
                    drv = c.drv, maxHp = c.maxHp, maxYear = c.maxYear, minYear = c.minYear, origin = c.origin, repNeed = c.repNeed,
                    fee = Round5(c.fee * 0.5f), prizes = new[] { first, Round5(first * 0.5f), Round5(first * 0.2f) }, bonus = 0,
                    period = c.period, phase = phase, fieldLo = c.fieldLo, fieldHi = c.fieldHi, skill = c.skill,
                    races = new[] { new EventRace(0, dow, slot, TrackCatalog.StripId) },
                });
            }
            // (never on the weekend of its own cup, nor in the block of the club that has the same cars)
            Add("rookie", "ROOKIE DRAGS", "DRAG RC", 1, Sat, Noon, "The quarter mile for new faces: eight cars, two at a time, the loser is out.");
            Add("ffcup", "FRONT DRIVE DRAGS", "DRAG FF", 2, Sun, Noon, "Front-wheel drive on the quarter mile. Whoever keeps his tires from spinning wins.");
            Add("classic", "CLASSIC DRAGS", "DRAG CL", 1, Sat, LifeRules.AfternoonSlot, "Cars from 1979 or before, two at a time down the quarter mile.");
            Add("frcup", "REAR DRIVE DRAGS", "DRAG FR", 1, Sun, Morning, "Engine in front, drive at the back, 280 hp at most, a quarter mile to go.");
            Add("jpcup", "IMPORT DRAGS", "DRAG JP", 0, Sat, Noon, "Japanese-built, 280 hp at most. Eight cars, three rounds, one afternoon.");
            Add("eucup", "CONTINENTAL DRAGS", "DRAG EU", 2, Sun, Morning, "European-built cars where they are seldom seen: on a drag strip.");
            Add("uscup", "AMERICAN STOCK DRAGS", "DRAG US", 1, Sat, LifeRules.AfternoonSlot, "American-built. What these cars were made for.");
            Add("mrcup", "MIDSHIP DRAGS", "DRAG MR", 1, Sun, Noon, "Engine in the middle, the weight on the driven wheels.");
            Add("awdcup", "ALL-WHEEL DRAGS", "DRAG 4W", 3, Sun, Noon, "Four driven wheels, 300 hp at most. The race is won in the first sixty feet.");
            return all.ToArray();
        }

        // ---------------- the day ----------------
        static readonly Dictionary<(string, int), int> dryDays = new Dictionary<(string, int), int>();
        /// <summary>Its own cup runs in that block: no rain date there, he may be in both.</summary>
        static bool CupThen(EventDef ev, int day, int slot)
        {
            var c = ById(ev.id.Substring(5)); if (c == null) return false;
            foreach (var r in c.races) { int from = 1 + 7 * (c.phase + r.week) + r.dow; if (r.slot == slot && day >= from && (day - from) % (7 * c.period) == 0) return true; }
            return false;
        }
        /// <summary>The written day, or its rain date.</summary>
        static int DryDay(EventDef ev, int day, int slot)
        {
            var key = (ev.id, day); if (dryDays.TryGetValue(key, out int d)) return d;
            // (the calendar's own weather, whatever the bench or a menu has put over the drive that is on)
            var keep = (RaceHandoff.WeatherOverride, RaceHandoff.SkyOverride, RaceHandoff.RoadOverride, RaceHandoff.RainRateOverride, RaceHandoff.Picks, RaceHandoff.ClimateDay);
            RaceHandoff.WeatherOverride = RaceHandoff.SkyOverride = RaceHandoff.RoadOverride = -1; RaceHandoff.RainRateOverride = -1f; RaceHandoff.Picks = default; RaceHandoff.ClimateDay = 0;
            d = day;
            try { foreach (int off in LifeRules.Dow(day) == Sat ? new[] { 0, 1, 7, 8 } : new[] { 0, 6, 7, 13 }) if (!CupThen(ev, day + off, slot) && DragWeather.At(day + off, TimeOfDay.ForSlot(slot, day + off)) == DragWeather.Shut.No) { d = day + off; break; } }
            finally { (RaceHandoff.WeatherOverride, RaceHandoff.SkyOverride, RaceHandoff.RoadOverride, RaceHandoff.RainRateOverride, RaceHandoff.Picks, RaceHandoff.ClimateDay) = keep; }
            return dryDays[key] = d;
        }
        static int WrittenDay(EventDef ev, int edition) => 1 + 7 * (ev.phase + Mathf.Max(0, edition) * ev.period + ev.races[0].week) + ev.races[0].dow;
        /// <summary>This running is on its rain date: "SAT JAN 9 IS RAINED OUT"; null = on its own day.</summary>
        public static string RainDate(EventDef ev, int edition)
        {
            if (ev == null || !ev.drag) return null; int d = WrittenDay(ev, edition); if (RaceDay(ev, edition, 0) == d) return null;
            return "RAIN DATE: " + LifeRules.WeekDayNames[LifeRules.WeekCol(d)] + " " + LifeRules.MonthShort[LifeRules.MonthOf(d) - 1] + " " + LifeRules.DayOfMonth(d) + " IS WET";
        }

        // ---------------- who comes ----------------
        /// <summary>The seven others: cars of the rule and of the cup's power, the quicker half of them. Nobody pays an entry to be two seconds behind.</summary>
        static Field FieldOfDrag(EventDef ev, int edition)
        {
            var f = new Field { cars = new List<CarSpec>(), skills = new List<float>() }; const int N = DragLadder.Cars - 1; List<CarSpec> pool = null;
            for (int widen = 0; widen < 4; widen++)
            {
                float lo = ev.fieldLo * (1f - 0.15f * widen), hi = ev.fieldHi * (1f + 0.15f * widen); pool = new List<CarSpec>();
                foreach (var c in CarCatalog.All)
                {
                    if (c == null || c.IsRaceCar || c.IsRallyCar || c.hp <= 0 || c.kg <= 0) continue; int hp = CarSpec.ToHp(c.hp);
                    if (RuleRefusal(ev, c, hp) == null && (widen == 3 || hp >= lo && hp <= hi)) pool.Add(c);
                }
                if (pool.Count >= 2 * N) break;
            }
            var by = new Dictionary<CarSpec, float>(); foreach (var c in pool) by[c] = DragLadder.Quarter(c.hp, c.kg, c.drv);
            pool.Sort((a, b) => by[a] != by[b] ? by[a].CompareTo(by[b]) : string.CompareOrdinal(a.id, b.id));
            int keep = Mathf.Min(pool.Count, Mathf.Max(2 * N, pool.Count / 2)); pool.RemoveRange(keep, pool.Count - keep);
            var rng = new System.Random(Seed(ev.id, edition, 0)); int n = Mathf.Min(N, pool.Count), sum = 0;
            for (int i = 0; i < n; i++) { int k = rng.Next(pool.Count); f.cars.Add(pool[k]); sum += CarSpec.ToHp(pool[k].hp); pool.RemoveAt(k); }
            for (int i = 0; i < n; i++) f.skills.Add(Mathf.Clamp(ev.skill + 0.04f - i * (0.08f / Mathf.Max(1, n - 1)), 0.80f, 1.05f));
            f.roughHp = n > 0 ? Mathf.RoundToInt(sum / (float)n / 5f) * 5 : 0; return f;
        }

        // ---------------- how it goes ----------------
        /// <summary>His entry in the drag event he is at now (RaceHandoff.DragEvent), or null.</summary>
        public static EventEntry DragEntry(LifeState s, out EventDef ev)
        {
            var e = string.IsNullOrEmpty(RaceHandoff.DragEvent) ? null : ByKey(s, RaceHandoff.DragEvent); ev = e != null ? ById(e.id) : null; if (ev == null || !ev.drag) { ev = null; return null; }
            if (e.dragEt == null) e.dragEt = new List<float>(); if (e.dragHis == null) e.dragHis = new List<float>(); Ensure(e, ev); return e;
        }
        /// <summary>The tree runs for him in a round: whoever walks out from here on has lost it.</summary>
        public static void DragUnderWay(EventEntry e) { if (e != null) e.dragOn = true; }
        /// <summary>The run did not count (both of them left the track, say): it is run again.</summary>
        public static void DragAgain(EventEntry e) { if (e != null) e.dragOn = false; }
        /// <summary>
        /// A round is over. Won: he is in the next one, and after the last he has the event. Lost: he is out, and has his place. Returns the line
        /// of the result when the event is over for him, else null.
        /// </summary>
        public static string DragRound(LifeState s, EventDef ev, EventEntry e, bool won, float et, float other, OwnedCar car)
        {
            if (s == null || ev == null || e == null || !ev.drag || PlaceOf(e, 0) != Pending) return null;
            if (e.dragEt == null) e.dragEt = new List<float>(); if (e.dragHis == null) e.dragHis = new List<float>();
            int r = e.dragWon; while (e.dragEt.Count <= r) e.dragEt.Add(0f); while (e.dragHis.Count <= r) e.dragHis.Add(0f);
            e.dragEt[r] = et > 0f ? et : 0f; e.dragHis[r] = other > 0f ? other : 0f; e.dragOn = false; if (won) e.dragWon++;
            return won && e.dragWon < DragLadder.Rounds ? null : RecordResult(s, e.Key, 0, DragLadder.PlaceAfter(e.dragWon), DragLadder.Cars, car);
        }
        /// <summary>He is home from the strip: what the event came to, in words. Null: he was at none.</summary>
        public static string DragHome(LifeState s, bool washedOut)
        {
            var e = DragEntry(s, out var ev); if (e == null) return null; string left = DragLeft(s, washedOut); if (left != null) return left; int p = PlaceOf(e, 0); if (p < 1) return null;
            return ev.name + ": " + DragLadder.PlaceWord(p) + (e.prize.Count > 0 && e.prize[0] > 0 ? " - " + MenuKit.Money(e.prize[0]) : " - no prize");
        }
        /// <summary>He has ended the drive with a round of it still to run: what he has reached is his place. Null = it was over already.</summary>
        public static string DragLeft(LifeState s, bool washedOut)
        {
            var e = DragEntry(s, out var ev); if (e == null || PlaceOf(e, 0) != Pending) return null; e.inFlight = -1;
            if (washedOut) return CallOff(s, ev, e);
            if (e.dragWon > 0 || e.dragOn) { e.dragOn = false; return RecordResult(s, e.Key, 0, DragLadder.PlaceAfter(e.dragWon), DragLadder.Cars, s.FindCar(RaceHandoff.CarId) ?? s.ActiveCar); }
            e.place[0] = Dnf; AddRep(s, ev, -DnfRacingRep); CloseIfDone(e, ev); string line = ev.name + ": LEFT BEFORE THE FIRST ROUND"; Post(s, s.day, line); return line;
        }
        /// <summary>The weather has stopped it for good (only a weather set by hand can: the calendar's rain moves the day beforehand). His entry is paid back.</summary>
        static string CallOff(LifeState s, EventDef ev, EventEntry e)
        {
            Ensure(e, ev); e.place[0] = Withdrawn; e.withdrawn = e.closed = true; e.inFlight = -1; s.money += e.fee;
            Notice(s, "CALLED OFF: " + ev.name, "The strip is closed by the weather. Your " + MenuKit.Money(e.fee) + " entry is paid back."); return ev.name + ": CALLED OFF, " + MenuKit.Money(e.fee) + " BACK";
        }
        /// <summary>The game was closed at the strip (SweepInFlight). In the middle of a run: it is lost. Between two rounds: the event waits for him at the next one.</summary>
        static string SweepDrag(LifeState s, EventEntry e, EventDef ev)
        {
            if (!e.dragOn) return e.dragWon > 0 ? ev.name + ": YOU ARE IN THE " + DragLadder.RoundWord(e.dragWon) : null;
            e.dragOn = false; string line = RecordResult(s, e.Key, 0, DragLadder.PlaceAfter(e.dragWon), DragLadder.Cars, s.ActiveCar);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": walked out of a run at the " + PhoneTalk.Sentence(ev.name)); return line;
        }
        /// <summary>The day is over and he has not run it to its end. True: it is settled here; false: a no-show like any other.</summary>
        static bool MissedDrag(LifeState s, EventEntry e, EventDef ev)
        {
            if (VenueOf(ev, 0) < 0 || DragWeather.At(RaceDay(ev, e.edition, 0), HourFor(ev, e.edition, 0)) != DragWeather.Shut.No) { CallOff(s, ev, e); return true; }   // (the strip has been switched off since, or a weather set by hand shut it)
            if (e.dragWon <= 0) return false; e.dragOn = false; RecordResult(s, e.Key, 0, DragLadder.PlaceAfter(e.dragWon), DragLadder.Cars, s.ActiveCar); return true;
        }

        /// <summary>The clubs' points for a drag event that was run on this day, and its winner for the news.</summary>
        static void ScoreDrag(LifeState s, EventDef ev, int day)
        {
            int n0 = (WeekendOf(day) - ev.phase) / Mathf.Max(1, ev.period);
            for (int n = Mathf.Max(0, n0 - 1); n <= n0; n++)
            {
                if (RaceDay(ev, n, 0) != day) continue; var e = EntryFor(s, ev, n); bool his = e != null && PlaceOf(e, 0) >= 1; var l = DragLadder.Of(ev, n, his ? e : null, null, his ? 15f : float.NaN); if (l.Champion == null) return;
                var rng = new System.Random(Seed(ev.id, n, 0) ^ 0x2545F491); string winner = null;
                foreach (var x in l.racers)
                {
                    if (x.you || x.spec == null) continue; var club = ClubOfDriver(x.spec, rng); int won = 0; while (won < DragLadder.Rounds && System.Array.Exists(l.round[won], p => p != null && p.Winner == x)) won++;
                    int place = DragLadder.PlaceAfter(won); if (place == 1) winner = x.name + (club != null ? " (" + club.shortName + ")" : ""); if (club != null && place <= 3) ScoreOf(s, club.id).points += ClubPoints[place - 1];
                }
                if (winner != null) Post(s, day, ev.name + ": " + winner + " WINS");
                return;
            }
        }
        /// <summary>"RACE 1 OF 2"; a drag event is one race of three rounds.</summary>
        public static string RaceWord(EventDef ev, int r) => ev.drag ? "8 CARS, 3 ROUNDS" : "RACE " + (r + 1) + " OF " + ev.races.Length;
    }
}
