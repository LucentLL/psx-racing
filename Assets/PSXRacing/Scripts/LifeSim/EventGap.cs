using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// BETWEEN TWO RACES OF AN EVENT (life148; owner, 2026-12-27: "attempting to repair cars between events like Rookie Cup is
    /// interesting. Repairing Day to day and week to week is already a feature, but maybe timelines can be made more visible
    /// during events, similar to a rally game between stages"). The hours from now to the next start, what is in them (a night's
    /// sleep, a shift, a meet), what he knows is wrong with the car, and what of that can be done where he is:
    ///   AT THE TRACK  the tools and parts he brought (<see cref="Packed"/>), on stands; the body only gets PATCHED there, with
    ///                 what a trackside crew has: tape, a hammer, a lamp, the bumper bolted back on. The real body work stays
    ///                 the paint shop's (<see cref="BodyShop"/>).
    ///   HOME          everything he owns. The drive takes a block.
    /// No second repair system: a job here IS a job of the bench (<see cref="Workbench"/>), its time and its odds are the bench's
    /// own, and the bench's rule holds: never whether it worked, never a fault he has not found.
    /// LAB row "eventgap", OFF until the owner has seen the pictures. PSX_EVENTGAP=1.
    /// </summary>
    public static class EventGap
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_EVENTGAP") == "1";

        public enum Place { Track, Home }

        // =================== the numbers, in one place ===================
        /// <summary>He stays at the track for as many blocks as this at most; a longer wait (next weekend's race) is spent at home.</summary>
        public const int StayBlocks = 9;
        /// <summary>From this many blocks on the page counts days.</summary>
        public const int DaysFrom = 13;

        /// <summary>From here to the next start.</summary>
        public class Gap
        {
            public EventDef ev;
            public EventEntry entry;
            /// <summary>The race he is waiting for, and the one before it.</summary>
            public int next, last;
            /// <summary>Blocks (Duty.Ord): the one the clock is in, the one the race is in.</summary>
            public int now, start;
            public int Blocks => Mathf.Max(0, start - now);
            public int Days => Mathf.Max(0, start / LifeRules.SlotCount - now / LifeRules.SlotCount);
            public bool InDays => Blocks >= DaysFrom;
        }

        /// <summary>The wait he is in with this event: at least one of its races is behind him, one is ahead. Null: none.</summary>
        public static Gap Of(LifeState s, EventDef ev)
        {
            var e = Events.ActiveEntry(s, ev);
            int r = Events.NextPending(e, ev);
            if (r < 1 || e.inFlight >= 0) return null;
            int start = Events.RaceOrd(ev, e.edition, r), now = Duty.NowOrd(s);
            return start < now ? null : new Gap { ev = ev, entry = e, next = r, last = r - 1, now = now, start = start };
        }

        /// <summary>The next one to come, of every event he is in the middle of.</summary>
        public static Gap Next(LifeState s)
        {
            Gap best = null;
            if (s != null && s.evEntries != null)
                foreach (var e in s.evEntries)
                {
                    var g = e != null && !e.closed && !e.withdrawn ? Of(s, Events.ById(e.id)) : null;
                    if (g != null && (best == null || g.start < best.start)) best = g;
                }
            return best;
        }

        // =================== where he is, and the road ===================

        /// <summary>That race is a drive from home: a mountain road, a block each way. (Charlotte's races start round the corner:
        /// there he is home between them, with every tool he has.)</summary>
        public static bool Away(EventDef ev, int r) { int v = ev != null ? Events.VenueOf(ev, r) : -1; return v >= 0 && !TrackCatalog.At(v).city; }

        /// <summary>He has not driven home since the race, or has driven out to the next one already.</summary>
        public static bool AtTrack(LifeState s, Gap g) => g != null && s != null && s.evTrack == g.entry.Key && g.Blocks <= StayBlocks && Away(g.ev, g.next);
        public static Place Here(LifeState s, Gap g) => AtTrack(s, g) ? Place.Track : Place.Home;

        /// <summary>He is standing in the paddock now: only what he brought, and no way to the house but the road.</summary>
        public static bool Out(LifeState s)
        {
            if (!On || s == null || string.IsNullOrEmpty(s.evTrack)) return false;
            var e = Events.ByKey(s, s.evTrack);
            return e != null && AtTrack(s, Of(s, Events.ById(e.id)));
        }

        /// <summary>He would have to be on the road in the block before the start.</summary>
        public static bool NeedsRoad(LifeState s, Gap g) => On && g != null && Away(g.ev, g.next) && !AtTrack(s, g);

        /// <summary>Is there time to go there? Home is worth the road when a block is left between the two drives.</summary>
        public static bool CanGo(LifeState s, Gap g, Place to) => to == Here(s, g) || (to == Place.Home ? g.Blocks >= 3 : g.Blocks >= 1 && g.Blocks <= StayBlocks && Away(g.ev, g.next));

        /// <summary>Down the road, home or back to the track: a block of the day.</summary>
        public static void Drive(LifeState s, Gap g, Place to)
        {
            if (to == Place.Home) s.evTrack = "";
            var car = s.ActiveCar;
            if (car != null) { Toolbox.SetRaise(s, car, Toolbox.Raise.Ground); car.benchLeft = 0; }
            // (there before the block is over: the start is no longer missed, see Settle)
            if (to == Place.Track) s.evTrack = g.entry.Key;
            LifeRules.SpendActivitySlot(s, LifeRules.ActDrive);
        }

        /// <summary>A race of his has been banked and its block spent (LifeRules.ApplyRaceResult): the tape has done its one race,
        /// and with the next start a day away he and the car are still at the track.</summary>
        public static void AfterRace(LifeState s, string key, OwnedCar car)
        {
            if (!On || s == null || string.IsNullOrEmpty(key)) return;
            var e = Events.ByKey(s, key);
            var g = e != null ? Of(s, Events.ById(e.id)) : null;
            bool stays = g != null && g.Blocks >= 1 && g.Blocks <= StayBlocks && Away(g.ev, g.last) && Away(g.ev, g.next) &&
                         car != null && car == s.ActiveCar && LifeRules.DriveRefusal(s, car) == null && !CrashFates.PageDue(s);
            s.evTrack = stays ? key : "";
            if (stays) car.benchLeft = 0;   // (what was left of a morning at home)
        }

        /// <summary>The tape comes off after a race, whichever it was.</summary>
        public static void Unpatch(OwnedCar car)
        {
            if (car != null && car.faults != null) foreach (var f in car.faults) if (f != null) f.patched = false;
        }

        /// <summary>The clock has moved (Duty.Settle, after every block spent or slept): a start he could no longer reach from home
        /// is a no-show now, not at midnight; and a wait that is over is over.</summary>
        public static void Settle(LifeState s)
        {
            if (!On || s == null || s.evEntries == null) return;
            int now = Duty.NowOrd(s);
            foreach (var e in s.evEntries.ToArray())
            {
                if (e == null || e.closed || e.withdrawn || e.inFlight >= 0) continue;
                var ev = Events.ById(e.id);
                int r = ev != null ? Events.NextPending(e, ev) : -1;
                if (r < 1 || s.evTrack == e.Key || !Away(ev, r) || Events.RaceOrd(ev, e.edition, r) > now) continue;
                Events.StillAtHome(s, e, ev, r);
            }
            if (string.IsNullOrEmpty(s.evTrack)) return;
            var at = Events.ByKey(s, s.evTrack);
            // (on the grid: not over yet)
            if (at != null && at.inFlight >= 0) return;
            if (at == null || !AtTrack(s, Of(s, Events.ById(at.id)))) s.evTrack = "";
        }

        // =================== rest ===================

        /// <summary>What a plate costs at the stand in the paddock.</summary>
        public const int TrackMeal = 8;

        /// <summary>The blocks the next rest takes: the sleep the hours begin with, or one.</summary>
        public static int RestBlocks(Lane[] blocks) => blocks.Length > 1 && blocks[0] == Lane.Sleep && blocks[1] == Lane.Sleep ? 2 : 1;

        /// <summary>The first stretch of the hours, slept: the night as they have it, else one block of rest. At the track he eats at
        /// the stand first, once a day.</summary>
        public static void RestOnce(LifeState s, Lane[] blocks)
        {
            if (Out(s) && !s.ateToday && s.money >= TrackMeal)
            {
                s.money -= TrackMeal;
                s.ateToday = true; s.daysSinceEat = 0; s.lastMealTier = "regular";
                s.calendarLog.Add(LifeRules.LogDate(s.day) + ": a plate at the stand in the paddock (" + MenuKit.Money(TrackMeal) + ")");
            }
            bool sleeps = blocks.Length > 0 && blocks[0] == Lane.Sleep, two = RestBlocks(blocks) == 2;
            if (sleeps && (two && s.slotIndex == LifeRules.EveningSlot || !two && s.slotIndex == LifeRules.NightSlot)) LifeRules.SleepToDawn(s);
            else if (sleeps) LifeRules.Sleep(s);
            else LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
        }

        /// <summary>Nothing to do to the car: he rests, sleeps and drives as the hours have it, up to the start.</summary>
        public static void WaitOut(LifeState s, Gap g)
        {
            for (int guard = 0; guard < 80; guard++)
            {
                var now = Of(s, g.ev);
                if (now == null || now.next != g.next || now.Blocks == 0) return;
                var blocks = Blocks(s, now, Here(s, now), true);
                if (blocks[0] == Lane.Drive) Drive(s, now, Place.Track); else RestOnce(s, blocks);
            }
        }

        /// <summary>Why this car cannot be driven to that start, or null: it does not run, it is not his to drive now, the rule
        /// turns it away.</summary>
        public static string CarRefusal(LifeState s, Gap g, OwnedCar car) => LifeRules.DriveRefusal(s, car) ?? Events.CarRefusal(g.ev, car, g.entry);

        /// <summary>The bench's own minutes left of a block that is paid for already.</summary>
        public static int Rest(LifeState s, OwnedCar car) => car != null && Inspection.OpenToday(s, car) ? Mathf.Clamp(car.benchLeft, 0, Workbench.BlockMin) : 0;
        public static int MinutesLeft(LifeState s, OwnedCar car, Gap g) => g.Blocks * Workbench.BlockMin + Rest(s, car);

        // =================== what is in the trunk ===================

        /// <summary>What may lie in a trunk: not a two-post lift.</summary>
        public static bool Packs(string tool) => tool != Toolbox.Lift;

        /// <summary>Is this tool in the trunk? (The floor jack and its stands always are, once he has them.)</summary>
        public static bool Packed(LifeState s, string tool) => Packs(tool) && Toolbox.Owned(s, tool) && (tool == Toolbox.Jack || s.evPacked != null && s.evPacked.Contains(tool));

        /// <summary>A part off his shelf that is in the trunk and does for this fault, or null.</summary>
        public static SparePart PartFor(LifeState s, string faultId)
        {
            if (s != null && s.partsShelf != null && s.evPacked != null)
                foreach (var p in s.partsShelf) if (p != null && s.evPacked.Contains(PartKey(p)) && Spares.Covers(p, faultId)) return p;
            return null;
        }
        public static string PartKey(SparePart p) => "part:" + p.id;

        /// <summary>How much there is room for beside the jack, the hand tools and the tape, and what each thing takes of it.</summary>
        public const int TrunkRoom = 8;
        public static int Takes(string tool) => 1;
        static readonly Dictionary<string, int> PartRoom = new Dictionary<string, int>
        {
            ["USED PLUG SET"] = 1, ["AIR FILTER + HOSES"] = 1, ["COIL + LEADS"] = 1, ["RATTLE CAN + PRIMER"] = 1, ["USED ALTERNATOR"] = 1, ["TAIL LIGHT + TRIM"] = 1,
            ["STARTER + BATTERY"] = 2, ["SINGLE STEEL WHEEL"] = 2, ["USED RADIATOR"] = 3, ["PART-WORN PAIR"] = 3, ["USED CLUTCH + FLYWHEEL"] = 3, ["MATCHED SET + TYRES"] = 6,
        };
        static readonly HashSet<string> Small = new HashSet<string> { "brakes", "suspension" };
        /// <summary>0: it does not go in a trunk (a door, an engine, a bumper).</summary>
        public static int Takes(SparePart p) => p == null ? 0 : PartRoom.TryGetValue(p.label ?? "", out int n) ? n : p.IsUpgrade && Small.Contains(p.upgradeKind) ? 3 : 0;

        /// <summary>What is in it now, of <see cref="TrunkRoom"/>. What was sold or fitted since is forgotten.</summary>
        public static int Loaded(LifeState s)
        {
            if (s.evPacked == null) { s.evPacked = new List<string>(); return 0; }
            int n = 0;
            for (int i = s.evPacked.Count - 1; i >= 0; i--)
            {
                string k = s.evPacked[i];
                int takes = 0;
                if (k != null && k.StartsWith("part:")) { var p = s.partsShelf != null ? s.partsShelf.Find(x => x != null && PartKey(x) == k) : null; takes = Takes(p); }
                else if (k != null && k != Toolbox.Jack && Packs(k) && Toolbox.Owned(s, k)) takes = Takes(k);
                if (takes == 0 || n + takes > TrunkRoom) s.evPacked.RemoveAt(i); else n += takes;
            }
            return n;
        }

        /// <summary>In, or out again. False: there is no room for it.</summary>
        public static bool Pack(LifeState s, string key, int takes)
        {
            int full = Loaded(s);
            if (s.evPacked.Remove(key)) return true;
            if (takes < 1 || full + takes > TrunkRoom) return false;
            s.evPacked.Add(key);
            return true;
        }

        /// <summary>Has he anything to choose from: a tool beside the jack, a part that goes in a trunk?</summary>
        public static bool AnythingToPack(LifeState s)
        {
            foreach (var t in Toolbox.All) if (t.id != Toolbox.Jack && Packs(t.id) && Toolbox.Owned(s, t.id)) return true;
            return s.partsShelf != null && s.partsShelf.Exists(p => Takes(p) > 0);
        }

        /// <summary>The trunk matters for this race: it is a drive away, and he may stay there for the one after it.</summary>
        public static bool PackFor(EventDef ev, EventEntry e, int r) =>
            On && ev != null && e != null && r >= 0 && r + 1 < ev.races.Length && Away(ev, r) && Away(ev, r + 1) &&
            Events.RaceOrd(ev, e.edition, r + 1) - Events.RaceOrd(ev, e.edition, r) - 1 <= StayBlocks;

        /// <summary>A part out of the trunk onto the car, for the job on this fault: it gives what a part of its grade gives.</summary>
        public static void TakePart(LifeState s, OwnedCar car, CarFault f, SparePart p)
        {
            s.partsShelf.Remove(p);
            s.evPacked.Remove(PartKey(p));
            foreach (var x in car.faults) if (x != null && x.id == f.id) x.add = Junkyard.EffectiveAdd(x.add, p.grade);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + Shown.Of(p.label) + " out of the trunk, for the " + car.displayName);
        }

        /// <summary>The tools he has there, the car as high as they lift it.</summary>
        public static Toolbox.Access AccessAt(LifeState s, OwnedCar car, Place at)
        {
            bool home = at == Place.Home;
            return new Toolbox.Access
            {
                lift = home && Toolbox.Owned(s, Toolbox.Lift),
                impact = home ? Toolbox.Owned(s, Toolbox.Impact) : Packed(s, Toolbox.Impact),
                scope = home ? Toolbox.Owned(s, Toolbox.Scope) : Packed(s, Toolbox.Scope),
                lamp = home ? Toolbox.Owned(s, Toolbox.Lamp) : Packed(s, Toolbox.Lamp),
                stands = Toolbox.Owned(s, Toolbox.Jack),
                raise = home && Toolbox.Owned(s, Toolbox.Lift) ? Toolbox.Raise.Lift : Toolbox.Owned(s, Toolbox.Jack) ? Toolbox.Raise.Stands : Toolbox.Raise.Ground,
            };
        }

        // =================== what can be done ===================

        /// <summary>
        /// What tape, a hammer and a lamp do for a bent car, and how long it takes: it is not repaired, it gets through ONE race
        /// (<see cref="CarFault.patched"/>, <see cref="Unpatch"/>). Only what the car is better for in that race stands here:
        ///   the metal is beaten back far enough for the panels to stay on and shut (CrashShape.DentsOf, <see cref="Beaten"/>);
        ///   the bumper bar stands where it should and takes the next hit as a whole one (DamageLedger.CarriedBars);
        ///   the lamp gives light (DamageLook.Read).
        /// </summary>
        static readonly Dictionary<string, (string how, int lo, int hi)> Patches = new Dictionary<string, (string, int, int)>
        {
            [DamageModel.PanelId] = ("HAMMER IT CLEAR", 40, 90), [VisualOnly.PanelId] = ("HAMMER + TAPE", 30, 60),
            [DamageModel.BarId] = ("REFIT THE BUMPER", 45, 100), [DamageModel.LampId] = ("TAPE A LAMP IN", 20, 45),
        };
        /// <summary>How deep a dent still is that was beaten back at the track.</summary>
        public const float Beaten = 0.6f;
        /// <summary>What spoils the look and nothing else: nobody spends an hour of a race weekend on it.</summary>
        static readonly HashSet<string> LooksOnly = new HashSet<string> { "bumper_dent", "bumper_crack", VisualOnly.LampId, VisualOnly.GlassId, DamageModel.GlassId, "paint_fade", "paint_bubble", "minor_rust" };

        /// <summary>Tape and a hammer on this fault: it holds for the next race, whatever else happens. No odds. The bench's clock.</summary>
        public static int Patch(LifeState s, OwnedCar car, Job j)
        {
            int took = Mathf.RoundToInt(Mathf.Lerp(j.lo, j.hi, Workbench.U01()) / 5f) * 5;
            Workbench.Spend(s, car, took);
            foreach (var f in car.faults) if (f != null && f.id == j.fault.id) f.patched = true;
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": patched up " + j.fault.label + " for the next race (" + car.displayName + ")");
            return took;
        }
        /// <summary>The blocks of the day that can take at worst (as Workbench.BlocksAtMost).</summary>
        public static int PatchBlocks(LifeState s, OwnedCar car, Job j)
        {
            bool open = Inspection.OpenToday(s, car);
            int over = j.hi - (open ? Mathf.Max(0, car.benchLeft) : Workbench.BlockMin);
            return (open ? 0 : 1) + (over > 0 ? Mathf.CeilToInt(over / (float)Workbench.BlockMin) : 0);
        }

        public class Job
        {
            public CarFault fault;
            public string name = "";
            /// <summary>Tape and a hammer, in one's own words; null = the whole job, at the bench.</summary>
            public string patch;
            /// <summary>All that is left of it, from the shortest to the longest the bench allows for.</summary>
            public int lo, hi;
            /// <summary>The next step's own chance (percent), and the steps.</summary>
            public int need, step, steps;
            /// <summary>What the part costs; 0 = it is in hand, or there is none.</summary>
            public int part;
            public bool partHere;
            /// <summary>Why it cannot be done there, or null.</summary>
            public string stall;
            /// <summary>Patched already: nothing more to do before the next race.</summary>
            public bool held;
            /// <summary>Every step is done: there is only to say so, or to go over it again. No hours are laid out for that.</summary>
            public bool together;
            public Workbench.Estimate est;
            /// <summary>It is in the plan, and there are not even the hours it takes at least (<see cref="Lay"/>).</summary>
            public bool late;
            /// <summary>...and not even an hour to begin it: the jobs before it take them all.</summary>
            public bool never;
        }

        /// <summary>The faults he knows of, as jobs at that place. What can be done first, the rest under it.</summary>
        public static List<Job> Jobs(LifeState s, OwnedCar car, Place at)
        {
            var l = new List<Job>();
            if (s == null || car == null) return l;
            var acc = AccessAt(s, car, at);
            foreach (var f in FaultView.KnownList(car))
            {
                if (l.Exists(x => x.fault.id == f.id)) continue;
                var j = new Job { fault = f, name = Shown.Of(f.label).ToUpperInvariant() };
                j.held = f.patched;
                bool tape = Patches.TryGetValue(f.id, out var p);
                if (tape && (at == Place.Track || f.patched)) Tape();
                else if (at == Place.Track && LooksOnly.Contains(f.id)) j.stall = "LOOKS ONLY: IT RACES AS IT IS";
                else
                {
                    var e = j.est = Workbench.ForRepair(s, car, f, acc);
                    int left = e.goOver ? 1 : Mathf.Max(1, e.steps - e.stepNo + 1);
                    j.together = e.goOver;
                    j.lo = e.goOver ? 0 : e.minLo * left; j.hi = e.goOver ? 0 : e.minHi * left;
                    j.need = e.need; j.step = e.stepNo; j.steps = e.steps;
                    j.partHere = e.job != null && e.job.partInHand;
                    j.part = j.partHere ? 0 : e.partCost;
                    j.stall = e.stall != null && e.stall.StartsWith("Needs " + Inspection.Name(e.comp) + " ") ? "NEEDS " + Inspection.Name(e.comp) + " SKILL " + (e.stepNeed - Workbench.StallGap) : e.stall;
                    if (at == Place.Track && !j.partHere)
                    {
                        if (BodyShop.Sends(f.id) || f.stat == "paint") j.stall = "NOT AT A TRACK";
                        else if (PartFor(s, f.id) != null) { j.part = 0; j.partHere = true; if (j.stall != null && j.stall.StartsWith("No part")) j.stall = null; }
                        else if (j.stall == null || j.stall.StartsWith("No part")) j.stall = "NO PART FOR IT WITH YOU";
                    }
                    // (every step is done: saying so needs no skill, no part and no lift - only going over it does, and the bench says that)
                    if (j.together) j.stall = null;
                    // (at home too, when the bench can do nothing for it now: the tape is in the garage as well)
                    if (tape && j.stall != null) { j.est = null; j.stall = null; j.part = 0; j.partHere = false; j.need = 0; Tape(); }
                }
                void Tape() { j.patch = p.how; j.lo = j.held ? 0 : p.lo; j.hi = j.held ? 0 : p.hi; j.step = j.steps = 1; }
                l.Add(j);
            }
            int Rank(Job j) => j.stall != null ? 1 : 0;
            var sorted = new List<Job>();
            for (int k = 0; k < 2; k++) foreach (var j in l) if (Rank(j) == k) sorted.Add(j);
            return sorted;
        }

        // =================== the hours, laid out ===================

        /// <summary>What a block is for. (Work: his own, for the jobs.)</summary>
        public enum Lane { Work, Sleep, Drive }
        public class Seg
        {
            public Lane lane;
            /// <summary>Minutes from the left edge of the bar.</summary>
            public int from, to;
            /// <summary>The job it is (its number in the plan, from 1), and whether it is only "if it runs long".</summary>
            public int job;
            public bool maybe;
            /// <summary>The road, in words.</summary>
            public string word;
        }

        public class Plan
        {
            public readonly List<Seg> segs = new List<Seg>();
            /// <summary>The bar's length, and where the clock's own block begins on it (the bench's rest stands before it).</summary>
            public int total, rest;
            public int workLo, workHi, sleep, drive;
            /// <summary>How far the work may run past the start (0 = it fits however long it takes), and at least does.</summary>
            public int overHi, overLo;
        }

        /// <summary>
        /// The blocks from now to the start, one by one. THE ROAD: the drive to where he goes first, and - whoever is at home -
        /// the drive to the track in the last block, or he is not there at the start. THE NIGHT: NIGHT and DAWN; when the road
        /// takes the DAWN he goes to bed in the EVENING, or sleeps a short night if that is past. A night raced through is slept
        /// off first. Everything else is his own.
        /// </summary>
        public static Lane[] Blocks(LifeState s, Gap g, Place at, bool sleep)
        {
            int n = g.Blocks;
            var l = new Lane[n];
            bool going = at != Here(s, g) && n > 0, back = at == Place.Home && NeedsRoad(s, g, at) && n > 0;
            int first = 0, last = n;
            if (back) l[--last] = Lane.Drive;
            if (sleep && LifeRules.LateNightOwed(s) && last >= (going ? 3 : 2)) { l[0] = l[1] = Lane.Sleep; first = 2; }
            if (going && first < last) l[first++] = Lane.Drive;
            if (sleep)
                for (int i = first; i < last; i++)
                {
                    if ((g.now + i) % LifeRules.SlotCount != LifeRules.NightSlot) continue;
                    l[i] = Lane.Sleep;
                    if (i + 1 < last) l[i + 1] = Lane.Sleep;
                    else if (i > first && l[i - 1] == Lane.Work) l[i - 1] = Lane.Sleep;
                }
            return l;
        }
        /// <summary>...asked of a place he is only weighing up.</summary>
        static bool NeedsRoad(LifeState s, Gap g, Place at) => at == Place.Home && Away(g.ev, g.next);

        /// <summary>The chosen jobs in the hours there are, one after the other round the sleep and the road: solid as long as they
        /// take at least, lighter up to the longest.</summary>
        public static Plan Lay(LifeState s, OwnedCar car, Gap g, List<Job> jobs, Lane[] blocks)
        {
            const int B = Workbench.BlockMin;
            var p = new Plan { rest = Rest(s, car) };
            // (what is left of the bench's own block goes with the place he leaves)
            if (blocks.Length > 0 && blocks[0] == Lane.Drive) p.rest = 0;
            p.total = p.rest + blocks.Length * B;
            for (int b = 0; b < blocks.Length; b++)
            {
                if (blocks[b] == Lane.Work) continue;
                int at = p.rest + b * B;
                if (blocks[b] == Lane.Drive)
                {
                    p.drive += B;
                    p.segs.Add(new Seg { lane = Lane.Drive, from = at, to = at + B, word = b < blocks.Length - 1 && Here(s, g) == Place.Track ? "DRIVE HOME" : Here(s, g) == Place.Track ? "DRIVE BACK" : "TO THE TRACK" });
                    continue;
                }
                p.sleep += B;
                var prev = p.segs.Count > 0 ? p.segs[p.segs.Count - 1] : null;
                if (prev != null && prev.lane == Lane.Sleep && prev.to == at) prev.to += B;
                else p.segs.Add(new Seg { lane = Lane.Sleep, from = at, to = at + B });
            }
            bool Free(int minute) { int b = minute < p.rest ? -1 : (minute - p.rest) / B; return b < 0 || b < blocks.Length && blocks[b] == Lane.Work; }
            int cur = 0;
            void Put(int minutes, int job, bool maybe)
            {
                Seg run = null;
                for (int done = 0; done < minutes && cur < p.total; cur += 5)
                {
                    if (!Free(cur)) { run = null; continue; }
                    if (run == null) p.segs.Add(run = new Seg { lane = Lane.Work, from = cur, to = cur, job = job, maybe = maybe });
                    run.to = cur + 5; done += 5;
                }
            }
            int free = 0;
            for (int m = 0; m < p.total; m += 5) if (Free(m)) free += 5;
            for (int i = 0; i < jobs.Count; i++)
            {
                p.workLo += jobs[i].lo; p.workHi += jobs[i].hi;
                jobs[i].late = jobs[i].lo > 0 && p.workLo > free; jobs[i].never = jobs[i].late && p.workLo - jobs[i].lo >= free;
                Put(jobs[i].lo, i + 1, false);
            }
            // (what it may take on top stands behind all of it: the next job begins when this one is done, whenever that is)
            Put(p.workHi - p.workLo, 0, true);
            p.overLo = Mathf.Max(0, p.workLo - free); p.overHi = Mathf.Max(0, p.workHi - free);
            return p;
        }

        /// <summary>"5 h", "2 h 30".</summary>
        public static string Hours(int minutes)
        {
            int h = minutes / 60, m = minutes % 60;
            return h == 0 ? m + " MIN" : m == 0 ? h + " H" : h + " H " + m.ToString("00");
        }
        public static string Range(int lo, int hi) => hi < 60 ? lo + " - " + hi + " MIN" : Hours(lo) + " - " + Hours(hi);
    }
}
