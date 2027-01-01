using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// The tuning ladder: five categories, four stages each, per owned car.
    /// Ported from RG2's config/cars/upgradeHeadroom.ts (the stage curves and
    /// their effects) and sim/upgradeCost.ts (what a stage costs, how long it
    /// takes, and how much mechanical skill it needs to do yourself).
    ///
    /// The endpoints are NOT computed here. A car's stock->built HP span and its
    /// minimum streetable weight come from RG2's platform table (a 13B-REW tops
    /// ~500 crank whether it started at 255 or 280; a 2JZ ~700) and are baked
    /// into <see cref="CarSpec.builtHp"/> / <see cref="CarSpec.minKg"/> by the
    /// catalog bake. This module only walks the ladder between them, which is
    /// what makes the same five categories mean something different on a 85 hp
    /// Civic and on a 600 hp Group C car.
    ///
    /// DELIBERATE DEVIATION from RG2: RG2's DIY path is two steps — mail-order a
    /// parts kit, wait for it, then install it — which needs an `ownedParts`
    /// inventory in the save. This port keeps the ONE-step shape the fault
    /// repairs already use (order -> queued in pendingParts -> resolves on a day
    /// rollover), because a menu-based build has no garage to walk into and a
    /// second queue would be state with no screen behind it. The DIY/shop
    /// distinction survives intact: DIY is the parts price and is skill-gated,
    /// the shop is 1.6x and is not.
    /// </summary>
    public static class Upgrades
    {
        /// <summary>
        /// SEAT IS THE SIXTH, and it is the odd one out on purpose: the only
        /// category that does nothing for the stopwatch. It exists for the
        /// pizza. A flat stock seat lets a box slide on any hard corner; a race
        /// bucket stands its bolsters an inch off the load and holds it. The
        /// owner's design note, verbatim: "the more racing oriented seats, the
        /// better they are suited to keep pizza boxes safe from side to side
        /// movement." Appended to the END of the enum because a save stores
        /// pending jobs by the string key below, but the stage arrays here are
        /// indexed by the enum's value, and inserting in the middle would
        /// re-point every one of them.
        /// </summary>
        public enum Kind { Power = 0, Weight = 1, Brakes = 2, Suspension = 3, Tires = 4, Seat = 5 }

        /// <summary>Highest kind, for the loops that walk the ladder. Written
        /// down once because two of those loops used to end at Kind.Tires by
        /// name, which is exactly how a sixth category never appears on the
        /// parts page.</summary>
        public const Kind LastKind = Kind.Seat;
        public const int KindCount = (int)LastKind + 1;

        public const int MaxStage = 4;

        public static readonly string[] KindLabels =
            { "POWER", "WEIGHT", "BRAKES", "SUSPENSION", "TIRES", "SEAT" };

        /// <summary>What each category is actually buying, for the shop rows.
        /// Stage-indexed 1..4; index 0 is the stock car.</summary>
        public static readonly string[][] StageNames =
        {
            // POWER, the NA path. The turbo path has its own names (below).
            new[] { "STOCK", "INTAKE + EXHAUST", "CAMS + ECU", "HEADS + PORTING", "BUILT ENGINE" },
            new[] { "STOCK", "STRIP INTERIOR", "LIGHT WHEELS", "GLASS + SEATS", "CARBON PANELS" },
            new[] { "STOCK", "SPORT PADS + BRAIDED LINES", "BIGGER SLOTTED ROTORS", "BIG BRAKE KIT", "RACE CALIPERS" },
            new[] { "STOCK", "LOWERING SPRINGS", "SPORT DAMPERS", "COILOVERS", "RACE COILOVERS" },
            new[] { "STOCK", "SPORT TIRES", "PERFORMANCE", "SEMI-SLICKS", "TRACK COMPOUND" },
            // The passenger seat, with the load in mind. The names are the real
            // ladder — a sport seat has a little side support, a bucket has a
            // lot, a race bucket is alcantara and hugs, and a fixed-back FIA
            // shell is the deepest thing you can bolt to a floor.
            new[] { "STOCK", "SPORT SEAT", "BUCKET SEAT", "RACE BUCKET", "FIXED-BACK RACE SEAT" },
        };

        // ---- stage curves --------------------------------------------------
        // The curves themselves live in CarTune, on the race side: the shop and
        // the stopwatch must agree on what a stage is worth, and the surest way
        // to make them disagree is to keep two tables.
        public static int BrakeMaxPct => Mathf.RoundToInt((CarTune.BuiltBrakeMult - 1f) * 100f);
        public static int SuspMaxPct => Mathf.RoundToInt((CarTune.BuiltSuspMult - 1f) * 100f);
        public static int GripMaxPct => Mathf.RoundToInt((CarTune.BuiltGripMult - 1f) * 100f);

        static int Clamp(int stage) => Mathf.Clamp(stage, 0, MaxStage);

        // ---- per-car state ------------------------------------------------
        public static int GetStage(OwnedCar car, Kind kind)
        {
            if (car == null) return 0;
            switch (kind)
            {
                case Kind.Power: return Clamp(car.upPower);
                case Kind.Weight: return CarTune.WeightCount(car.upWeight);   // (how many of the four jobs are done)
                case Kind.Brakes: return Clamp(car.upBrakes);
                case Kind.Suspension: return Clamp(car.upSuspension);
                case Kind.Tires: return Clamp(car.upTires);
                default: return Clamp(car.upSeat);
            }
        }

        public static void SetStage(OwnedCar car, Kind kind, int stage)
        {
            if (car == null) return;
            stage = Clamp(stage);
            switch (kind)
            {
                case Kind.Power: car.upPower = stage; break;
                case Kind.Weight: car.upWeight = stage; break;
                case Kind.Brakes: car.upBrakes = stage; break;
                case Kind.Suspension: car.upSuspension = stage; break;
                case Kind.Tires: car.upTires = stage; break;
                default: car.upSeat = stage; break;
            }
        }

        /// <summary>A booked stage is on the car. A build only ever steps up (two jobs on one category can be booked, a save can be
        /// edited or migrated under one), but for the seat: the new one goes in and the old one sells for half (life151, owner,
        /// slide 5: "You can buy any seat"). A weight stage of an older save is the jobs up to it.</summary>
        public static void Finish(LifeState s, OwnedCar car, CarSpec spec, Kind kind, int stage)
        {
            if (car == null) return;
            stage = Clamp(stage);
            if (kind == Kind.Weight) { car.upWeight = CarTune.WeightCode(CarTune.WeightMask(car.upWeight) | CarTune.WeightMask(stage)); return; }
            if (kind == Kind.Seat)
            {
                int old = GetStage(car, kind);
                if (old > 0 && old != stage && s != null && spec != null)
                {
                    int got = PlanStep(s, car, spec, kind, old - 1, false).diyPrice / 2;
                    s.money += got;
                    s.calendarLog.Add(LifeRules.CarLine(s, car) + "the old " + StageNames[(int)kind][old].ToLowerInvariant() + " sold (" + MenuKit.Money(got) + ")");
                }
                SetStage(car, kind, stage);
                return;
            }
            SetStage(car, kind, Mathf.Max(GetStage(car, kind), stage));
            if (kind == Kind.Power) Settle(car, spec);
            if (kind == Kind.Brakes) car.brakeWear = 0f;   // (new pads come with every one of them)
        }

        public static bool IsStock(OwnedCar car) =>
            car != null && car.upPower == 0 && car.upWeight == 0 && car.upBrakes == 0 &&
            car.upSuspension == 0 && car.upTires == 0 && car.upSeat == 0;

        /// <summary>Total stages bought across all six categories, 0-24. The
        /// one-number "how built is this car" the garage list shows.</summary>
        public static int TotalStages(OwnedCar car) =>
            car == null ? 0 : Clamp(car.upPower) + CarTune.WeightCount(car.upWeight) + Clamp(car.upBrakes) +
                              Clamp(car.upSuspension) + Clamp(car.upTires) + Clamp(car.upSeat);

        // ---- pricing ------------------------------------------------------
        public const int PerHp = 55;
        /// <summary>Weight reduction is the CHEAP mod early — stage 1 is pulling
        /// the interior and a lighter battery, mostly labour. $45/kg made a Civic
        /// interior-strip cost ~$1.5k, which is absurd for 1999; $12/kg plus the
        /// steep per-stage premium below keeps stage 1 cheap and still makes
        /// stage 4 carbon panels properly expensive.</summary>
        const int PerKg = 12;
        const int BaseBrake = 220;   // S1 = pads + fluid
        const int BaseSusp = 200;    // S1 = lowering springs
        const int BaseTire = 250;    // S1 = a set of sport tyres
        /// <summary>S1 = a sport seat from a breaker. Priced like the handling
        /// hardware because it is bolted-on hardware: a flat base with the
        /// steep per-stage premium below, so a used sport seat is cheap and an
        /// FIA shell is properly dear.</summary>
        const int BaseSeat = 180;
        const float ShopMult = 1.6f;

        /// <summary>DIY skill requirement by category and target stage. Handling
        /// bolt-ons need less than an engine build; tyres are the easiest swap of
        /// the five.</summary>
        static readonly int[][] SkillReq =
        {
            new[] { 0, 25, 45, 65, 85 },   // power
            new[] { 0, 20, 35, 55, 75 },   // weight
            new[] { 0, 15, 30, 50, 70 },   // brakes
            new[] { 0, 20, 38, 58, 78 },   // suspension
            new[] { 0, 10, 22, 40, 60 },   // tires
            // A seat is four bolts and a slider. The FIA shell wants a bracket
            // fabricated, which is the only step that asks anything of you.
            new[] { 0,  8, 18, 30, 55 },   // seat
        };

        /// <summary>Car-class price multiplier — exotics cost more to work on.
        /// sqrt of price against a $15k reference, capped at 3.5x (at 5x, big
        /// jobs printed five-figure bills on $300k cars). Race cars take a
        /// further 1.5x: nothing on them is a catalogue part.</summary>
        public static float CarCostMult(CarSpec spec)
        {
            if (spec == null) return 1f;
            float price = spec.price > 0 ? spec.price : 15000f;
            float mult = Mathf.Clamp(Mathf.Sqrt(price / 15000f), 0.6f, 3.5f);
            return spec.IsRaceCar ? mult * 1.5f : mult;
        }

        /// <summary>
        /// The car multiplier DAMPED by how much labour the job actually is. A
        /// cheap consumable barely tracks car value in the real world — an NSX
        /// oil change is not 2.4x a Civic's — while an engine build tracks it
        /// fully. Without this, stage-1 brakes on an NSX quoted $6,336.
        /// </summary>
        public static float EffCostMult(CarSpec spec, int baseCost)
        {
            float full = CarCostMult(spec);
            float labour = Mathf.Clamp(0.45f + ((baseCost - 150f) / 450f) * 0.55f, 0.45f, 1f);
            return 1f + (full - 1f) * labour;
        }

        /// <summary>Exotics need more mechanical skill to touch. Race cars jump
        /// straight to +60 — you are not doing that in a driveway.</summary>
        public static int CarSkillBoost(CarSpec spec)
        {
            if (spec == null) return 0;
            if (spec.IsRaceCar) return 60;
            float price = spec.price > 0 ? spec.price : 15000f;
            return Mathf.Clamp(Mathf.FloorToInt((price - 15000f) / 8000f), 0, 25);
        }

        /// <summary>Days in the workshop for each seat: four bolts, or a bracket made for it.</summary>
        static readonly float[] SeatWork = { 0f, 0.5f, 1f, 2f, 3f };

        /// <summary>One quoted stage step: what it changes, what it costs both
        /// ways, how long it takes and what it needs of you.</summary>
        public struct Plan
        {
            public Kind kind;
            public int fromStage, toStage;
            /// <summary>Displayed before/after value in <see cref="unit"/>.</summary>
            public int fromVal, toVal;
            /// <summary>Positive magnitude of the change (hp gained, kg shed, % gained).</summary>
            public int delta;
            public string unit;          // "hp" / "kg" / "%"
            /// <summary>Peak torque before/after, Nm, on a POWER plan (0 on
            /// the others) - shown beside the horsepower (owner, 2026-09-26:
            /// "Torque should be displayed by HP when upgrading power").</summary>
            public int fromTqNm, toTqNm;
            public int diyPrice, shopPrice, days, skillReq;
            /// <summary>Days in the workshop, without the day the parts take to come (<see cref="WorkOrder"/>).</summary>
            public float work;
            public bool canDiy;
            public string stageName;
            /// <summary>What this stage changes about the car BESIDES the one
            /// number in <see cref="delta"/>, in words. Empty on most stages.
            /// It exists because the suspension ladder lowers the car, and a
            /// change to the car that no row on the shop screen mentions is a
            /// change the player finds out about by noticing it.</summary>
            public string sideEffect;
            public bool valid;
        }

        /// <summary>
        /// Quote the NEXT stage for a category. Returns an invalid plan when the
        /// car is already maxed — the caller shows "MAXED" rather than a price.
        /// </summary>
        public static Plan NextStagePlan(LifeState s, OwnedCar car, CarSpec spec, Kind kind)
        {
            if (s == null || car == null || spec == null || RaceCarRefuses(spec, kind) != null || kind == Kind.Power && TurboOffRefuses(s, car, spec) != null)
                return new Plan { kind = kind, valid = false };
            if (car.turboOff) spec = CarCatalog.As(spec, true);
            if (kind == Kind.Power && car.turbo && GetStage(car, kind) + 1 > KitTop(s, car)) return new Plan { kind = kind, valid = false };
            return PlanStep(s, car, spec, kind, GetStage(car, kind), car.turbo);
        }

        // ---- boost on an NA build (life151; CarTune, "boost and compression") ---------
        //
        // A kit goes on any NA engine now. On stages 1 and 2 (intake, cams) the NA parts come off, half of their price comes back
        // and the engine is on the turbo ladder as ever. On 3 and 4 the build stays in (OwnedCar.naUnder): it takes the kit, stops
        // at what its compression allows, and LOW-COMPRESSION PISTONS open the stages behind it.

        public const string CompHigh = "TOO MUCH COMPRESSION FOR MORE BOOST";

        /// <summary>The NA build under the car's kit; before there is one: the build a kit would sit on. 0 = none that matters.</summary>
        public static int NaUnder(OwnedCar car)
        {
            if (car == null) return 0;
            if (car.turbo) return car.naUnder;
            int na = GetStage(car, Kind.Power);
            return na >= CarTune.HighComp ? na : 0;
        }

        /// <summary>Low-compression pistons are in it, on their way, or on the order he is making.</summary>
        public static bool LowComp(LifeState s, OwnedCar car) =>
            car != null && (car.pistons > 0 || ModJob(s, car, Mod.LowPistons) != null || WorkOrder.Picked(car, PartShop.Find("pistons")) > 0);

        /// <summary>The highest stage of the turbo ladder this engine takes now.</summary>
        public static int KitTop(LifeState s, OwnedCar car) => NaUnder(car) >= CarTune.HighComp && !LowComp(s, car) ? 1 : MaxStage;

        /// <summary>The engine is committed to the turbo path with a kit that is paid for: what is under it stays or comes off.
        /// Returns what the parts that came off sold for.</summary>
        public static int StartKit(LifeState s, OwnedCar car, CarSpec spec)
        {
            if (car == null || car.turbo) return 0;
            if (spec == null || !spec.CanFitTurboKit) { car.turbo = true; return 0; }   // (a used turbo on a factory turbo: its ladder is the turbo one already)
            int na = GetStage(car, Kind.Power), got = 0;
            if (na >= CarTune.HighComp) car.naUnder = na;
            else
                for (int from = 0; from < na; from++) got += PlanStep(s, car, spec, Kind.Power, from, false).diyPrice / 2;
            SetStage(car, Kind.Power, 0);
            car.turbo = true;
            if (got > 0 && s != null)
            {
                s.money += got;
                s.calendarLog.Add(LifeRules.CarLine(s, car) + "the NA parts came off for the turbo and sold (" + MenuKit.Money(got) + ")");
            }
            return got;
        }

        /// <summary>What <see cref="StartKit"/> would pay for the NA parts that come off, 0 = they stay or there are none.</summary>
        public static int KitTradeIn(LifeState s, OwnedCar car, CarSpec spec)
        {
            int na = car == null || car.turbo ? 0 : GetStage(car, Kind.Power), got = 0;
            if (na < CarTune.HighComp) for (int from = 0; from < na; from++) got += PlanStep(s, car, spec, Kind.Power, from, false).diyPrice / 2;
            return got;
        }

        /// <summary>The turbo stages an NA build under a kit makes already count as fitted, once the pistons let the boost up:
        /// what is left to buy is what adds power.</summary>
        internal static void Settle(OwnedCar car, CarSpec spec)
        {
            if (car == null || spec == null || !car.turbo || car.naUnder < CarTune.HighComp || car.pistons == 0) return;
            int st = GetStage(car, Kind.Power);
            while (st >= 1 && st < MaxStage && spec.HpAtStage(st + 1, true) <= spec.CapHp(car.naUnder)) st++;
            SetStage(car, Kind.Power, st);
        }

        // ---- the two power paths ------------------------------------------------
        //
        // (CarTune, "two ladders".) An NA road car picks one with its first
        // power stage: the NA ladder (the POWER row) or a TURBO KIT (a row of
        // its own until one is chosen). The choice holds until the engine is
        // put back to stock (RevertEngine). A factory turbo car has only the
        // turbo ladder, under the POWER row, and names it that way - unless the
        // game has the figures of its engine without the turbo (EngineNatural,
        // 2026-12-30): then the NA ladder and the blower are open to it as well,
        // on the sheet CarSpec.WithoutTurbo. Whoever asks for a stage of them
        // hands that sheet over; the turbo is off (OwnedCar.turboOff) from the
        // day the first part is ON, and back with the engine back to stock.

        /// <summary>The turbo ladder on an NA engine.</summary>
        public static readonly string[] TurboKitStageNames =
            { "STOCK", "TURBO KIT", "BIGGER TURBO + INTERCOOLER", "RACE TURBO + FUEL", "BUILT ENGINE + BIG TURBO" };
        /// <summary>The turbo ladder on a factory turbo engine.</summary>
        public static readonly string[] FactoryTurboStageNames =
            { "STOCK", "ECU + BOOST", "BIGGER TURBO + INTERCOOLER", "RACE TURBO + FUEL", "BUILT ENGINE" };

        /// <summary>The ladder without boost of a rotary: it has neither cams nor heads, its ports are its cams.</summary>
        static readonly string[] RotaryStageNames = { "STOCK", "INTAKE + EXHAUST", "STREET PORT + ECU", "BRIDGE PORT", "BUILT ENGINE" };
        /// <summary>A sentence of the shop about an engine, in the words of this one: a rotary has rotors where the others have pistons.</summary>
        public static string PartWords(CarSpec spec, string s) =>
            s == null || spec == null || !spec.IsRotary ? s : s.Replace("PISTONS", "ROTORS").Replace("pistons", "rotors");

        /// <summary>The name of a power stage on this car's own path.</summary>
        public static string PowerStageName(CarSpec spec, bool turboKit, int stage)
        {
            stage = Mathf.Clamp(stage, 0, MaxStage);
            if (spec != null && spec.IsTurbo) return FactoryTurboStageNames[stage];
            if (spec != null && spec.TurboOff && stage == 1) return "TURBO OFF + NA MANIFOLDS";
            if (spec != null && spec.OnTurboPath(turboKit)) return TurboKitStageNames[stage];
            return spec != null && spec.IsRotary ? RotaryStageNames[stage] : StageNames[(int)Kind.Power][stage];
        }

        /// <summary>A stage's name, power on the car's own path.</summary>
        public static string StageName(OwnedCar car, CarSpec spec, Kind kind, int stage) =>
            kind == Kind.Power ? PowerStageName(spec, car != null && car.turbo, stage)
                               : StageNames[(int)kind][Mathf.Clamp(stage, 0, MaxStage)];

        /// <summary>Why the factory's turbo cannot come off now, for an NA stage or a blower; null = it can, or it is off, or there
        /// is none. <paramref name="spec"/>: the sheet without it.</summary>
        public static string TurboOffRefuses(LifeState s, OwnedCar car, CarSpec spec)
        {
            if (car == null || spec == null || !spec.TurboOff || car.turboOff) return null;
            if (GetStage(car, Kind.Power) > 0) return "TURBO BUILD INSTALLED";
            var job = s != null ? PendingFor(s, car, Kind.Power) : null;
            return job != null && !job.turboOff ? "TURBO STAGE BOOKED" : null;
        }

        /// <summary>Why this car cannot start the turbo path now, or null.</summary>
        public static string TurboKitRefuses(LifeState s, OwnedCar car, CarSpec spec)
        {
            if (car == null || spec == null) return "no car";
            if (spec.IsBuiltToTune) return AlreadyBuilt(spec);
            if (car.turboOff) return car.supercharged ? "BLOWER INSTALLED — NA BUILD" : "NA BUILD INSTALLED";
            if (spec.Factory.IsTurbo) return "ALREADY TURBOCHARGED";
            if (!spec.CanFitTurboKit) return "ALREADY SUPERCHARGED";
            if (car.turbo) return "TURBO INSTALLED";
            if (car.supercharged) return "BLOWER INSTALLED — NA BUILD";
            if (s != null && (PendingFor(s, car, Kind.Power) ?? ModJob(s, car, Mod.Supercharger)) != null) return "already booked";
            return null;
        }

        /// <summary>The quote for the first turbo stage on an NA car (the
        /// TURBO KIT row). Valid only while the path is still open.</summary>
        public static Plan TurboKitPlan(LifeState s, OwnedCar car, CarSpec spec)
        {
            if (s == null || TurboKitRefuses(s, car, spec) != null)
                return new Plan { kind = Kind.Power, valid = false };
            return PlanStep(s, car, spec, Kind.Power, 0, true);
        }

        /// <summary>Why the engine cannot be put back to stock now, or null.</summary>
        public static string RevertRefuses(LifeState s, OwnedCar car, CarSpec spec)
        {
            if (s == null || car == null || spec == null) return "no car";
            if (!spec.ThreeWays) return "one path only";
            if ((PendingFor(s, car, Kind.Power) ?? ModJob(s, car, Mod.Supercharger) ?? ModJob(s, car, Mod.LowPistons)) != null) return "power work booked";
            if (GetStage(car, Kind.Power) <= 0 && !car.turbo && !car.supercharged && !car.turboOff && car.pistons == 0) return "already stock";
            return null;
        }

        /// <summary>What reverting would pay back: half the DIY price of every
        /// power stage on the car's path, and half the blower's.</summary>
        public static int RevertRefund(LifeState s, OwnedCar car, CarSpec spec)
        {
            if (s == null || car == null || spec == null) return 0;
            spec = CarCatalog.As(spec, car.turboOff);
            int refund = 0, stage = GetStage(car, Kind.Power);
            for (int from = 0; from < stage; from++)
                refund += PlanStep(s, car, spec, Kind.Power, from, car.turbo).diyPrice / 2;
            if (car.supercharged)
            {
                // Quoted as if not fitted: OfferFor answers "FITTED" otherwise.
                car.supercharged = false;
                refund += OfferFor(s, car, spec, Mod.Supercharger).price / 2;
                car.supercharged = true;
            }
            if (car.turbo) for (int from = 0; from < car.naUnder; from++) refund += PlanStep(s, car, spec, Kind.Power, from, false).diyPrice / 2;
            if (car.pistons == 1) refund += OfferFor(s, car, spec, Mod.LowPistons).price / 2;   // (2: they cost him nothing)
            return refund;
        }

        /// <summary>
        /// Put the engine back to stock so the other path can be chosen: the
        /// power stages and the blower come off and sell for half of what they
        /// cost to fit yourself. A factory turbo that was off goes back on.
        /// Refused on a car with one path (a race car, a factory boost without
        /// figures for the others) and while power work is booked.
        /// </summary>
        public static string RevertEngine(LifeState s, OwnedCar car, CarSpec spec, out int refund)
        {
            string no = RevertRefuses(s, car, spec);
            refund = no == null ? RevertRefund(s, car, spec) : 0;
            if (no != null) return no;
            SetStage(car, Kind.Power, 0);
            car.supercharged = false;
            car.turbo = false;
            car.naUnder = car.pistons = 0;
            bool on = car.turboOff;
            car.turboOff = false;
            s.money += refund;
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + car.displayName +
                              " engine back to stock" + (on ? ", its turbo is on again" : "") + " (" + MenuKit.Money(refund) + " for the parts)");
            return null;
        }

        /// <summary>The quote for the step up from <paramref name="from"/> on a ladder, for the
        /// parts shop's look at ANY stage (a later one, one already fitted): price, days, skill
        /// and numbers. It says nothing about whether the car may have it now - that is
        /// <see cref="NextStagePlan"/> and <see cref="TurboKitPlan"/>, which <see cref="Order"/>
        /// asks. Invalid on a car this ladder is not for.</summary>
        public static Plan PlanFrom(LifeState s, OwnedCar car, CarSpec spec, Kind kind, int from, bool turboKit)
        {
            if (s == null || car == null || spec == null || from < 0 || RaceCarRefuses(spec, kind) != null)
                return new Plan { kind = kind, valid = false };
            return PlanStep(s, car, spec, kind, from, turboKit);
        }

        /// <summary>The quote for one step up a ladder from
        /// <paramref name="from"/>, with no question asked about whether the
        /// car may have it. <see cref="NextStagePlan"/> asks; the v16
        /// migration, which is pricing stages a race car should never have
        /// been sold, does not.</summary>
        static Plan PlanStep(LifeState s, OwnedCar car, CarSpec spec, Kind kind, int from, bool turboKit)
        {
            var p = new Plan { kind = kind, valid = false };
            int to = from + 1;
            if (to > MaxStage) return p;

            p.fromStage = from;
            p.toStage = to;
            p.stageName = kind == Kind.Power ? PowerStageName(spec, turboKit, to) : StageNames[(int)kind][to];

            int basePrice;
            switch (kind)
            {
                case Kind.Power:
                    p.fromVal = spec.HpAtStage(from, turboKit);
                    p.toVal = spec.HpAtStage(to, turboKit);
                    p.fromTqNm = spec.TorqueAtStage(from, turboKit);
                    p.toTqNm = spec.TorqueAtStage(to, turboKit);
                    p.delta = Mathf.Max(0, p.toVal - p.fromVal);
                    p.unit = "hp";
                    basePrice = p.delta * PerHp;
                    int under = turboKit ? NaUnder(car) : 0;
                    if (under > 0)
                    {
                        // (a kit on an NA build of high compression: the kit costs what a kit costs, a later stage what it adds to
                        // what the engine makes by then, with the low-compression pistons it needs)
                        var a = new CarTune.Stages { power = from, under = under };
                        var b = new CarTune.Stages { power = to, under = under };
                        p.fromVal = spec.HpOf(a, true); p.toVal = spec.HpOf(b, true);
                        p.fromTqNm = spec.TorqueOf(a, true); p.toTqNm = spec.TorqueOf(b, true);
                        p.delta = Mathf.Max(0, p.toVal - p.fromVal);
                        if (to > 1) basePrice = p.delta * PerHp;
                    }
                    // The top speed goes up with it, by the percentage the
                    // physics is then solved to reach (CarTune.TopSpeedMult) —
                    // so the row that sells the stage says what it is worth on
                    // a straight, in the unit the player reads.
                    bool blown = car.supercharged && !turboKit;
                    p.sideEffect = "top speed " + TopSpeedText(spec, from, blown, turboKit) + " -> " +
                                   TopSpeedText(spec, to, blown, turboKit) + (spec.TurboOff ? "" : " (+" +
                                   CarTune.TopSpeedGainPct(to, blown, spec.PathShare(turboKit)) + "% over stock)") +
                                   (spec.OnTurboPath(turboKit) ? "  ·  turbo lag grows with each stage" : "");
                    break;
                case Kind.Weight:
                    p.fromVal = CarTune.WeightAtStage(spec.kg, spec.minKg, from);
                    p.toVal = CarTune.WeightAtStage(spec.kg, spec.minKg, to);
                    p.delta = Mathf.Max(0, p.fromVal - p.toVal);
                    p.unit = "kg";
                    basePrice = p.delta * PerKg;
                    break;
                case Kind.Brakes:
                    p.fromVal = Mathf.RoundToInt((CarTune.BrakeStageMult(from) - 1f) * 100f);
                    p.toVal = Mathf.RoundToInt((CarTune.BrakeStageMult(to) - 1f) * 100f);
                    p.delta = Mathf.Max(0, p.toVal - p.fromVal);
                    p.unit = "%";
                    basePrice = BaseBrake;
                    break;
                case Kind.Suspension:
                    p.fromVal = Mathf.RoundToInt((CarTune.SuspStageMult(from) - 1f) * 100f);
                    p.toVal = Mathf.RoundToInt((CarTune.SuspStageMult(to) - 1f) * 100f);
                    p.delta = Mathf.Max(0, p.toVal - p.fromVal);
                    p.unit = "%";
                    basePrice = BaseSusp;
                    {
                        // The height is the part's decision until stage 3, so
                        // say what the part decides. From stage 3 it becomes
                        // the driver's, and the wording changes to match.
                        int mm = Mathf.RoundToInt(CarTune.RideDropAtStage(to) * 1000f);
                        p.sideEffect = to >= 3
                            ? "sits " + mm + " mm low, and the height is yours to set"
                            : "sits the car " + mm + " mm lower";
                    }
                    break;
                case Kind.Tires:
                    p.fromVal = Mathf.RoundToInt((CarTune.GripStageMult(from) - 1f) * 100f);
                    p.toVal = Mathf.RoundToInt((CarTune.GripStageMult(to) - 1f) * 100f);
                    p.delta = Mathf.Max(0, p.toVal - p.fromVal);
                    p.unit = "%";
                    basePrice = BaseTire;
                    break;
                default:
                    {
                        // Quoted in HUNDREDTHS OF A G held sideways, straight
                        // off the seat table the physics builds from — so the
                        // row says what the boxes will feel and cannot say
                        // anything else. The row renderer prints it as a g
                        // figure; the integer is only so the plan's delta and
                        // its before/after stay the ints they are everywhere.
                        var a = PizzaCargo.SeatAt(from);
                        var b = PizzaCargo.SeatAt(to);
                        p.fromVal = Mathf.RoundToInt(a.HoldsG * 100f);
                        p.toVal = Mathf.RoundToInt(b.HoldsG * 100f);
                        p.delta = Mathf.Max(0, p.toVal - p.fromVal);
                        p.unit = "cg";
                        basePrice = BaseSeat;
                        PizzaCargo.SeatBolsters(to, out float innerHalf, out float tall);
                        int gapMm = Mathf.RoundToInt((innerHalf - 0.205f) * 1000f);
                        int tallMm = Mathf.RoundToInt(tall * 1000f);
                        p.sideEffect = "bolsters " + tallMm + " mm tall, " +
                                       Mathf.Max(0, gapMm) + " mm off a pizza box";
                    }
                    break;
            }

            // Handling categories are hardware with a flat base, so they use the
            // labour-damped multiplier and a steep per-stage premium: stage 1 is
            // a consumable, stage 4 is race hardware. Power keeps the full car
            // multiplier (engine money really does scale with the car) and a
            // gentle premium, since its front-loaded gain curve already makes
            // late stages worse value per dollar. The seat is hardware and
            // prices like it.
            bool handling = kind == Kind.Brakes || kind == Kind.Suspension ||
                            kind == Kind.Tires || kind == Kind.Seat;
            float mult = handling ? EffCostMult(spec, basePrice) : CarCostMult(spec);
            float premiumPerStage = (kind == Kind.Weight || handling) ? 1.0f : 0.25f;
            float stagePremium = 1f + (to - 1) * premiumPerStage;

            p.diyPrice = Mathf.RoundToInt(basePrice * mult * stagePremium);
            p.shopPrice = Mathf.RoundToInt(p.diyPrice * ShopMult);
            p.work = kind == Kind.Seat ? SeatWork[to] : to;
            if (kind == Kind.Power && turboKit && to > 1 && p.delta == 0) p.work = 0f;   // (nothing to fit: the engine makes more already)
            p.days = 1 + Mathf.CeilToInt(p.work);  // stage 1 = 2 days ... stage 4 = 5
            p.skillReq = Mathf.Min(95, SkillReq[(int)kind][to] + CarSkillBoost(spec));
            p.canDiy = s.mechSkill >= p.skillReq;
            p.valid = true;
            return p;
        }

        /// <summary>DIY skill to fit stage <paramref name="stage"/> of a
        /// category on this car: the same number a shop order's plan carries.
        /// For a spare off the shelf that REPLACES worn hardware rather than
        /// stepping a car up (Spares), which has no plan of its own.</summary>
        public static int FitSkill(Kind kind, int stage, CarSpec spec) =>
            Mathf.Min(95, SkillReq[(int)kind][Mathf.Clamp(stage, 1, MaxStage)] + CarSkillBoost(spec));

        /// <summary>
        /// What one stage of a category costs to fit yourself on the $15k
        /// reference car the price multipliers are built around (a mult of
        /// 1.0). Power and weight are priced off a typical step (20 hp,
        /// 25 kg), because their real price is per hp / per kg of a car.
        /// Used to price a used part that is not going on any car yet
        /// (Junkyard.KeepPrice): a part's value is the part's.
        /// </summary>
        public static int RefDiyPrice(Kind kind, int stage)
        {
            stage = Mathf.Clamp(stage, 1, MaxStage);
            switch (kind)
            {
                case Kind.Power: return Mathf.RoundToInt(20 * PerHp * (1f + (stage - 1) * 0.25f));
                case Kind.Weight: return 25 * PerKg * stage;
                case Kind.Brakes: return BaseBrake * stage;
                case Kind.Suspension: return BaseSusp * stage;
                case Kind.Tires: return BaseTire * stage;
                default: return BaseSeat * stage;
            }
        }

        /// <summary>The job booked on a category; when more was added to it since (WorkOrder), the one that goes furthest.</summary>
        public static PendingPart PendingFor(LifeState s, OwnedCar car, Kind kind)
        {
            if (s == null || car == null) return null;
            string key = UpgradeKindKey(kind);
            PendingPart best = null;
            foreach (var p in s.pendingParts)
                if (p != null && p.carId == car.id && p.upgradeKind == key && (best == null || p.upgradeStage > best.upgradeStage)) best = p;
            return best;
        }

        /// <summary>A one-off part a shop is fitting (WorkOrder): the same field, "mod:" and its name.</summary>
        public static string ModKey(Mod mod) => "mod:" + mod;
        public static Mod? ModOf(PendingPart p)
        {
            if (p == null || p.upgradeKind == null || !p.upgradeKind.StartsWith("mod:", System.StringComparison.Ordinal)) return null;
            foreach (var m in AllMods) if (p.upgradeKind == ModKey(m)) return m;
            foreach (var m in Jobs) if (p.upgradeKind == ModKey(m)) return m;
            return null;
        }
        public static PendingPart ModJob(LifeState s, OwnedCar car, Mod mod)
        {
            if (s == null || car == null) return null;
            var job = s.pendingParts.Find(p => p != null && p.carId == car.id && ModOf(p) == mod);
            if (job != null || WeightJob(mod) < 0) return job;
            var old = PendingFor(s, car, Kind.Weight);   // (booked in an older save as a stage: the jobs up to it)
            return old != null && old.upgradeStage > WeightJob(mod) ? old : null;
        }

        /// <summary>The key of a part that is bought used, for its job: a weight part is one of the four jobs, not a stage.</summary>
        public static string JobKey(string kindKey, int stage) =>
            kindKey == UpgradeKindKey(Kind.Weight) && stage >= 1 && stage <= CarTune.WeightJobs ? ModKey(Mod.StripInterior + stage - 1) : kindKey;

        /// <summary>The quote for a used part (the yard, the shelf): the next stage of its category; a weight part is its own job,
        /// the wheels off a street car or the carbon off a race car, whatever else was done.</summary>
        public static Plan UsedPlan(LifeState s, OwnedCar car, CarSpec spec, Kind kind, int maxStage)
        {
            if (kind != Kind.Weight) return NextStagePlan(s, car, spec, kind);
            var p = new Plan { kind = kind, valid = false };
            if (s == null || car == null || spec == null || RaceCarRefuses(spec, kind) != null) return p;
            var mod = maxStage <= 2 ? Mod.TrackWheels : Mod.CarbonPanels;
            int job = WeightJob(mod);
            if (Bought(car, mod)) return p;
            var o = OfferFor(s, car, spec, mod);
            p.fromStage = job; p.toStage = job + 1; p.stageName = o.name; p.unit = "kg";
            int mask = CarTune.WeightMask(car.upWeight);
            p.fromVal = CarTune.WeightAtStage(spec.kg, spec.minKg, car.upWeight);
            p.toVal = CarTune.WeightAtStage(spec.kg, spec.minKg, CarTune.WeightCode(mask | 1 << job));
            p.delta = p.fromVal - p.toVal;
            p.diyPrice = o.price; p.shopPrice = o.price + o.labor;
            p.work = WorkOrder.ModDays(mod); p.days = 1 + Mathf.CeilToInt(p.work);
            p.skillReq = o.skillReq; p.canDiy = o.canDiy; p.valid = true;
            return p;
        }

        /// <summary>Save-format key for a category. A string rather than the enum
        /// int because a reordered enum would silently re-point every queued job
        /// in every existing save.</summary>
        public static string UpgradeKindKey(Kind kind) => KindLabels[(int)kind].ToLowerInvariant();

        public static Kind KindFromKey(string key)
        {
            for (int i = 0; i < KindLabels.Length; i++)
                if (KindLabels[i].ToLowerInvariant() == key) return (Kind)i;
            return Kind.Power;
        }

        /// <summary>
        /// Buy a stage. Queues into the same pendingParts list the fault repairs
        /// use, so a build costs real days that the player passes by sleeping —
        /// and so a car in the middle of a build is visibly in the shop.
        /// Returns null on success, or the reason it was refused.
        /// </summary>
        /// <param name="turboKit">Start the TURBO path with this order (the
        /// TURBO KIT row): Power only, and only while the path is open.</param>
        public static string Order(LifeState s, OwnedCar car, CarSpec spec, Kind kind, bool useShop,
                                   bool turboKit = false)
        {
            if (car == null || spec == null) return "no car";
            if (kind == Kind.Tires && car.noWheels) return "no wheels on it";
            string race = RaceCarRefuses(spec, kind);
            if (race != null) return race;
            if (turboKit && kind != Kind.Power) return "a turbo kit is a power part";
            if (turboKit)
            {
                string no = TurboKitRefuses(s, car, spec);
                if (no != null) return no;
            }
            if (car.turboOff) spec = CarCatalog.As(spec, true);
            if (kind == Kind.Power && !turboKit)
            {
                string no = TurboOffRefuses(s, car, spec);
                if (no != null) return no;
            }
            var plan = turboKit ? TurboKitPlan(s, car, spec) : NextStagePlan(s, car, spec, kind);
            if (!plan.valid) return "already maxed";
            if (PendingFor(s, car, kind) != null) return "already booked";
            if (!useShop && !plan.canDiy) return "needs skill " + plan.skillReq;
            // A car is in one place: the shop cannot build a car that is at
            // the dealership, and you cannot build one that is not at home.
            string elsewhere = CarWhere.RefuseWork(s, car,
                useShop ? CarWhere.VenueMechanic : CarWhere.VenueDiy, counter: false);
            if (elsewhere != null) return elsewhere;

            int price = useShop ? plan.shopPrice : plan.diyPrice;
            if (s.money < price) return "need " + MenuKit.Money(price);

            s.money -= price;
            if (!useShop)
                s.mechSkill = Mathf.Min(100f, s.mechSkill +
                                        FaultCatalog.DiySkillGain(s.mechSkill, plan.skillReq));

            // The path is chosen when the kit is PAID FOR, not when it is
            // fitted: the car is committed to it from here, and the stage
            // arrives with the job. (A turbo path at stage 0 is the stock
            // engine exactly - see CarTune.TurboOffBoost.)
            if (turboKit) StartKit(s, car, spec);

            // (on a car that is being worked on already it is one more job: WorkOrder)
            int days = WorkOrder.Days(s, car, useShop ? CarWhere.VenueMechanic : CarWhere.VenueDiy, new System.Collections.Generic.List<float> { plan.work }, null);
            s.pendingParts.Add(new PendingPart
            {
                carId = car.id,
                faultId = "",
                label = (kind == Kind.Power ? plan.stageName : KindLabels[(int)kind] + " STAGE " + plan.toStage),
                stat = "engine",
                add = 0,
                readyDay = s.day + days,
                venue = useShop ? 1 : 0,
                upgradeKind = UpgradeKindKey(kind),
                upgradeStage = plan.toStage,
                turboOff = kind == Kind.Power && spec.TurboOff,
            });
            s.calendarLog.Add(LifeRules.CarLine(s, car) + "booked " + KindLabels[(int)kind] +
                              " stage " + plan.toStage + " (" + MenuKit.Money(price) + ", " +
                              days + "d)");
            // A shop build keeps the car for as long as it takes: it is on
            // their ramp, not on your drive. Doing it yourself does not.
            if (useShop) LifeRules.DropOff(s, car, CarWhere.VenueMechanic);
            return null;
        }

        // ---- one-off mods ---------------------------------------------------
        /// <summary>
        /// The two bolt-ons that are not a ladder. Ported from RG2's PARTS_SHOP
        /// rows of the same names; prices and skill gates are its numbers.
        ///
        /// The supercharger is offered on NATURALLY ASPIRATED cars only. RG2's
        /// modular port allows it on anything because CatalogCar never grew the
        /// per-car `canSC` flag, but its own documentation is explicit that the
        /// monolith excluded turbo cars — they already have forced induction —
        /// and `asp` is right there in the baked spec, so the gate costs nothing
        /// to honour. It is also what keeps the blower whine on cars that should
        /// have one.
        /// </summary>
        /// <summary>
        /// Append-only. The ordinal is not persisted — OwnedCar holds one bool
        /// per mod — but it IS the row order on the parts page, and the six
        /// after the original two are the ADJUSTABLE parts: none of them changes
        /// the car on its own, each unlocks a group of sliders on the advanced-
        /// tuning screen. That is the point. Buying a coilover and being handed
        /// a car that drives itself differently is an upgrade; buying one and
        /// being handed a spring rate to choose is tuning.
        /// </summary>
        public enum Mod
        {
            WeldedDiff = 0, Supercharger = 1,
            SwayBars = 2, SteeringRack = 3, AeroKit = 4,
            FinalDrive = 5, LimitedSlip = 6, GearSet = 7,
            // life151 (owner, slides 6 and 9): the four weight jobs, each on or off, in the order of CarTune's bits, and the pistons
            // that let an NA engine take the full boost. Each takes its days, also under his own hands (Jobs, below).
            StripInterior = 8, TrackWheels = 9, LightParts = 10, CarbonPanels = 11, LowPistons = 12,
        }

        /// <summary>Which of the four weight jobs it is (0 to 3), -1 = none of them.</summary>
        public static int WeightJob(Mod m) => m >= Mod.StripInterior && m <= Mod.CarbonPanels ? m - Mod.StripInterior : -1;

        /// <summary>Whether the car HAS the part: bought, or (the LSD) fitted
        /// at the factory - see <see cref="FactoryFitted"/>.</summary>
        public static bool HasMod(OwnedCar car, Mod mod) =>
            Bought(car, mod) || FactoryFitted(car, mod);

        /// <summary>TO SPEC (2026-10-07): a car whose sheet shows a limited-slip
        /// diff on its driven axle left the factory with it (CarSpec.
        /// HasFactoryLsd). It works at its factory figures but opens NO slider
        /// on a road car ("Factory parts are not tuneable", the owner,
        /// 2026-10-07): the shop sells the adjustable plate pack in its place
        /// (OfferFor), and only that BOUGHT part opens the diff rows. A weld
        /// replaces it (the same hole in the car), and it is never refunded
        /// as a part, because nobody paid for it.</summary>
        public static bool FactoryFitted(OwnedCar car, Mod mod)
        {
            if (car == null || mod != Mod.LimitedSlip || car.welded) return false;
            var spec = CarCatalog.Get(car);
            return spec != null && spec.HasFactoryLsd;
        }

        /// <summary>Only what the player PAID for (the save's own flags).</summary>
        public static bool Bought(OwnedCar car, Mod mod)
        {
            if (car == null) return false;
            switch (mod)
            {
                case Mod.WeldedDiff: return car.welded;
                case Mod.Supercharger: return car.supercharged;
                case Mod.SwayBars: return car.swayBars;
                case Mod.SteeringRack: return car.steeringRack;
                case Mod.AeroKit: return car.aeroKit;
                case Mod.FinalDrive: return car.finalDriveSet;
                case Mod.LimitedSlip: return car.lsd;
                case Mod.GearSet: return car.gearSet;
                case Mod.StripInterior: case Mod.TrackWheels: case Mod.LightParts: case Mod.CarbonPanels:
                    return (CarTune.WeightMask(car.upWeight) & 1 << WeightJob(mod)) != 0;
                case Mod.LowPistons: return car.pistons > 0;
                // Explicit, so appending a ninth mod is a visible error rather
                // than a second row silently selling the gear set's bool.
                default:
                    Debug.LogError("Upgrades.HasMod: unhandled mod " + mod);
                    return false;
            }
        }

        /// <summary>Internal rather than private for one caller: the debug
        /// bench (<see cref="DebugCarOps"/>) fits and REMOVES parts without the
        /// wallet, and nothing in the shop ever takes one off again.</summary>
        internal static void SetMod(OwnedCar car, Mod mod, bool on)
        {
            if (car == null) return;
            switch (mod)
            {
                case Mod.WeldedDiff: car.welded = on; break;
                case Mod.Supercharger: car.supercharged = on; break;
                case Mod.SwayBars: car.swayBars = on; break;
                case Mod.SteeringRack: car.steeringRack = on; break;
                case Mod.AeroKit: car.aeroKit = on; break;
                case Mod.FinalDrive: car.finalDriveSet = on; break;
                case Mod.LimitedSlip: car.lsd = on; break;
                case Mod.GearSet: car.gearSet = on; break;
                case Mod.StripInterior: case Mod.TrackWheels: case Mod.LightParts: case Mod.CarbonPanels:
                {
                    int bit = 1 << WeightJob(mod), mask = CarTune.WeightMask(car.upWeight);
                    car.upWeight = CarTune.WeightCode(on ? mask | bit : mask & ~bit);
                    break;
                }
                case Mod.LowPistons:
                    car.pistons = !on ? 0 : car.pistons > 0 ? car.pistons : 1;
                    if (on) Settle(car, CarCatalog.Get(car));
                    break;
                default: Debug.LogError("Upgrades.SetMod: unhandled mod " + mod); break;
            }
        }

        /// <summary>The parts that are work, not only a purchase: days also under his own hands (life151).</summary>
        public static readonly Mod[] Jobs = { Mod.StripInterior, Mod.TrackWheels, Mod.LightParts, Mod.CarbonPanels, Mod.LowPistons };
        public static bool IsJob(Mod m) => m >= Mod.StripInterior;

        /// <summary>The bolt-ons that go on the same day, for the bench and the checks to iterate.</summary>
        public static readonly Mod[] AllMods =
        {
            Mod.WeldedDiff, Mod.Supercharger, Mod.SwayBars, Mod.SteeringRack,
            Mod.AeroKit, Mod.FinalDrive, Mod.LimitedSlip, Mod.GearSet,
        };

        public struct ModOffer
        {
            public Mod mod;
            public string name, effect, blockedReason;
            public int price, skillReq;
            /// <summary>What the shop takes for its hands, on top of the price.</summary>
            public int labor;
            public bool owned, canDiy, available;
        }

        /// <summary>
        /// Both mods are same-day garage work, skill-gated, with no shop
        /// alternative. RG2 routes the supercharger through a mechanic over one
        /// day, which here would mean teaching PendingPart a third job type for
        /// a one-off purchase nobody waits on twice. The skill 85 gate is what
        /// actually paces the blower, and that survives intact.
        /// </summary>

        /// <summary>Name, effect line, base price and base skill for each mod.
        /// The cheap ones price off <see cref="EffCostMult"/> (a bar is mostly
        /// labour and barely tracks car value); the rest off
        /// <see cref="CarCostMult"/>, because a gear set for an exotic really
        /// does cost what an exotic costs.</summary>
        static void ModSpec(Mod mod, out string name, out string effect,
                            out int baseCost, out int baseSkill, out bool cheapMult)
        {
            switch (mod)
            {
                case Mod.WeldedDiff:
                    name = "WELD DIFF"; effect = "both driven wheels break away together";
                    baseCost = 150; baseSkill = 35; cheapMult = true; return;
                case Mod.Supercharger:
                    name = "SUPERCHARGER"; effect = "+30% torque, tapering to +15% at redline";
                    baseCost = 3000; baseSkill = 85; cheapMult = false; return;
                case Mod.SwayBars:
                    name = "ADJUSTABLE SWAY BARS"; effect = "unlocks roll stiffness, front and rear";
                    baseCost = 400; baseSkill = 30; cheapMult = true; return;
                case Mod.SteeringRack:
                    name = "QUICK STEERING RACK"; effect = "unlocks lock, rate and self-centring";
                    baseCost = 700; baseSkill = 55; cheapMult = false; return;
                case Mod.AeroKit:
                    name = "ADJUSTABLE AERO"; effect = "unlocks downforce level and balance";
                    baseCost = 800; baseSkill = 40; cheapMult = false; return;
                case Mod.FinalDrive:
                    name = "FINAL DRIVE SET"; effect = "unlocks the final drive ratio";
                    baseCost = 900; baseSkill = 65; cheapMult = false; return;
                case Mod.LimitedSlip:
                    name = "LIMITED-SLIP DIFF"; effect = "unlocks accel, decel and preload lock";
                    baseCost = 1400; baseSkill = 70; cheapMult = false; return;
                case Mod.GearSet:
                    name = "CLOSE-RATIO GEAR SET"; effect = "unlocks every individual ratio";
                    baseCost = 2600; baseSkill = 80; cheapMult = false; return;
                case Mod.StripInterior:
                    name = "STRIP THE INTERIOR"; effect = "carpets, trim and sound deadening out";
                    baseCost = 0; baseSkill = 0; cheapMult = false; return;
                case Mod.TrackWheels:
                    name = "TRACK WHEELS"; effect = "same look, cast in magnesium";
                    baseCost = 900; baseSkill = 5; cheapMult = false; return;
                case Mod.LightParts:
                    name = "LIGHT PARTS"; effect = "small battery, thin glass, light brackets";
                    baseCost = 0; baseSkill = 40; cheapMult = false; return;   // (by what it takes off this car: OfferFor)
                case Mod.CarbonPanels:
                    name = "CARBON PANELS"; effect = "hood, trunk lid and fenders in carbon";
                    baseCost = 0; baseSkill = 75; cheapMult = false; return;
                case Mod.LowPistons:
                    name = "LOW-COMPRESSION PISTONS"; effect = "the engine takes the full boost";
                    baseCost = 1300; baseSkill = 85; cheapMult = false; return;
                default:
                    Debug.LogError("Upgrades.ModSpec: unhandled mod " + mod);
                    name = "?"; effect = ""; baseCost = 0; baseSkill = 99;
                    cheapMult = true; return;
            }
        }

        /// <summary>Just the display name, for a padlock that has to say what
        /// would open it without pricing the part.</summary>
        public static void ModName(Mod mod, out string name) =>
            ModSpec(mod, out name, out _, out _, out _, out _);

        /// <summary>
        /// Whether ADJUSTABLE AERO can go on this car at all: race cars only,
        /// 23 of the catalog's 317 (prototypes, GT1, JGTC — everything whose
        /// name carries "Race Car").
        ///
        /// A wing whose angle you can dial in is a racing part. In 1999 a road
        /// car did not have one and the aftermarket did not sell one that did
        /// anything: a bolt-on spoiler is styling, and calling it two sliders
        /// of downforce made every hatchback in the game a candidate for 35%
        /// of its weight in aero. Same shape as the supercharger gate above —
        /// a fact about the car, checked before the wallet.
        ///
        /// Deliberately a FUNCTION rather than a check written out twice: the
        /// parts shop refuses to sell it here and
        /// <see cref="CarSetupGate.BlockedReason"/> has to say the same thing
        /// on the tuning row, and a padlock reading "NEEDS ADJUSTABLE AERO"
        /// beside a shop that will never sell one is the worst of both.
        /// </summary>
        public static bool AeroKitAllowed(CarSpec spec) => spec != null && spec.IsRaceCar;

        /// <summary>
        /// Why this CAR can never take this mod, whoever is paying — or null
        /// when it can. The two facts-about-the-car gates, pulled out of
        /// <see cref="OfferFor"/> so the debug bench asks the same question in
        /// the same words: "any modification available to the car" has to mean
        /// what the parts shop means by it, and a second copy of these two
        /// tests is a bench that bolts a wing to a hatchback the shop refuses.
        /// </summary>
        public static string CarRefuses(CarSpec spec, Mod mod)
        {
            // First: a BUILT car (race, rally, touring - CarSpec.IsBuiltToTune)
            // takes nothing. Its tuning rows all open without these parts
            // (CarSetupGate), and the owner, 2026-10-07: race and rally cars
            // "can't receive different parts" - the weld and the blower too.
            if (spec != null && spec.IsBuiltToTune) return AlreadyBuilt(spec);
            if (mod == Mod.AeroKit && !AeroKitAllowed(spec)) return "RACE CARS ONLY";
            if (mod == Mod.LowPistons && spec != null && !spec.CanFitTurboKit) return "MADE FOR BOOST ALREADY";
            // (a factory turbo with its turbo off, and nobody sells a blower for it: no boost, no pistons for boost)
            if ((mod == Mod.LowPistons || mod == Mod.Supercharger) && spec != null && spec.noBlower != null) return "NO BLOWER IS SOLD FOR IT";
            if (mod == Mod.Supercharger && spec != null && spec.IsForcedInduction)
                return spec.IsTurbo ? "ALREADY TURBOCHARGED" : "ALREADY SUPERCHARGED";
            return null;
        }

        /// <summary>Name and effect line for a mod, without pricing it.</summary>
        public static void ModText(Mod mod, out string name, out string effect) =>
            ModSpec(mod, out name, out effect, out _, out _, out _);

        public static ModOffer OfferFor(LifeState s, OwnedCar car, CarSpec spec, Mod mod)
        {
            var o = new ModOffer { mod = mod };
            ModSpec(mod, out o.name, out o.effect, out int baseCost, out int baseSkill,
                    out bool cheapMult);

            o.price = Mathf.RoundToInt(baseCost * (cheapMult ? EffCostMult(spec, baseCost)
                                                             : CarCostMult(spec)));
            o.skillReq = Mathf.Min(95, baseSkill + CarSkillBoost(spec));
            o.labor = Mathf.RoundToInt(o.price * WorkOrder.ShopLabor);
            // The weight jobs cost by what a quarter of the car's spare weight always cost (PerKg): stripping is work and no
            // parts, light parts and panels are the old ladder's third and fourth stage.
            float step = spec == null ? 0f : 0.25f * Mathf.Max(0, spec.kg - spec.minKg) * PerKg * CarCostMult(spec);
            if (mod == Mod.StripInterior) { o.skillReq = 0; o.labor = Mathf.RoundToInt(0.6f * step); }
            else if (mod == Mod.TrackWheels) { o.price = baseCost; o.labor = 60; }   // (one price for one wheel, whatever the car is worth; four tires over and balanced)
            else if (mod == Mod.LightParts || mod == Mod.CarbonPanels)
            {
                o.price = Mathf.RoundToInt((mod == Mod.LightParts ? 3f : 4f) * step);
                o.labor = Mathf.RoundToInt(o.price * WorkOrder.ShopLabor);
            }
            o.canDiy = s != null && s.mechSkill >= o.skillReq;
            // BOUGHT, not HasMod: a factory LSD is fitted and working, but it
            // opens no slider on a road car (CarSetupGate), so the shop sells
            // the adjustable plate pack that replaces it.
            o.owned = Bought(car, mod);

            if (o.owned) { o.blockedReason = "INSTALLED"; return o; }
            if (FactoryFitted(car, mod)) o.effect = "factory LSD installed; this one adjusts";
            string never = CarRefuses(spec, mod);
            if (never != null) { o.blockedReason = never; return o; }
            // The blower is an NA part: a turbo build has its boost already.
            if (mod == Mod.Supercharger && car != null && car.turbo)
            { o.blockedReason = "TURBO INSTALLED"; return o; }
            string turbo = mod == Mod.Supercharger ? TurboOffRefuses(s, car, spec) : null;
            if (turbo != null) { o.blockedReason = turbo; return o; }
            if (ModJob(s, car, mod) != null) { o.blockedReason = "BOOKED"; return o; }
            if (mod == Mod.TrackWheels && car != null && car.noWheels) { o.blockedReason = "NO WHEELS ON THE CAR"; return o; }
            if (mod == Mod.LowPistons && car != null)
            {
                bool Picked(string key) => WorkOrder.Picked(car, PartShop.Find(key)) > 0;
                var na = PartShop.Find("engine_na");
                bool high = NaUnder(car) >= CarTune.HighComp || !car.turbo && (WorkOrder.Picked(car, na) >= CarTune.HighComp || (PendingFor(s, car, Kind.Power)?.upgradeStage ?? 0) >= CarTune.HighComp);
                bool boost = car.turbo || car.supercharged || ModJob(s, car, Mod.Supercharger) != null || Picked("supercharger") || Picked("turbo_kit");
                if (!high) { o.blockedReason = "THIS ENGINE TAKES FULL BOOST AS IT IS"; return o; }
                if (!boost) { o.blockedReason = "ONLY WITH A TURBO OR A BLOWER"; return o; }
            }
            // A weld and a plate pack are the same hole in the car. Whichever
            // went in first blocks the other, and says which.
            if (mod == Mod.LimitedSlip && car != null && (car.welded || ModJob(s, car, Mod.WeldedDiff) != null))
            { o.blockedReason = car.welded ? "DIFF IS WELDED" : "A WELD IS BOOKED"; return o; }
            if (mod == Mod.WeldedDiff && car != null && (car.lsd || ModJob(s, car, Mod.LimitedSlip) != null))
            { o.blockedReason = car.lsd ? "LSD INSTALLED" : "AN LSD IS BOOKED"; return o; }
            o.available = true;
            return o;
        }

        /// <summary>Buy a mod. The welded diff is a garage job and lands the same
        /// day; the blower goes to a shop and takes one.</summary>
        public static string OrderMod(LifeState s, OwnedCar car, CarSpec spec, Mod mod)
        {
            // OfferFor tolerates a null car — HasMod returns false and both
            // exclusion checks guard — so it would happily report a null car's
            // weld as available and this would then null-ref on the fitting.
            // Order has the same guard for the same reason.
            if (s == null || car == null) return "no car";
            if (car.turboOff) spec = CarCatalog.As(spec, true);
            var o = OfferFor(s, car, spec, mod);
            if (!o.available) return o.blockedReason ?? "unavailable";
            if (IsJob(mod)) return "a job of days: put it on a work order";
            if (!o.canDiy) return "needs skill " + o.skillReq;
            // Garage work, on a car that has to be IN the garage.
            string elsewhere = CarWhere.RefuseWork(s, car, CarWhere.VenueDiy);
            if (elsewhere != null) return elsewhere;
            if (s.money < o.price) return "need " + MenuKit.Money(o.price);

            s.money -= o.price;
            s.mechSkill = Mathf.Min(100f, s.mechSkill +
                                    FaultCatalog.DiySkillGain(s.mechSkill, o.skillReq));
            SetMod(car, mod, true);
            if (mod == Mod.Supercharger && spec != null && spec.TurboOff) car.turboOff = true;   // (it goes where the turbo was)
            s.calendarLog.Add(LifeRules.CarLine(s, car) + "installed " + o.name + " (" +
                              MenuKit.Money(o.price) + ")");
            return null;
        }

        // ---- the car as it actually performs --------------------------------
        /// <summary>This car's stages in the form the race scene consumes.</summary>
        public static CarTune.Stages StagesOf(OwnedCar car) => new CarTune.Stages
        {
            power = GetStage(car, Kind.Power),
            weight = car != null ? car.upWeight : 0,   // (the number as the save has it: CarTune.WeightMask)
            under = car != null && car.turbo ? car.naUnder : 0,
            limit = car != null && car.pistons == 0,
            brakes = GetStage(car, Kind.Brakes),
            suspension = GetStage(car, Kind.Suspension),
            tires = GetStage(car, Kind.Tires),
            seat = GetStage(car, Kind.Seat),
        };

        /// <summary>A torque in the player's units: lb-ft beside MPH, Nm
        /// beside km/h - the pair every spec sheet of the era printed.</summary>
        public static int TorqueIn(int nm) => SpeedUnits.Mph ? Mathf.RoundToInt(nm * 0.73756f) : nm;
        public static string TorqueUnit => SpeedUnits.Mph ? "lb-ft" : "Nm";
        public static string TorqueText(int nm) => TorqueIn(nm) + " " + TorqueUnit;

        /// <summary>A weight in the player's units: pounds beside MPH and lb-ft, kilograms beside km/h and Nm.</summary>
        public static int WeightIn(int kg) => SpeedUnits.Mph ? Mathf.RoundToInt(kg * 2.20462f) : kg;
        public static string WeightUnit => SpeedUnits.Mph ? "lb" : "kg";
        public static string WeightText(int kg) => WeightIn(kg).ToString("N0") + " " + WeightUnit;
        /// <summary>Horsepower per ton of 2,000 lb beside pounds, per tonne beside kilograms.</summary>
        public static int PowerToWeightIn(int hp, int kg) => kg > 0 ? Mathf.RoundToInt(hp * 1000f / kg * (SpeedUnits.Mph ? 0.907185f : 1f)) : 0;
        public static string PowerToWeightUnit => SpeedUnits.Mph ? "hp / ton" : "hp / tonne";

        /// <summary>A blower of ours is on it and working (a turbo kit, a factory boost and a car built to race have none).</summary>
        public static bool Blown(OwnedCar car, CarSpec spec) => car != null && spec != null && car.supercharged && !car.turbo && Own(car, spec).CanFitTurboKit;

        /// <summary>The sheet of this car with the engine it has now, whichever of its two the caller holds.</summary>
        static CarSpec Own(OwnedCar car, CarSpec spec) => car == null ? spec : CarCatalog.As(spec, car.turboOff);

        /// <summary>Peak torque as built, Nm, the blower's share in it.</summary>
        public static int EffectiveTorqueNm(OwnedCar car, CarSpec spec) =>
            spec == null ? 0
            : spec.IsBuiltToTune ? spec.peakTorqueNm
            : Blown(car, spec) ? Mathf.RoundToInt(Own(car, spec).TorqueAtStage(GetStage(car, Kind.Power), false) * EnginePaths.BlowerGain(Own(car, spec), Own(car, spec).BlowCap(StagesOf(car))).y)
            : Own(car, spec).TorqueOf(StagesOf(car), car != null && car.turbo);

        /// <summary>Crank HP as built — what the SPECS screen should show
        /// instead of the factory figure once anything is bolted on. A race
        /// car's stock figure IS its built one. A blower counts (until PC149
        /// it did not: the pages and the events' limit read the engine under
        /// it); <paramref name="blower"/> false = the figure without it.</summary>
        public static int EffectiveHp(OwnedCar car, CarSpec spec, bool blower = true) =>
            spec == null ? 0
            : spec.IsBuiltToTune ? spec.hp
            : blower && Blown(car, spec) ? Mathf.RoundToInt(Own(car, spec).HpAtStage(GetStage(car, Kind.Power), false) * EnginePaths.BlowerGain(Own(car, spec), Own(car, spec).BlowCap(StagesOf(car))).x)
            : Own(car, spec).HpOf(StagesOf(car), car != null && car.turbo);

        public static int EffectiveKg(OwnedCar car, CarSpec spec) =>
            spec == null ? 0
            : CarTune.MassAt(spec.kg, spec.minKg, spec.IsBuiltToTune, StagesOf(car)) + (car != null ? WheelSize.KgOn(car.wheelKey, spec) : 0);

        /// <summary>This car's top speed AS BUILT, m/s: the stock GT4 figure
        /// times its power build's percentage. The physics is solved to reach
        /// exactly this on the car's own gearing (CarController.DeriveDrag).
        /// </summary>
        public static float EffectiveTopSpeedMps(OwnedCar car, CarSpec spec) =>
            spec == null ? 0f
            : Own(car, spec).TopSpeedOf(StagesOf(car), car != null && car.supercharged, car != null && car.turbo);

        /// <summary>The build's top speed over stock, whole percent.</summary>
        public static int EffectiveTopSpeedPct(OwnedCar car, CarSpec spec) =>
            spec == null || spec.IsBuiltToTune ? 0
            : car != null && (car.turboOff || car.turbo && car.naUnder > 0) && spec.Factory.topSpeedMps > 1f ? Mathf.RoundToInt((EffectiveTopSpeedMps(car, spec) / spec.Factory.topSpeedMps - 1f) * 100f)
            : CarTune.TopSpeedGainPct(GetStage(car, Kind.Power),
                                      car != null && car.supercharged && !car.turbo,
                                      spec.PathShare(car != null && car.turbo));

        /// <summary>A top speed in the player's unit, rounded, for a shop row.</summary>
        static string TopSpeedText(CarSpec spec, int powerStage, bool blower, bool turboKit) =>
            Mathf.RoundToInt(SpeedUnits.FromKmh(spec.BuildTopSpeedMps(powerStage, blower, turboKit) * 3.6f)) +
            SpeedUnits.Suffix;

        // ---- race cars ----------------------------------------------------
        //
        // The owner, 2026-09-21: "Race cars are assumed to already be maxed
        // out by default so they don't get upgrades, but they should also be
        // close to the upper limit of speed, handling, etc." The physics half
        // is CarTune.HandlingOf / BoughtOf; this is the shop half, and it is
        // one sentence on every row that would otherwise have sold something.

        public const string RaceCarBuilt = "RACE CAR — ALREADY BUILT";
        public const string RallyCarBuilt = "RALLY CAR — ALREADY BUILT";
        /// <summary>The rest of CarSpec.IsBuiltToTune: touring cars, the JGTC
        /// GT-R, the 155 TI, the Escudo dirt car.</summary>
        public const string RaceSpecBuilt = "RACE-SPEC — ALREADY BUILT";

        /// <summary>Why a BUILT car (CarSpec.IsBuiltToTune) takes no part, in
        /// its own words; null on any other car.</summary>
        public static string AlreadyBuilt(CarSpec spec) =>
            spec == null || !spec.IsBuiltToTune ? null
            : spec.IsRaceCar ? RaceCarBuilt : spec.IsRallyCar ? RallyCarBuilt : RaceSpecBuilt;

        /// <summary>Why this ladder is not for sale on this car, or null: every
        /// ladder on a built car (CarSpec.IsBuiltToTune). The SEAT is not a
        /// performance part — it is the passenger seat the pizza rides on — so
        /// a built car can still have one fitted.</summary>
        public static string RaceCarRefuses(CarSpec spec, Kind kind) =>
            kind != Kind.Seat ? AlreadyBuilt(spec) : null;

        /// <summary>
        /// Take off a BUILT car (CarSpec.IsBuiltToTune: race cars since v16,
        /// rally and touring cars since 2026-10-07) everything the shop used
        /// to sell it and will not any more — the performance stages, every bolt-on, and any of
        /// those still queued at a shop — and return what they cost. The
        /// money goes back into <paramref name="s"/>; the caller writes the
        /// diary line. The seat stays: it is the pizza's.
        ///
        /// Refunded at the DIY price, stage by stage and at this car's own
        /// multiplier: that is what the parts cost, and a save does not
        /// remember whether the labour was bought too. A queued job is
        /// refunded the same way, as the one stage it would have fitted.
        /// </summary>
        public static int StripRaceCar(LifeState s, OwnedCar car, CarSpec spec)
        {
            if (s == null || car == null || spec == null || !spec.IsBuiltToTune) return 0;
            int back = 0;
            for (var k = Kind.Power; k <= LastKind; k++)
            {
                if (RaceCarRefuses(spec, k) == null) continue;
                for (int from = GetStage(car, k) - 1; from >= 0; from--)
                {
                    var p = PlanStep(s, car, spec, k, from, car.turbo);
                    if (p.valid) back += p.diyPrice;
                }
                SetStage(car, k, 0);
            }
            // The power path goes with the power stages: a built car takes no
            // turbo kit (CarSpec.CanFitTurboKit).
            car.turbo = false;
            car.naUnder = car.pistons = 0;
            foreach (var mod in AllMods)
            {
                // Bought, not HasMod: a factory LSD is not a part to refund.
                if (!Bought(car, mod)) continue;
                back += OfferFor(s, car, spec, mod).price;
                SetMod(car, mod, false);
            }
            if (s.pendingParts != null)
                s.pendingParts.RemoveAll(job =>
                {
                    if (job == null || job.carId != car.id || string.IsNullOrEmpty(job.upgradeKind))
                        return false;
                    if (ModOf(job) is Mod m) { back += OfferFor(s, car, spec, m).price; return true; }
                    var k = KindFromKey(job.upgradeKind);
                    if (RaceCarRefuses(spec, k) == null) return false;
                    var p = PlanStep(s, car, spec, k, Mathf.Clamp(job.upgradeStage, 1, MaxStage) - 1, car.turbo);
                    if (p.valid) back += p.diyPrice;
                    return true;
                });
            s.money += back;
            return back;
        }
    }
}
