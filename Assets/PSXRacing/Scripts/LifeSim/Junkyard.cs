using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// Piedmont Auto Salvage: a shelf of used parts that turns over on its own
    /// clock, reached from the paper the way the classifieds are.
    ///
    /// WHY IT EXISTS. Every other way to put condition back into a car in this
    /// game scales with what the car cost — <see cref="LifeRules.ServiceCost"/>
    /// and <see cref="Upgrades.CarCostMult"/> both run a sqrt of the price out
    /// to 3.5x, which is right for a shop quoting labour on an exotic and is
    /// what makes an expensive car a trap on a delivery driver's wage. A used
    /// part off a donor is not that: it costs roughly what it costs whatever it
    /// came off, so the yard's multiplier caps at 1.8. That gap IS the yard.
    /// It is how a career keeps something quick alive, and it is why the shop
    /// still exists for anyone who can afford not to gamble.
    ///
    /// WHAT IT COSTS YOU. Grade, and what grade means. Every pull is graded
    /// openly — you can see rust — and grade moves the price, how much of the
    /// part's rated restoration you actually get, and the chance it seeds a
    /// HIDDEN fault on the lane it went in on. Hidden, not announced: the yard
    /// feeds the inspection layer rather than working around it, so a cheap
    /// part that was a mistake is something the car tells you about on track
    /// first and an inspection names later.
    ///
    /// HOW IT TURNS OVER. Three shelves on three clocks — see
    /// <see cref="Shelf"/> — which is the whole reason it is a page worth
    /// opening rather than a shop that is always the same.
    /// </summary>
    public static class Junkyard
    {
        public const string YardName = "PIEDMONT AUTO SALVAGE";

        /// <summary>
        /// The three shelves, and they are three CLOCKS rather than three
        /// categories of thing.
        ///
        ///   Bin      — the picked-over stuff by the gate. Gone tomorrow,
        ///              restocked tomorrow. Cheap, small, always something.
        ///   Week     — a week's worth of what came in off the wreckers. The
        ///              shelf a player actually plans around.
        ///   BackLot  — engines, gearboxes, front clips, race hardware. Sits
        ///              for a month, so finding one is an event and losing one
        ///              costs you a month.
        ///
        /// Same shape as the classifieds — expire, then top back up on the
        /// rollover — but at three speeds instead of one, so the page reads
        /// differently depending on how long it has been since you last looked.
        /// </summary>
        public enum Shelf { Bin = 0, Week = 1, BackLot = 2 }

        public static readonly string[] ShelfNames =
            { "THE BIN — GONE TOMORROW", "THIS WEEK'S PULLS", "THE BACK LOT" };

        /// <summary>Rows each shelf holds, and the stall life of a part on it:
        /// minimum days plus a spread. The Bin's one-day floor is what makes it
        /// a different shelf and not just a cheaper one.</summary>
        static readonly (int slots, int minDays, int spreadDays)[] ShelfLife =
        {
            (5, 1, 2),      // Bin      — 1-2 days
            (4, 5, 5),      // Week     — 5-9 days
            (3, 25, 16),    // BackLot  — 25-40 days
        };

        public static int SlotsOn(Shelf shelf) => ShelfLife[(int)shelf].slots;

        // ================= what is on the shelves =================

        /// <summary>One kind of thing the yard can have: a used part that puts
        /// a condition lane back up. `add` is what a PERFECT example restores;
        /// grade takes its cut in <see cref="EffectiveAdd"/>.</summary>
        struct ServiceKind
        {
            public string label, donorHint, stat;
            public int add, basePrice, days;
            public ServiceKind(string label, string stat, int add, int basePrice,
                               int days, string donorHint)
            {
                this.label = label; this.stat = stat; this.add = add;
                this.basePrice = basePrice; this.days = days; this.donorHint = donorHint;
            }
        }

        // Priced against LifeRules.MechanicServices, which is the thing a player
        // compares these to: an OIL CHANGE is $50 for +15 engine at a 1.0x car.
        // The yard is a shade dearer per point there ON A CHEAP CAR and much
        // cheaper on an expensive one, because of the multiplier cap above —
        // plus it costs days and can bite. Nobody should buy used plugs for a
        // Civic; everybody should buy a used radiator for an NSX.
        static readonly ServiceKind[] BinStock =
        {
            new ServiceKind("USED PLUG SET",        "engine",  8,  18, 1, "pulled this morning"),
            new ServiceKind("AIR FILTER + HOSES",   "engine",  6,  12, 1, "off a runner"),
            new ServiceKind("USED ALTERNATOR",      "engine", 14,  55, 1, "spins free"),
            new ServiceKind("COIL + LEADS",         "engine", 10,  34, 1, "untested"),
            new ServiceKind("PART-WORN PAIR",       "tires",  18,  60, 1, "6/32 left"),
            new ServiceKind("SINGLE STEEL WHEEL",   "tires",   8,  30, 1, "true, not bent"),
            new ServiceKind("MIRROR + WIPERS",      "hp",      5,  10, 1, "color-matched, nearly"),
            new ServiceKind("RATTLE CAN + PRIMER",  "paint",  12,  16, 1, "close enough at night"),
            new ServiceKind("TAIL LIGHT + TRIM",    "hp",      7,  22, 1, "one lens crazed"),
        };

        static readonly ServiceKind[] WeekStock =
        {
            new ServiceKind("USED RADIATOR",        "engine", 22, 120, 2, "pressure-tested"),
            new ServiceKind("STARTER + BATTERY",    "engine", 18,  95, 2, "cranks strong"),
            new ServiceKind("USED CLUTCH + FLYWHEEL","engine",26, 180, 3, "half a life left"),
            new ServiceKind("EXHAUST, CAT BACK",    "engine", 14, 110, 2, "one weld repair"),
            new ServiceKind("MATCHED SET + TYRES",  "tires",  45, 260, 2, "four the same, finally"),
            new ServiceKind("STRAIGHT FENDER",      "hp",     22, 110, 2, "no filler in it"),
            new ServiceKind("DOOR SKIN + GLASS",    "hp",     26, 150, 2, "winds up and down"),
            new ServiceKind("BUMPER, UNCRACKED",    "hp",     18, 100, 2, "tabs all there"),
            new ServiceKind("PANEL SET, RESPRAYED", "paint",  35, 190, 2, "shade off in daylight"),
        };

        static readonly ServiceKind[] BackLotStock =
        {
            new ServiceKind("DONOR ENGINE, RUNNING","engine", 60, 900, 5, "heard it run in the car"),
            new ServiceKind("GEARBOX, LOW MILES",   "engine", 40, 650, 4, "no crunch into second"),
            new ServiceKind("FRONT CLIP",           "hp",     55, 700, 4, "rails straight"),
            new ServiceKind("SHELL PANELS, WHOLE CAR","paint", 50, 520, 3, "one owner, one color"),
            new ServiceKind("REAR SUBFRAME + DIFF", "hp",     38, 480, 3, "no play in it"),
        };

        static ServiceKind[] StockFor(Shelf shelf) =>
            shelf == Shelf.Bin ? BinStock : shelf == Shelf.Week ? WeekStock : BackLotStock;

        /// <summary>
        /// The upgrade hardware each shelf can turn up, and the highest stage
        /// that hardware can serve.
        ///
        /// A pull is a PART, not a plan: a set of second-hand coilovers is a
        /// set of coilovers whoever fits them, so the yard offers a category
        /// and a ceiling and the price is quoted against your car's next step
        /// when you look at it. The Bin never carries any — nothing on that
        /// shelf is a stage of anything — and the back lot is where the stage 3
        /// and 4 hardware turns up, which is what makes it worth the walk.
        /// </summary>
        static readonly (Upgrades.Kind kind, string label, int maxStage)[] WeekHardware =
        {
            (Upgrades.Kind.Brakes,     "USED PADS + ROTORS",      2),
            (Upgrades.Kind.Suspension, "TAKE-OFF SPRINGS + STRUTS",2),
            (Upgrades.Kind.Tires,      "SPORT TYRES, HALF WORN",   2),
            (Upgrades.Kind.Weight,     "LIGHT WHEELS + SEATS",     2),
            (Upgrades.Kind.Power,      "INTAKE + HEADER, USED",    2),
            (Upgrades.Kind.Seat,       "SPORT SEAT, TORN BOLSTER", 2),
        };

        /// <summary>A power pull that is a turbo, not generic engine parts.</summary>
        static bool IsTurboPull(YardPart part) =>
            part != null && part.upgradeKind == "power" && part.label != null && part.label.Contains("TURBO");

        static readonly (Upgrades.Kind kind, string label, int maxStage)[] BackLotHardware =
        {
            (Upgrades.Kind.Power,      "TURBO + MANIFOLD, USED",   4),
            (Upgrades.Kind.Brakes,     "BIG BRAKE KIT, TRACK CAR", 4),
            (Upgrades.Kind.Suspension, "COILOVERS OFF A RACE CAR", 4),
            (Upgrades.Kind.Weight,     "CARBON PANELS, REPAIRED",  4),
            (Upgrades.Kind.Tires,      "SEMI-SLICKS, ONE WEEKEND", 3),
            (Upgrades.Kind.Seat,       "RACE BUCKET, OUT OF DATE", 3),
        };

        /// <summary>How often a slot comes up hardware rather than a service
        /// part. Under a half on both shelves that carry any, so the yard reads
        /// as a scrapyard with the odd good find in it rather than a discount
        /// speed shop.</summary>
        const float WeekHardwareChance = 0.35f;
        const float BackLotHardwareChance = 0.45f;

        // ================= grade =================

        /// <summary>
        /// Grade bands, worst first, as (floor, what the yard calls it).
        /// The word is the row's headline and the number is in the detail line:
        /// a player scanning the page should be able to sort the shelf without
        /// reading a single percentage.
        /// </summary>
        static readonly (int floor, string word)[] GradeWords =
        {
            (85, "CLEAN"), (70, "SOLID"), (55, "SERVICEABLE"),
            (40, "ROUGH"), (0, "SCRAP"),
        };

        public static string GradeWord(int grade)
        {
            foreach (var g in GradeWords) if (grade >= g.floor) return g.word;
            return GradeWords[GradeWords.Length - 1].word;
        }

        /// <summary>
        /// What a part actually restores. A perfect pull gives its rated add; a
        /// scrap one still gives most of it, because the failure mode of a bad
        /// used part is the FAULT it brings with it, not a part that does
        /// nothing. Two punishments for one bad roll is how a system stops
        /// being a gamble and starts being a tax.
        /// </summary>
        public static int EffectiveAdd(int ratedAdd, int grade) =>
            Mathf.Max(1, Mathf.RoundToInt(ratedAdd * (0.55f + 0.45f * Mathf.Clamp01(grade / 100f))));

        /// <summary>
        /// Percent chance the part seeds a hidden fault on its own lane when it
        /// goes in. Nothing at all above 55 — a clean pull is a clean pull —
        /// then it climbs to about a third at the bottom of the shelf.
        ///
        /// Rolled at INSTALL rather than at purchase, and carried on the queued
        /// job to get there (<see cref="PendingPart.junkRisk"/>). It matters:
        /// a fault that appeared the day you paid would be on the car for the
        /// days it sits waiting on you, which is a car broken by a part that is
        /// still in the boot.
        /// </summary>
        public static int FaultRisk(int grade) =>
            grade >= 55 ? 0 : Mathf.Clamp(Mathf.RoundToInt((55 - grade) * 0.6f), 0, 40);

        /// <summary>
        /// The car multiplier, CAPPED AT 1.8 where every other one in the game
        /// runs to 3.5. See the note at the top of the file: this cap is the
        /// design, not a rounding of someone else's.
        /// </summary>
        public static float CarMult(CarSpec spec)
        {
            float price = spec != null && spec.price > 0 ? spec.price : 15000f;
            return Mathf.Clamp(Mathf.Sqrt(price / 15000f), 0.7f, 1.8f);
        }

        // ================= stocking the shelves =================

        /// <summary>
        /// Drop what has gone and top each shelf back up. Called from the daily
        /// rollover beside <see cref="CarMarket.RefreshListings"/>, so the yard
        /// turns over while the player is asleep — and at three different
        /// speeds, so a week away changes the Bin completely and leaves the
        /// back lot recognisable.
        /// </summary>
        public static void RefreshStock(LifeState s)
        {
            Shells.AtTheYard(s);   // life152: a whole car that does not run, some weeks
            if (s.junkyard == null) s.junkyard = new List<YardPart>();
            // A hold lapses first (v34); a part still held stays on its rack past its day.
            TickHolds(s);
            s.junkyard.RemoveAll(p => p == null || (p.expiresDay < s.day && !IsHeld(s, p)));

            for (int sh = 0; sh < ShelfLife.Length; sh++)
            {
                var shelf = (Shelf)sh;
                // Dedupe WITHIN the shelf only. The same used radiator turning
                // up in the Bin and in the week's pulls at two grades and two
                // prices is a scrapyard; two of them on the same shelf is a
                // listing bug.
                var have = new HashSet<string>();
                int count = 0;
                foreach (var p in s.junkyard)
                    if (p.shelf == sh) { have.Add(p.label); count++; }

                int guard = 0;
                while (count < ShelfLife[sh].slots && guard++ < 40)
                {
                    var part = Roll(s, shelf);
                    if (part == null || have.Contains(part.label)) continue;
                    s.junkyard.Add(part);
                    have.Add(part.label);
                    count++;
                }
            }
        }

        static YardPart Roll(LifeState s, Shelf shelf) => RollWith(s, shelf, null);

        // Two dice, one roll. The shelves want Unity's Random — a shop that
        // reshuffles is the point of a shop — and the WRECKS want a seeded one,
        // because a wreck is scenery that must hold still for a week. One body
        // serves both so the two kinds of pull can never drift apart on what a
        // part IS.
        static int Next(System.Random rng, int min, int maxExcl) =>
            rng != null ? rng.Next(min, maxExcl) : Random.Range(min, maxExcl);
        static float Value01(System.Random rng) =>
            rng != null ? (float)rng.NextDouble() : Random.value;

        static YardPart RollWith(LifeState s, Shelf shelf, System.Random rng)
        {
            int idx = (int)shelf;
            var part = new YardPart
            {
                shelf = idx,
                // Grade is flat across 25..100 rather than bell-shaped on
                // purpose: a yard where most of everything is average is a yard
                // with nothing to find. The two ends are the reason to look.
                grade = Next(rng, 25, 101),
                expiresDay = s.day + ShelfLife[idx].minDays +
                             Next(rng, 0, ShelfLife[idx].spreadDays + 1),
            };

            float hardwareChance = shelf == Shelf.Week ? WeekHardwareChance
                                 : shelf == Shelf.BackLot ? BackLotHardwareChance : 0f;
            if (Value01(rng) < hardwareChance)
            {
                var table = shelf == Shelf.BackLot ? BackLotHardware : WeekHardware;
                var pick = table[Next(rng, 0, table.Length)];
                part.label = pick.label;
                part.upgradeKind = Upgrades.UpgradeKindKey(pick.kind);
                part.maxStage = pick.maxStage;
                part.stat = "engine";           // the lane a bad one bites, as Upgrades does
                part.donorHint = DonorHint(rng);
                return part;
            }

            var stock = StockFor(shelf);
            var kind = stock[Next(rng, 0, stock.Length)];
            part.label = kind.label;
            part.stat = kind.stat;
            part.add = kind.add;
            part.basePrice = kind.basePrice;
            part.days = kind.days;
            part.donorHint = kind.donorHint;
            return part;
        }

        /// <summary>Flavour for a hardware pull, which has no fixed line of its
        /// own because it is quoted per car. Says where it came off, which on a
        /// used performance part is most of what you would want to know.</summary>
        static string DonorHint(System.Random rng = null)
        {
            string[] hints =
            {
                "off a track car", "one season on it", "seller says lightly used",
                "boxed, no receipts", "still on the donor", "swapped out for newer",
            };
            return hints[Next(rng, 0, hints.Length)];
        }

        // ================= a hold (round MENU-OPEN, 2026-12-13, save v34) =================
        //
        // The owner's phone row: the yard holds ONE listed part for the player
        // until the end of the NEXT day. It is paid for at the yard when it is
        // collected (the yard's own price, the standing's factor in it, as any
        // part); while it is held it cannot leave the list. A hold nobody came
        // for lapses with a line in the diary and a small knock to the standing
        // with the yard.

        /// <summary>The hold runs to the end of the day this many days on (1 = tomorrow).</summary>
        public const int HoldDays = 1;
        /// <summary>What a lapsed hold costs the standing with the yard (a
        /// late delivery there is -2).</summary>
        public const int HoldLapsePoints = -1;

        /// <summary>Is this part held for the player today?</summary>
        public static bool IsHeld(LifeState s, YardPart part) => HomeMenu.On && s != null && part != null && part.heldUntil > 0 && part.heldUntil >= s.day;

        /// <summary>The part the yard is holding for the player, or null.</summary>
        public static YardPart Held(LifeState s)
        {
            if (s == null || s.junkyard == null) return null;
            foreach (var p in s.junkyard) if (IsHeld(s, p)) return p;
            return null;
        }

        /// <summary>Why the yard will not hold this part, or null.</summary>
        public static string HoldRefusal(LifeState s, YardPart part)
        {
            if (s == null || part == null || s.junkyard == null || !s.junkyard.Contains(part)) return "it is gone";
            var held = Held(s);
            if (held == part) return "it is held for you already";
            if (held != null) return "one hold at a time - you have the " + Shown.Of(held.label).ToLowerInvariant();
            return null;
        }

        /// <summary>The yard puts the part aside until the end of the next day.
        /// Returns the refusal or null.</summary>
        public static string Hold(LifeState s, YardPart part)
        {
            string no = HoldRefusal(s, part);
            if (no != null) return no;
            part.heldUntil = Mathf.Max(1, s.day) + HoldDays;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": the yard is holding " + Shown.Of(part.label).ToLowerInvariant() +
                                  " for you until the end of " + LifeRules.LogDate(part.heldUntil) + " - pay at the yard");
            return null;
        }

        /// <summary>One more day for the part he is holding.</summary>
        public static void HoldLonger(LifeState s)
        {
            var held = Held(s);
            if (held != null) held.heldUntil++;
        }

        /// <summary>A favor on the phone: a good one comes off a wreck, goes on the week's rack and is held at once. The part.</summary>
        public static YardPart PullGood(LifeState s)
        {
            if (s == null || s.junkyard == null || Held(s) != null) return null;
            YardPart part = null;
            for (int i = 0; i < 40; i++)
            {
                part = Roll(s, Shelf.Week);
                if (!part.IsUpgrade && !s.junkyard.Exists(x => x != null && x.label == part.label)) break;
            }
            part.grade = Mathf.Max(part.grade, PullGoodGrade);
            s.junkyard.Add(part);
            Hold(s, part);
            HoldLonger(s);
            return part;
        }
        public const int PullGoodGrade = 85;

        /// <summary>The player rings to let the hold go, in time: no knock.</summary>
        public static bool DropHold(LifeState s)
        {
            var held = Held(s);
            if (held == null) return false;
            held.heldUntil = 0;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": let the yard's hold on " + Shown.Of(held.label).ToLowerInvariant() + " go");
            return true;
        }

        /// <summary>The daily rollover: a hold whose day has passed lapses - the
        /// part goes back on the rack, the diary says so, and the yard remembers
        /// (Relations, when its LAB row is on). Returns how many lapsed.</summary>
        public static int TickHolds(LifeState s)
        {
            if (s == null || s.junkyard == null) return 0;
            int n = 0;
            foreach (var p in s.junkyard)
            {
                if (p == null || p.heldUntil <= 0 || p.heldUntil >= s.day) continue;
                p.heldUntil = 0;
                n++;
                Relations.Knock(s, "junkyard", HoldLapsePoints);
                if (s.calendarLog != null)
                    s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": the yard's hold on " + Shown.Of(p.label).ToLowerInvariant() +
                                      " lapsed - it is back on the rack");
            }
            return n;
        }

        // ================= quoting and buying =================

        /// <summary>What one row on the shelf costs and does FOR THIS CAR, and
        /// the reason it cannot be bought when it cannot.</summary>
        public struct Quote
        {
            public int price, days, skillReq, risk;
            public bool available, isUpgrade;
            /// <summary>Restored condition, for a service part.</summary>
            public int add;
            /// <summary>Stage this pull would install, for a hardware part.</summary>
            public int stage;
            public string effect, blockedReason;
        }

        public static Quote GetQuote(LifeState s, OwnedCar car, CarSpec spec, YardPart part)
        {
            var q = new Quote { available = false, risk = FaultRisk(part.grade) };
            if (car == null) { q.blockedReason = "no car"; return q; }
            if (car.noWheels && (part.stat == "tires" || part.upgradeKind == "tires"))
            {
                q.blockedReason = "no wheels on it";
                return q;
            }

            if (part.IsUpgrade)
            {
                q.isUpgrade = true;
                // Asked BEFORE the plan, because NextStagePlan answers "no" the
                // same way to a maxed car and to a car it has no numbers for —
                // and the starter RX-7 is the one car in the game written by
                // hand rather than baked from the catalog, so it really has
                // none. "Already maxed" on a stock car is a lie the player
                // cannot argue with.
                if (spec == null)
                {
                    q.blockedReason = "nothing on paper for this car";
                    return q;
                }
                var kind = Upgrades.KindFromKey(part.upgradeKind);
                var plan = Upgrades.UsedPlan(s, car, spec, kind, part.maxStage);
                // A USED TURBO is turbo hardware (CarTune, "two ladders"): it
                // goes on a turbo engine, or it starts an unbuilt NA engine
                // down the turbo path - never onto an NA build.
                if (IsTurboPull(part) && !spec.OnTurboPath(car.turbo))
                {
                    string no = Upgrades.TurboKitRefuses(s, car, spec);
                    if (no != null)
                    {
                        q.blockedReason = spec.IsSupercharged || spec.IsBuiltToTune ? no
                                        : "turbo part - this engine is NA";
                        return q;
                    }
                    plan = Upgrades.TurboKitPlan(s, car, spec);
                }
                // Not "already maxed" (owner, 2026-11-11: a pull refused for
                // that "doesn't make any sense"). It is a reason not to FIT it
                // to this car; the part still comes home as a spare (Spares).
                if (!plan.valid)
                {
                    q.blockedReason = kind == Upgrades.Kind.Weight ? "these are on the car already"
                                    : kind == Upgrades.Kind.Power && car.turbo && Upgrades.KitTop(s, car) < Upgrades.MaxStage ? "too much compression for more boost"
                                    : "fully built - nothing to step up";
                    return q;
                }
                if (plan.toStage > part.maxStage)
                {
                    // The pull is not good enough for where this car already is.
                    // Said plainly rather than hidden, because "your car is past
                    // this" is information — it is the row telling you that you
                    // outgrew the shelf it is on.
                    q.blockedReason = "you are past this — it is stage " + part.maxStage + " kit";
                    return q;
                }
                if (Upgrades.PendingFor(s, car, kind) != null)
                {
                    q.blockedReason = "already building";
                    return q;
                }
                q.stage = plan.toStage;
                q.days = plan.days;
                q.skillReq = plan.skillReq;
                // A third to two thirds of what the same stage costs new, by
                // grade. Fitting it is on you either way — there is no shop
                // price on a part with no warranty behind it.
                q.price = Relations.Price(s, "junkyard", Mathf.RoundToInt(plan.diyPrice *
                                           (0.30f + 0.30f * Mathf.Clamp01(part.grade / 100f))));   // the yard's price to this player (round RELATIONS)
                q.effect = plan.stageName +
                           (kind == Upgrades.Kind.Weight ? "" : "  ·  stage " + plan.toStage) +
                           (plan.unit == "kg" ? "  ·  -" + Upgrades.WeightText(Mathf.RoundToInt(plan.delta))
                            : plan.unit == "hp" ? "  ·  +" + (CarSpec.ToHp(plan.toVal) - CarSpec.ToHp(plan.fromVal)) + " hp"
                                              : "  ·  +" + plan.delta + " " + plan.unit);
                if (s.mechSkill < plan.skillReq)
                {
                    q.blockedReason = "needs skill " + plan.skillReq;
                    return q;
                }
                q.available = true;
                return q;
            }

            q.add = EffectiveAdd(part.add, part.grade);
            q.days = part.days;
            q.price = Relations.Price(s, "junkyard", Mathf.Max(8, Mathf.RoundToInt(
                part.basePrice * CarMult(spec) * (0.5f + 0.5f * Mathf.Clamp01(part.grade / 100f)))));
            q.effect = "+" + q.add + " " + StatWord(part.stat);
            // One job per lane per car, matching the rule the mechanic bench
            // keeps: two radiators queued for the same engine is one radiator
            // and a receipt.
            if (s.pendingParts.Exists(p => p.carId == car.id && p.stat == part.stat && !p.IsUpgrade))
            {
                q.blockedReason = "a " + StatWord(part.stat) + " job is already booked";
                return q;
            }
            q.available = true;
            return q;
        }

        /// <summary>
        /// What a part is worth with NO car in the picture - the $15k
        /// reference car every multiplier in the game is built around. A
        /// service part: its base price by grade, as the shelf quotes it on a
        /// 1.0x car. Hardware: the reference price of the highest stage it
        /// serves (Upgrades.RefDiyPrice), by grade, at the same third-to-two-
        /// thirds the shelf takes off a car's own stage price.
        /// </summary>
        public static int PartValue(YardPart part)
        {
            if (part == null) return 0;
            float g = Mathf.Clamp01(part.grade / 100f);
            if (part.IsUpgrade)
                return Mathf.RoundToInt(Upgrades.RefDiyPrice(Upgrades.KindFromKey(part.upgradeKind),
                                                             Mathf.Max(1, part.maxStage)) * (0.30f + 0.30f * g));
            return Mathf.RoundToInt(part.basePrice * (0.5f + 0.5f * g));
        }

        /// <summary>A part off the RACK to keep as a spare: its value, never
        /// under the rack's own $8 floor.</summary>
        public static int RackKeepPrice(YardPart part) => Relations.PriceNow("junkyard", Mathf.Max(8, PartValue(part)));

        /// <summary>A part pulled off a WRECK to keep as a spare: the same
        /// pull discount a fit gets, plus the tool rental.</summary>
        public static int PullKeepPrice(LifeState s, YardPart part) =>
            Relations.Price(s, "junkyard", Mathf.Max(5, Mathf.RoundToInt(PartValue(part) * PullPriceMult))) + ToolRental(s);

        /// <summary>
        /// Buy a racked part to keep (v24, Spares): no car involved, so
        /// nothing about any car can refuse it. Returns null or the reason.
        /// </summary>
        public static string BuyToShelf(LifeState s, YardPart part)
        {
            if (part == null) return "gone";
            if (!s.junkyard.Contains(part)) return "someone else took it";
            if (Spares.Full(s)) return "the shelf is full (" + Spares.Capacity + ") - sell something";
            int price = RackKeepPrice(part);
            if (s.money < price) return "need " + MenuKit.Money(price);
            s.money -= price;
            Spares.Shelve(s, part, "", "THE YARD'S RACK", price);
            s.junkyard.Remove(part);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": bought " + Shown.Of(part.label) + " at the yard to keep (" +
                              MenuKit.Money(price) + ", " + GradeWord(part.grade).ToLowerInvariant() + ")");
            return null;
        }

        public static string StatWord(string stat) =>
            stat == "engine" ? "engine" : stat == "tires" ? "tires" :
            stat == "paint" ? "paint" : "body";

        /// <summary>
        /// Buy it and take it home. Queues into the same pendingParts list the
        /// repairs and the builds use, so a yard part costs the days it costs
        /// and the car is visibly in bits while you wait — and so the ONE place
        /// that applies a queued job stays the one place.
        ///
        /// Returns null on success, or the reason it was refused.
        /// </summary>
        public static string Buy(LifeState s, OwnedCar car, CarSpec spec, YardPart part)
        {
            if (part == null) return "gone";
            if (!s.junkyard.Contains(part)) return "someone else took it";
            var q = GetQuote(s, car, spec, part);
            if (!q.available) return q.blockedReason;
            if (s.money < q.price) return "need " + MenuKit.Money(q.price);

            s.money -= q.price;
            // You fitted it, so you learned something — the same DIY gain the
            // bench pays, against the same difficulty scale. A service part is
            // graded off its own downtime for want of a skill number of its own.
            s.mechSkill = Mathf.Min(100f, s.mechSkill + FaultCatalog.DiySkillGain(
                s.mechSkill, q.isUpgrade ? q.skillReq : 10 + q.days * 8));

            s.pendingParts.Add(new PendingPart
            {
                carId = car.id,
                faultId = "",
                label = part.label,
                stat = part.stat,
                add = q.isUpgrade ? 0 : q.add,
                readyDay = s.day + q.days,
                venue = 0,                      // DIY: it is a yard, you fit it
                upgradeKind = q.isUpgrade ? Upgrades.JobKey(part.upgradeKind, q.stage) : "",
                upgradeStage = q.isUpgrade ? q.stage : 0,
                junkRisk = q.risk, used = true,
            });
            // Bought a used turbo for an unbuilt NA engine: it is on the turbo
            // path from here, as a turbo kit from the shop would put it.
            if (q.isUpgrade && IsTurboPull(part)) Upgrades.StartKit(s, car, spec);
            s.junkyard.Remove(part);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": bought " + Shown.Of(part.label) +
                              " at the yard for the " + PhoneTalk.CarTold(s.cars, car) + " (" + MenuKit.Money(q.price) + ", " +
                              GradeWord(part.grade).ToLowerInvariant() + ", " + q.days + "d)");
            return null;
        }

        /// <summary>The shelf, in the order the page prints it. A fresh list
        /// rather than a filter over the save, so the page cannot reorder the
        /// state it is drawing.</summary>
        public static List<YardPart> OnShelf(LifeState s, Shelf shelf)
        {
            var rows = new List<YardPart>();
            if (s.junkyard == null) return rows;
            foreach (var p in s.junkyard) if (p != null && p.shelf == (int)shelf) rows.Add(p);
            // Best first: a scrapyard page sorted by nothing is a scrapyard.
            rows.Sort((a, b) => b.grade.CompareTo(a.grade));
            return rows;
        }

        // ================= walking the wrecks =================
        //
        // The shelves are what the yard already pulled and racked. The WRECKS
        // are what it has not got to, and they are the reason to walk the
        // compound instead of reading the advert.
        //
        // THIS USED TO BE ONE PART PER SHELL, handed over on sight. Reported:
        // "instead of inspecting the car for all possible parts (including
        // good, bad, worn, shot) parts, looking at the car only gave me one
        // part to pull. It didn't require an inspection. This defeats the fun
        // of searching junkyards." Correct on every count. A shell now carries
        // a whole car's worth of slots, each with its own grade, and you have
        // to LOOK IT OVER before the yard tells you what is on it — and some of
        // them are already gone, because somebody got there first, which is the
        // other half of what makes finding a good one feel like finding
        // something.

        /// <summary>Part slots a shell in the compound carries. Five is a front
        /// end, a back end, wheels and whatever is under the bonnet — enough
        /// that two shells are worth checking, few enough that one car is one
        /// page.</summary>
        public const int WreckSlots = 5;

        /// <summary>Chance a slot was stripped before the player got to it. A
        /// third, which is what makes the yard a place you SEARCH: a compound
        /// where every car is whole is a shop with its stock on the floor.</summary>
        const float StrippedChance = 0.34f;

        /// <summary>Flat fee for the yard's loan-a-tool van, waived for
        /// somebody who walked in with an impact wrench of their own. "Tools
        /// can be rented" is the owner's own design note.</summary>
        public const int ToolRentalFee = 25;

        public static int ToolRental(LifeState s) =>
            Toolbox.Owned(s, Toolbox.Impact) ? 0 : ToolRentalFee;

        /// <summary>Yard-pull discount against the shelf quote for the same
        /// part. The yard's crew did not pull, clean or rack this one — you did
        /// — so the counter takes what a donor shell is worth and no more. This
        /// IS the "cheaper than buying the parts from a dealership" the yard
        /// exists for.</summary>
        const float PullPriceMult = 0.55f;

        /// <summary>The week a wreck's contents live under. Off day/7, the same
        /// clock the yard's scenery turns over on, so the cars and what is in
        /// them change together — and a shell you walked away from is the same
        /// shell when you walk back.</summary>
        static int WreckWeek(LifeState s) => s.day / 7;

        static string PullKey(LifeState s, int wreck, int slot) =>
            WreckWeek(s) + ":" + wreck + ":" + slot;
        static string LookKey(LifeState s, int wreck) =>
            WreckWeek(s) + ":L" + wreck;

        /// <summary>Has the player been over this shell yet? Until they have,
        /// the yard does not tell them what is on it.</summary>
        public static bool WreckLookedOver(LifeState s, int wreck) =>
            s != null && s.yardPulls != null && s.yardPulls.Contains(LookKey(s, wreck));

        /// <summary>
        /// Go over one shell.
        ///
        /// Free — the price of looking is the walk, and a yard with an
        /// admission charge on every bonnet is a yard nobody searches — but it
        /// is a thing you have to DO, and that is the whole point. It also
        /// pays a little skill, because looking over a wrecked car and working
        /// out what is worth having off it IS the trade.
        /// </summary>
        public static void LookOverWreck(LifeState s, int wreck)
        {
            if (s == null || WreckLookedOver(s, wreck)) return;
            Forget(s);
            s.yardPulls.Add(LookKey(s, wreck));
            s.mechSkill = Mathf.Min(100f, s.mechSkill + FaultCatalog.DiySkillGain(s.mechSkill, 8));
        }

        public static bool SlotPulled(LifeState s, int wreck, int slot) =>
            s != null && s.yardPulls != null && s.yardPulls.Contains(PullKey(s, wreck, slot));

        /// <summary>Drop keys from previous weeks. The wrecks they named are
        /// gone, and a list that only grows is a save that only grows.</summary>
        static void Forget(LifeState s)
        {
            if (s.yardPulls == null) s.yardPulls = new List<string>();
            string week = WreckWeek(s) + ":";
            s.yardPulls.RemoveAll(k => k == null || !k.StartsWith(week));
        }

        /// <summary>One slot on one shell: what is bolted there, and whether it
        /// is still bolted there.</summary>
        public struct WreckSlot
        {
            public int slot;
            public YardPart part;
            /// <summary>You pulled this one.</summary>
            public bool taken;
            /// <summary>It was gone before you got here.</summary>
            public bool stripped;
            public bool Present => !taken && !stripped;
        }

        /// <summary>
        /// Everything on wreck <paramref name="wreck"/> this week, gone slots
        /// included.
        ///
        /// SEEDED, and seeded PER SLOT: a shell is a thing you walk back to,
        /// and one whose engine became a fender between two looks would read as
        /// the yard lying. The seed carries the week, the wreck and the slot,
        /// so pulling slot 2 cannot reshuffle slot 3.
        /// </summary>
        public static List<WreckSlot> WreckContents(LifeState s, int wreck)
        {
            var rows = new List<WreckSlot>();
            if (s == null) return rows;
            for (int slot = 0; slot < WreckSlots; slot++)
            {
                var rng = new System.Random(WreckWeek(s) * 7919 + wreck * 101 + slot * 17 + 13);
                bool stripped = rng.NextDouble() < StrippedChance;
                double r = rng.NextDouble();
                var shelf = r < 0.45 ? Shelf.Bin : r < 0.88 ? Shelf.Week : Shelf.BackLot;
                rows.Add(new WreckSlot
                {
                    slot = slot,
                    part = RollWith(s, shelf, rng),
                    taken = SlotPulled(s, wreck, slot),
                    stripped = stripped,
                });
            }
            return rows;
        }

        /// <summary>How many parts are still on a shell — what the walk-up
        /// prompt counts once the car has been looked over.</summary>
        public static int WreckPartsLeft(LifeState s, int wreck)
        {
            int n = 0;
            foreach (var w in WreckContents(s, wreck)) if (w.Present) n++;
            return n;
        }

        /// <summary>Skill a pull demands. Hardware quotes its own number via
        /// the build plan; a service part is graded off its own downtime, the
        /// same proxy the bench pays skill against — a plug set is an
        /// afternoon, a donor engine is a crane and a week.</summary>
        public static int PullSkillReq(YardPart part, Quote q) =>
            q.isUpgrade ? q.skillReq : Mathf.Max(0, (part.days - 1) * 15);

        /// <summary>One slot's offer, priced and gated for THIS player and their
        /// active car. Everything a row on the wreck's page prints.</summary>
        public struct PullOffer
        {
            public YardPart part;
            public Quote quote;
            /// <summary>price / can / blocked are the FIT action: pull it and
            /// put it straight on the car you are in.</summary>
            public int slot, price, rental, skillReq;
            public bool can, pulled, stripped;
            public string blocked;
            /// <summary>The KEEP action (v24): pull it onto the garage shelf.
            /// No car is asked anything, so only money and shelf room can
            /// refuse it.</summary>
            public int keepPrice;
            public bool canKeep;
            public string keepBlocked;
        }

        public static PullOffer GetPull(LifeState s, OwnedCar car, CarSpec carSpec,
                                        int wreck, int slot)
        {
            var o = new PullOffer { slot = slot };
            if (s == null) { o.blocked = "no save"; return o; }

            var contents = WreckContents(s, wreck);
            if (slot < 0 || slot >= contents.Count) { o.blocked = "nothing there"; return o; }
            var row = contents[slot];
            o.part = row.part;

            if (row.stripped)
            {
                o.stripped = true;
                o.blocked = "gone — somebody got here first";
                return o;
            }
            if (row.taken)
            {
                o.pulled = true;
                o.blocked = "yours — in the trunk";
                return o;
            }

            o.rental = ToolRental(s);
            o.keepPrice = PullKeepPrice(s, o.part);
            if (Spares.Full(s)) o.keepBlocked = "the shelf is full (" + Spares.Capacity + ")";
            else if (s.money < o.keepPrice) o.keepBlocked = "need " + MenuKit.Money(o.keepPrice);
            else o.canKeep = true;

            o.quote = GetQuote(s, car, carSpec, o.part);
            // Never dearer than keeping it: a part fitted today and the same
            // part kept and fitted next week are the same part, so the fit
            // takes the lower of its car-scaled quote and the part's own price.
            o.price = Mathf.Min(Mathf.Max(5, Mathf.RoundToInt(o.quote.price * PullPriceMult)) + o.rental,
                                o.keepPrice);
            o.skillReq = PullSkillReq(o.part, o.quote);
            if (!o.quote.available) { o.blocked = o.quote.blockedReason; return o; }
            if (s.mechSkill < o.skillReq)
            {
                o.blocked = "needs skill " + o.skillReq + " — yours is " +
                            Mathf.FloorToInt(s.mechSkill);
                return o;
            }
            if (s.money < o.price) { o.blocked = "need " + MenuKit.Money(o.price); return o; }
            o.can = true;
            return o;
        }

        /// <summary>
        /// Pull it. Queues into the same pendingParts lane the shelves and the
        /// bench use — a pulled part still costs the days it costs and still
        /// carries its grade's hidden-fault risk — and marks that SLOT spent for
        /// the week. Returns null on success, or the reason it was refused.
        /// </summary>
        public static string PullFromWreck(LifeState s, OwnedCar car, CarSpec carSpec,
                                           int wreck, int slot)
        {
            var o = GetPull(s, car, carSpec, wreck, slot);
            if (!o.can) return o.blocked;
            if (car == null) return "no car";

            s.money -= o.price;
            // Doing the pull yourself teaches more than signing for a box: the
            // bench's own DIY gain, graded against the pull's own demand.
            s.mechSkill = Mathf.Min(100f, s.mechSkill + FaultCatalog.DiySkillGain(
                s.mechSkill, Mathf.Max(o.skillReq, 10 + o.part.days * 8)));

            s.pendingParts.Add(new PendingPart
            {
                carId = car.id,
                faultId = "",
                label = o.part.label,
                stat = o.part.stat,
                add = o.quote.isUpgrade ? 0 : o.quote.add,
                readyDay = s.day + o.quote.days,
                venue = 0,                      // DIY twice over: you pulled it AND you fit it
                upgradeKind = o.quote.isUpgrade ? Upgrades.JobKey(o.part.upgradeKind, o.quote.stage) : "",
                upgradeStage = o.quote.isUpgrade ? o.quote.stage : 0,
                junkRisk = o.quote.risk, used = true,
            });
            if (o.quote.isUpgrade && IsTurboPull(o.part)) Upgrades.StartKit(s, car, carSpec);

            Forget(s);
            s.yardPulls.Add(PullKey(s, wreck, slot));

            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": pulled " + Shown.Of(o.part.label) +
                              " off a wreck at the yard for the " + PhoneTalk.CarTold(s.cars, car) + " (" + MenuKit.Money(o.price) +
                              (o.rental > 0 ? " incl. tool rental" : "") + ", " +
                              GradeWord(o.part.grade).ToLowerInvariant() + ", " +
                              o.quote.days + "d)");
            return null;
        }

        /// <summary>
        /// Pull it and KEEP it (v24): onto the garage shelf as a spare, for a
        /// car you own, a car you will own, or a part that will wear out.
        /// Whatever you drive and whatever stage it is at: no car is asked.
        /// The yard's loan tools are what the rental pays for, so skill is the
        /// FIT's question, asked when it goes on. Returns null or the reason.
        /// </summary>
        public static string PullToShelf(LifeState s, int wreck, int slot,
                                         string donorSpec, string donorName)
        {
            var o = GetPull(s, s != null ? s.ActiveCar : null,
                            s != null && s.ActiveCar != null ? CarCatalog.Get(s.ActiveCar) : null,
                            wreck, slot);
            if (o.part == null || o.stripped || o.pulled) return o.blocked ?? "nothing there";
            if (!o.canKeep) return o.keepBlocked;

            s.money -= o.keepPrice;
            // Getting it off a shell is half the trade.
            s.mechSkill = Mathf.Min(100f, s.mechSkill + FaultCatalog.DiySkillGain(s.mechSkill, 8));
            Spares.Shelve(s, o.part, donorSpec, donorName, o.keepPrice - o.rental);

            Forget(s);
            s.yardPulls.Add(PullKey(s, wreck, slot));
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": pulled " + Shown.Of(o.part.label) +
                              " off a wreck to keep (" + MenuKit.Money(o.keepPrice) +
                              (o.rental > 0 ? " incl. tool rental" : "") + ", " +
                              GradeWord(o.part.grade).ToLowerInvariant() + ")");
            return null;
        }
    }
}
