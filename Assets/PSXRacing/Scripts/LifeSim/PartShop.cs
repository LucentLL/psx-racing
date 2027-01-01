using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHAT THE PARTS SHOP SHOWS (owner, 2026-12-22, slides 9 to 13: "Parts &amp;
    /// Tuning tab could use overhaul"): the car's parts as GROUPS (an icon each),
    /// a group's LINES (a ladder of four stages, or a one-off part), and for each
    /// stage its name, what it does and costs the driver, and every number it
    /// changes, before and after.
    ///
    /// Nothing is sold here and no rule lives here: prices, skill, days, the two
    /// power paths and every refusal are <see cref="Upgrades"/>', what a part
    /// opens on the tuning page is <see cref="CarSetupGate"/>'s, and the numbers
    /// come from the same curves the race is built from (<see cref="CarTune"/>).
    ///
    /// A group is only shown when this car can have something in it, so no tile
    /// opens on an empty page; a part the car can never take (a blower on a
    /// turbo engine, a wing on a road car) is not listed at all.
    ///
    /// PICTURES: Resources/PartPics, by name, no code - see <see cref="Pic"/>.
    /// </summary>
    public static class PartShop
    {
        /// <summary>The engine is ONE group, whatever way it goes (owner, 12-30): its lines are the stages behind the page that shows
        /// the ways side by side (<see cref="EnginePaths"/>).</summary>
        public enum Group { Engine, Drivetrain, Suspension, Brakes, Tires, Weight, Seat }

        public static readonly Group[] AllGroups =
        {
            Group.Engine, Group.Drivetrain, Group.Suspension,
            Group.Brakes, Group.Tires, Group.Weight, Group.Seat,
        };

        /// <summary>One thing the shop sells: a ladder (<see cref="mod"/> null) or a one-off part.</summary>
        public sealed class Line
        {
            /// <summary>The picture's file name, the page's id and the text's key.</summary>
            public string key;
            public string name;
            public Group group;
            public Upgrades.Kind kind;
            public Upgrades.Mod? mod;
            /// <summary>The turbo ladder of a car that left the factory without one.</summary>
            public bool kit;
            /// <summary>Four products and not four stages: any of them can be bought, the new one replaces the old (the seats).</summary>
            public bool choice;
            /// <summary>The picture's file name when it is not <see cref="key"/>.</summary>
            public string pic;
            public bool IsLadder => !mod.HasValue;
        }

        static readonly Line[] Lines =
        {
            new Line { key = "engine_na", name = "NATURALLY ASPIRATED BUILD", group = Group.Engine, kind = Upgrades.Kind.Power },
            new Line { key = "engine_boost", name = "ENGINE + BOOST", group = Group.Engine, kind = Upgrades.Kind.Power },
            new Line { key = "turbo_kit", name = "TURBO KIT", group = Group.Engine, kind = Upgrades.Kind.Power, kit = true },
            new Line { key = "supercharger", name = "SUPERCHARGER", group = Group.Engine, mod = Upgrades.Mod.Supercharger },
            new Line { key = "pistons", name = "LOW-COMPRESSION PISTONS", group = Group.Engine, mod = Upgrades.Mod.LowPistons, pic = "engine_na_4" },
            new Line { key = "lsd", name = "LIMITED-SLIP DIFF", group = Group.Drivetrain, mod = Upgrades.Mod.LimitedSlip },
            new Line { key = "welded_diff", name = "WELDED DIFF", group = Group.Drivetrain, mod = Upgrades.Mod.WeldedDiff },
            new Line { key = "final_drive", name = "FINAL DRIVE SET", group = Group.Drivetrain, mod = Upgrades.Mod.FinalDrive },
            new Line { key = "gear_set", name = "CLOSE-RATIO GEAR SET", group = Group.Drivetrain, mod = Upgrades.Mod.GearSet },
            new Line { key = "suspension", name = "SPRINGS + DAMPERS", group = Group.Suspension, kind = Upgrades.Kind.Suspension },
            new Line { key = "sway_bars", name = "ADJUSTABLE SWAY BARS", group = Group.Suspension, mod = Upgrades.Mod.SwayBars },
            new Line { key = "steering_rack", name = "QUICK STEERING RACK", group = Group.Suspension, mod = Upgrades.Mod.SteeringRack },
            new Line { key = "brakes", name = "BRAKES", group = Group.Brakes, kind = Upgrades.Kind.Brakes },
            new Line { key = "tires", name = "TIRES", group = Group.Tires, kind = Upgrades.Kind.Tires },
            new Line { key = "strip", name = "STRIP THE INTERIOR", group = Group.Weight, mod = Upgrades.Mod.StripInterior, pic = "weight_1" },
            new Line { key = "track_wheels", name = "TRACK WHEELS", group = Group.Weight, mod = Upgrades.Mod.TrackWheels, pic = "weight_2" },
            new Line { key = "light_parts", name = "LIGHT PARTS", group = Group.Weight, mod = Upgrades.Mod.LightParts, pic = "weight_3" },
            new Line { key = "carbon_panels", name = "CARBON PANELS", group = Group.Weight, mod = Upgrades.Mod.CarbonPanels, pic = "weight_4" },
            new Line { key = "seat", name = "PASSENGER SEAT", group = Group.Seat, kind = Upgrades.Kind.Seat, choice = true },
        };

        /// <summary>Every line, for the picture list and the checks.</summary>
        public static IReadOnlyList<Line> AllLines => Lines;

        public static Line Find(string key)
        {
            foreach (var l in Lines) if (l.key == key) return l;
            return null;
        }

        /// <summary>The sheet a line works on: a factory turbo has two, and its NA ladder and the blower are on the one without the
        /// turbo (EngineNatural). Every other line, and every other car, has the one it was asked with.</summary>
        public static CarSpec SheetFor(CarSpec spec, Line l)
        {
            if (spec == null || l == null || !spec.Factory.IsTurbo) return spec;
            if (l.key == "engine_boost") return spec.Factory;
            return l.key == "engine_na" || l.mod == Upgrades.Mod.Supercharger || l.mod == Upgrades.Mod.LowPistons ? spec.WithoutTurbo ?? spec : spec;
        }

        /// <summary>Can this MODEL of car ever have this line? Not whether it may be bought today.</summary>
        public static bool Offered(CarSpec spec, Line l)
        {
            if (spec == null || l == null) return false;
            if (l.mod.HasValue) return Upgrades.CarRefuses(SheetFor(spec, l), l.mod.Value) == null;
            if (Upgrades.RaceCarRefuses(spec, l.kind) != null) return false;
            if (l.kind != Upgrades.Kind.Power) return true;
            return spec.Factory.IsTurbo ? l.key == "engine_boost" || l.key == "engine_na" && spec.WithoutTurbo != null
                 : l.kit ? spec.CanFitTurboKit : l.key == "engine_na";
        }

        public static List<Line> LinesOf(CarSpec spec, Group g)
        {
            var r = new List<Line>();
            foreach (var l in Lines) if (l.group == g && Offered(spec, l)) r.Add(l);
            return r;
        }

        /// <summary>The groups with something in them for this car, in the grid's order.</summary>
        public static List<Group> GroupsFor(CarSpec spec)
        {
            var r = new List<Group>();
            foreach (var g in AllGroups) if (LinesOf(spec, g).Count > 0) r.Add(g);
            return r;
        }

        public static string GroupName(CarSpec spec, Group g)
        {
            switch (g)
            {
                case Group.Engine: return "ENGINE";
                case Group.Drivetrain: return "DRIVETRAIN";
                case Group.Suspension: return "SUSPENSION";
                case Group.Brakes: return "BRAKES";
                case Group.Tires: return "TIRES";
                case Group.Weight: return "WEIGHT";
                default: return "PASSENGER SEAT";
            }
        }

        public static string GroupIcon(Group g)
        {
            switch (g)
            {
                case Group.Engine: return "engine";
                case Group.Drivetrain: return "drivetrain";
                case Group.Suspension: return "suspension";
                case Group.Brakes: return "brakes";
                case Group.Tires: return "tires";
                case Group.Weight: return "weight";
                default: return "seat";
            }
        }

        /// <summary>A line's own icon: the engine's ways have one each.</summary>
        public static string LineIcon(Line l) =>
            l.mod == Upgrades.Mod.Supercharger ? "blower" : l.kit || l.key == "engine_boost" ? "turbo" : GroupIcon(l.group);

        /// <summary>A line's title on its page: the ladder of a car with a factory blower is not a build without boost.</summary>
        public static string LineTitle(CarSpec spec, Line l) => l.key == "engine_na" && spec != null && spec.IsSupercharged ? "ENGINE + BLOWER" : Upgrades.PartWords(spec, l.name);

        // ---------------- where the car stands on a line ----------------

        public static int MaxStage(Line l) => l.IsLadder ? Upgrades.MaxStage : 1;

        /// <summary>Is the engine committed to the OTHER power path?</summary>
        public static bool OtherPath(OwnedCar car, CarSpec spec, Line l) =>
            car != null && spec != null && l.IsLadder && l.kind == Upgrades.Kind.Power &&
            (spec.Factory.IsTurbo ? spec.ThreeWays && (l.key == "engine_na") != car.turboOff : spec.CanFitTurboKit && car.turbo != l.kit);

        /// <summary>The stage fitted on THIS line (0..4, or 0/1 for a one-off part).</summary>
        public static int StageOf(OwnedCar car, CarSpec spec, Line l)
        {
            if (l.mod.HasValue) return Upgrades.Bought(car, l.mod.Value) ? 1 : 0;
            return OtherPath(car, spec, l) ? 0 : Upgrades.GetStage(car, l.kind);
        }

        /// <summary>A job already on its way on this line (the other power path's is not this line's).</summary>
        public static PendingPart PendingOf(LifeState s, OwnedCar car, CarSpec spec, Line l)
        {
            if (!l.IsLadder) return Upgrades.ModJob(s, car, l.mod.Value);
            var job = Upgrades.PendingFor(s, car, l.kind);
            if (job == null) return null;
            // (the first NA stage of a turbo car: the car is still a turbo until the job is done)
            if (l.kind == Upgrades.Kind.Power && spec != null && spec.Factory.IsTurbo) return (l.key == "engine_na") == (car.turboOff || job.turboOff) ? job : null;
            return OtherPath(car, spec, l) ? null : job;
        }

        /// <summary>The job that brings this stage, when more than one is booked on a line (WorkOrder): the first that goes so far.</summary>
        public static PendingPart JobFor(LifeState s, OwnedCar car, Line l, int stage)
        {
            if (!l.IsLadder) return Upgrades.ModJob(s, car, l.mod.Value);
            string key = Upgrades.UpgradeKindKey(l.kind);
            PendingPart best = null;
            foreach (var p in s.pendingParts)
                if (p != null && p.carId == car.id && p.upgradeKind == key && p.upgradeStage >= stage && (best == null || p.upgradeStage < best.upgradeStage)) best = p;
            return best;
        }

        public static string StageName(CarSpec spec, Line l, int stage) =>
            l.mod.HasValue ? (stage > 0 ? l.name : "NOT INSTALLED")
            : l.kind == Upgrades.Kind.Power ? Upgrades.PowerStageName(SheetFor(spec, l), l.kit, stage)
            : Upgrades.StageName(null, spec, l.kind, stage);

        /// <summary>The quote for a stage, whether or not the car is ready for it.</summary>
        public static Upgrades.Plan PlanTo(LifeState s, OwnedCar car, CarSpec spec, Line l, int stage) =>
            Upgrades.PlanFrom(s, car, SheetFor(spec, l), l.kind, stage - 1, l.kit);

        /// <summary>Why nothing on this ladder can be bought NOW because of the engine's other path or the blower; null = open.</summary>
        public static string PathRefusal(LifeState s, OwnedCar car, CarSpec spec, Line l)
        {
            if (l.choice) return Upgrades.PendingFor(s, car, l.kind) != null ? "ONE IS ON ITS WAY" : null;   // (one seat at a time)
            if (!spec.ThreeWays) return null;
            bool engine = l.IsLadder && l.kind == Upgrades.Kind.Power;
            if (spec.Factory.IsTurbo)
            {
                if (!engine && l.mod != Upgrades.Mod.Supercharger) return null;
                int built = Upgrades.GetStage(car, Upgrades.Kind.Power);
                var job = Upgrades.PendingFor(s, car, Upgrades.Kind.Power);
                if (l.key == "engine_boost")
                    return car.turboOff ? car.supercharged ? "THE BLOWER IS INSTALLED" : "THE ENGINE HAS AN NA BUILD" : job != null && job.turboOff ? "AN NA STAGE IS BOOKED"
                         : Upgrades.ModJob(s, car, Upgrades.Mod.Supercharger) != null ? "A BLOWER IS BOOKED" : null;
                return car.turboOff ? null : built > 0 ? "ITS TURBO IS BUILT UP" : job != null && !job.turboOff ? "A TURBO STAGE IS BOOKED" : null;
            }
            if (l.mod == Upgrades.Mod.Supercharger) return car.turbo ? "THE ENGINE HAS A TURBO KIT" : null;
            if (!l.IsLadder || l.kind != Upgrades.Kind.Power) return null;
            if (l.kit)
            {
                if (car.turbo) return null;
                if (car.supercharged) return "THE BLOWER IS INSTALLED";
                if (Upgrades.PendingFor(s, car, Upgrades.Kind.Power) != null) return "AN NA STAGE IS BOOKED";
                if (Upgrades.ModJob(s, car, Upgrades.Mod.Supercharger) != null) return "A BLOWER IS BOOKED";
                return null;
            }
            return car.turbo ? "THE ENGINE HAS A TURBO KIT" : null;
        }

        /// <summary>Why THIS stage of an open line is not for the engine as it is; null = it is. The turbo stages past the first on an
        /// engine of high compression: they need the pistons (Upgrades.KitTop).</summary>
        public static string StageRefusal(LifeState s, OwnedCar car, CarSpec spec, Line l, int stage) =>
            l.kit && stage > Upgrades.KitTop(s, car) ? Upgrades.CompHigh : null;

        /// <summary>The engine has more compression than a boost likes, now or with the NA stage he has booked or picked: its NA stage,
        /// 0 = no. <paramref name="now"/>: only what is on it.</summary>
        public static int HighComp(LifeState s, OwnedCar car, bool now = false)
        {
            int na = Upgrades.NaUnder(car);
            if (!now && !car.turbo) na = Mathf.Max(na, Mathf.Max(WorkOrder.Picked(car, Find("engine_na")), Upgrades.PendingFor(s, car, Upgrades.Kind.Power)?.upgradeStage ?? 0));
            return na >= CarTune.HighComp ? na : 0;
        }

        // ---------------- before and after ----------------

        public struct Num
        {
            public string label, from, to, gain;
            /// <summary>Whether the change is one the driver wants (green) or only a change (white).</summary>
            public bool good, same;
        }

        static Num N(string label, string from, string to, string gain, bool good = true) =>
            new Num { label = label, from = from, to = to, gain = gain, good = good, same = Same(from, to) };

        /// <summary>"1.05" and "1.05 G" are the same number; "15" and "150 MPH" are not.</summary>
        static bool Same(string from, string to) =>
            from != "" && to.StartsWith(from) && (to.Length == from.Length || !char.IsDigit(to[from.Length]) && to[from.Length] != '.');

        static string Signed(int d) => (d > 0 ? "+" : "") + d;

        static int Speed(float mps) => Mathf.RoundToInt(SpeedUnits.FromKmh(mps * 3.6f));
        public static string SpeedUnit => SpeedUnits.Suffix.Trim().ToUpperInvariant();

        /// <summary>What a car corners at and stops at, in g, for these stages: the numbers ApplySpec builds.</summary>
        public static void HandlingG(CarSpec spec, CarTune.Stages st, out float corner, out float stop)
        {
            var hw = CarTune.HandlingOf(spec.IsRaceCar, spec.IsBuiltToTune, st);
            float mu = 0.5f * (CarController.TireMuFrontOf(spec) + CarController.TireMuRearOf(spec));
            corner = mu * 1.25f * CarTune.GripStageMult(hw.tires);
            stop = CarTune.BrakeDemandG(CarController.DefaultBrakeDemandG, hw);
        }

        /// <summary>Every number a stage changes on this car as it is built now, before and after.</summary>
        /// <param name="start">The stage it is compared with; -1 = the one before it.</param>
        public static List<Num> Changes(LifeState s, OwnedCar car, CarSpec spec, Line l, int stage, int start = -1)
        {
            var r = new List<Num>();
            spec = SheetFor(spec, l);
            int kg = Upgrades.EffectiveKg(car, spec);
            var st = Upgrades.StagesOf(car);
            if (l.mod.HasValue) { ModChanges(s, car, spec, l, kg, r); return r; }

            int from = l.choice ? Upgrades.GetStage(car, l.kind) : start >= 0 ? Mathf.Min(start, stage - 1) : Mathf.Max(0, stage - 1);
            if (l.choice && from == stage) from = 0;   // (the one that is in it: against the car's own)
            var p = PlanTo(s, car, spec, l, stage);
            if (l.choice) p.fromVal = from == 0 ? PlanTo(s, car, spec, l, 1).fromVal : PlanTo(s, car, spec, l, from).toVal;
            else if (from < stage - 1) p.fromVal = PlanTo(s, car, spec, l, from + 1).fromVal;
            switch (l.kind)
            {
                case Upgrades.Kind.Power:
                {
                    // (what the engine makes of the stage: with the blower that is on it, and the boost its revs allow)
                    bool blown = car.supercharged && !l.kit && spec.CanFitTurboKit;
                    var was = Before(car, spec, from);
                    // (and with what its compression allows; a kit's first stage starts from the engine as it is, NA parts and all)
                    bool wasKit = l.kit && (car.turbo || from > 0);
                    int under = l.kit ? Upgrades.NaUnder(car) : 0;
                    var ta0 = new CarTune.Stages { power = wasKit || !l.kit ? from : Upgrades.GetStage(car, Upgrades.Kind.Power), under = under, limit = car.pistons == 0 };
                    var tb0 = new CarTune.Stages { power = stage, under = under, limit = l.kit ? stage <= 1 && !Upgrades.LowComp(s, car) : !Upgrades.LowComp(s, car) };
                    EnginePaths.Peak(was, ta0, blown, wasKit, out int a, out int na, out _);
                    EnginePaths.Peak(spec, tb0, blown, l.kit, out int b, out int nb, out _);
                    r.Add(N("POWER", a + "", b + " HP", Signed(b - a), b >= a));
                    int ta = Upgrades.TorqueIn(na), tb = Upgrades.TorqueIn(nb);
                    r.Add(N("TORQUE", ta + "", tb + " " + Upgrades.TorqueUnit.ToUpperInvariant(), Signed(tb - ta), tb >= ta));
                    int pa = Upgrades.PowerToWeightIn(a, kg), pb = Upgrades.PowerToWeightIn(b, kg);
                    r.Add(N("POWER TO WEIGHT", pa + "", pb + " " + Upgrades.PowerToWeightUnit.ToUpperInvariant(), Signed(pb - pa), pb >= pa));
                    int va = Speed(was.TopSpeedOf(ta0, blown, wasKit)), vb = Speed(spec.TopSpeedOf(tb0, blown, l.kit));
                    r.Add(N("TOP SPEED", va + "", vb + " " + SpeedUnit, Signed(vb - va), vb >= va));
                    break;
                }
                case Upgrades.Kind.Weight:
                {
                    int wa = Upgrades.WeightIn(p.fromVal), wb = Upgrades.WeightIn(p.toVal);
                    r.Add(N("WEIGHT", wa.ToString("N0"), wb.ToString("N0") + " " + Upgrades.WeightUnit.ToUpperInvariant(), Signed(wb - wa)));
                    EnginePaths.Now(car, spec, out int hp, out _);
                    int pa = Upgrades.PowerToWeightIn(hp, p.fromVal), pb = Upgrades.PowerToWeightIn(hp, p.toVal);
                    r.Add(N("POWER TO WEIGHT", pa + "", pb + " " + Upgrades.PowerToWeightUnit.ToUpperInvariant(), Signed(pb - pa)));
                    break;
                }
                case Upgrades.Kind.Brakes:
                {
                    r.Add(N("BRAKING FORCE", "+" + p.fromVal, "+" + p.toVal + "%", Signed(p.toVal - p.fromVal)));
                    var a = st; a.brakes = from; var b = st; b.brakes = stage;
                    HandlingG(spec, a, out _, out float ga); HandlingG(spec, b, out _, out float gb);
                    r.Add(N("STOPS AT", G(ga), G(gb) + " G", GainG(ga, gb)));
                    int wa = Mathf.RoundToInt(FaultCatalog.BrakeWearSpared(from) * 100f), wb = Mathf.RoundToInt(FaultCatalog.BrakeWearSpared(stage) * 100f);
                    if (wb > 0) r.Add(N("WEAR AND WARPING", wa == 0 ? "AS STOCK" : "-" + wa, "-" + wb + "%", wa == 0 ? "" : Signed(wa - wb)));
                    break;
                }
                case Upgrades.Kind.Suspension:
                {
                    r.Add(N("STEERING RESPONSE", "+" + p.fromVal, "+" + p.toVal + "%", Signed(p.toVal - p.fromVal)));
                    int da = Mathf.RoundToInt(CarTune.RideDropAtStage(from) * 1000f), db = Mathf.RoundToInt(CarTune.RideDropAtStage(stage) * 1000f);
                    r.Add(N("RIDE HEIGHT", Drop(da), Drop(db) + " MM", Signed(da - db), good: false));
                    break;
                }
                case Upgrades.Kind.Tires:
                {
                    var a = st; a.tires = from; var b = st; b.tires = stage;
                    HandlingG(spec, a, out float ca, out float sa); HandlingG(spec, b, out float cb, out float sb);
                    r.Add(N("CORNERS AT", G(ca), G(cb) + " G", GainG(ca, cb)));
                    r.Add(N("STOPS AT", G(sa), G(sb) + " G", GainG(sa, sb)));
                    break;
                }
                default:
                {
                    float ha = p.fromVal / 100f, hb = p.toVal / 100f;
                    r.Add(N("HOLDS A BOX TO", G(ha), G(hb) + " G", GainG(ha, hb), hb >= ha));
                    PizzaCargo.SeatBolsters(from, out _, out float ta); PizzaCargo.SeatBolsters(stage, out _, out float tb);
                    int ma = Mathf.RoundToInt(ta * 1000f), mb = Mathf.RoundToInt(tb * 1000f);
                    r.Add(N("SIDE SUPPORT", ma + "", mb + " MM", Signed(mb - ma), mb >= ma));
                    if (!spec.IsBuiltToTune)
                    {
                        int ka = Upgrades.WeightIn(kg + CarTune.SeatSaves(st.seat) - CarTune.SeatSaves(from)), kb = Upgrades.WeightIn(kg + CarTune.SeatSaves(st.seat) - CarTune.SeatSaves(stage));
                        r.Add(N("THE CAR WEIGHS", ka.ToString("N0"), kb.ToString("N0") + " " + Upgrades.WeightUnit.ToUpperInvariant(), Signed(kb - ka), kb <= ka));
                    }
                    break;
                }
            }
            return r;
        }

        /// <summary>What a first step starts from: a factory turbo still has its turbo, so the numbers before it are that engine's.</summary>
        static CarSpec Before(OwnedCar car, CarSpec spec, int from) => from == 0 && spec.TurboOff && !car.turboOff ? spec.Factory : spec;

        static void ModChanges(LifeState s, OwnedCar car, CarSpec spec, Line l, int kg, List<Num> r)
        {
            switch (l.mod.Value)
            {
                case Upgrades.Mod.StripInterior:
                case Upgrades.Mod.TrackWheels:
                case Upgrades.Mod.LightParts:
                case Upgrades.Mod.CarbonPanels:
                {
                    // (a job that is done: against the car without it)
                    int bit = 1 << Upgrades.WeightJob(l.mod.Value), mask = CarTune.WeightMask(car.upWeight), seat = CarTune.SeatSaves(car.upSeat);
                    int w0 = CarTune.WeightAtStage(spec.kg, spec.minKg, CarTune.WeightCode(mask & ~bit)) - seat, w1 = CarTune.WeightAtStage(spec.kg, spec.minKg, CarTune.WeightCode(mask | bit)) - seat;
                    int wa = Upgrades.WeightIn(w0), wb = Upgrades.WeightIn(w1);
                    r.Add(N("WEIGHT", wa.ToString("N0"), wb.ToString("N0") + " " + Upgrades.WeightUnit.ToUpperInvariant(), Signed(wb - wa)));
                    EnginePaths.Now(car, spec, out int hp, out _);
                    int pa = Upgrades.PowerToWeightIn(hp, w0), pb = Upgrades.PowerToWeightIn(hp, w1);
                    r.Add(N("POWER TO WEIGHT", pa + "", pb + " " + Upgrades.PowerToWeightUnit.ToUpperInvariant(), Signed(pb - pa)));
                    break;
                }
                case Upgrades.Mod.LowPistons:
                {
                    int na = Mathf.Max(CarTune.HighComp, HighComp(s, car));
                    if (car.turbo || WorkOrder.Picked(car, Find("turbo_kit")) > 0)
                    {
                        r.Add(N("TURBO STAGES", "1", "UP TO " + Upgrades.MaxStage, ""));
                        r.Add(N("POWER THEY REACH", CarSpec.ToHp(spec.CapHp(na)) + "", CarSpec.ToHp(spec.HpAtStage(Upgrades.MaxStage, true)) + " HP",
                            Signed(CarSpec.ToHp(spec.HpAtStage(Upgrades.MaxStage, true)) - CarSpec.ToHp(spec.CapHp(na)))));
                        break;
                    }
                    EnginePaths.Peak(spec, new CarTune.Stages { power = na, limit = true }, true, false, out int a, out int ta, out _);
                    EnginePaths.Peak(spec, new CarTune.Stages { power = na }, true, false, out int b, out int tb, out _);
                    r.Add(N("POWER WITH THE BLOWER", a + "", b + " HP", Signed(b - a), b >= a));
                    r.Add(N("TORQUE", Upgrades.TorqueIn(ta) + "", Upgrades.TorqueIn(tb) + " " + Upgrades.TorqueUnit.ToUpperInvariant(), Signed(Upgrades.TorqueIn(tb) - Upgrades.TorqueIn(ta)), tb >= ta));
                    break;
                }
                case Upgrades.Mod.Supercharger:
                {
                    int stage = Upgrades.GetStage(car, Upgrades.Kind.Power);
                    var was = Before(car, spec, stage);
                    int va = Speed(was.BuildTopSpeedMps(stage, false, false)), vb = Speed(spec.BuildTopSpeedMps(stage, true, false));
                    EnginePaths.Peak(was, stage, false, false, out int a, out int na, out _);
                    EnginePaths.Peak(spec, new CarTune.Stages { power = stage, limit = !Upgrades.LowComp(s, car) }, true, false, out int b, out int nb, out _);
                    r.Add(N("POWER", a + "", b + " HP", Signed(b - a), b >= a));
                    int ta = Upgrades.TorqueIn(na), tb = Upgrades.TorqueIn(nb);
                    r.Add(N("TORQUE", ta + "", tb + " " + Upgrades.TorqueUnit.ToUpperInvariant(), Signed(tb - ta), tb >= ta));
                    int pa = Upgrades.PowerToWeightIn(a, kg), pb = Upgrades.PowerToWeightIn(b, kg);
                    r.Add(N("POWER TO WEIGHT", pa + "", pb + " " + Upgrades.PowerToWeightUnit.ToUpperInvariant(), Signed(pb - pa), pb >= pa));
                    r.Add(N("TOP SPEED", va + "", vb + " " + SpeedUnit, Signed(vb - va), vb >= va));
                    break;
                }
                case Upgrades.Mod.WeldedDiff:
                {
                    int fa = Mathf.RoundToInt(CarController.FactoryDiffAccelOf(spec) * 100f);
                    r.Add(N("DIFF LOCK, POWER ON", fa + "", "100%", Signed(100 - fa), good: false));
                    int fd = Mathf.RoundToInt(CarController.FactoryDiffDecelOf(spec) * 100f);
                    r.Add(N("DIFF LOCK, POWER OFF", fd + "", "100%", Signed(100 - fd), good: false));
                    break;
                }
                // An adjustable part changes no number until it is set: the page says what it opens instead.
            }
        }

        static string G(float g) => g.ToString("0.00");
        static string GainG(float a, float b) => (b - a >= 0.005f ? "+" : "") + (b - a).ToString("0.00");
        static string Drop(int mm) => mm == 0 ? "STOCK" : "-" + mm;

        // ---------------- words ----------------

        /// <summary>What one track wheel weighs less than the car's own, a quarter of what the set takes off this car: "7 lb ".</summary>
        static string CornerSaves(CarSpec spec)
        {
            int kg = spec == null ? 0 : spec.kg - CarTune.WeightAtStage(spec.kg, spec.minKg, CarTune.WeightCode(1 << Upgrades.WeightJob(Upgrades.Mod.TrackWheels)));
            int n = Mathf.RoundToInt(Upgrades.WeightIn(kg) / 4f);
            return n <= 0 ? "" : n + " " + Upgrades.WeightUnit + " ";
        }

        /// <summary>What the stage does and what it asks in return. True of the game's own car: a drawback
        /// named here is one the physics has.</summary>
        public static string About(CarSpec spec, Line l, int stage)
        {
            stage = Mathf.Clamp(stage, 1, MaxStage(l));
            string k = l.IsLadder ? l.key + stage : l.key;
            bool off = SheetFor(spec, l) != null && SheetFor(spec, l).TurboOff;
            if (off && k == "engine_na1") return "The turbo and its pipes come off. Manifolds of its own, a free exhaust and a re-mapped ECU let the engine breathe by itself. It makes less than it did with the boost, and it answers the throttle at once. The other three stages build on it.";
            if (spec != null && spec.IsRotary)
                switch (k)
                {
                    case "engine_na2": return "The ports in the housings are opened up and a re-mapped ECU feeds the extra air. The power arrives with the revs and answers the throttle at once: no lag.";
                    case "engine_na3": return "A second port is cut beside the first one and the rotors squeeze harder. The engine pulls to the redline without running out of breath. From here on it takes only a little boost.";
                    case "engine_na4": return "Balanced rotors, stronger seals, very high compression: all this engine can give without boost. A turbo build ends higher. This one never makes you wait.";
                    case "pistons": return "Rotors with a deeper dish. They bring the compression of an engine that was built to breathe by itself down to what boost likes, so a turbo or a blower can give all it has.";
                }
            if (off && k == "engine_na4") return "Forged inside, higher compression, balanced and blueprinted: all this engine can give without boost. A turbo build ends higher. This one never makes you wait.";
            if (off && k == "supercharger") return "The turbo comes off and a belt-driven Roots blower takes its place. It pushes from idle, so there is no lag, and it whines. The gain is " + Mathf.RoundToInt((CarTune.SuperchargerPeak - 1f) * 100f) + "% low down and fades to " + Mathf.RoundToInt((CarTune.SuperchargerTop - 1f) * 100f) + "% at the redline, over the engine without its turbo. Every NA stage goes on under it.";
            switch (k)
            {
                case "engine_na1": return "A cold intake and a free-flowing exhaust let the engine breathe. It is the biggest single step of this build and the cheapest power there is. More power drinks more fuel.";
                case "engine_na2": return "Longer cams hold the valves open and a re-mapped ECU feeds the extra air. The power arrives with the revs and answers the throttle at once: no lag.";
                case "engine_na3": return "Ported heads, bigger valves and higher compression. The engine pulls to the redline without running out of breath. From here on it takes only a little boost.";
                case "engine_na4": return spec != null && spec.IsSupercharged
                    ? "Forged inside, balanced and blueprinted: all this engine can give behind its blower. It pushes from idle, so it never makes you wait."
                    : "Forged inside, very high compression, balanced and blueprinted: all this engine can give without boost. A turbo build ends higher. This one never makes you wait.";
                case "turbo_kit1": return "A small turbo, manifold and fuel. The boost comes in with the revs, after a moment of lag. This commits the engine to the turbo path: an NA build or a blower needs the engine back to stock first.";
                case "pistons": return "Forged pistons with a deeper dish. They bring the compression of an engine that was built to breathe by itself down to what boost likes, so a turbo or a blower can give all it has.";
                case "turbo_kit2": return "A bigger turbo pushes more air and the intercooler keeps it cool and dense. More power at the top. It wakes up later in the rev range and takes longer to spool.";
                case "turbo_kit3": return "A race turbo with the pump and injectors to feed it. The power comes in one lump, so be straight before it lands. The lag grows again.";
                case "turbo_kit4": return "Forged inside for the biggest turbo the block will hold: the highest power this engine can make. Off boost it is an ordinary engine. Keep the revs up.";
                case "engine_boost1": return "A re-mapped ECU and more boost from the turbo that is already there. The biggest single step of the build for the least work. More power drinks more fuel.";
                case "engine_boost2": return "A bigger turbo, and an intercooler that keeps its air cool and dense. More power at the top. It wakes up later in the rev range and takes longer to spool.";
                case "engine_boost3": return "A race turbo with the pump and injectors to feed it. The power comes in one lump, so be straight before it lands. The lag grows again.";
                case "engine_boost4": return "Forged inside for the biggest turbo the block will hold: the highest power this engine can make. Off boost it is an ordinary engine. Keep the revs up.";
                case "supercharger": return "A belt-driven Roots blower. It pushes from idle, so there is no lag, and it whines. The gain is " + Mathf.RoundToInt((CarTune.SuperchargerPeak - 1f) * 100f) + "% low down and fades to " + Mathf.RoundToInt((CarTune.SuperchargerTop - 1f) * 100f) + "% at the redline. It goes on any NA build, but the engine cannot take a turbo as well.";
                case "lsd": return "Plates that make both driven wheels pull together out of a corner. It arrives OPEN: it changes nothing until you set how hard it locks on the tuning page. It cannot go in with a welded diff.";
                case "welded_diff": return "The cheapest locked diff there is. Both driven wheels always turn together, so the tail breaks away as one: easy to slide, hard to park. It fights the steering in tight corners, and it cannot be adjusted.";
                case "final_drive": return "A set of final drive gears. A shorter one pulls harder in every gear; a longer one runs further before the redline. It arrives at the factory ratio: choose yours on the tuning page.";
                case "gear_set": return "Every ratio in the box becomes yours to choose. Keep the engine in its power from corner to corner. It arrives at the factory ratios: set them on the tuning page.";
                case "suspension1": return "Shorter, stiffer springs. The car sits lower and turns in sooner. There is less travel left for bumps, and the front wheels can be aligned from here on.";
                case "suspension2": return "Firmer dampers on a shorter strut. They settle the body after a bump and slow the roll into a corner. You can set how firm they are.";
                case "suspension3": return "Threaded coilovers. Spring rate and ride height are yours now, and the rear wheels can be aligned too. Set too low, the car runs out of travel on rough roads.";
                case "suspension4": return "Race coilovers with solid bushings: the sharpest answer to the wheel this car can have. It sits lowest of all, with the least travel left for bumps.";
                case "sway_bars": return "Thicker bars that tie the left wheel to the right and hold the body flat. A stiff bar takes grip from its own end, so front against rear is your balance. They arrive at the factory rate.";
                case "steering_rack": return "Fewer turns from lock to lock. You choose how far the wheels turn, how fast they get there and how hard the wheel comes back to center. It arrives at the factory settings.";
                case "brakes1": return "A pad material that bites harder, braided steel lines and racing fluid. The pedal is firm, the car stops sooner, and the pressure is yours to set. With no ABS a wheel also locks sooner.";
                case "brakes2": return "A bigger rotor gives the pad more leverage: that is where the force comes from. The slots carry heat, gas and dust away, so rotors warp and brakes wear out less often.";
                case "brakes3": return "Four-piston calipers on bigger two-piece rotors, and a valve that sets how the force is split front to rear. They stay cooler still. The tires have the last word on how hard the car can stop.";
                case "brakes4": return "Six-piston race calipers and the biggest rotors the wheels clear: all the force the tires could ever use, and the least heat. On stock tires most of it only locks the wheels.";
                case "tires1": return "A softer sport tire. Everything the car does goes through its tires, so this is felt in every corner and at every stop. The pressures become yours to set.";
                case "tires2": return "A wider contact patch in a stickier compound. It also raises the ceiling for the brakes. More grip leans the body harder on its springs.";
                case "tires3": return "A tread that is barely there, on a race carcass. The car holds a line that would slide on street rubber. The springs and bars have more weight to control.";
                case "tires4": return "Track compound: the most grip this car can put on the road. Wet or cold ground takes its share from this tire like any other.";
                case "strip": return "Carpets, trim, rear bench and sound deadening come out. It costs nothing but time: three days of screws, clips and scraping. The car gets loud inside. Everything it does, it does more easily.";
                case "track_wheels": return "They look like any other aftermarket wheel. The difference is the metal: cast in magnesium, each corner is " + CornerSaves(spec) + "lighter, so the springs and brakes have less to move.";
                case "light_parts": return "A small battery, thin glass, light brackets and bolts. The weight comes off high in the car and at its ends. It adds no power, but a small engine feels it most.";
                case "carbon_panels": return "Hood, trunk lid and fenders in carbon. It is the most expensive pound you will ever remove, and every panel has to be made to fit.";
                case "seat1": return "For the pizza, not the driver. A little side support and a grippier cloth keep a box in place through a normal corner. A hard one still slides it.";
                case "seat2": return "Real side bolsters. A box leans on them instead of sliding to the door. Deliveries can be driven faster.";
                case "seat3": return "A race bucket in grippy suede. The boxes sit between tall bolsters and stay flat through most of what the car can do.";
                case "seat4": return "A fixed shell with the deepest sides sold. The base is tilted back, so braking holds the boxes too. It needs a bracket made to fit.";
                default: return "";
            }
        }

        // ---------------- pictures and icons ----------------

        static readonly Dictionary<string, Texture2D> pics = new Dictionary<string, Texture2D>();

        static Texture2D Load(string path)
        {
            if (pics.TryGetValue(path, out var t) && t != null) return t;
            t = Resources.Load<Texture2D>(path);
            pics[path] = t;
            return t;
        }

        /// <summary>
        /// The picture for a line at a stage: Resources/PartPics/&lt;key&gt;_&lt;stage&gt;, else
        /// the line's own &lt;key&gt;. A new or better picture is a file put there under
        /// that name (PNG or JPG); nothing here changes. Null when there is none: the
        /// page then shows the group's icon.
        /// </summary>
        public static Texture2D Pic(Line l, int stage = 0) =>
            l == null ? null : (stage > 0 && l.IsLadder ? Load("PartPics/" + l.key + "_" + stage) : null) ?? Load("PartPics/" + (l.pic ?? l.key));

        /// <summary>One of our own drawn icons (tools/part_icons.ps1), white on clear: the page colours it.</summary>
        public static Texture2D Icon(string key) => Load("PartIcons/" + key);

        /// <summary>The big drawing on a group's tile. Its detail runs together when it is small, so the title's pill
        /// and the rows keep the simple icon of the same name.</summary>
        public static Texture2D TileIcon(string key) => Load("PartIcons/tile_" + key);

        public static void ForgetPictures() => pics.Clear();
    }
}
