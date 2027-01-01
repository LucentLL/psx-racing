using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// BETWEEN THE RACES OF AN EVENT (life148-1228, EventGap; LAB row off). Every wait of every event there is: how long it is,
    /// where he is in it, what the road and the night take, and that he stands at the start when it comes, whichever way he
    /// spent it; or is a no-show the moment it comes, if he let the road go by. Then the shift that falls into it, the trunk, the
    /// tape that holds for one race, and that the page says the same of a repair that took and of one that did not.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static void RunEventGapTests()
        {
            bool was = EventGap.On;
            var d = Workbench.D100; var u = Workbench.U01; var sl = Workbench.Slip; var hu = Workbench.Hunch;
            EventGap.On = true;
            try
            {
                Guard(nameof(TestEventGapHours), TestEventGapHours);
                Guard(nameof(TestEventGapNights), TestEventGapNights);
                Guard(nameof(TestEventGapTrunk), TestEventGapTrunk);
                Guard(nameof(TestEventGapPatch), TestEventGapPatch);
                Guard(nameof(TestEventGapSecret), TestEventGapSecret);
                EventGap.On = false;
                Guard(nameof(TestEventGapOff), TestEventGapOff);
                Guard(nameof(TestEventGapRealSave), TestEventGapRealSave);
            }
            finally { EventGap.On = was; Workbench.D100 = d; Workbench.U01 = u; Workbench.Slip = sl; Workbench.Hunch = hu; Duty.lastNotice = null; SkipAsk.ForgetYes(); }
        }

        /// <summary>A career that has just run race <paramref name="r"/> of this event (from 0) and has the next before it; no job,
        /// no club. The race is run and banked by the rules that do it in the game.</summary>
        static LifeState GapCareer(EventDef ev, int r, out EventEntry e, bool run = true)
        {
            var s = EvCareer(EvCivic79);
            s.playerJob = ""; s.clubs.Clear(); s.bookings.Clear(); s.dutyLog.Clear();
            int ed = Events.OpenEdition(ev, Duty.Ord(1, LifeRules.MorningSlot));
            e = new EventEntry { id = ev.id, edition = ed, signedDay = 1, fee = ev.fee, hadCar = true };
            for (int k = 0; k < ev.races.Length; k++) { e.place.Add(k < r ? 2 : Events.Pending); e.prize.Add(0); }
            s.evEntries.Clear(); s.evEntries.Add(e);
            SkAt(s, Events.RaceDay(ev, ed, r), Events.RaceSlot(ev, r));
            s.FedAndWell();
            if (run) RunEventRace(s, 3);
            return s;
        }
        /// <summary>He is fed and well: an empty stomach is another test's.</summary>
        static void FedAndWell(this LifeState s) { s.health = 90f; s.daysSinceEat = 0; s.ateToday = true; }

        static LifeState GapCopy(LifeState s, out EventEntry e) { var c = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s)); e = c.evEntries[0]; return c; }

        /// <summary>A real save of the build before (PSX_GAP_SAVE = a COPY of it; without it nothing is run): read, brought to v38,
        /// written, read again. What was written lies beside the copy (.v38.json), to be held against it field by field.</summary>
        static void TestEventGapRealSave()
        {
            string from = System.Environment.GetEnvironmentVariable("PSX_GAP_SAVE");
            if (string.IsNullOrEmpty(from) || !System.IO.File.Exists(from)) return;
            string raw = System.IO.File.ReadAllText(from);
            foreach (bool on in new[] { false, true })
            {
                EventGap.On = on;
                string row = on ? "[row on] " : "[row off] ";
                Line("between the races - a real save of the build before " + row + ":");
                try
                {
                    LifeSimManager.UseScratchSave("selftest.gapsave");
                    PlayerPrefs.SetString(LifeSimManager.SaveKey, raw);
                    var old = JsonUtility.FromJson<LifeState>(raw);
                    var s = LifeSimManager.Reload();
                    Check(old.saveVersion == 37 && s.saveVersion == LifeSimManager.CodeVersion && LifeSimManager.Trouble == LifeSimManager.SaveTrouble.None && !LifeSimManager.ReadOnly, row + "read and brought up to date", "v" + old.saveVersion + " -> v" + s.saveVersion);
                    var kept = LifeSimManager.BackupKeys();
                    Check(kept.Count == 1 && LifeSimManager.ReadCopy(kept[0]) == raw, row + "the save as it was is kept whole", kept.Count + " copies");
                    Check(s.evPacked != null && s.evPacked.Count == 0 && s.evTrack == "" && s.cars.TrueForAll(c => c.faults.TrueForAll(f => !f.patched)), row + "at home, nothing in the trunk but what is always in it, nothing patched");
                    LifeSimManager.Save();
                    string one = PlayerPrefs.GetString(LifeSimManager.SaveKey);
                    System.IO.File.WriteAllText(from + (on ? ".on" : ".off") + ".v38.json", one);
                    s = LifeSimManager.Reload();
                    LifeSimManager.Save();
                    string two = PlayerPrefs.GetString(LifeSimManager.SaveKey);
                    Check(one == two, row + "written, read and written again it is the same, letter for letter", one == two ? one.Length + " letters" : FirstDifference(one, two));
                    Check(LifeSimManager.BackupKeys().Count == 1 && s.saveVersion == LifeSimManager.CodeVersion, row + "and no second copy is made");
                }
                finally { LifeSimManager.UseScratchSave("selftest.gapsave"); LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
            }
        }

        static void TestEventGapHours()
        {
            Line("between the races of an event - every wait of every event:");
            if (!CarCatalog.Ready || EvCivic79 == null) { Check(false, "the catalog loads"); return; }
            int waits = 0, away = 0, days = 0;
            foreach (var ev in Events.All)
                for (int r = 0; r + 1 < ev.races.Length; r++)
                {
                    waits++;
                    string who = ev.shortName + " R" + (r + 1) + " > R" + (r + 2);
                    var s = GapCareer(ev, r, out var e);
                    var g = EventGap.Of(s, ev);
                    if (g == null) { Check(false, who + ": there is a wait", "none"); continue; }
                    int ran = Events.RaceOrd(ev, e.edition, r), start = Events.RaceOrd(ev, e.edition, r + 1);
                    bool there = EventGap.Away(ev, r) && EventGap.Away(ev, r + 1) && start - ran - 1 <= EventGap.StayBlocks;
                    bool road = EventGap.Away(ev, r + 1);
                    if (road) away++;
                    if (g.InDays) days++;
                    Check(g.next == r + 1 && g.Blocks == start - ran - 1 && EventGap.MinutesLeft(s, s.ActiveCar, g) == (start - ran - 1) * Workbench.BlockMin && EventGap.Out(s) == there,
                          who + ": " + g.Blocks + " blocks" + (g.InDays ? " (" + g.Days + " days)" : " (" + EventGap.Hours(g.Blocks * Workbench.BlockMin) + ")") + ", he is " + (there ? "at the track" : "at home"),
                          "next " + (g.next + 1) + ", " + g.Blocks + " blocks, out " + EventGap.Out(s));

                    // ---- the hours laid out, for both places, with and without the night ----
                    string bad = null;
                    foreach (EventGap.Place at in new[] { EventGap.Place.Track, EventGap.Place.Home })
                        foreach (bool sleep in new[] { true, false })
                        {
                            if (!EventGap.CanGo(s, g, at)) continue;
                            var b = EventGap.Blocks(s, g, at, sleep);
                            bool going = at != EventGap.Here(s, g), back = at == EventGap.Place.Home && road;
                            if (b.Length != g.Blocks) bad = at + ": " + b.Length + " blocks";
                            int drives = b.Count(x => x == EventGap.Lane.Drive), nights = 0, slept = 0;
                            if (drives != (going ? 1 : 0) + (back ? 1 : 0)) bad = at + ": " + drives + " drives";
                            // (after a race in the night the lost sleep comes first, when there is room for it and the road)
                            int owed = sleep && LifeRules.LateNightOwed(s) && b.Length - (back ? 1 : 0) >= (going ? 3 : 2) ? 2 : 0;
                            if (owed == 2 && (b[0] != EventGap.Lane.Sleep || b[1] != EventGap.Lane.Sleep)) bad = at + ": the lost night is not slept off first";
                            if (going && b[owed] != EventGap.Lane.Drive) bad = at + ": the road there is not first";
                            if (back && b[b.Length - 1] != EventGap.Lane.Drive) bad = at + ": the road back is not last";
                            for (int i = 0; i < b.Length; i++)
                            {
                                bool night = (g.now + i) % LifeRules.SlotCount == LifeRules.NightSlot;
                                if (night) { nights++; if (sleep && b[i] == EventGap.Lane.Work) bad = at + ": works through the night in block " + i; }
                                if (b[i] == EventGap.Lane.Sleep) slept++;
                            }
                            if (!sleep && slept > 0) bad = at + ": sleeps, told not to";
                            // (two blocks a night, or one short one when the road takes the dawn and the evening is past)
                            if (sleep && (slept < nights || slept > nights * 2 + (LifeRules.LateNightOwed(s) ? 2 : 0))) bad = at + ": " + slept + " blocks of sleep in " + nights + " nights";
                            var job = new List<EventGap.Job> { new EventGap.Job { lo = 120, hi = 400 }, new EventGap.Job { lo = 200, hi = 900 } };
                            var lay = EventGap.Lay(s, s.ActiveCar, g, job, b);
                            int free = b.Count(x => x == EventGap.Lane.Work) * Workbench.BlockMin, solid = lay.segs.Where(x => x.lane == EventGap.Lane.Work && !x.maybe).Sum(x => x.to - x.from),
                                loose = lay.segs.Where(x => x.maybe).Sum(x => x.to - x.from);
                            if (solid != Mathf.Min(320, free) || solid + loose != Mathf.Min(1300, free) || lay.overLo != Mathf.Max(0, 320 - free) || lay.overHi != Mathf.Max(0, 1300 - free))
                                bad = at + ": the work is not in the hours (" + solid + " + " + loose + " of " + free + ", over " + lay.overLo + " / " + lay.overHi + ")";
                            foreach (var a in lay.segs) foreach (var c in lay.segs) if (a != c && a.from < c.to && c.from < a.to) bad = at + ": two things at once at minute " + Mathf.Max(a.from, c.from);
                            if (lay.sleep != slept * Workbench.BlockMin || lay.drive != drives * Workbench.BlockMin) bad = at + ": the sums are not the bar's";
                        }
                    Check(bad == null, who + ": the road, the night and the work each have their own hours", bad);

                    // ---- he waits where he is, he goes home and comes back: at the start both times ----
                    foreach (bool home in new[] { false, true })
                    {
                        if (home && (!there || !EventGap.CanGo(s, g, EventGap.Place.Home))) continue;
                        var c = GapCopy(s, out var ce);
                        if (home)
                        {
                            EventGap.Drive(c, EventGap.Of(c, ev), EventGap.Place.Home);
                            Check(!EventGap.Out(c) && Duty.NowOrd(c) == ran + 2, who + ": the road home takes a block", Duty.NowOrd(c) - ran - 1);
                        }
                        EventGap.WaitOut(c, EventGap.Of(c, ev));
                        var due = Events.DueNow(c);
                        Check(Duty.NowOrd(c) == start && due.Valid && due.ev == ev && due.race == r + 1 && Events.PlaceOf(ce, r + 1) == Events.Pending && EventGap.Out(c) == road,
                              who + ": " + (home ? "home and back" : there ? "waited at the track" : "waited at home") + ", he is at the start",
                              LifeRules.DateLabel(c.day) + " " + LifeRules.SlotNames[c.slotIndex] + ", due " + due.Valid + ", place " + Events.PlaceOf(ce, r + 1) + ", out " + EventGap.Out(c));
                        // and the race can be run from there: the wait is over with it
                        if (!due.Valid) continue;
                        RunEventRace(c, 1);
                        Check(Events.PlaceOf(c.evEntries[0], r + 1) == 1 && (EventGap.Of(c, ev) != null || !EventGap.Out(c)), who + ": it is run, and nobody is left standing in the paddock", c.evTrack);
                    }

                    // ---- he lets the road go by ----
                    {
                        var c = GapCopy(s, out var ce);
                        if (there) { if (!EventGap.CanGo(c, EventGap.Of(c, ev), EventGap.Place.Home)) continue; EventGap.Drive(c, EventGap.Of(c, ev), EventGap.Place.Home); }
                        while (Duty.NowOrd(c) < start - 1) { SkipSpend(c); }
                        var told = SkipAsk.In(c, 1);
                        Check(told.Exists(m => m.kind == SkipAsk.Event) == road, who + ": in the block before the start he is " + (road ? "asked: the road is now" : "not asked: it is round the corner"), SkText(told));
                        SkipSpend(c);
                        Check(Duty.NowOrd(c) == start && (Events.PlaceOf(ce, r + 1) == Events.NoShow) == road, who + (road ? ": still at home at the start: a no-show, then and there" : ": at home at the start, he can go"),
                              "place " + Events.PlaceOf(ce, r + 1) + ", " + LifeRules.SlotNames[c.slotIndex]);
                    }
                }
            Check(waits == Events.All.Sum(x => x.races.Length - 1) && waits > 0, "every wait there is was looked at", waits);
            Line("    " + waits + " waits: " + away + " to a race a drive away, " + (waits - away) + " in the city, " + days + " counted in days");
        }
        /// <summary>A block spent at home on nothing.</summary>
        static void SkipSpend(LifeState s) { s.FedAndWell(); LifeRules.SpendActivitySlot(s, LifeRules.ActErrand); }

        static void TestEventGapNights()
        {
            Line("between the races - the night, the shift, the meet:");
            var ev = Events.ById("rookie");
            var s = GapCareer(ev, 0, out var e);
            var g = EventGap.Of(s, ev);
            string Words(LifeState st, EventGap.Gap x, EventGap.Place at, bool sleep) => string.Join(" ", EventGap.Blocks(st, x, at, sleep).Select(b => b == EventGap.Lane.Work ? "W" : b == EventGap.Lane.Sleep ? "S" : "D"));
            // SAT NOON to SUN MORNING: NOON AFTERNOON EVENING NIGHT DAWN
            Check(Words(s, g, EventGap.Place.Track, true) == "W W W S S", "ROOKIE CUP at the track: three blocks to work, the night slept", Words(s, g, EventGap.Place.Track, true));
            Check(Words(s, g, EventGap.Place.Track, false) == "W W W W W", "...or all five, awake", Words(s, g, EventGap.Place.Track, false));
            Check(Words(s, g, EventGap.Place.Home, true) == "D W S S D", "at home: 4 h there, 4 h back for the start, the sleep moved up to the evening", Words(s, g, EventGap.Place.Home, true));
            Check(Words(s, g, EventGap.Place.Home, false) == "D W W W D", "...or worked through", Words(s, g, EventGap.Place.Home, false));

            // the night as it is slept: the health it gives, the morning it wakes on
            var c = GapCopy(s, out _);
            EventGap.Drive(c, EventGap.Of(c, ev), EventGap.Place.Home);
            LifeRules.SpendActivitySlot(c, LifeRules.ActErrand);
            Check(c.slotIndex == LifeRules.EveningSlot, "(at home in the evening)", c.slotIndex);
            float hp = c.health; int day = c.day;
            EventGap.RestOnce(c, EventGap.Blocks(c, EventGap.Of(c, ev), EventGap.Place.Home, true));
            Check(c.day == day + 1 && c.slotIndex == LifeRules.DawnSlot && c.health >= hp, "to bed in the evening, up at dawn for the road", LifeRules.DateLabel(c.day) + " " + LifeRules.SlotNames[c.slotIndex] + ", health " + hp + " > " + c.health);
            EventGap.Drive(c, EventGap.Of(c, ev), EventGap.Place.Track);
            Check(EventGap.Out(c) && Events.DueNow(c).Valid, "and there for the start");

            // a Saturday car meet in that evening must not keep him from his bed (the nap rule is the house's)
            c = GapCopy(s, out _); c.day = s.day; c.slotIndex = LifeRules.EveningSlot;
            EventGap.RestOnce(c, new[] { EventGap.Lane.Sleep, EventGap.Lane.Sleep });
            Check(c.day == s.day + 1 && c.slotIndex <= LifeRules.MorningSlot, "a night is a night, meet or no meet", LifeRules.SlotNames[c.slotIndex]);

            // the shift that falls into the wait is on the bar and is asked about
            s.playerJob = LifeRules.DeliveryJobName; s.jobFrom = 0; s.dutyFrom = 0;
            var gap = EventGap.Of(s, ev);
            int shifts = 0;
            for (int o = gap.now; o < gap.start; o++) if (WorkSchedule.StartAt(s, o / LifeRules.SlotCount, o % LifeRules.SlotCount) >= 0) shifts++;
            var miss = SkipAsk.In(s, gap.Blocks, SkipAsk.Event);
            Check((shifts > 0) == miss.Exists(m => m.kind == SkipAsk.Shift), "a shift in those hours (" + shifts + " blocks of it) is said", SkText(miss));
            // a week's wait has one for certain
            var three = Events.ById("jpcup");
            var w = GapCareer(three, 1, out _);
            w.playerJob = LifeRules.DeliveryJobName; w.jobFrom = 0; w.dutyFrom = 0;
            gap = EventGap.Of(w, three);
            miss = SkipAsk.In(w, gap.Blocks, SkipAsk.Event);
            Check(gap.InDays && miss.Exists(m => m.kind == SkipAsk.Shift), "a week to race 3: his shifts are on it", SkText(miss));
            Check(EventGap.Blocks(w, gap, EventGap.Place.Home, true).Last() == EventGap.Lane.Drive, "and the road to race 3 is its last block");

            // a plate at the stand, once a day, and never on credit
            c = GapCopy(s, out _); c.ateToday = false; c.money = 100;
            EventGap.RestOnce(c, new[] { EventGap.Lane.Work });
            Check(c.ateToday && c.money == 100 - EventGap.TrackMeal, "he eats at the stand before he lies down", c.money);
            int left = c.money; EventGap.RestOnce(c, new[] { EventGap.Lane.Work });
            Check(c.money == left, "once a day", c.money);
            c = GapCopy(s, out _); c.ateToday = false; c.money = 3;
            EventGap.RestOnce(c, new[] { EventGap.Lane.Work });
            Check(c.money == 3 && !c.ateToday, "not without money", c.money);
        }

        static void TestEventGapTrunk()
        {
            Line("between the races - the trunk:");
            var ev = Events.ById("rookie");
            var s = GapCareer(ev, 0, out var e);
            var car = s.ActiveCar;
            s.tools.Clear(); foreach (var id in new[] { Toolbox.Jack, Toolbox.Lift, Toolbox.Impact, Toolbox.Lamp }) s.tools.Add(id);
            s.partsShelf.Clear(); s.evPacked.Clear();
            var plugs = new SparePart { id = "gap_plugs", label = "USED PLUG SET", grade = 70, stat = "engine", add = 12, basePrice = 30 };
            var wheels = new SparePart { id = "gap_wheels", label = "MATCHED SET + TYRES", grade = 70, stat = "tires", add = 30, basePrice = 300 };
            var door = new SparePart { id = "gap_door", label = "STRAIGHT DOOR", grade = 70, stat = "paint", add = 10, basePrice = 120 };
            s.partsShelf.Add(plugs); s.partsShelf.Add(wheels); s.partsShelf.Add(door);
            Check(EventGap.PackFor(ev, e, 0) && !EventGap.PackFor(ev, e, 1) && EventGap.AnythingToPack(s), "ROOKIE CUP: the trunk is packed before race 1, not before the last");
            Check(!EventGap.Pack(s, Toolbox.Lift, EventGap.Packs(Toolbox.Lift) ? 1 : 0), "a two-post lift stays where it is");
            Check(!EventGap.Pack(s, EventGap.PartKey(door), EventGap.Takes(door)), "so does a door");
            Check(EventGap.Pack(s, Toolbox.Impact, 1) && EventGap.Pack(s, EventGap.PartKey(plugs), EventGap.Takes(plugs)) && EventGap.Pack(s, EventGap.PartKey(wheels), EventGap.Takes(wheels)) && EventGap.Loaded(s) == EventGap.TrunkRoom,
                  "a wrench, a plug set and four wheels fill it", EventGap.Loaded(s));
            Check(!EventGap.Pack(s, Toolbox.Lamp, 1) && EventGap.Loaded(s) == EventGap.TrunkRoom, "and then there is no room for the lamp");
            Check(EventGap.Pack(s, EventGap.PartKey(wheels), 6) && EventGap.Loaded(s) == 2 && EventGap.Pack(s, Toolbox.Lamp, 1) && EventGap.Loaded(s) == 3, "a second press takes a thing out again", EventGap.Loaded(s));

            var at = EventGap.AccessAt(s, car, EventGap.Place.Track);
            Check(!at.lift && at.impact && at.lamp && !at.scope && at.raise == Toolbox.Raise.Stands, "at the track: what he brought, on stands");
            var home = EventGap.AccessAt(s, car, EventGap.Place.Home);
            Check(home.lift && home.impact && home.lamp && !home.scope, "at home: all he owns");
            Toolbox.SetRaise(s, car, Toolbox.BestRaise(s));
            Check(Toolbox.RaiseOf(s, car) == Toolbox.Raise.Stands, "the bench in the paddock has no lift either", Toolbox.RaiseOf(s, car));

            // a job there: with the part, without it
            car.faults.Clear();
            var f = BenchPlant(car, "spark_plugs", false); var alt = BenchPlant(car, "alternator", false);
            for (int i = 0; i < 12; i++) { Workbench.Skill(s, Inspection.Comp.Engine); if (i < s.sysSkill.Count) s.sysSkill[i] = 90f; }
            s.mechSkill = 90f;
            var jobs = EventGap.Jobs(s, car, EventGap.Place.Track);
            var jp = jobs.Find(j => j.fault == f); var ja = jobs.Find(j => j.fault == alt);
            Check(jp != null && jp.stall == null && jp.partHere && jp.part == 0, "the plugs he brought do for the plugs", jp != null ? jp.stall : "no job");
            Check(ja != null && ja.stall == "NO PART FOR IT WITH YOU", "an alternator nobody packed: not here", ja != null ? ja.stall : "no job");
            var est = Workbench.ForRepair(s, car, f);
            var no = Workbench.ForRepair(s, car, alt);
            Check(est.trunk == plugs && est.partCost == 0 && est.stall == null && no.stall != null, "and the bench says the same", est.stall + " / " + no.stall);
            Check(jp != null && jp.need == est.need && jp.lo == est.minLo * est.steps && jp.hi == est.minHi * est.steps, "the tile's hours and odds are the bench's own", jp != null ? jp.lo + "-" + jp.hi + " " + jp.need : "");
            int money = s.money;
            BenchDice(1);
            var roll = Workbench.DoRepairStep(s, car, f);
            Check(roll.outcome != Workbench.Outcome.Stalled && s.money == money && !s.partsShelf.Contains(plugs) && !s.evPacked.Contains(EventGap.PartKey(plugs)), "the part comes out of the trunk, and costs nothing twice", roll.line);
            // at home the shop is open
            var c = GapCopy(s, out _); EventGap.Drive(c, EventGap.Of(c, ev), EventGap.Place.Home);
            var hj = EventGap.Jobs(c, c.ActiveCar, EventGap.Place.Home).Find(j => j.fault.id == "alternator");
            Check(hj != null && hj.stall == null && hj.part > 0, "at home the alternator can be had", hj != null ? hj.stall + " " + hj.part : "no job");
            // sold off the shelf since: it is not in the trunk any more
            s.partsShelf.Clear();
            Check(EventGap.Loaded(s) == 2, "what was sold since is not in it", EventGap.Loaded(s));

            // an old career: nothing packed, the jack he has and the hand tools always there
            var old = GapCareer(ev, 0, out _); old.saveVersion = 37; old.evPacked = null; old.evTrack = null; old.tools.Add(Toolbox.Jack);
            LifeSimManager.MigrateToTrunk(old);
            Check(old.saveVersion == 38 && old.evPacked != null && old.evPacked.Count == 0 && old.evTrack == "" && EventGap.Packed(old, Toolbox.Jack), "a save from before: the floor jack and the hand tools are in it", old.saveVersion);
        }

        static void TestEventGapPatch()
        {
            Line("between the races - tape and a hammer:");
            var ev = Events.ById("rookie");
            var s = GapCareer(ev, 0, out var e);
            var car = s.ActiveCar;
            car.faults.Clear();
            foreach (var id in new[] { DamageModel.PanelId, DamageModel.BarId, DamageModel.LampId, DamageModel.GlassId, "bumper_crack", DamageModel.RadiatorId })
            {
                var f = BenchPlant(car, id, false);
                if (f == null) { Check(false, id + " can be planted"); return; }
                f.zone1 = DamageModel.ZFront; f.stage = 2f; f.mag = 5f;
            }
            var half = new Vector3(0.85f, 0.65f, 2.1f);
            var dents = new List<Dent>();
            float Deep() { CrashShape.DentsOf(car, null, 0f, half, dents); return dents.Count > 0 ? dents.Max(x => x.depth) : 0f; }
            var jobs = EventGap.Jobs(s, car, EventGap.Place.Track);
            EventGap.Job J(string id) => jobs.Find(x => x.fault.id == id);
            Check(J(DamageModel.PanelId).patch != null && J(DamageModel.BarId).patch != null && J(DamageModel.LampId).patch != null, "metal, bumper and lamp can be patched there");
            Check(J(DamageModel.GlassId).stall != null && J(DamageModel.GlassId).patch == null && J("bumper_crack").stall != null, "glass and a cracked cover only spoil the look: nobody offers to tape them", J(DamageModel.GlassId).stall);
            Check(J(DamageModel.RadiatorId).stall != null, "a radiator needs a radiator", J(DamageModel.RadiatorId).stall);
            foreach (var j in jobs) if (j.patch != null) Check(j.part == 0 && j.need == 0 && j.lo > 0 && j.hi > j.lo && j.hi <= 100, "    " + j.name + ": " + j.patch + ", " + EventGap.Range(j.lo, j.hi) + ", no odds");
            float deep = Deep(); var look = DamageLook.Read(car.faults, (DamageLedger)null);
            int now = Duty.NowOrd(s);
            BenchDice(100);
            foreach (var id in new[] { DamageModel.PanelId, DamageModel.BarId, DamageModel.LampId })
            {
                var j = J(id);
                int most = EventGap.PatchBlocks(s, car, j), before = Duty.NowOrd(s), took = EventGap.Patch(s, car, j);
                Check(took >= j.lo && took <= j.hi && Duty.NowOrd(s) - before <= most, "    " + j.patch + ": " + took + " min, no more blocks than it was asked for", Duty.NowOrd(s) - before + " of " + most);
            }
            Check(Duty.NowOrd(s) - now == 1, "all three go into one block, as at the bench", Duty.NowOrd(s) - now);
            Check(car.faults.Count == 6 && car.faults.Count(x => x.patched) == 3, "none of it is repaired: every fault is still on the car", car.faults.Count);
            Check(deep > 0f && Mathf.Abs(Deep() - deep * EventGap.Beaten) < 0.001f, "the metal is beaten back to " + EventGap.Beaten + " of its depth", deep + " > " + Deep());
            Check(!DamageLook.Read(car.faults, (DamageLedger)null).Equals(look), "the car looks it");
            jobs = EventGap.Jobs(s, car, EventGap.Place.Track);
            Check(J(DamageModel.PanelId).held && J(DamageModel.PanelId).hi == 0, "it is not offered twice");
            EventGap.WaitOut(s, EventGap.Of(s, ev));
            Check(car.faults.Count(x => x.patched) == 3, "it holds to the start");
            RunEventRace(s, 2);
            Check(car.faults.Count(x => x.patched) == 0 && Mathf.Abs(Deep() - deep) < 0.001f, "one race later the tape is off and the car is as bent as it was", car.faults.Count(x => x.patched));
        }

        /// <summary>The 12-22 rule on this page too: the same job, done right and done wrong. The page before the next race, the
        /// bench it opened and the log must not differ by a letter, a color or a place.</summary>
        static void TestEventGapSecret()
        {
            Line("between the races - a repair that took and one that did not look the same:");
            LifeSimManager.UseScratchSave("selftest.gap");
            try
            {
                LifeSimManager.StartNewGame("GAP", 30, LifeRules.DefaultJobIndex);
                var ev = Events.ById("rookie");
                var s0 = GapCareer(ev, 0, out _);
                var car0 = s0.ActiveCar; car0.id = BenchCar; s0.activeCar = BenchCar; car0.faults.Clear();
                Workbench.Skill(s0, Inspection.Comp.Engine); for (int i = 0; i < s0.sysSkill.Count; i++) s0.sysSkill[i] = 60f;
                BenchPlant(car0, "spark_plugs", false);
                BenchPlant(car0, "ball_joint", true);   // (one he has not found)
                var plugs = new SparePart { id = "gap_plugs", label = "USED PLUG SET", grade = 70, stat = "engine", add = 12, basePrice = 30 };
                s0.partsShelf.Clear(); s0.partsShelf.Add(plugs); s0.evPacked.Clear(); s0.evPacked.Add(EventGap.PartKey(plugs));
                s0.evEntries[0].plan.Add("spark_plugs");
                string world = JsonUtility.ToJson(s0);
                var seen = new string[2];
                for (int k = 0; k < 2; k++)
                {
                    var s = BenchLoad(world, out var car);
                    var f = Workbench.KnownRow(car, "spark_plugs");
                    var sb = new StringBuilder("eventgap\n");
                    sb.Append(BenchPage("eventgap", car, Inspection.Comp.Engine, "", "", null));
                    Check(sb.ToString().Contains("GAP_"), "(the page is built)", sb.Length);
                    Check(!sb.ToString().ToUpperInvariant().Contains("BALL JOINT"), "a fault he has not found is not on it");
                    for (int i = 0; i < 8; i++)
                    {
                        var est = Workbench.ForRepair(s, car, f);
                        if (est.goOver || est.stall != null) break;
                        BenchDice(k == 0 ? 1 : 100);
                        var r = Workbench.DoRepairStep(s, car, f);
                        sb.Append(BenchVisible(s, car, r)).Append("inspect\n").Append(BenchPage("inspect", car, est.comp, est.sub != null ? est.sub.key : "", f.id, r));
                        sb.Append("eventgap\n").Append(BenchPage("eventgap", car, Inspection.Comp.Engine, "", "", null));
                    }
                    Check(EventGap.Jobs(s, car, EventGap.Here(s, EventGap.Of(s, ev))).Find(j => j.fault == f)?.together == true, "every step done: the tile says so, and no more" + (k == 0 ? "" : " (done wrong)"));
                    // (a hand that could not go over it can still say it is done, there and at home)
                    var low = BenchLoad(JsonUtility.ToJson(s), out var lowCar);
                    Workbench.Skill(low, Inspection.Comp.Engine); for (int i = 0; i < low.sysSkill.Count; i++) low.sysSkill[i] = 0f;
                    foreach (EventGap.Place p in new[] { EventGap.Place.Track, EventGap.Place.Home })
                    {
                        var j = EventGap.Jobs(low, lowCar, p).Find(x => x.fault.id == "spark_plugs");
                        Check(j != null && j.together && j.stall == null && j.hi == 0, p + ": all back together is never shut off for want of skill", j == null ? "no tile" : j.stall ?? "" + j.hi);
                    }
                    sb.Append("eventgap\n").Append(BenchPage("eventgap", car, Inspection.Comp.Engine, "", "", null));
                    Workbench.CallDone(s, car, f);
                    sb.Append(BenchVisible(s, car, null)).Append("eventgap\n").Append(BenchPage("eventgap", car, Inspection.Comp.Engine, "", "", null));
                    seen[k] = sb.ToString();
                    Check(car.faults.Exists(x => x.id == "spark_plugs") == (k == 1), k == 0 ? "done right it is gone" : "done wrong it is still there, and goes to the start with him");
                }
                string df = BenchDiff(seen[0], seen[1]);
                Check(df == null, "right = wrong, on this page, on the bench and in the log (" + seen[0].Length + " letters)", df);
            }
            finally { BenchHoldSaves(false); LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
        }

        /// <summary>The LAB row off: the game as it was.</summary>
        static void TestEventGapOff()
        {
            Line("between the races - the LAB row off:");
            string bad = null;
            foreach (var ev in Events.All)
                for (int r = 0; r + 1 < ev.races.Length; r++)
                {
                    var s = GapCareer(ev, r, out var e);
                    int start = Events.RaceOrd(ev, e.edition, r + 1);
                    if (EventGap.Out(s) || !string.IsNullOrEmpty(s.evTrack)) bad = ev.shortName + ": left at the track";
                    while (Duty.NowOrd(s) < start) { if (SkipAsk.In(s, 1).Exists(m => m.kind == SkipAsk.Event)) bad = ev.shortName + ": asked for a road there is not"; SkipSpend(s); }
                    if (!Events.DueNow(s).Valid || Events.PlaceOf(e, r + 1) != Events.Pending) bad = ev.shortName + " R" + (r + 2) + ": not at the start";
                    if (EventGap.PackFor(ev, e, r)) bad = ev.shortName + ": asked to pack";
                }
            Check(bad == null, "no road, no trunk, no no-show at home: every race can be started from the house", bad);
        }
    }
}
