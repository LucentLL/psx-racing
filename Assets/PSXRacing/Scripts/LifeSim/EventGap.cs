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

        // =================== where he is ===================

        /// <summary>He has not driven home since the race.</summary>
        public static bool AtTrack(LifeState s, Gap g) => g != null && s != null && s.evTrack == g.entry.Key && g.Blocks <= StayBlocks;
        public static Place Here(LifeState s, Gap g) => AtTrack(s, g) ? Place.Track : Place.Home;

        /// <summary>The bench's own minutes left of a block that is paid for already.</summary>
        public static int Rest(LifeState s, OwnedCar car) => car != null && Inspection.OpenToday(s, car) ? Mathf.Clamp(car.benchLeft, 0, Workbench.BlockMin) : 0;
        public static int MinutesLeft(LifeState s, OwnedCar car, Gap g) => g.Blocks * Workbench.BlockMin + Rest(s, car);

        // =================== what is in the trunk ===================

        /// <summary>What may lie in a trunk: not a two-post lift.</summary>
        public static bool Packs(string tool) => tool != Toolbox.Lift;

        /// <summary>Is this tool in the trunk? (The floor jack always is: it comes with the car.)</summary>
        public static bool Packed(LifeState s, string tool) => Packs(tool) && Toolbox.Owned(s, tool) && (tool == Toolbox.Jack || s.evPacked != null && s.evPacked.Contains(tool));

        /// <summary>A part off his shelf that is in the trunk and does for this fault, or null.</summary>
        public static SparePart PartFor(LifeState s, string faultId)
        {
            if (s != null && s.partsShelf != null && s.evPacked != null)
                foreach (var p in s.partsShelf) if (p != null && s.evPacked.Contains(PartKey(p)) && Spares.Covers(p, faultId)) return p;
            return null;
        }
        public static string PartKey(SparePart p) => "part:" + p.id;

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
                raise = home ? Toolbox.BestRaise(s) : Toolbox.Raise.Stands,
            };
        }

        // =================== what can be done ===================

        /// <summary>What tape, a hammer and a lamp do for a bent car, and how long it takes: it is not repaired, it gets through a race.</summary>
        static readonly Dictionary<string, (string how, int lo, int hi)> Patches = new Dictionary<string, (string, int, int)>
        {
            [DamageModel.PanelId] = ("HAMMER IT CLEAR", 40, 90), [VisualOnly.PanelId] = ("HAMMER + TAPE", 30, 60),
            [DamageModel.BarId] = ("REFIT THE BUMPER", 45, 100), ["bumper_dent"] = ("REFIT THE BUMPER", 30, 70), ["bumper_crack"] = ("TAPE THE BUMPER", 20, 45),
            [DamageModel.LampId] = ("TAPE A LAMP IN", 20, 45), [VisualOnly.LampId] = ("TAPE THE LAMP", 10, 25),
            [DamageModel.GlassId] = ("TAPE THE GLASS", 20, 45), [VisualOnly.GlassId] = ("TAPE THE GLASS", 15, 30),
        };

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
                if (at == Place.Track && Patches.TryGetValue(f.id, out var p))
                {
                    j.patch = p.how; j.lo = p.lo; j.hi = p.hi; j.step = j.steps = 1;
                }
                else
                {
                    var e = j.est = Workbench.ForRepair(s, car, f, acc);
                    int left = e.goOver ? 1 : Mathf.Max(1, e.steps - e.stepNo + 1);
                    j.lo = e.minLo * left; j.hi = e.minHi * left;
                    j.need = e.need; j.step = e.stepNo; j.steps = e.steps;
                    j.partHere = e.job != null && e.job.partInHand;
                    j.part = j.partHere ? 0 : e.partCost;
                    j.stall = e.stall != null && e.stall.StartsWith("Needs " + Inspection.Name(e.comp) + " ") ? "NEEDS " + Inspection.Name(e.comp) + " SKILL " + (e.stepNeed - Workbench.StallGap) : e.stall;
                    if (at == Place.Track && !j.partHere)
                    {
                        if (BodyShop.Sends(f.id) || f.id == "minor_rust" || f.stat == "paint") j.stall = "NOT AT A TRACK";
                        else if (PartFor(s, f.id) != null) { j.part = 0; j.partHere = true; if (j.stall != null && j.stall.StartsWith("No part")) j.stall = null; }
                        else if (j.stall == null || j.stall.StartsWith("No part")) j.stall = "NO PART FOR IT WITH YOU";
                    }
                }
                l.Add(j);
            }
            int Rank(Job j) => j.stall != null ? 1 : 0;
            var sorted = new List<Job>();
            for (int k = 0; k < 2; k++) foreach (var j in l) if (Rank(j) == k) sorted.Add(j);
            return sorted;
        }

        // =================== the hours, laid out ===================

        public enum Lane { Work, Sleep, Drive }
        public class Seg
        {
            public Lane lane;
            /// <summary>Minutes from the left edge of the bar.</summary>
            public int from, to;
            /// <summary>The job it is (its number in the plan, from 1), and whether it is only "if it runs long".</summary>
            public int job;
            public bool maybe;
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

        /// <summary>The blocks he sleeps in from now to the start: every NIGHT with its DAWN; a night raced through is slept off.</summary>
        public static bool SleepsIn(LifeState s, Gap g, int ord)
        {
            int slot = ord % LifeRules.SlotCount;
            if (LifeRules.LateNightOwed(s) && ord - g.now < 2) return true;
            // (a race in that very NIGHT is not slept through, and neither is the DAWN before one in it)
            return slot == LifeRules.NightSlot && ord + 1 < g.start || slot == LifeRules.DawnSlot && ord > g.now;
        }

        /// <summary>The chosen jobs in the hours there are, one after the other round the sleep: solid as long as they take at
        /// least, lighter up to the longest.</summary>
        public static Plan Lay(LifeState s, OwnedCar car, Gap g, List<Job> jobs, bool sleep, bool drive)
        {
            var p = new Plan { rest = Rest(s, car) };
            p.total = p.rest + g.Blocks * Workbench.BlockMin;
            var busy = new bool[g.Blocks];
            if (drive && g.Blocks > 0) { busy[0] = true; p.drive = Workbench.BlockMin; p.rest = 0; p.total = g.Blocks * Workbench.BlockMin; p.segs.Add(new Seg { lane = Lane.Drive, from = 0, to = Workbench.BlockMin }); }
            for (int b = 0; b < g.Blocks; b++)
            {
                if (busy[b] || !sleep || !SleepsIn(s, g, g.now + b)) continue;
                busy[b] = true;
                p.sleep += Workbench.BlockMin;
                int at = p.rest + b * Workbench.BlockMin;
                var prev = p.segs.Count > 0 ? p.segs[p.segs.Count - 1] : null;
                if (prev != null && prev.lane == Lane.Sleep && prev.to == at) prev.to += Workbench.BlockMin;
                else p.segs.Add(new Seg { lane = Lane.Sleep, from = at, to = at + Workbench.BlockMin });
            }
            bool Free(int minute) { int b = minute < p.rest ? -1 : (minute - p.rest) / Workbench.BlockMin; return b < 0 || b < busy.Length && !busy[b]; }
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
                jobs[i].late = p.workLo > free; jobs[i].never = p.workLo - jobs[i].lo >= free;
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
