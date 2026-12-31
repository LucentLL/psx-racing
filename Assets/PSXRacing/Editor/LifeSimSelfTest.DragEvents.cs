using System.Collections.Generic;
using System.Linq;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>THE DRAG EVENTS (dragevent-1230, Events.Drag.cs, DragLadder): the catalogue, the rain dates, the ladder, and an event from the entry to the prize with the career saved in the middle.</summary>
    public static partial class LifeSimSelfTest
    {
        static void TestDragEvents()
        {
            Line("drag events - the catalogue:");
            var drags = Events.All.Where(e => e.drag).ToArray(); var cups = Events.All.Where(e => !e.drag && !e.street).ToArray();
            bool rule(EventDef e) => e.drv != null || e.maxHp > 0 || e.maxYear > 0 || e.minYear > 0 || e.origin != null;
            Check(drags.Length == 9 && cups.Where(rule).All(c => Events.ById("drag_" + c.id) != null) && cups.Where(c => !rule(c)).All(c => Events.ById("drag_" + c.id) == null), "every cup with a rule about the car has its drags, the open one has none",
                  drags.Length + " drags, left out: " + string.Join(", ", cups.Where(c => !rule(c)).Select(c => c.name)));
            var bad = new List<string>();
            foreach (var d in drags)
            {
                var c = Events.ById(d.id.Substring(5));
                if (c == null || c.drv != d.drv || c.maxHp != d.maxHp || c.maxYear != d.maxYear || c.minYear != d.minYear || c.origin != d.origin || c.repNeed != d.repNeed) bad.Add(d.id + " rule");
                if (d.races.Length != 1 || d.street || d.bonus != 0 || d.prizes.Length != 3 || !(d.prizes[0] > d.prizes[1] && d.prizes[1] > d.prizes[2] && d.prizes[2] > 0) || d.fee <= 0 || d.fee >= c.fee) bad.Add(d.id + " money");
                if (string.IsNullOrEmpty(d.shortName) || d.shortName.Length > 10 || d.blurb.Length < 20) bad.Add(d.id + " words");
                if (c != null && Enumerable.Range(0, 24).Any(k => Enumerable.Range(0, 24).Any(j => Enumerable.Range(0, c.races.Length).Any(r => Events.RaceOrd(c, j, r) == Events.RaceOrd(d, k, 0))))) bad.Add(d.id + " in the same block as its cup");
            }
            Check(bad.Count == 0, "each: the rule and the rep of its cup, half its entry, three prizes, no bonus, never in the block of its cup", string.Join(", ", bad));
            Check(Events.OfKind(false).All(e => !e.drag) && Events.OfKind(true).All(e => !e.drag) && Events.OfKind(false, true).Count == drags.Length, "the board's two sheets: the road races on one, the drags on the other");

            Line("drag events - the days, and no runs in rain:");
            int wet = 0, moved = 0, n = 0; var wrong = new List<string>(); string eg = null;
            foreach (var d in drags)
                for (int k = 0; k < 30; k++)
                {
                    n++; int day = Events.RaceDay(d, k, 0), col = LifeRules.WeekCol(day), hour = Events.HourFor(d, k, 0); if (col != EvSat && col != EvSun) wrong.Add(d.id + " #" + k + " on a weekday");
                    if (DragWeather.At(day, hour) != DragWeather.Shut.No) wet++; if (!TimeOfDay.InSlot(hour, Events.RaceSlot(d, 0))) wrong.Add(d.id + " #" + k + " hour");
                    if (k > 0 && Events.RaceOrd(d, k, 0) <= Events.RaceOrd(d, k - 1, 0)) wrong.Add(d.id + " #" + k + " before the one before"); if (Events.RainDate(d, k) is string r) { moved++; eg = eg ?? d.name + ", " + r; }
                }
            Check(wrong.Count == 0, "every running is on a Saturday or a Sunday, in its block, after the one before", string.Join(", ", wrong.Take(6)));
            Check(wet == 0, "no running stands in a wet block: it has its rain date", wet + " of " + n + " wet"); Check(moved > 0 && moved < n / 3, "some have one, most do not", moved + " of " + n + ", e.g. " + eg);
            var rc = Events.ById("drag_rookie"); var o = RaceHandoff.WeatherOverride; int before = Events.RaceDay(rc, 41, 0); RaceHandoff.WeatherOverride = 1; int with = Events.RaceDay(rc, 42, 0); RaceHandoff.WeatherOverride = o;
            Check(with - before == 7 * rc.period || Mathf.Abs(with - before - 7 * rc.period) <= 8, "a weather set by hand does not move the days", with - before + " days");

            Line("drag events - the field and the ladder:");
            var thin = new List<string>(); int first = 0, all = 0; float far = 0f; var champs = new HashSet<int>();
            foreach (var d in drags)
                for (int k = 0; k < 12; k++)
                {
                    var f = Events.FieldFor(d, k, 0); var g = Events.FieldFor(d, k, 0); if (f.cars.Count != DragLadder.Cars - 1) thin.Add(d.id + " x" + f.cars.Count); if (f.cars.Any(c => Events.RuleRefusal(d, c, CarSpec.ToHp(c.hp)) != null)) thin.Add(d.id + " rule");
                    if (!f.cars.Select(c => c.id).SequenceEqual(g.cars.Select(c => c.id)) || f.cars.Select(c => c.id).Distinct().Count() != f.cars.Count) thin.Add(d.id + " not seeded, or a car twice");
                    var l = DragLadder.Of(d, k, null, null, float.NaN); if (l.racers.Count != 8 || l.racers.Select(r => r.name).Distinct().Count() != 8 || l.You != null || l.Champion == null || l.round.Any(r => r.Any(p => p.won < 0))) thin.Add(d.id + " ladder without him"); else { champs.Add(l.Champion.seed); all++; if (l.Champion.seed == 1) first++; }
                    for (int i = 1; i < l.racers.Count; i++) if (l.racers[i].dial < l.racers[i - 1].dial - 0.06f) thin.Add(d.id + " order"); far = Mathf.Max(far, l.racers[7].dial - l.racers[0].dial);
                }
            Check(thin.Count == 0, "seven others that keep the rule, no car twice, eight names, and a ladder that is run to its end without him too", string.Join(", ", thin.Distinct().Take(8)));
            Check(champs.Count >= 4 && first < all * 0.75f, "it is not always the quickest who wins", first + " of " + all + " by the quickest, winners from " + champs.Count + " places; the widest field spans " + far.ToString("0.00") + " s");

            Line("drag events - from the entry to the prize:");
            string told0 = null; var spec = FirstSpec(c => Events.RuleRefusal(rc, c, CarSpec.ToHp(c.hp)) == null && CarSpec.ToHp(c.hp) > 100); if (spec == null || !DragVisit.InMenu) { Check(spec != null, "a car for the ROOKIE DRAGS"); Line("    (no strip in this project: the rest is not run)"); return; }
            for (int win = 0; win <= 3; win++) DragEventRun(rc, spec, win);

            // ---- walked out in the middle of a run; away for the whole day; the strip shut by a weather set by hand ----
            var s = DragCareer(rc, spec, out var e); int money = s.money; Events.Begin(s, Events.DueNow(s)); Events.DragUnderWay(e); string line = Events.SweepInFlight(s);
            Check(Events.PlaceOf(e, 0) == 5 && s.money == money && !Events.DueNow(s).Valid, "the game closed in the middle of the first run: that run is lost, out in round 1", Events.PlaceOf(e, 0) + ", " + line);
            s = DragCareer(rc, spec, out e); money = s.money; float rep = s.racingRep; while (s.day <= Events.RaceDay(rc, e.edition, 0)) SkipSpend(s);   // (told at midnight, as at any event)
            Check(Events.PlaceOf(e, 0) == Events.NoShow && s.money == money && s.racingRep < rep, "who does not come is a no-show, as at any event", Events.PlaceOf(e, 0) + ", rep " + (s.racingRep - rep).ToString("0.0"));
            s = DragCareer(rc, spec, out e); money = s.money; rep = s.racingRep; Events.Begin(s, Events.DueNow(s)); DragHand(s, e); RaceHandoff.DragRained = true; line = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll();
            Check(Events.PlaceOf(e, 0) == Events.Withdrawn && s.money == money + rc.fee && s.racingRep >= rep && line.Contains("CALLED OFF"), "shut by the weather while he is there: called off, the entry is paid back, no rep lost", line + ", " + (s.money - money));
            s = DragCareer(rc, spec, out e); money = s.money; rep = s.racingRep; Events.Begin(s, Events.DueNow(s)); DragHand(s, e); line = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll();
            Check(Events.PlaceOf(e, 0) < 0 && s.money == money && s.racingRep < rep && line.Contains("LEFT"), "gone home before the first round: no prize, the entry is gone", line);

            // ---- a career written before there were drags: none of their fields is in its file ----
            s = DragCareer(rc, spec, out e); string file = JsonUtility.ToJson(s), old = System.Text.RegularExpressions.Regex.Replace(file, ",\"drag\\w+\":(\\[[^\\]]*\\]|[^,}\\]]+)", ""); s = JsonUtility.FromJson<LifeState>(old); var was = s.evEntries.Find(x => x.id == rc.id);
            bool stands = was != null && old.Length < file.Length && !old.Contains("dragWon"); if (stands) { var at = Events.DueNow(s); Events.SweepInFlight(s); Events.Begin(s, at); var l = DragLadder.Of(rc, was.edition, was, spec, 14f); stands = at.Valid && l.Now == 0 && l.Next != null; told0 = Events.DragRound(s, rc, was, false, 15f, 14f, s.ActiveCar); stands &= Events.PlaceOf(was, 0) == 5; }
            Check(stands, "a career without the drags' fields loads, and he can run one", (file.Length - old.Length) + " letters fewer, " + told0);
        }

        static LifeState DragCareer(EventDef ev, CarSpec spec, out EventEntry e)
        {
            var s = EvCareer(spec); s.racingRep = 50; bool ok = Events.SignUp(s, ev, out string line); e = Events.ActiveEntry(s, ev); if (!ok || e == null) { Check(false, ev.name + ": signed up", line); return s; }
            int day = Events.RaceDay(ev, e.edition, 0); s.day = day; s.slotIndex = Events.RaceSlot(ev, 0); return s;
        }
        /// <summary>He comes home from the strip.</summary>
        static void DragHand(LifeState s, EventEntry e)
        {
            RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = RaceHandoff.FreeRoam = RaceHandoff.ResultReady = true; RaceHandoff.CarId = s.activeCar; RaceHandoff.FreeRoamPlace = "CHARLOTTE"; RaceHandoff.DragSeat = DragVisit.InLine; RaceHandoff.DragEvent = e.Key;
        }

        /// <summary>An event with so many rounds won, the career written to disk and read back before every round.</summary>
        static void DragEventRun(EventDef ev, CarSpec spec, int wins)
        {
            var s = DragCareer(ev, spec, out var e); if (e == null) return; string who = "ROOKIE DRAGS, " + wins + " won: "; int money = s.money, at = Duty.NowOrd(s); var met = new List<string>(); string told = null; bool kept = true; var car = s.ActiveCar; float dial = DragMeet.Promise(car, spec); string pairs = null;
            for (int r = 0; r < DragLadder.Rounds && told == null; r++)
            {
                var due = Events.DueNow(s); if (!due.Valid || due.ev != ev) { Check(false, who + "round " + (r + 1) + " can be started", "nothing due"); return; }
                Events.Begin(s, due); e = due.entry; var l = DragLadder.Of(ev, e.edition, e, spec, dial); if (e.dragSeed <= 0) e.dragSeed = l.You.seed;
                if (l.Now != r || l.Next == null || met.Contains(l.Next.name)) { Check(false, who + "round " + (r + 1) + " has its man", l.Now + " " + l.Next?.name); return; } met.Add(l.Next.name);
                Events.DragUnderWay(e); told = Events.DragRound(s, ev, e, r < wins, 15.1f + r * 0.01f, 15.4f, car);
                // the game is closed here, and the career read again from its file
                string json = JsonUtility.ToJson(s); s = JsonUtility.FromJson<LifeState>(json); Events.SweepInFlight(s); car = s.ActiveCar;
                e = s.evEntries.Find(x => x.id == ev.id && x.dragSeed > 0) ?? e; var again = DragLadder.Of(ev, e.edition, e, spec, dial + 0.7f); string now = string.Join("|", again.round[0].Select(p => p.a.name + "/" + p.b.name + ":" + p.won)); if (pairs == null) pairs = now; if (pairs != now || told == null && (again.Now != r + 1 || e.dragWon != r + 1)) kept = false;
            }
            int place = DragLadder.PlaceAfter(wins), prize = place <= ev.prizes.Length ? ev.prizes[place - 1] : 0;
            Check(told != null && Events.PlaceOf(e, 0) == place && s.money == money + prize && met.Count == Mathf.Min(3, wins + 1), who + DragLadder.PlaceWord(place) + ", " + MenuKit.Money(prize), told + "; met " + string.Join(", ", met) + "; " + (s.money - money));
            Check(kept, who + "saved and loaded after every round, the ladder stands and he is in the right one", pairs);
            Check(!Events.DueNow(s).Valid && Duty.NowOrd(s) == at, who + "it cannot be run twice, and the block is not spent before he is home");
            DragHand(s, e); string line = LifeRules.ApplyRaceResult(s) ?? ""; RaceHandoff.ClearAll();
            Check(Duty.NowOrd(s) == at + 1 && s.money == money + prize && line.Contains(ev.name), who + "home: one block of the day, the prize once, and the diary says so", line);
        }
    }
}
