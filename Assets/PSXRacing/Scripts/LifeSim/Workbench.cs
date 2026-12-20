using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>A repair the player has under way on the bench: which fault, how
    /// many steps the job is, how many are done, and whether the part is in hand.
    /// Kept on the car (<see cref="OwnedCar.benchJobs"/>) so a stopped or stalled
    /// job keeps its progress across blocks and days.</summary>
    [Serializable]
    public class BenchJob
    {
        public string faultId = "";
        public int steps = 1;
        public int done;
        /// <summary>The part is bought and on the bench. A mishap can ruin it.</summary>
        public bool partInHand;
        public int partCost;
        public int startedDay;
    }

    /// <summary>
    /// INSPECT-1220 (owner, 2026-12-20, slides 7-10): inspecting and repairing as an
    /// OPENLY SHOWN SKILL CHECK, like a tabletop game. Before anything is spent the
    /// player sees his skill for that system, the tools and part the work needs and
    /// whether he has them, the chance (rounded to 5 % - and that rounded number IS
    /// the number the die is rolled against), the time as a range (wider the less
    /// skilled), how often it runs long, and what can go wrong. Then the d100 is
    /// rolled in front of him: NEEDED, ROLLED, WHAT HAPPENED.
    ///
    /// Built on the game's own pieces, nothing beside them: the eight systems and
    /// their checks are <see cref="Inspection"/>'s, the tools are <see cref="Toolbox"/>'s,
    /// the faults, their difficulty and their DIY part price are <see cref="FaultCatalog"/>'s,
    /// time is the day's six blocks (<see cref="LifeRules.SpendActivitySlot(LifeState,string)"/>),
    /// a finished repair goes through the same three lines a finished DIY job does
    /// (<see cref="LifeRules.FinishFaultRepair"/>), and a mishap is a new fault with the
    /// existing cause <see cref="FaultCause.Workmanship"/>.
    ///
    /// Skill per system (<see cref="LifeState.sysSkill"/>) starts, in an old save, at
    /// the one general skill the game had (<see cref="LifeState.mechSkill"/>); doing
    /// the work grows that system's skill, and a quarter of it the general one, which
    /// the upgrade and parts gates still read.
    ///
    /// LAB row "inspectbench" (PSX_INSPECT_BENCH=0: the old two-page inspection).
    /// </summary>
    public static class Workbench
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_INSPECT_BENCH") != "0";

        /// <summary>A block of the day is four hours of work on the bench.</summary>
        public const int BlockMin = 240;

        // ------------------------------------------------------------------ skill
        static void Ensure(LifeState s)
        {
            if (s.sysSkill == null) s.sysSkill = new List<float>();
            while (s.sysSkill.Count < Inspection.Order.Length) s.sysSkill.Add(s.mechSkill);
        }

        public static float Skill(LifeState s, Inspection.Comp c)
        {
            if (s == null) return 0f;
            Ensure(s);
            return Mathf.Clamp(s.sysSkill[(int)c], 0f, 100f);
        }

        public static int SkillPts(LifeState s, Inspection.Comp c) => Mathf.FloorToInt(Skill(s, c));

        public static string SkillWord(float k) =>
            k < 15f ? "NOVICE" : k < 35f ? "HANDY" : k < 55f ? "CAPABLE" : k < 75f ? "SKILLED" : k < 90f ? "EXPERT" : "MASTER";

        public static void Grow(LifeState s, Inspection.Comp c, float amount)
        {
            if (s == null || amount <= 0f) return;
            Ensure(s);
            s.sysSkill[(int)c] = Mathf.Min(100f, s.sysSkill[(int)c] + amount);
            s.mechSkill = Mathf.Min(100f, s.mechSkill + amount * 0.25f);
        }

        // ------------------------------------------------------------------ the estimate
        public class Factor { public string what; public int pct; }

        public class Estimate
        {
            public bool repair;
            public Inspection.Comp comp;
            public Inspection.Sub sub;
            public CarFault fault;
            public BenchJob job;
            /// <summary>The number the d100 must come in at or under (5..95).</summary>
            public int need;
            /// <summary>A roll above 100 - fumble is a mishap.</summary>
            public int fumble;
            public string mishapWhat = "";
            public int minLo, minHi;
            /// <summary>Chance the work runs past the top of the range.</summary>
            public int longPct;
            public readonly List<Factor> factors = new List<Factor>();
            /// <summary>Why the work cannot go on now (a tool, the car on its wheels,
            /// a part not paid for, the skill too far short). Null = it can.</summary>
            public string stall;
            /// <summary>The step's own skill line (repairs).</summary>
            public int stepNeed;
            public int partCost;
            public int stepNo, steps;
            /// <summary>The first step the player's present skill cannot attempt, or -1.</summary>
            public int stallsAtStep = -1;
        }

        static int Round5(float pct) => Mathf.Clamp(Mathf.RoundToInt(pct / 5f) * 5, 5, 95);

        static bool Dark(LifeState s) =>
            s.slotIndex == LifeRules.EveningSlot || s.slotIndex == LifeRules.NightSlot || s.slotIndex == LifeRules.DawnSlot;

        /// <summary>Light, grime and where the car stands: the shared part of every estimate.</summary>
        static float Surroundings(LifeState s, OwnedCar car, Toolbox.Access acc, bool underside, Estimate e)
        {
            float p = 0f;
            if (acc.lamp) { p += 0.05f; e.factors.Add(new Factor { what = "lamp", pct = 5 }); }
            else if (Dark(s)) { p -= 0.10f; e.factors.Add(new Factor { what = "bare bulb", pct = -10 }); }
            if (underside)
            {
                if (acc.raise == Toolbox.Raise.Lift) { p += 0.15f; e.factors.Add(new Factor { what = "lift", pct = 15 }); }
                else if (acc.raise == Toolbox.Raise.Stands) { p -= 0.05f; e.factors.Add(new Factor { what = "on your back", pct = -5 }); }
                if (car.odoMiles > 120000f || car.carHP < 40f)
                { p -= 0.05f; e.factors.Add(new Factor { what = "grime", pct = -5 }); }
            }
            return p;
        }

        /// <summary>The handled parts: what a fumble breaks, as a fault id the catalog
        /// knows, and the words for it. Checks that only LOOK cannot break anything.</summary>
        static readonly Dictionary<string, (string id, string what)> InspectMishaps = new Dictionary<string, (string, string)>
        {
            ["plugs"] = ("spark_plugs", "crack a plug's porcelain"),
            ["oilpan"] = ("oil_pan_gasket", "strip the drain plug"),
            ["sensors"] = ("electrical_sensor", "snap a brittle connector"),
            ["battery"] = ("battery_drain", "short a terminal"),
            ["pslines"] = ("ps_leak", "crack a line fitting"),
            ["interior"] = ("trim_rattle", "break a trim clip"),
            ["valvecover"] = ("valve_cover_gasket", "tear the cover gasket"),
        };

        /// <summary>What a repair fumble damages on each system (a new fault), or
        /// nothing: then the new part itself is ruined.</summary>
        static readonly Dictionary<Inspection.Comp, (string id, string what)> RepairMishaps = new Dictionary<Inspection.Comp, (string, string)>
        {
            [Inspection.Comp.Engine] = ("valve_cover_gasket", "tear the cover gasket"),
            [Inspection.Comp.Steering] = ("ps_leak", "crack a line fitting"),
            [Inspection.Comp.Suspension] = ("bushing_clunk", "split a bushing"),
            [Inspection.Comp.Body] = ("trim_rattle", "break trim clips"),
        };

        /// <summary>Why a check cannot be made where the car stands, short enough for
        /// one line of the bench (Inspection.RefusalFor says it at length).</summary>
        public static string Refusal(Inspection.Sub sub, Toolbox.Access acc)
        {
            if (sub.liftOnly && acc.raise != Toolbox.Raise.Lift)
                return acc.lift ? "Needs it up on the lift" : "Needs a lift (the toolbox)";
            if (sub.underside && acc.raise == Toolbox.Raise.Ground) return "Needs the car up: on stands";
            return "Out of reach";
        }

        static int FumblePct(float skill) => Mathf.Clamp(Mathf.RoundToInt((35f - skill) * 0.3f), 0, 10);

        static int R5min(float m) => Mathf.Max(5, Mathf.RoundToInt(m / 5f) * 5);

        /// <summary>An inspection check, priced before anything is spent.</summary>
        public static Estimate ForCheck(LifeState s, OwnedCar car, Inspection.Comp c, Inspection.Sub sub)
        {
            var e = new Estimate { comp = c, sub = sub };
            var acc = Toolbox.AccessFor(s, car);
            float k = Skill(s, c);
            float p = 0.40f + k * 0.005f;
            e.factors.Add(new Factor { what = "skill", pct = Mathf.RoundToInt(k * 0.5f) });
            p += Surroundings(s, car, acc, sub.underside, e);
            if (sub.scope && acc.scope) { p += 0.15f; e.factors.Add(new Factor { what = "scope", pct = 15 }); }
            p = Mathf.Clamp(p, 0.05f, 0.95f);
            if (sub.wheelOff && !Inspection.WheelsComeOff(acc))
            {
                if (p > 0.15f) e.factors.Add(new Factor { what = "wheels on", pct = -Mathf.RoundToInt((p - 0.15f) * 100f) });
                p = Mathf.Min(p, 0.15f);
            }
            e.need = Round5(p * 100f);

            if (!Inspection.Reachable(sub, acc)) e.stall = Refusal(sub, acc);
            else if (Inspection.AlreadyChecked(car, c, sub)) e.stall = "Already looked at that today";

            float baseMin = 20f + (sub.underside ? 25f : 0f) + (sub.scope ? 30f : 0f)
                          + (sub.wheelOff && Inspection.WheelsComeOff(acc) ? 30f : 0f) + (sub.liftOnly ? 15f : 0f);
            Times(e, baseMin, k, sub.underside && acc.raise == Toolbox.Raise.Lift);

            if (InspectMishaps.TryGetValue(sub.key, out var m))
            {
                e.fumble = FumblePct(k);
                e.mishapWhat = m.what;
            }
            e.longPct = Round5(10f + (100f - e.need) * 0.3f);
            if (e.longPct < 5) e.longPct = 5;
            return e;
        }

        static void Times(Estimate e, float baseMin, float k, bool lift)
        {
            float mult = 1.5f - k * 0.008f;              // 1.5x at 0, 0.7x at 100
            if (lift) mult *= 0.8f;
            float spread = 0.6f - k * 0.004f;            // +-60 % at 0, +-20 % at 100
            float mid = baseMin * mult;
            e.minLo = R5min(mid * (1f - spread));
            e.minHi = Mathf.Max(e.minLo + 5, R5min(mid * (1f + spread)));
        }

        /// <summary>The system a fault is found under (its check), or null.</summary>
        public static Inspection.Sub SubOf(string faultId, out Inspection.Comp comp)
        {
            foreach (var c in Inspection.Order)
                foreach (var sub in Inspection.SubsOf(c))
                    if (Array.IndexOf(sub.ids, faultId) >= 0) { comp = c; return sub; }
            comp = Inspection.Comp.Body;
            return null;
        }

        /// <summary>Known (found) faults the player could work on, under this check.</summary>
        public static List<CarFault> KnownUnder(OwnedCar car, Inspection.Sub sub)
        {
            var l = new List<CarFault>();
            if (car == null || sub == null) return l;
            foreach (var f in car.faults)
                if (f != null && !f.hidden && Array.IndexOf(sub.ids, f.id) >= 0) l.Add(f);
            return l;
        }

        public static BenchJob JobFor(OwnedCar car, string faultId)
        {
            if (car == null || car.benchJobs == null) return null;
            foreach (var j in car.benchJobs) if (j != null && j.faultId == faultId) return j;
            return null;
        }

        /// <summary>How many steps a repair is: the DIY days the shop quote would
        /// have had the player wait, now blocks of work at the bench.</summary>
        public static int StepsFor(CarFault f)
        {
            int diff = FaultCatalog.Difficulty(f);
            return Mathf.Clamp(Mathf.Max(1, f.days) + Mathf.CeilToInt(diff / 25f) - 1, 1, 6);
        }

        /// <summary>A step's own skill line: taking it apart is easier than putting it
        /// back and setting it up.</summary>
        public static int StepNeed(CarFault f, int step, int steps)
        {
            int diff = FaultCatalog.Difficulty(f);
            float t = steps <= 1 ? 1f : step / (float)(steps - 1);
            return Mathf.RoundToInt(diff - 25f + 30f * t);
        }

        /// <summary>A step needing more than this much over the player's skill
        /// cannot be attempted: the work stalls there.</summary>
        public const int StallGap = 35;

        /// <summary>A repair's next step, priced before anything is spent.</summary>
        public static Estimate ForRepair(LifeState s, OwnedCar car, CarFault f)
        {
            var sub = SubOf(f.id, out var c);
            var e = new Estimate { repair = true, comp = c, sub = sub, fault = f };
            var job = JobFor(car, f.id);
            e.job = job;
            e.steps = job != null ? job.steps : StepsFor(f);
            int step = job != null ? Mathf.Clamp(job.done, 0, e.steps - 1) : 0;
            e.stepNo = step + 1;
            var acc = Toolbox.AccessFor(s, car);
            float k = Skill(s, c);
            e.stepNeed = StepNeed(f, step, e.steps);
            for (int i = step; i < e.steps; i++)
                if (k + StallGap < StepNeed(f, i, e.steps)) { e.stallsAtStep = i + 1; break; }

            float p = 0.55f + (k - e.stepNeed) * 0.012f;
            e.factors.Add(new Factor { what = "skill vs job", pct = Mathf.RoundToInt(5f + (k - e.stepNeed) * 1.2f) });
            bool under = sub != null && sub.underside;
            p += Surroundings(s, car, acc, under, e);
            p = Mathf.Clamp(p, 0.05f, 0.95f);
            e.need = Round5(p * 100f);

            var q = FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Diy);
            e.partCost = job != null && job.partCost > 0 ? job.partCost : q.price;

            if (CarWhere.Away(s, car)) e.stall = "The car is not here";
            else if (DamageHomes.DealerOnly(f.id)) e.stall = "Dealer parts only";
            else if (sub != null && !Inspection.Reachable(sub, acc)) e.stall = Refusal(sub, acc);
            else if (k + StallGap < e.stepNeed)
                e.stall = "This step needs " + Inspection.Name(c) + " " + (e.stepNeed - StallGap) + " to try";
            else if ((job == null || !job.partInHand) && s.money < e.partCost)
                e.stall = "No part: it costs " + MenuKit.Money(e.partCost);

            float baseMin = 150f + (under ? 30f : 0f);
            Times(e, baseMin, k, under && acc.raise == Toolbox.Raise.Lift);
            e.fumble = Mathf.Clamp(FumblePct(k) + Mathf.Max(0, (e.stepNeed - Mathf.RoundToInt(k)) / 10), 0, 15);
            e.mishapWhat = RepairMishaps.TryGetValue(c, out var m) ? m.what : "ruin the new part";
            e.longPct = Round5(10f + (100f - e.need) * 0.3f);
            return e;
        }

        // ------------------------------------------------------------------ the roll
        public enum Outcome { Found, Clean, Missed, Done, Progress, NoHeadway, Stalled, Mishap }

        public class Roll
        {
            public Estimate est;
            public int rolled;
            public Outcome outcome;
            public bool tookLonger;
            public int minutes;
            public float skillBefore, skillAfter;
            public string line = "";
            public readonly List<string> revealed = new List<string>();
            public int blocksSpent;
        }

        public static string OutcomeWord(Roll r)
        {
            switch (r.outcome)
            {
                case Outcome.Found: return "FOUND";
                case Outcome.Clean: return "NOTHING WRONG HERE";
                case Outcome.Missed: return "MISSED - THE CHECK FAILED";
                case Outcome.Done: return "REPAIRED";
                case Outcome.Progress: return "STEP DONE";
                case Outcome.NoHeadway: return "NO HEADWAY";
                case Outcome.Stalled: return "STALLED";
                default: return "MISHAP";
            }
        }

        /// <summary>The die. Tests may pin it.</summary>
        public static Func<int> D100 = () => UnityEngine.Random.Range(1, 101);
        public static Func<float> U01 = () => UnityEngine.Random.value;

        /// <summary>Opens the day's inspection if it is not open (one block), and
        /// takes the minutes off the bench's block, buying the next block when
        /// the work runs past it. Returns the blocks spent.</summary>
        static int Spend(LifeState s, OwnedCar car, int minutes)
        {
            int blocks = 0;
            if (!Inspection.OpenToday(s, car)) { Inspection.Enter(s, car); blocks++; }
            if (car.benchLeft <= 0) car.benchLeft = 0;
            car.benchLeft -= minutes;
            int guard = 0;
            while (car.benchLeft < 0 && guard++ < 12)
            {
                LifeRules.SpendActivitySlot(s, LifeRules.ActInspect);
                car.benchLeft += BlockMin;
                blocks++;
                // Past midnight the inspection carries on: today is the day it is open.
                if (car.inspectDay != s.day) car.inspectDay = s.day;
            }
            return blocks;
        }

        static int TimeOf(Estimate e, out bool longer)
        {
            longer = U01() * 100f < e.longPct;
            float t = longer
                ? e.minHi * (1.25f + U01() * 0.35f)
                : Mathf.Lerp(e.minLo, e.minHi, U01());
            return R5min(t);
        }

        /// <summary>Roll an inspection check. The latch, the reveal and the floor's
        /// rules are Inspection's; only how the chance is made and shown is new.</summary>
        public static Roll DoCheck(LifeState s, OwnedCar car, Inspection.Comp c, Inspection.Sub sub)
        {
            var e = ForCheck(s, car, c, sub);
            var r = new Roll { est = e, skillBefore = Skill(s, c) };
            if (e.stall != null) { r.outcome = Outcome.Stalled; r.line = e.stall; r.skillAfter = r.skillBefore; return r; }

            r.minutes = TimeOf(e, out r.tookLonger);
            r.blocksSpent = Spend(s, car, r.minutes);
            car.inspectedSubs.Add((int)c + ":" + sub.key);
            r.rolled = D100();

            if (r.rolled <= e.need)
            {
                foreach (var f in car.faults)
                {
                    if (f == null || !f.hidden || Array.IndexOf(sub.ids, f.id) < 0) continue;
                    f.hidden = false;
                    f.diagnosed = true;
                    r.revealed.Add(f.label);
                }
                r.outcome = r.revealed.Count > 0 ? Outcome.Found : Outcome.Clean;
                r.line = r.revealed.Count > 0 ? (string.IsNullOrEmpty(sub.found) ? "Found a problem." : sub.found) : sub.clean;
                if (r.revealed.Count == 0 && sub.HasCoolPart)
                {
                    float cond = LifeRules.CoolPartCond(car, sub.coolPart);
                    if (cond < Inspection.CoolPartWornBelow)
                        r.line = (string.IsNullOrEmpty(r.line) ? "" : r.line + "  ") + Inspection.CoolPartVerdict(sub.coolPart, cond);
                }
                Grow(s, c, r.revealed.Count > 0 ? 0.6f + 0.3f : 0.3f);
            }
            else if (e.fumble > 0 && r.rolled > 100 - e.fumble)
            {
                r.outcome = Outcome.Mishap;
                var m = InspectMishaps[sub.key];
                r.line = "You " + m.what + ". " + AddMishapFault(s, car, m.id, m.what);
                Grow(s, c, 0.1f);
            }
            else
            {
                r.outcome = Outcome.Missed;
                r.line = "Nothing obvious - but the check failed, so something may have been missed. Look again tomorrow.";
                Grow(s, c, 0.1f);
            }
            r.skillAfter = Skill(s, c);
            return r;
        }

        /// <summary>A fumble's damage as a new KNOWN fault (you did it, you saw it),
        /// caused by your own work. Returns the words that say what it became.</summary>
        static string AddMishapFault(LifeState s, OwnedCar car, string id, string what)
        {
            if (car.faults.Exists(x => x != null && x.id == id)) return "It makes a fault it already had worse.";
            var spec = CarCatalog.Get(car.specId);
            var f = FaultCatalog.MakeById(id, spec != null ? spec.origin : "jpn");
            if (f == null) return "";
            f.hidden = false;
            f.diagnosed = true;
            FaultCause.Stamp(f, FaultCause.Workmanship, s.day, car.odoMiles, "your own work: " + what);
            car.faults.Add(f);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + car.displayName + " - " + what + " (" + f.label + ")");
            return "Now it needs " + f.label + ".";
        }

        /// <summary>Work one step of a repair: buy the part if it is not on the bench,
        /// roll, and keep the progress on the car.</summary>
        public static Roll DoRepairStep(LifeState s, OwnedCar car, CarFault f)
        {
            var e = ForRepair(s, car, f);
            var r = new Roll { est = e, skillBefore = Skill(s, e.comp) };
            if (e.stall != null) { r.outcome = Outcome.Stalled; r.line = e.stall; r.skillAfter = r.skillBefore; return r; }

            var job = e.job;
            if (job == null)
            {
                job = new BenchJob { faultId = f.id, steps = e.steps, startedDay = s.day, partCost = e.partCost };
                car.benchJobs.Add(job);
                e.job = job;
                s.calendarLog.Add(LifeRules.LogDate(s.day) + ": started on " + f.label + " (" + car.displayName + ")");
            }
            if (!job.partInHand)
            {
                s.money -= job.partCost;
                job.partInHand = true;
            }

            r.minutes = TimeOf(e, out r.tookLonger);
            r.blocksSpent = Spend(s, car, r.minutes);
            r.rolled = D100();
            float gain = FaultCatalog.DiySkillGain(Skill(s, e.comp), e.stepNeed) / Mathf.Max(1, job.steps);

            if (r.rolled <= e.need)
            {
                job.done++;
                Grow(s, e.comp, gain);
                if (job.done >= job.steps)
                {
                    r.outcome = Outcome.Done;
                    LifeRules.FinishFaultRepair(s, car, f);
                    car.benchJobs.Remove(job);
                    r.line = f.label + " is fixed.";
                }
                else
                {
                    r.outcome = Outcome.Progress;
                    r.line = "Step " + job.done + " of " + job.steps + " done.";
                }
            }
            else if (e.fumble > 0 && r.rolled > 100 - e.fumble)
            {
                r.outcome = Outcome.Mishap;
                if (job.done > 0) job.done--;
                string lost = "A step's progress is lost.";
                if (RepairMishaps.TryGetValue(e.comp, out var m) && !car.faults.Exists(x => x != null && x.id == m.id))
                    r.line = "You " + m.what + ". " + lost + " " + AddMishapFault(s, car, m.id, m.what);
                else
                {
                    job.partInHand = false;
                    r.line = "You ruin the new part. " + lost + " Another costs " + MenuKit.Money(job.partCost) + ".";
                    s.calendarLog.Add(LifeRules.LogDate(s.day) + ": ruined a part working on " + f.label + " (your own work)");
                }
                Grow(s, e.comp, gain * 0.3f);
            }
            else
            {
                r.outcome = Outcome.NoHeadway;
                r.line = "A seized fastener, the wrong order, a fiddly clip: no headway this step.";
                Grow(s, e.comp, gain * 0.3f);
            }
            r.skillAfter = Skill(s, e.comp);
            return r;
        }

        /// <summary>Drop a job: the car goes back together as it was; the part, if
        /// bought, goes back on the shelf money-wise at nothing (it was opened).</summary>
        public static void Abandon(OwnedCar car, string faultId)
        {
            var j = JobFor(car, faultId);
            if (j != null) car.benchJobs.Remove(j);
        }

        // ------------------------------------------------------------------ words
        public static string Minutes(int m)
        {
            if (m < 60) return m + " min";
            int h = m / 60, mm = m % 60;
            return mm == 0 ? h + "h" : h + "h" + mm.ToString("00");
        }

        public static string Range(Estimate e) =>
            e.minHi < 60 ? e.minLo + "-" + e.minHi + " min" : Minutes(e.minLo) + "-" + Minutes(e.minHi);

        public static string FactorLine(Estimate e)
        {
            var parts = new List<string>();
            foreach (var f in e.factors)
                if (f.pct != 0) parts.Add(f.what + " " + (f.pct > 0 ? "+" : "") + f.pct);
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>The odds table: chance and time for a plain check, an underside
        /// check on stands, and a mid repair, by skill. For the hand-back.</summary>
        public static string OddsTable()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("skill | look (plain, day) | underside on stands (day) | on the lift | fumble | repair, first step of a difficulty-45 job (needs 20): chance");
            foreach (int k in new[] { 0, 15, 30, 50, 70, 90, 100 })
            {
                float pPlain = Mathf.Clamp(0.40f + k * 0.005f, 0.05f, 0.95f);
                float pStands = Mathf.Clamp(pPlain - 0.05f, 0.05f, 0.95f);
                float pLift = Mathf.Clamp(pPlain + 0.15f, 0.05f, 0.95f);
                float pRep = Mathf.Clamp(0.55f + (k - 20) * 0.012f, 0.05f, 0.95f);
                var e1 = new Estimate(); Times(e1, 20f, k, false);
                var e2 = new Estimate(); Times(e2, 45f, k, false);
                var e3 = new Estimate(); Times(e3, 150f, k, false);
                sb.AppendLine(k + " | " + Round5(pPlain * 100f) + "% " + Range(e1) + " | " + Round5(pStands * 100f) + "% " + Range(e2)
                    + " | " + Round5(pLift * 100f) + "% | " + FumblePct(k) + "% | "
                    + (k + StallGap < 20 ? "STALLS" : Round5(pRep * 100f) + "% " + Range(e3)));
            }
            sb.AppendLine("night without a lamp -10, lamp +5, grime underneath -5, borescope +15 inside the engine, wheels left on: capped at 15.");
            sb.AppendLine("runs long: 10 + 0.3 x (100 - chance) percent; a long job takes 1.25-1.6 x the top of the range.");
            return sb.ToString();
        }
    }
}
