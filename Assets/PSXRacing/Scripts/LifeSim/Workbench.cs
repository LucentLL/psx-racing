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
        // ---- HIDDEN-1222 (owner, 12-22, slides 3-5). ADDED fields: 0 in an old save.
        /// <summary>What is wrong with the work so far. THE TRUTH: no screen, line,
        /// colour or number may ever read it. It decides <see cref="Workbench.CallDone"/>.</summary>
        public int flaws;
        /// <summary>What the player makes of the finished work: 0 not judged yet,
        /// 1 "you think that got it", 2 "you are not sure that got it".</summary>
        public int belief;
        /// <summary>Minutes put into the job so far.</summary>
        public int minutes;

        /// <summary>Every step is done and it is all back together: go over it, or call it done.</summary>
        public bool Assembled => done >= steps;
    }

    /// <summary>
    /// INSPECT-1220 (owner, 2026-12-20, slides 7-10): inspecting and repairing as a
    /// skill check whose ODDS are shown before anything is spent: his skill for that
    /// system, the tools and part the work needs and whether he has them, the chance
    /// (rounded to 5 % - and that rounded number IS the number the die is rolled
    /// against), the time as a range (wider the less skilled), how often it runs long,
    /// and what can go wrong.
    ///
    /// HIDDEN-1222 (owner, 2026-12-22, slides 3-5): "The player shouldn't know whether
    /// they passed or failed. Just how long it took, whether they believe it to be
    /// fixed, and a choice to keep inspecting/attempting to repair." So:
    ///  - A LOOK that finds nothing reads the same whether nothing was there or it was
    ///    missed: same words, colour, skill gained, time. What is FOUND is shown. Any
    ///    part can be looked at again, for its time and a fresh roll.
    ///  - A REPAIR always moves on; a step that goes wrong leaves a hidden flaw
    ///    (<see cref="BenchJob.flaws"/>). With the last step done the player BELIEVES
    ///    something (<see cref="Judge"/>), and goes over it again or calls it done.
    ///    Called done with a flaw in it, the fault stays on the car, unknown to him,
    ///    with his own work as its cause (<see cref="LeaveUnfixed"/>).
    ///  - A MISHAP (a torn gasket) is something he sees happen. It has its own die, so
    ///    it says nothing about the look.
    /// Rule for whoever changes this: anything drawn, logged, paid or learnt may depend
    /// on what was found, on the belief, on the odds and on the time - never on
    /// <see cref="Roll.passed"/> or <see cref="BenchJob.flaws"/>. LifeSimSelfTest.Bench
    /// walks both outcomes and compares every string and colour.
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
            /// <summary>Looks at this part already today (a check).</summary>
            public int looks;
            /// <summary>Every step is done: this is going over the work again (a repair).</summary>
            public bool goOver;
            /// <summary>(life148) At a track: the part for it that lies in the trunk.</summary>
            public SparePart trunk;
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
                int pct = StandsPct(acc.raise);
                p += pct * 0.01f;
                e.factors.Add(new Factor { what = acc.raise == Toolbox.Raise.Lift ? "lift" : acc.raise == Toolbox.Raise.Stands ? "on your back" : "beside it", pct = pct });
                if (car.odoMiles > 120000f || car.carHP < 40f)
                { p -= 0.05f; e.factors.Add(new Factor { what = "grime", pct = -5 }); }
            }
            return p;
        }

        /// <summary>
        /// THE STANDS AND THE LIFT (owner, 2026-12-31, slide 5: "I should be able to inspect the frame rails on stands or lift.
        /// Stands can make certain inspections easier. Lifts can make certain inspections even easier."). One scale for
        /// everything under the car: with it on its wheels he lies beside it and reaches in (only what
        /// <see cref="Inspection.Sub.fromGround"/> allows at all), on stands he is on his back under it, on a lift he
        /// stands under it.
        /// </summary>
        static int StandsPct(Toolbox.Raise r) => r == Toolbox.Raise.Lift ? 15 : r == Toolbox.Raise.Stands ? -5 : -15;
        /// <summary>...and the time the same work takes there.</summary>
        static float StandsTime(Toolbox.Raise r) => r == Toolbox.Raise.Lift ? 0.7f : r == Toolbox.Raise.Stands ? 1f : 1.2f;

        /// <summary>The same look three ways, in one line: the chance with the car on its wheels, on stands, on a lift. Null: how it
        /// stands makes no difference to this part.</summary>
        public static string RaiseLine(LifeState s, OwnedCar car, Inspection.Comp c, Inspection.Sub sub)
        {
            if (sub == null || !sub.underside && !sub.wheelOff) return null;
            int looks = Looks(s, car, c, sub);
            string At(Toolbox.Raise r)
            {
                var a = Toolbox.AccessFor(s, car); a.raise = r;
                return Inspection.Reachable(sub, a) ? NeedFor(s, car, c, sub, looks, null, r) + "%" : "no";
            }
            return "On wheels " + At(Toolbox.Raise.Ground) + "  ·  stands " + At(Toolbox.Raise.Stands) + "  ·  lift " + At(Toolbox.Raise.Lift) + ", faster";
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
            if (!Inspection.Reachable(sub, acc)) return acc.lift ? "Needs the car up: on the lift" : acc.stands ? "Needs the car up: on stands" : Inspection.NoLook;
            return "Out of reach";
        }

        static int FumblePct(float skill) => Mathf.Clamp(Mathf.RoundToInt((35f - skill) * 0.3f), 0, 10);

        static int R5min(float m) => Mathf.Max(5, Mathf.RoundToInt(m / 5f) * 5);

        /// <summary>How often this part was looked at today (0 on a day not opened yet).</summary>
        public static int Looks(LifeState s, OwnedCar car, Inspection.Comp c, Inspection.Sub sub)
        {
            if (s == null || car == null || sub == null || car.inspectedSubs == null || !Inspection.OpenToday(s, car)) return 0;
            string key = (int)c + ":" + sub.key;
            int n = 0;
            foreach (var k in car.inspectedSubs) if (k == key) n++;
            return n;
        }

        /// <summary>The same eyes in the same light: every further look at a part the
        /// same day has this much less chance (percent), four looks deep at most.</summary>
        public const int AgainPct = 5, AgainMax = 20;
        /// <summary>The cover is off and the way is known: a further look takes less time.</summary>
        public const float AgainTime = 0.75f;

        /// <summary>The chance that a fault here would have shown itself in today's
        /// looks at this part, 0..1. Made from the odds the player was shown and the
        /// number of looks, never from what the dice did.</summary>
        public static float SeenChance(LifeState s, OwnedCar car, Inspection.Comp c, Inspection.Sub sub)
        {
            int n = Looks(s, car, c, sub);
            if (n <= 0) return 0f;
            float miss = 1f;
            for (int i = 0; i < n; i++) miss *= 1f - NeedFor(s, car, c, sub, i, null) / 100f;
            return 1f - miss;
        }

        /// <summary>How sure the looks leave him, in words. Same for every truth.</summary>
        public static string SureWord(float seen) =>
            seen < 0.50f ? "NOT VERY SURE" : seen < 0.75f ? "FAIRLY SURE" : seen < 0.90f ? "QUITE SURE" : "AS SURE AS YOU CAN BE";

        static int NeedFor(LifeState s, OwnedCar car, Inspection.Comp c, Inspection.Sub sub, int looksBefore, Estimate e, Toolbox.Raise? standing = null)
        {
            var into = e ?? new Estimate();
            var acc = Toolbox.AccessFor(s, car);
            if (standing != null) acc.raise = standing.Value;
            float k = Skill(s, c);
            float p = 0.40f + k * 0.005f;
            into.factors.Add(new Factor { what = "skill", pct = Mathf.RoundToInt(k * 0.5f) });
            p += Surroundings(s, car, acc, sub.underside, into);
            if (sub.scope && acc.scope) { p += 0.15f; into.factors.Add(new Factor { what = "scope", pct = 15 }); }
            int again = Mathf.Min(AgainMax, looksBefore * AgainPct);
            if (again > 0) { p -= again * 0.01f; into.factors.Add(new Factor { what = "again", pct = -again }); }
            p = Mathf.Clamp(p, 0.05f, 0.95f);
            if (sub.wheelOff && !Inspection.WheelsComeOff(acc))
            {
                float cap = Mathf.Max(0.05f, 0.15f - again * 0.01f);
                if (p > cap) into.factors.Add(new Factor { what = "wheels on", pct = -Mathf.RoundToInt((p - cap) * 100f) });
                p = Mathf.Min(p, cap);
            }
            return Round5(p * 100f);
        }

        /// <summary>An inspection check, priced before anything is spent.</summary>
        public static Estimate ForCheck(LifeState s, OwnedCar car, Inspection.Comp c, Inspection.Sub sub)
        {
            var e = new Estimate { comp = c, sub = sub };
            var acc = Toolbox.AccessFor(s, car);
            float k = Skill(s, c);
            e.looks = Looks(s, car, c, sub);
            e.need = NeedFor(s, car, c, sub, e.looks, e);

            if (!Inspection.Reachable(sub, acc)) e.stall = Refusal(sub, acc);

            float baseMin = 20f + (sub.underside ? sub.fromGround ? 10f : 25f : 0f) + (sub.scope ? 30f : 0f)
                          + (sub.wheelOff && Inspection.WheelsComeOff(acc) ? 30f : 0f) + (sub.fixOnLift ? 15f : 0f);
            if (e.looks > 0) baseMin *= AgainTime;
            Times(e, baseMin, k, sub.underside || sub.wheelOff ? StandsTime(acc.raise) : 1f);

            if (InspectMishaps.TryGetValue(sub.key, out var m))
            {
                e.fumble = FumblePct(k);
                e.mishapWhat = m.what;
            }
            e.longPct = Round5(10f + (100f - e.need) * 0.3f);
            if (e.longPct < 5) e.longPct = 5;
            return e;
        }

        static void Times(Estimate e, float baseMin, float k, float pace)
        {
            float mult = (1.5f - k * 0.008f) * pace;     // 1.5x at 0, 0.7x at 100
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

        /// <summary>The row of an id the player knows of: what the list shows and the bench
        /// works on. Never the first row of that id - that may be a hidden one, his own
        /// repair that did not hold, with a new hit's row behind it.</summary>
        public static CarFault KnownRow(OwnedCar car, string faultId)
        {
            if (car == null || car.faults == null || string.IsNullOrEmpty(faultId)) return null;
            foreach (var f in car.faults) if (f != null && !f.hidden && f.id == faultId) return f;
            return null;
        }

        /// <summary>A repair that did not hold, damaged anew: it is a fault like any other
        /// again, worth its points when it is put right.</summary>
        public static void Renew(CarFault f, string origin)
        {
            if (f == null || !f.botched) return;
            f.botched = false;
            var fresh = FaultCatalog.MakeById(f.id, origin);
            if (fresh != null) f.add = fresh.add;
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

        /// <summary>A repair's next step, priced before anything is spent - or, with every
        /// step done, going over the whole of it again.</summary>
        /// <param name="at">What there is to work with somewhere else (<see cref="EventGap"/>: at the track, or at home once he
        /// is there); null = where the car stands now, on what it stands.</param>
        public static Estimate ForRepair(LifeState s, OwnedCar car, CarFault f, Toolbox.Access? at = null)
        {
            var sub = SubOf(f.id, out var c);
            var e = new Estimate { repair = true, comp = c, sub = sub, fault = f };
            var job = JobFor(car, f.id);
            e.job = job;
            e.steps = job != null ? job.steps : StepsFor(f);
            int step = job != null ? Mathf.Clamp(job.done, 0, e.steps - 1) : 0;
            e.stepNo = step + 1;
            e.goOver = job != null && job.Assembled;
            var acc = at ?? Toolbox.AccessFor(s, car);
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
            // (life148, EventGap) At a track nobody sells parts: it lies in the trunk or it waits.
            bool noPart = false;
            if (at == null && (job == null || !job.partInHand) && EventGap.Out(s))
            {
                e.trunk = EventGap.PartFor(s, f.id);
                if (e.trunk != null) e.partCost = 0; else noPart = true;
            }

            if (CarWhere.Away(s, car)) e.stall = "The car is not here";
            else if (DamageHomes.DealerOnly(f.id)) e.stall = "Dealer parts only";
            else if (sub != null && !Inspection.Reachable(sub, acc)) e.stall = acc.lift || acc.stands ? Refusal(sub, acc) : "Needs a floor jack + stands";
            else if (sub != null && sub.fixOnLift && acc.raise != Toolbox.Raise.Lift)
                e.stall = acc.lift ? "Needs it up on the lift" : "Needs a lift (the mechanic sells one)";
            else if (k + StallGap < e.stepNeed)
                e.stall = "Needs " + Inspection.Name(c) + " " + (e.stepNeed - StallGap) + " to try";
            else if (noPart) e.stall = "No part for it with you";
            else if ((job == null || !job.partInHand) && s.money < e.partCost)
                e.stall = "No part: it costs " + MenuKit.Money(e.partCost);

            float baseMin = (e.goOver ? 90f : 150f) + (under && !sub.fromGround ? 30f : 0f);
            Times(e, baseMin, k, under ? StandsTime(acc.raise) : 1f);
            e.fumble = Mathf.Clamp(FumblePct(k) + Mathf.Max(0, (e.stepNeed - Mathf.RoundToInt(k)) / 10), 0, 15);
            e.mishapWhat = RepairMishaps.TryGetValue(c, out var m) ? m.what : "ruin the new part";
            e.longPct = Round5(10f + (100f - e.need) * 0.3f);
            return e;
        }

        // ------------------------------------------------------------------ the roll
        /// <summary>What the player is told happened. There is no word here for a check
        /// that failed: LooksFine is both "nothing there" and "missed".</summary>
        public enum Outcome { Found, LooksFine, Progress, Judged, Stalled, Mishap }

        public class Roll
        {
            public Estimate est;
            public Outcome outcome;
            public int minutes;
            public float skillBefore, skillAfter;
            public string line = "";
            public readonly List<string> revealed = new List<string>();
            public int blocksSpent;
            /// <summary>A fault he already knew of is on this part.</summary>
            public bool knewOne;
            /// <summary>On a car for sale: what the seller came down by for what this look found.</summary>
            public int priceOff;
            /// <summary>THE TRUTH, for the tests only. No screen may read it.</summary>
            public bool passed;
        }

        /// <summary>The result's headline: what he makes of it.</summary>
        public static string OutcomeWord(Roll r)
        {
            switch (r.outcome)
            {
                case Outcome.Found: return r.revealed.Count > 0 ? "FOUND: " + string.Join(", ", r.revealed.ToArray()) : "FOUND: IT IS WORN";
                case Outcome.LooksFine: return r.knewOne ? "NOTHING NEW THAT YOU CAN SEE" : "LOOKS FINE TO YOU";
                case Outcome.Progress: return "STEP " + r.est.job.done + " OF " + r.est.job.steps + " DONE";
                case Outcome.Judged: return BeliefWord(r.est.job);
                case Outcome.Stalled: return "NOT NOW";
                default: return "MISHAP";
            }
        }

        /// <summary>What he believes about a job that is all back together.</summary>
        public static string BeliefWord(BenchJob j) =>
            j != null && j.belief == 1 ? "YOU THINK THAT GOT IT" : "YOU ARE NOT SURE THAT GOT IT";

        public static string BeliefLine(BenchJob j) =>
            j != null && j.belief == 1 ? "It went back together the way it should."
                                       : "Something about it still bothers you.";

        /// <summary>Where a job under way stands, by the steps alone.</summary>
        public static string StepLine(BenchJob j)
        {
            float t = j.steps <= 1 ? 1f : j.done / (float)j.steps;
            return t <= 0f ? "Nothing is apart yet." : t < 0.4f ? "It is apart and the old part is out."
                 : t < 0.7f ? "The new part is going in." : "Nearly back together.";
        }

        /// <summary>The dice. Tests may pin them.</summary>
        public static Func<int> D100 = () => UnityEngine.Random.Range(1, 101);
        public static Func<float> U01 = () => UnityEngine.Random.value;
        /// <summary>The mishap's own die: 0..1, a mishap below fumble / 100.</summary>
        public static Func<float> Slip = () => UnityEngine.Random.value;
        /// <summary>The die behind what he believes of finished work.</summary>
        public static Func<float> Hunch = () => UnityEngine.Random.value;

        /// <summary>How often work that IS right leaves him thinking so: 70 % at skill 0,
        /// 82 % at 50, 95 % at 100.</summary>
        public static float SureWhenRight(float skill) => 0.70f + 0.25f * Mathf.Clamp01(skill / 100f);

        /// <summary>How often work that is NOT right still leaves him thinking it is: what is
        /// left of the above, and less when the job was a long shot anyway (he knows it was),
        /// so that "you think that got it" is right more often than not at every skill.</summary>
        public static float SureWhenWrong(float skill, int need) =>
            (1f - SureWhenRight(skill)) * Mathf.Min(1f, need / 70f);

        /// <summary>1 = he thinks that got it, 2 = he is not sure. Usually right.</summary>
        static int Judge(float skill, int need, bool right, CarFault f)
        {
            if (PlainToSee(f)) return right ? 1 : 2;
            return Hunch() < (right ? SureWhenRight(skill) : SureWhenWrong(skill, need)) ? 1 : 2;
        }

        /// <summary>A wreck's rows (a bent frame, a broken knuckle): the car does not move
        /// until they are right, so nobody can believe the wrong thing about them.</summary>
        public static bool PlainToSee(CarFault f) => f != null && CrashFates.IsFailRow(f.id);

        /// <summary>Damage that needs no check to be seen: a wreck's rows, what the car's own
        /// picture shows (<see cref="DamageView.Shows"/>) and a spent airbag. Whoever looks at
        /// that part finds it however the roll went: "LOOKS FINE TO YOU" beside a dented door
        /// would say that the roll had failed.</summary>
        public static bool InPlainView(CarFault f) =>
            PlainToSee(f) || DamageView.Shows(f) || (f != null && f.id == SrsBag.Id && f.mag > 0f);

        /// <summary>Opens the day's inspection if it is not open (one block), and
        /// takes the minutes off the bench's block, buying the next block when
        /// the work runs past it. Returns the blocks spent.</summary>
        internal static int Spend(LifeState s, OwnedCar car, int minutes)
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

        /// <summary>The blocks of the day a step can take at worst (<see cref="Spend"/> with the longest time
        /// <see cref="TimeOf"/> can roll): what the player is asked about before it is started.</summary>
        public static int BlocksAtMost(LifeState s, OwnedCar car, Estimate e)
        {
            if (s == null || car == null || e == null || e.stall != null) return 0;
            bool open = Inspection.OpenToday(s, car);
            int most = R5min(e.longPct > 0 ? e.minHi * LongMost : e.minHi), over = most - (open ? Mathf.Max(0, car.benchLeft) : BlockMin);
            return (open ? 0 : 1) + (over > 0 ? Mathf.CeilToInt(over / (float)BlockMin) : 0);
        }

        const float LongLeast = 1.25f, LongMost = 1.6f;

        /// <summary>How long it took: rolled before and apart from the check, so it says
        /// nothing about how the check went.</summary>
        static int TimeOf(Estimate e)
        {
            bool longer = U01() * 100f < e.longPct;
            float t = longer
                ? e.minHi * (LongLeast + U01() * (LongMost - LongLeast))
                : Mathf.Lerp(e.minLo, e.minHi, U01());
            return R5min(t);
        }

        /// <summary>What a look teaches, found or not (less each time the same day);
        /// finding something teaches more.</summary>
        public const float LookGain = 0.2f, FindGain = 0.6f;

        /// <summary>Roll an inspection check. The reveal is Inspection's; how the chance is
        /// made, and that nothing here says how the roll went, is this file's.</summary>
        public static Roll DoCheck(LifeState s, OwnedCar car, Inspection.Comp c, Inspection.Sub sub)
        {
            var e = ForCheck(s, car, c, sub);
            var r = new Roll { est = e, skillBefore = Skill(s, c) };
            if (e.stall != null) { r.outcome = Outcome.Stalled; r.line = e.stall; r.skillAfter = r.skillBefore; return r; }

            r.minutes = TimeOf(e);
            r.blocksSpent = Spend(s, car, r.minutes);
            car.inspectedSubs.Add((int)c + ":" + sub.key);
            r.passed = D100() <= e.need;
            bool slip = e.fumble > 0 && Slip() * 100f < e.fumble;

            // On a car for sale a find is a find wherever it is made: the seller comes down for it, as after the walk-round.
            var visit = Viewings.VisitOf(s, car);
            int asked = visit != null ? Viewings.Reprice(visit) : 0;

            var known = KnownUnder(car, sub);
            r.knewOne = known.Count > 0;
            r.outcome = Outcome.LooksFine;
            r.line = r.knewOne ? "Only the " + known[0].label + " you know about." : sub.clean;
            bool mine = false;
            foreach (var f in car.faults)
            {
                if (f == null || !f.hidden || Array.IndexOf(sub.ids, f.id) < 0) continue;
                if (!r.passed && !InPlainView(f)) continue;
                f.hidden = false;
                f.diagnosed = true;
                mine |= f.botched;
                r.revealed.Add(f.label);
            }
            if (r.revealed.Count > 0)
            {
                r.outcome = Outcome.Found;
                r.line = (string.IsNullOrEmpty(sub.found) ? "Found a problem." : sub.found)
                         + (mine ? " Your own repair did not hold." : "");
                if (visit != null) r.priceOff = Viewings.ComeDown(visit, asked);
            }
            if (r.revealed.Count == 0 && sub.HasCoolPart)
            {
                // Wear is plain to whoever looks, however the roll went (the car's own page
                // says it is tired): only a FAULT can be missed.
                float cond = LifeRules.CoolPartCond(car, sub.coolPart);
                if (cond < Inspection.CoolPartWornBelow)
                {
                    r.outcome = Outcome.Found;
                    r.line = Inspection.CoolPartVerdict(sub.coolPart, cond);
                }
            }
            Grow(s, c, LookGain / (1f + e.looks) + (r.revealed.Count > 0 ? FindGain : 0f));
            if (slip)
            {
                // He saw himself do it. What the look showed is told as ever.
                var m = InspectMishaps[sub.key];
                string say = "You " + m.what + ". " + AddMishapFault(s, car, m.id, m.what);
                r.line = r.outcome == Outcome.Found ? say + " " + r.line : say;
                r.outcome = Outcome.Mishap;
            }
            r.skillAfter = Skill(s, c);
            return r;
        }

        /// <summary>A fumble's damage as a KNOWN fault (you did it, you saw it), caused by
        /// your own work. A hidden one of the same kind becomes this one, in the same
        /// words: the mishap must not tell that it was there. Returns the words that say
        /// what it became.</summary>
        static string AddMishapFault(LifeState s, OwnedCar car, string id, string what)
        {
            var f = KnownRow(car, id);
            if (f != null) return "It was already due for " + f.label + ".";
            var spec = CarCatalog.Get(car);
            string origin = spec != null ? spec.origin : "jpn";
            f = car.faults.Find(x => x != null && x.id == id);
            if (f == null)
            {
                f = FaultCatalog.MakeById(id, origin);
                if (f == null) return "";
                car.faults.Add(f);
            }
            Renew(f, origin);
            f.hidden = false;
            f.diagnosed = true;
            FaultCause.Stamp(f, FaultCause.Workmanship, s.day, car.odoMiles, "your own work: " + what);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + car.displayName + " - " + what + " (" + f.label + ")");
            return "New on the list: " + f.label + ".";
        }

        /// <summary>What a step teaches, as a share of the job's own gain: the same however
        /// it went. Going over finished work teaches half as much.</summary>
        const float StepGain = 0.7f, OverGain = 0.35f;

        /// <summary>Work one session of a repair: buy the part if it is not on the bench and
        /// move the job on a step; with every step done, go over it once more. How the roll
        /// went is kept in the job and shown nowhere.</summary>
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
                if (e.trunk != null)
                {
                    EventGap.TakePart(s, car, f, e.trunk);
                    job.partCost = FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Diy).price;   // (what another would cost)
                }
                else s.money -= job.partCost;
                job.partInHand = true;
            }

            r.minutes = TimeOf(e);
            job.minutes += r.minutes;
            r.blocksSpent = Spend(s, car, r.minutes);
            bool slip = e.fumble > 0 && Slip() * 100f < e.fumble;
            float gain = FaultCatalog.DiySkillGain(Skill(s, e.comp), e.stepNeed) / Mathf.Max(1, job.steps);
            Grow(s, e.comp, gain * (e.goOver ? OverGain : StepGain));
            r.skillAfter = Skill(s, e.comp);

            if (slip)
            {
                r.outcome = Outcome.Mishap;
                job.belief = 0;
                job.done = Mathf.Max(0, Mathf.Min(job.done, job.steps) - 1);
                string lost = "A step's work is undone.";
                if (RepairMishaps.TryGetValue(e.comp, out var m) && KnownRow(car, m.id) == null)
                    r.line = "You " + m.what + ". " + lost + " " + AddMishapFault(s, car, m.id, m.what);
                else
                {
                    job.partInHand = false;
                    r.line = "You ruin the new part. " + lost + " Another costs " + MenuKit.Money(job.partCost) + ".";
                    s.calendarLog.Add(LifeRules.CarLine(s, car) + "ruined a part working on " + f.label + " (your own work)");
                }
                return r;
            }

            // The truth. A step that goes right also shows and mends one thing an earlier one
            // left wrong; going over the finished work mends all of it, or finds nothing.
            r.passed = D100() <= e.need;
            if (e.goOver) { if (r.passed) job.flaws = 0; }
            else
            {
                job.done++;
                job.flaws = r.passed ? Mathf.Max(0, job.flaws - 1) : Mathf.Min(3, job.flaws + 1);
            }

            if (job.Assembled)
            {
                job.belief = Judge(Skill(s, e.comp), e.need, job.flaws == 0, f);
                r.outcome = Outcome.Judged;
                r.line = BeliefLine(job);
            }
            else
            {
                r.outcome = Outcome.Progress;
                r.line = StepLine(job);
            }
            return r;
        }

        /// <summary>May this job be called done? Every step in, and nothing anybody could
        /// see is still wrong (only a wreck's rows are plain to see).</summary>
        public static bool CanCallDone(BenchJob j, CarFault f) => j != null && j.Assembled && !(PlainToSee(f) && j.belief != 1);

        /// <summary>CALL IT DONE. Work that is right takes the fault off the car. Work that is
        /// not leaves it there, unknown to him (<see cref="LeaveUnfixed"/>); everything he can
        /// see - the diary, the condition, the list of known faults - is the same either way.</summary>
        public static bool CallDone(LifeState s, OwnedCar car, CarFault f)
        {
            var job = car != null && f != null ? JobFor(car, f.id) : null;
            if (!CanCallDone(job, f)) return false;
            car.benchJobs.Remove(job);
            LifeRules.FinishFaultRepair(s, car, f, job.flaws <= 0);
            return true;
        }

        /// <summary>
        /// The row of a repair that did not hold: hidden again, his own work its cause, doing
        /// to the car what it did before - a look, a shop or the road brings it out. What could
        /// be SEEN of it (a dent, a dark lamp, dull paint) was put right, so the car looks the
        /// same as after a repair that held. Its condition points were just given and are not
        /// given twice.
        /// </summary>
        public static void LeaveUnfixed(LifeState s, OwnedCar car, CarFault f)
        {
            string was = string.IsNullOrEmpty(f.cause) ? "" : " (before that: " + f.cause + (string.IsNullOrEmpty(f.causeNote) ? "" : ", " + f.causeNote) + ")";
            f.hidden = true;
            f.diagnosed = false;
            f.botched = true;
            f.add = 0;
            FaultCause.Stamp(f, FaultCause.Workmanship, s != null ? s.day : 0, car.odoMiles, "your own repair did not hold" + was);
            f.zone1 = 0; f.hitSide = 0; f.corner1 = 0; f.mag = 0f;
            f.glassWas?.Clear();      // (the windscreen's earlier cracks too: they gave the hidden row away)
            if (f.id != DamageModel.RadiatorId) f.stage = 0f;   // a leaking core still leaks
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
        /// check on stands, and a mid repair, by skill, and how far the belief can be
        /// trusted. For the hand-back.</summary>
        public static string OddsTable()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("skill | look (plain, day) | looked at 2 / 3 / 4 times: chance a fault has shown | underside on stands (day) | on the lift | fumble | repair, last step of a difficulty-45 job (needs 50): chance");
            foreach (int k in new[] { 0, 15, 30, 50, 70, 90, 100 })
            {
                float pPlain = Mathf.Clamp(0.40f + k * 0.005f, 0.05f, 0.95f);
                float pStands = Mathf.Clamp(pPlain - 0.05f, 0.05f, 0.95f);
                float pLift = Mathf.Clamp(pPlain + 0.15f, 0.05f, 0.95f);
                float pRep = Mathf.Clamp(0.55f + (k - 50) * 0.012f, 0.05f, 0.95f);
                var e1 = new Estimate(); Times(e1, 20f, k, 1f);
                var e2 = new Estimate(); Times(e2, 45f, k, 1f);
                var e3 = new Estimate(); Times(e3, 150f, k, 1f);
                float miss = 1f; string seen = "";
                for (int i = 0; i < 4; i++)
                {
                    miss *= 1f - Round5(Mathf.Clamp(pPlain - i * AgainPct * 0.01f, 0.05f, 0.95f) * 100f) / 100f;
                    if (i > 0) seen += (i > 1 ? " / " : "") + Mathf.RoundToInt((1f - miss) * 100f) + "%";
                }
                sb.AppendLine(k + " | " + Round5(pPlain * 100f) + "% " + Range(e1) + " | " + seen + " | " + Round5(pStands * 100f) + "% " + Range(e2)
                    + " | " + Round5(pLift * 100f) + "% | " + FumblePct(k) + "% | "
                    + (k + StallGap < 50 ? "STALLS" : Round5(pRep * 100f) + "% " + Range(e3)));
            }
            sb.AppendLine("night without a lamp -10, lamp +5, grime underneath -5, borescope +15 inside the engine, wheels left on: capped at 15.");
            sb.AppendLine("under the car: on its wheels -15 and 1.2 x the time (only what can be seen from beside it), on stands -5, on a lift +15 and 0.7 x the time.");
            sb.AppendLine("every further look the same day: -5 (at most -20), and three quarters of the time.");
            sb.AppendLine("runs long: 10 + 0.3 x (100 - chance) percent; a long job takes 1.25-1.6 x the top of the range. Rolled apart from the check.");
            sb.AppendLine();
            sb.AppendLine("the belief, when a three-step job is all back together (chance = each step's):");
            sb.AppendLine("skill | chance | the work is right | says THINK THAT GOT IT when right / when wrong | THINK THAT GOT IT is true | NOT SURE is a flaw");
            foreach (var kn in new[] { (15, 15), (30, 30), (50, 55), (70, 75), (90, 95) })
            {
                float p = kn.Item2 / 100f, q = 1f - p;
                float right = p * (1f - q * q);                // the last step right, and not both before it wrong
                float a = SureWhenRight(kn.Item1), b = SureWhenWrong(kn.Item1, kn.Item2);
                sb.AppendLine(kn.Item1 + " | " + kn.Item2 + "% | " + Mathf.RoundToInt(right * 100f) + "% | " + Mathf.RoundToInt(a * 100f) + "% / " + Mathf.RoundToInt(b * 100f) + "% | "
                    + Mathf.RoundToInt(100f * right * a / (right * a + (1f - right) * b)) + "% | "
                    + Mathf.RoundToInt(100f * (1f - right) * (1f - b) / ((1f - right) * (1f - b) + right * (1f - a))) + "%");
            }
            return sb.ToString();
        }
    }
}
