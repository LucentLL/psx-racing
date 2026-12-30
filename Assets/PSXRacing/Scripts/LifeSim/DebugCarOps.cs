using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE DEBUG BENCH: give the car being driven any fault in the catalog and
    /// any part it could be sold, right now, and have the car under the player
    /// become that car.
    ///
    /// The owner's brief (2026-09-18): "In Debug Mode, I want the option to
    /// give my car any fault or any upgrade modification available to the car
    /// at any time. So I can actively test the effects of the faults and mods
    /// mid-race or free roam."
    ///
    /// Until this existed a fault could only be ROLLED — a lane, a mileage
    /// gate, one per lane, a dice throw — and a part could only be bought,
    /// waited days for, and met at the next scene load. Testing "what does a
    /// warped rotor do to this car" meant buying American cars until one had
    /// one. PLANT FAULTS on the options page was the only tool, and it plants
    /// at random.
    ///
    /// This class is the RULES, with no UI in it, so the self-test can drive
    /// it: <see cref="DebugCarPanel"/> is the page the pause menu opens.
    ///
    /// THREE DECISIONS worth writing down:
    ///
    ///   * THE CHANGE IS MADE TO THE OWNED CAR, not to the physics. The bench
    ///     edits the save's <see cref="OwnedCar"/>, rewrites the race request
    ///     through the garage's own <see cref="LifeHomeScreen.FillCarRequestFor"/>
    ///     and has <see cref="RaceHandoffApplier.ReapplyCar"/> read it back —
    ///     the identical path a scene load takes. A bench that poked
    ///     faultGripMult directly would be testing itself: the point is to
    ///     feel what the GAME does with a fault, aggregate rule and all. It
    ///     also means the car in the garage afterwards is the car that was
    ///     driven, and RESTART RACE comes back as the same car.
    ///   * A BENCH FAULT IS AN ORDINARY FAULT. Hidden, like every other one,
    ///     priced and repairable like every other one. The inspection layer
    ///     can then be tested against a fault the tester KNOWS is there, which
    ///     is the one thing PLANT FAULTS could never offer. The bench lists
    ///     what the car carries regardless — it is a debug page.
    ///   * "AVAILABLE TO THE CAR" MEANS WHAT THE SHOP MEANS. The wallet, the
    ///     skill gate, the days and the where-is-the-car rule are all waived;
    ///     the two facts about the CAR are not (<see cref="Upgrades.CarRefuses"/>:
    ///     no wing on a road car, no blower on a turbo engine). A weld and a
    ///     plate pack are still the same hole in the car, so fitting one takes
    ///     the other out rather than refusing.
    /// </summary>
    public static class DebugCarOps
    {
        /// <summary>
        /// Whether the bench exists at all right now: a debug career, in a
        /// drive the LifeSim started. FromLifeSim is tested FIRST and that
        /// order is load-bearing — <see cref="LifeSimManager.State"/> creates
        /// a career on first touch, and a standalone editor race must not
        /// grow one because somebody opened the pause menu.
        /// </summary>
        public static bool Available =>
            RaceHandoff.FromLifeSim && Edition.HasCareer && LifeSimManager.State != null &&
            LifeSimManager.State.debugMode;

        // ---- the CITY edition's bench (owner, 2026-10-02: "In Charlotte/City
        // fork the debug menu is not available when driving") ---------------
        const string PrefCityDebug = "psx.city.debug";

        /// <summary>The Charlotte edition's debug switch (its OPTIONS page):
        /// that edition has no career to keep a debug flag in.</summary>
        public static bool CityDebug
        {
            get => PlayerPrefs.GetInt(PrefCityDebug, 0) == 1;
            set { PlayerPrefs.SetInt(PrefCityDebug, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>A Charlotte-edition drive with its debug switch on: the
        /// bench opens on WORLD and MAP only (FAULTS, PARTS and CAR are a
        /// career's car, which this edition does not have).</summary>
        public static bool CityBenchAvailable =>
            RaceHandoff.FromLifeSim && !Edition.HasCareer && CityDebug;

        /// <summary>Whether the pause menu offers DEBUG BENCH at all.</summary>
        public static bool BenchAvailable => Available || CityBenchAvailable;

        // ------------------------------------------------------------------
        //  TEST RULES (owner, 2026-12-13: "There needs to be options to
        //  disable "death", "concussion", and "vehicle damage" in Debug menu
        //  for more efficient testing.")
        //
        //  Three switches on the bench's RULES page, each ON by default (the
        //  normal game), kept in the career's own save (LifeState.dbgNo*), read
        //  only in a debug career. They gate the game's own paths, nothing new:
        //   DEATH off          CrashFates.Gate: a fatal injury score is read as
        //                      the worst HOSPITAL injury (no obituary, no locked
        //                      career).
        //   CONCUSSION off     CrashFates.Gate: no injury short of death - no
        //                      blackout (InjuryFx never starts, the drive does
        //                      not end for the driver's sake) and no hospital
        //                      stay, days or bill. With DEATH off too nobody is
        //                      ever hurt (what PSX_INJURY=0 does for the tools).
        //   VEHICLE DAMAGE off DamageLedger.Reresolve: a crash, roll, drop,
        //                      kerb or bump-stop strike leaves the car nothing -
        //                      no dents or glass, no part rows, no bags, no
        //                      structural FAIL ("the car cannot go on"), no
        //                      write-off - and LifeRules' end-of-drive body and
        //                      paint loss by contact is skipped. NOT switched
        //                      off: wear by distance, heat (a cooked engine
        //                      still seizes), fuel, and faults the bench plants.
        //  VEHICLE DAMAGE HAS THREE (owner, 2026-12-26: he turned it eight times
        //  looking for VISUAL ONLY): ON, VISUAL ONLY (LifeState.damageVisualOnly,
        //  the row SETTINGS > GAMEPLAY > DAMAGE sets: one value, two places) and
        //  OFF. All of them at once, in the middle of a drive.
        //  A set PSX_INJURY=0 / PSX_FAULT_FAIL=0 still wins, as before.
        // ------------------------------------------------------------------
        public const int RuleDeath = 0, RuleConcussion = 1, RuleDamage = 2, RuleCount = 3;
        public static readonly string[] RuleNames = { "DEATH", "CONCUSSION", "VEHICLE DAMAGE" };
        public static readonly string[] RuleOnText =
        {
            "ON: a crash that is hard enough kills the driver and ends the career.",
            "ON: a hard hit knocks the driver out; a harder one is hospital days and a bill.",
            "ON: crashes dent the car, break parts and can end the drive.",
        };
        public static readonly string[] RuleOffText =
        {
            "OFF: the driver cannot die. A crash that would kill is the longest hospital stay.",
            "OFF: no blackout and no hospital stay. With DEATH off too, the driver is never hurt.",
            "OFF: crashes leave no dents, broken parts or wreck. Wear, heat and bench faults stay.",
        };

        /// <summary>Whether a rule is ON (the normal game). Always ON outside a
        /// debug career: a flag left in a save does nothing there.</summary>
        public static bool RuleOn(LifeState s, int rule)
        {
            if (s == null || !s.debugMode) return true;
            return rule == RuleDeath ? !s.dbgNoDeath : rule == RuleConcussion ? !s.dbgNoConcussion : !s.dbgNoDamage;
        }

        /// <summary>Set a rule on the career (the caller saves: the bench writes once, on close).</summary>
        public static void SetRule(LifeState s, int rule, bool on)
        {
            if (s == null) return;
            if (rule == RuleDeath) s.dbgNoDeath = !on;
            else if (rule == RuleConcussion) s.dbgNoConcussion = !on;
            else if (rule == RuleDamage) s.dbgNoDamage = !on;
            Debug.Log("[Bench] rule " + RuleNames[Mathf.Clamp(rule, 0, RuleCount - 1)] + " -> " + (on ? "ON" : "OFF"));
        }

        public const int DamageIsOn = 0, DamageIsLook = 1, DamageIsOff = 2;
        public const string DamageLookText = "VISUAL ONLY: dents and broken glass show; no crash slows the car, ends the drive or hurts.";

        /// <summary>VEHICLE DAMAGE as it stands: ON, VISUAL ONLY or OFF.</summary>
        public static int DamageRule(LifeState s) => DamageOff(s) ? DamageIsOff : VisualOnly.In(s) ? DamageIsLook : DamageIsOn;

        /// <summary>The next of them (ON, VISUAL ONLY, and in a debug career OFF). The caller saves.</summary>
        public static void NextDamageRule(LifeState s)
        {
            if (s == null) return;
            int to = (DamageRule(s) + 1) % (s.debugMode ? 3 : 2);
            s.damageVisualOnly = to == DamageIsLook;
            s.dbgNoDamage = to == DamageIsOff;
            Debug.Log("[Bench] rule " + RuleNames[RuleDamage] + " -> " + DamageWord(to));
        }
        static string DamageWord(int v) => v == DamageIsOff ? "OFF" : v == DamageIsLook ? "VISUAL ONLY" : "ON";

        /// <summary>A rule as its button says it, and the line under it.</summary>
        public static string RuleWord(LifeState s, int rule) => rule == RuleDamage ? DamageWord(DamageRule(s)) : RuleOn(s, rule) ? "ON" : "OFF";
        public static string RuleText(LifeState s, int rule) =>
            rule == RuleDamage && DamageRule(s) == DamageIsLook ? DamageLookText : RuleOn(s, rule) ? RuleOnText[rule] : RuleOffText[rule];
        /// <summary>Is it as in the normal game?</summary>
        public static bool RuleNormal(LifeState s, int rule) => RuleOn(s, rule) && (rule != RuleDamage || !VisualOnly.In(s));

        /// <summary>A press on it.</summary>
        public static void NextRule(LifeState s, int rule)
        {
            if (rule == RuleDamage) NextDamageRule(s);
            else SetRule(s, rule, !RuleOn(s, rule));
        }

        public static bool DeathOff(LifeState s) => !RuleOn(s, RuleDeath);
        public static bool ConcussionOff(LifeState s) => !RuleOn(s, RuleConcussion);
        public static bool DamageOff(LifeState s) => !RuleOn(s, RuleDamage);

        /// <summary>"RULES OFF: DEATH, VEHICLE DAMAGE", or null with all three on.</summary>
        public static string RulesLine(LifeState s)
        {
            string l = null;
            for (int i = 0; i < RuleCount; i++)
                if (!RuleOn(s, i)) l = (l == null ? "RULES OFF: " : l + ", ") + RuleNames[i];
            return l;
        }

        /// <summary>
        /// The car under the player, as the SAVE knows it.
        ///
        /// A test drive is the seller's car, which lives on the viewing and
        /// not in the garage — and falling back to the active car there would
        /// have the bench quietly rebuilding the player's own car, parked at
        /// home, while they drove somebody else's. So a test drive that cannot
        /// find its viewing gets NO car rather than the wrong one.
        /// </summary>
        public static OwnedCar TargetCar(LifeState s)
        {
            if (s == null) return null;
            if (RaceHandoff.TestDrive)
            {
                var v = Viewings.ByKey(s, RaceHandoff.TestDriveKey);
                return v != null ? v.car : null;
            }
            return s.FindCar(RaceHandoff.CarId) ?? s.ActiveCar;
        }

        // ------------------------------------------------------------------
        //  Drive side (owner, 2026-10-16: "In Debug mode, option to choose
        //  RHD or LHD should be an option if there is a choice")
        // ------------------------------------------------------------------

        /// <summary>Whether the bench offers DRIVE SIDE on this car: a debug
        /// career, and a car whose real counterpart was sold both ways
        /// (DriveSide.Either). Every other car shows its one side and no
        /// choice; a player outside debug never sees one.</summary>
        public static bool CanPickSide(LifeState s, OwnedCar car) =>
            s != null && s.debugMode && car != null && DriveSide.Either(car.specId);

        /// <summary>The pick that applies: "RHD" / "LHD", or empty for the
        /// catalog's side. Gated like <see cref="CanPickSide"/>, so a pick left
        /// on a car is inert anywhere the choice is not offered.</summary>
        public static string SidePick(LifeState s, OwnedCar car)
        {
            if (!CanPickSide(s, car)) return "";
            string p = car.debugDriveSide ?? "";
            return p == "RHD" || p == "LHD" ? p : "";
        }

        /// <summary>Right-hand drive for an owned car: the pick, else its row.</summary>
        public static bool IsRHD(LifeState s, OwnedCar car)
        {
            string p = SidePick(s, car);
            return p.Length > 0 ? p == "RHD" : car != null && DriveSide.IsRHD(car.specId);
        }

        /// <summary>The spec-sheet word for an owned car, pick included.</summary>
        public static string SideLabel(LifeState s, OwnedCar car) => DriveSide.Label(IsRHD(s, car));

        /// <summary>Sit this car's driver on one side. Stored explicitly (not
        /// "empty when it matches the row"), so a later edit to the owner's
        /// CSV cannot quietly move a car the tester set by hand. Refused, and
        /// false, where <see cref="CanPickSide"/> is.</summary>
        public static bool SetDriveSide(LifeState s, OwnedCar car, bool rhd)
        {
            if (!CanPickSide(s, car)) return false;
            car.debugDriveSide = DriveSide.Label(rhd);
            return true;
        }

        // ------------------------------------------------------------------
        //  Lamp lenses A / B (owner, 2026-10-16: "I want to test out
        //  headlight/taillight lenses")
        // ------------------------------------------------------------------

        /// <summary>Whether the bench offers LAMP LENSES on this car: a debug
        /// career, and a car whose shell carries a lens variant
        /// (CarModelDef.HasLensVariant - the R32's, today).</summary>
        public static bool CanPickLens(LifeState s, OwnedCar car)
        {
            if (s == null || !s.debugMode || car == null) return false;
            var spec = CarCatalog.Get(car);
            var def = spec != null ? CarModelLibrary.LoadFor(spec) : null;
            return def != null && def.HasLensVariant;
        }

        /// <summary>B (the clear covers) for this car; A everywhere the choice
        /// is not offered, so a pick left on a car is inert outside debug.</summary>
        public static bool LensB(LifeState s, OwnedCar car) =>
            CanPickLens(s, car) && car.debugLampLens == "B";

        /// <summary>The bench's word for it.</summary>
        public static string LensLabel(bool b) => b ? "B COVERS" : "A OPAQUE";

        /// <summary>Put A or B on this car. False, and nothing stored, where
        /// <see cref="CanPickLens"/> is false.</summary>
        public static bool SetLens(LifeState s, OwnedCar car, bool b)
        {
            if (!CanPickLens(s, car)) return false;
            car.debugLampLens = b ? "B" : "A";
            return true;
        }

        static string OriginOf(CarSpec spec) =>
            spec != null && !string.IsNullOrEmpty(spec.origin) ? spec.origin : "jpn";

        // ------------------------------------------------------------------
        //  Faults
        // ------------------------------------------------------------------

        /// <summary>The three lanes a fault can sit in, in the order the page
        /// lists them, with what the lane is actually about.</summary>
        public static readonly string[] Lanes = { "engine", "tires", "hp" };
        public static readonly string[] LaneTitles =
        {
            "ENGINE + DRIVELINE   ·   power, fuel, shifting, cooling",
            "TIRES, SUSPENSION, BRAKES   ·   grip, pull, stopping",
            "BODY + ELECTRICS   ·   gauges, and things that only cost money",
        };

        public struct FaultRow
        {
            public string id, name, stat;
            /// <summary>What it does, in the driver's terms.</summary>
            public string effect;
            /// <summary>False when nothing the drive simulates changes — the
            /// fault is money only, or its effect is one this port never
            /// wired. Said on the row, because a tester who switches it on and
            /// feels nothing must be told that nothing is the right answer.
            /// </summary>
            public bool felt;
        }

        /// <summary>
        /// Every fault in the catalog, lane by lane — ALL of them, not the
        /// car's own origin pool. Named from the car's own row where it has
        /// one (see <see cref="FaultCatalog.PoolRow"/>).
        /// </summary>
        public static List<FaultRow> FaultRows(CarSpec spec, string lane)
        {
            string origin = OriginOf(spec);
            var rows = new List<FaultRow>();
            var origins = new List<string>();
            // Every id a car can carry - the pools, R0b's used rows and R1a's hit
            // rows - or a car's crash damage has no switch here and the page
            // shows ten faults with three lit (owner 11-13).
            foreach (var id in FaultCatalog.AllIdsWithUsed())
            {
                var p = FaultCatalog.PoolRow(id, origin);
                string name, stat, rowOrigin;
                if (p != null) { name = p.name; stat = p.stat; rowOrigin = p.origin; }
                else
                {
                    var made = FaultCatalog.MakeById(id, origin);
                    if (made == null) continue;
                    name = made.label; stat = made.stat; rowOrigin = origin;
                }
                if (stat != lane) continue;
                var row = new FaultRow { id = id, name = name, stat = stat };
                row.effect = Describe(FaultCatalog.Effect(id), out row.felt);
                rows.Add(row);
                origins.Add(rowOrigin);
            }

            // TWO IDS CAN WEAR ONE NAME. RG2's Japanese pool has `oil_leak` and
            // its American pool has `oil_pan_gasket`, both printed OIL PAN
            // GASKET LEAK with the same effect — separate rows in the data and
            // so separate switches here, and two identical switches side by
            // side read as a bug in the page. Where a name collides, each copy
            // says whose pool it came from.
            var uses = new Dictionary<string, int>();
            foreach (var r in rows) uses[r.name] = uses.TryGetValue(r.name, out int n) ? n + 1 : 1;
            for (int i = 0; i < rows.Count; i++)
            {
                if (uses[rows[i].name] < 2) continue;
                var r = rows[i];
                r.name = r.name + " (" + origins[i].ToUpperInvariant() + ")";
                rows[i] = r;
            }
            return rows;
        }

        /// <summary>
        /// An effect entry in words. Fuller than
        /// <see cref="FaultCatalog.EffectSummary"/>, which is the garage's
        /// line and leaves out what the garage has no use for: cooling (it
        /// prints "wear"), and the two RG2 effects this port carries in its
        /// data and never simulated. Those are NAMED here rather than hidden —
        /// a bench that lists forty faults and lets four of them silently do
        /// nothing reads as a broken bench.
        /// </summary>
        public static string Describe(FaultCatalog.EffectEntry e, out bool felt)
        {
            var parts = new List<string>();
            if (e.accelMult < 0.999f) parts.Add("power " + Pct(e.accelMult));
            if (e.gripMult < 0.999f) parts.Add("grip " + Pct(e.gripMult));
            if (e.brakeMult < 0.999f) parts.Add("brakes " + Pct(e.brakeMult));
            if (FaultCatalog.DamperMultOf(e.id) < 0.999f) parts.Add("damping " + Pct(FaultCatalog.DamperMultOf(e.id)));
            if (Mathf.Abs(e.steerPull) > 0.001f)
                // R0a: the alignment row pulls in road-wheel degrees by its
                // severity (CrashStopGap), not in shares of lock.
                parts.Add(CrashStopGap.On && e.id == FaultCatalog.AlignmentId
                    ? "pulls " + CrashStopGap.PullDegMinor.ToString("0.0##") + " deg (" +
                      CrashStopGap.PullDegSevere.ToString("0.0##") + " severe)"
                    : "pulls " + Mathf.RoundToInt(Mathf.Abs(e.steerPull) * 100f) + "% of lock");
            if (e.shiftMult > 1.001f) parts.Add("shifts x" + e.shiftMult.ToString("0.#") + " slower");
            if (e.fuelMult > 1.001f) parts.Add("fuel +" + Mathf.RoundToInt((e.fuelMult - 1f) * 100f) + "%");
            if (e.engineWearMult > 1.001f)
                parts.Add("cooling " + Pct(CoolMultFor(e.engineWearMult)));
            if (e.hideGauges) parts.Add("dead gauges");
            if (e.rpmFlutter) parts.Add("tach flutter");
            felt = parts.Count > 0;
            // R1a part 2: what each hit row does. Said AFTER felt: it acts live (heat,
            // a dark lamp) or in money, not through the aggregate a bench switch moves.
            string hit = DamageHomes.EffectText(e.id);
            if (hit != null) parts.Add(hit);

            // In RG2's data, carried across by the bake, read by nothing here.
            if (e.steerSlow) parts.Add("slow steering (not simulated)");
            if (e.nightVisMult < 0.999f) parts.Add("dim lights (not simulated)");

            // A single-spaced dot: this line has to fit a cell ~430 units wide
            // at the type floor, and the worst row carries three effects.
            return parts.Count == 0 ? "costs money, changes nothing on the road"
                                    : string.Join(" · ", parts);
        }

        static string Pct(float mult)
        {
            int p = Mathf.RoundToInt((mult - 1f) * 100f);
            return (p > 0 ? "+" : "") + p + "%";
        }

        /// <summary>How much cooling is left for a given engine-wear
        /// multiplier — the SAME expression FillCarRequestFor uses for the
        /// whole car, so the row quotes what the gauge will do.</summary>
        static float CoolMultFor(float engineWearMult) =>
            Mathf.Clamp(1f / Mathf.Max(1f, engineWearMult), 0.3f, 1f);

        // ------------------------------------------------------------------
        //  Cooling
        // ------------------------------------------------------------------

        /// <summary>What to go and LOOK for once this part has been dropped.
        /// The bench's cooling rows are worth nothing without it: four bars
        /// that all make the needle climb are four ways of saying the same
        /// thing, and the whole point of splitting the system into parts is
        /// that they do not.</summary>
        public static string CoolPartNote(LifeRules.CoolPart part)
        {
            switch (part)
            {
                case LifeRules.CoolPart.Radiator:
                    return "the core. Fine at a cruise, cooks under load";
                case LifeRules.CoolPart.Fan:
                    return "only worth anything under 60 km/h — stop and watch";
                case LifeRules.CoolPart.Hoses:
                    return "holds pressure. Weeps once it is hot, and keeps weeping";
                default:
                    return "what is in it. Under 55% the loop loses authority";
            }
        }

        /// <summary>Set one cooling part on the car record. Clamped, and the
        /// coolant is topped back up with the hardware for the same reason the
        /// mechanic does it: no job that opens the system leaves it empty.
        /// </summary>
        public static void SetCoolPart(OwnedCar car, LifeRules.CoolPart part, int value)
        {
            if (car == null) return;
            float v = Mathf.Clamp(value, 0f, 100f);
            switch (part)
            {
                case LifeRules.CoolPart.Radiator: car.radiator = v; break;
                case LifeRules.CoolPart.Fan: car.fan = v; break;
                case LifeRules.CoolPart.Hoses: car.hoses = v; break;
                default: car.coolant = v; return;
            }
        }

        /// <summary>The model running under the player RIGHT NOW, or null in a
        /// menu. The bench's three live buttons need it; everything else on the
        /// page goes through the car record and the handoff.</summary>
        public static EngineTemp LiveTemp()
        {
            var applier = Object.FindFirstObjectByType<RaceHandoffApplier>();
            var car = applier != null ? applier.playerCar : null;
            if (car == null && RaceManager.Instance != null) car = RaceManager.Instance.playerCar;
            return car != null ? car.GetComponent<EngineTemp>() : null;
        }

        /// <summary>One line per fault row for the debug bench: what it is,
        /// whether anyone has found it, how bad, what it does to the drive and
        /// where it came from (owner 11-13: "Debug should have all information").
        /// </summary>
        public static string RowLine(CarFault f)
        {
            if (f == null) return "";
            var sb = new System.Text.StringBuilder();
            sb.Append((string.IsNullOrEmpty(f.label) ? f.id : f.label).ToUpperInvariant());
            sb.Append(f.hidden ? "  [HIDDEN]" : "  [FOUND]");
            sb.Append("  ").Append(f.id).Append("  sev ").Append(f.severity.ToString("0.#"));
            if (f.stage > 0f) sb.Append(" stage ").Append(f.stage.ToString("0.#"));
            string fx = Describe(FaultCatalog.Effect(f.id), out bool felt);
            // line two: what it does, where it came from (a hit row's live / money effect counts)
            sb.Append("\n      ").Append(felt || DamageHomes.EffectText(f.id) != null ? fx : "no driving effect yet");
            sb.Append("  ·  ").Append(string.IsNullOrEmpty(f.cause) ? "cause ?" : f.cause);
            if (f.hitMps > 0f)
                sb.Append(" ").Append(DamageModel.ZoneName(f.zone1))
                  .Append(f.hitSide < 0 ? " L" : f.hitSide > 0 ? " R" : "")
                  .Append(" dv ").Append(Mathf.RoundToInt(f.hitMps * 2.237f)).Append(" mph");
            if (f.bornDay > 0) sb.Append(" day ").Append(f.bornDay);
            return sb.ToString();
        }

        public static bool HasFault(OwnedCar car, string id) =>
            car != null && car.faults.Exists(f => f.id == id);

        // ------------------------------------------------------------------
        //  The drive under way (fix pass 1, owner 11-14: "I just wrecked my
        //  car. It shows zero faults in debug menu ... When I clear the faults
        //  in debug menu, they are not visibly or mechanically removed from
        //  car in race"). A drive's crash damage lives in its ledger and its
        //  pending damage file until the drive ends; the bench reads and puts
        //  right both. PSX_BENCH_LIVE=0: car.faults only, as before.
        // ------------------------------------------------------------------
        public static bool LiveOn = System.Environment.GetEnvironmentVariable("PSX_BENCH_LIVE") != "0";

        /// <summary>The banking ledger of the drive under way on this car, and
        /// the car it is on; null when the car is not being driven.</summary>
        public static DamageLedger LiveLedger(OwnedCar car, out CarController driven)
        {
            driven = null;
            if (!LiveOn || car == null || string.IsNullOrEmpty(car.id)) return null;
            // the ledger armed for this drive (a hidden car - the self-test's bench
            // car - is not seen by FindObjectsByType)
            var cur = DamageLedger.Current;
            if (cur != null && cur.Banks && cur.CarId == car.id && cur.Car != null)
            {
                var cr = cur.Car.GetComponent<CollisionResponder>();
                if (cr != null && cr.Damage == cur) { driven = cur.Car; return cur; }
            }
            foreach (var r in Object.FindObjectsByType<CollisionResponder>(FindObjectsSortMode.None))
            {
                var L = r != null ? r.Damage : null;
                if (L == null || !L.Banks || L.CarId != car.id) continue;
                driven = r.GetComponent<CarController>();
                return L;
            }
            return null;
        }

        /// <summary>This drive's rows, not banked yet: what its incidents would
        /// put on the car (or raise) at the drive's end, one per row at its
        /// worst stage. Empty out of a drive.</summary>
        public static List<CarFault> UnbankedRows(LifeState s, OwnedCar car)
        {
            var list = new List<CarFault>();
            var L = LiveLedger(car, out _);
            if (L == null) return list;
            int day = s != null ? s.day : 0;
            foreach (var inc in L.incidents)
            {
                if (inc == null || (!inc.outcome.Any && inc.fail == DamageRules.FailNone)) continue;
                foreach (var f in DamageBank.Preview(car, DamageBank.Record(inc), day))
                {
                    int at = list.FindIndex(x => x.id == f.id && x.zone1 == f.zone1 && x.hitSide == f.hitSide);
                    if (at < 0) list.Add(f);
                    else if (f.stage > list[at].stage) list[at] = f;
                }
            }
            return list;
        }

        /// <summary>The bench's live state of the car: any of this drive's
        /// damage (rows, a FAIL) not banked yet.</summary>
        public static bool LiveDamage(OwnedCar car)
        {
            var L = LiveLedger(car, out _);
            return L != null && (L.Failed != DamageRules.FailNone || L.incidents.Exists(i => i != null && i.outcome.Any));
        }

        /// <summary>The ledger changed under the bench: its live effects onto the
        /// car from scratch, the look re-read (after the applier re-specs it).</summary>
        public static void LiveSync(OwnedCar car, bool accelFresh)
        {
            if (!LiveOn || car == null) return;
            var L = LiveLedger(car, out var driven);
            if (L == null) return;
            bool wasOut = L.Failed != DamageRules.FailNone;
            L.Relive(car.faults, accelFresh);
            if (driven != null)
            {
                DamageLook.Refresh(driven);
                var rm = RaceManager.Instance;
                if (wasOut || L.Failed == DamageRules.FailNone)
                    if (L.Failed == DamageRules.FailNone && rm != null && rm.playerCar == driven) rm.ReinstatePlayer();
            }
        }

        /// <summary>Put a fault on, or take it off. True when the car
        /// changed. Taking one off removes EVERY copy: the severe lane rule
        /// can in principle leave two of one id on a neglected car, and a
        /// switch that says OFF has to mean off.</summary>
        public static bool SetFault(OwnedCar car, CarSpec spec, string id, bool on)
        {
            if (car == null || string.IsNullOrEmpty(id)) return false;
            if (!on)
            {
                bool took = car.faults.RemoveAll(f => f.id == id) > 0;
                if (LiveOn)
                {
                    // fix pass 1: off means off in the drive under way too
                    var L = LiveLedger(car, out _);
                    if (L != null && L.DropRows(id) > 0) took = true;
                    if (CrashFates.IsFailRow(id)) car.wreckHit = 0;
                }
                return took;
            }
            if (HasFault(car, id)) return false;
            var f = FaultCatalog.MakeById(id, OriginOf(spec));
            if (f == null) return false;
            // R0b: every row carries its cause - this one was planted (day
            // unknown: the bench does not touch the career to find it).
            FaultCause.Stamp(f, FaultCause.Planted, 0, car.odoMiles, "the debug bench");
            car.faults.Add(f);
            return true;
        }

        public static int ClearFaults(OwnedCar car)
        {
            if (car == null) return 0;
            int n = car.faults.Count, rows = n;
            car.faults.Clear();
            if (!LiveOn) { Debug.Log($"[Bench] CLEAR ALL FAULTS on {car.id}: {n} row(s) gone"); return n; }
            // fix pass 1: a full repair - the FAIL's mark, this drive's damage
            // not banked yet (the driver's injury stays: it is not the car's),
            // and the pending file, so nothing folds back at the drive's end.
            // Commit then puts it onto the car (LiveSync).
            car.wreckHit = 0;
            var L = LiveLedger(car, out _);
            int hits = L != null ? L.incidents.Count : 0;
            if (L != null)
            {
                var s = LifeSimManager.State;
                n += UnbankedRows(s, car).Count;
                foreach (var inc in L.incidents)
                    if (inc != null && inc.injury > CrashFates.None) CrashFates.KeepInjury(s, car, DamageBank.Record(inc));
                L.Forget();
            }
            int files = DamageBank.DropFiles(car.id);
            // (his log has to tell a car he cleared from damage that was lost. DAMAGE, 12-26)
            Debug.Log($"[Bench] CLEAR ALL FAULTS on {car.id}: {rows} row(s) gone; {(L != null ? $"in the drive, {hits} hit(s) of it forgotten before they were booked" : "not in a drive")}; {files} damage file(s) dropped");
            return n;
        }

        // ------------------------------------------------------------------
        //  Parts
        // ------------------------------------------------------------------

        /// <summary>Set a ladder straight to a stage — not "buy the next
        /// one": a tester comparing stock against stage 4 wants two taps, not
        /// eight.</summary>
        public static bool SetStage(OwnedCar car, Upgrades.Kind kind, int stage)
        {
            if (car == null) return false;
            // A race car is already built — a fact about the CAR, which the
            // bench honours like the shop's other two (see the class comment).
            if (Upgrades.RaceCarRefuses(CarCatalog.Get(car), kind) != null) return false;
            int before = Upgrades.GetStage(car, kind);
            Upgrades.SetStage(car, kind, stage);
            return Upgrades.GetStage(car, kind) != before;
        }

        /// <summary>What a ladder is worth at a stage, for the row: the same
        /// curves the shop quotes and the race builds from.</summary>
        public static string StageValue(CarSpec spec, Upgrades.Kind kind, int stage)
        {
            if (spec == null) return "";
            switch (kind)
            {
                case Upgrades.Kind.Power:
                    return CarSpec.ToHp(CarTune.PowerAtStage(spec.hp, spec.builtHp, stage)) + " hp, top speed +" +
                           CarTune.TopSpeedGainPct(stage, false) + "%";
                case Upgrades.Kind.Weight:
                    return CarTune.WeightAtStage(spec.kg, spec.minKg, stage) + " kg";
                case Upgrades.Kind.Brakes:
                    return "+" + Mathf.RoundToInt((CarTune.BrakeStageMult(stage) - 1f) * 100f) + "% bite";
                case Upgrades.Kind.Suspension:
                    return "+" + Mathf.RoundToInt((CarTune.SuspStageMult(stage) - 1f) * 100f) +
                           "% turn-in, " + Mathf.RoundToInt(CarTune.RideDropAtStage(stage) * 1000f) +
                           " mm lower";
                case Upgrades.Kind.Tires:
                    return "+" + Mathf.RoundToInt((CarTune.GripStageMult(stage) - 1f) * 100f) + "% grip";
                default:
                    return "holds " + PizzaCargo.SeatAt(stage).HoldsG.ToString("0.00") + " g";
            }
        }

        /// <summary>Why the bench will not fit this mod, or null. Only the
        /// facts about the car — see the class comment.</summary>
        public static string ModRefusal(CarSpec spec, Upgrades.Mod mod) =>
            spec == null ? "NO CATALOG ENTRY" : Upgrades.CarRefuses(spec, mod);

        /// <summary>
        /// Fit or remove a mod. Returns the refusal, or null when it went on
        /// (or came off). Fitting a weld takes the plate pack out and the
        /// other way round: they are the same hole in the car, and "refused —
        /// go and remove the other one first" is a shop's answer, not a
        /// bench's.
        /// </summary>
        public static string SetMod(OwnedCar car, CarSpec spec, Upgrades.Mod mod, bool on)
        {
            if (car == null) return "no car";
            if (on)
            {
                string no = ModRefusal(spec, mod);
                if (no != null) return no;
                if (mod == Upgrades.Mod.WeldedDiff) Upgrades.SetMod(car, Upgrades.Mod.LimitedSlip, false);
                if (mod == Upgrades.Mod.LimitedSlip) Upgrades.SetMod(car, Upgrades.Mod.WeldedDiff, false);
            }
            Upgrades.SetMod(car, mod, on);
            return null;
        }

        /// <summary>Every ladder to the top and every part the car will take.
        /// The plate pack rather than the weld, where the two collide: it is
        /// the one that unlocks something.</summary>
        public static void BuildEverything(OwnedCar car, CarSpec spec)
        {
            if (car == null) return;
            for (var k = Upgrades.Kind.Power; k <= Upgrades.LastKind; k++)
                if (Upgrades.RaceCarRefuses(spec, k) == null)
                    Upgrades.SetStage(car, k, Upgrades.MaxStage);
            foreach (var mod in Upgrades.AllMods)
            {
                if (mod == Upgrades.Mod.WeldedDiff) continue;
                SetMod(car, spec, mod, true);
            }
            if (car.supercharged && car.pistons == 0) car.pistons = 1;   // (everything: the blower gives all it has on the built engine)
        }

        /// <summary>Back to the car the factory built. The driver's TUNE is
        /// left in the save untouched — with the parts gone Sanitize zeroes
        /// it on the way to the car, and it is still there when they go back
        /// on.</summary>
        public static void StripEverything(OwnedCar car)
        {
            if (car == null) return;
            for (var k = Upgrades.Kind.Power; k <= Upgrades.LastKind; k++)
                Upgrades.SetStage(car, k, 0);
            foreach (var mod in Upgrades.AllMods) Upgrades.SetMod(car, mod, false);
            car.turboOff = false;
            car.naUnder = car.pistons = 0;
        }

        // ------------------------------------------------------------------
        //  A different car altogether
        // ------------------------------------------------------------------
        //
        // The owner, 2026-09-21: "There should also be options in Debug mode
        // to change time of day, weather, and car mid-race." The car half is
        // here. It keeps the bench's first decision — THE CHANGE IS MADE TO
        // THE SAVE, and the drive reads it back — so the car driven is always
        // a car the garage holds: one of the player's own, or the LOANER, a
        // single slot the bench fills from the catalog. Everything that keys
        // off the driven car's id (the result, the fuel, the wear, this
        // bench's own FAULTS and PARTS pages) then needs to know nothing
        // about any of this.

        /// <summary>The scene's applier while a LifeSim drive is running, or
        /// null in a menu. The WORLD and CAR pages exist only when there is
        /// one: there is no sky in the garage and no car to climb out of.</summary>
        public static RaceHandoffApplier LiveApplier() =>
            RaceHandoff.FromLifeSim ? Object.FindFirstObjectByType<RaceHandoffApplier>() : null;

        /// <summary>Why the car cannot be changed right now, or null. Two
        /// drives are ABOUT the car they started in: a test drive is the
        /// seller's, and a delivery has a seat built round the boxes standing
        /// on it (the same reason the SEAT ladder waits for the next load).</summary>
        public static string SwapRefusal()
        {
            if (RaceHandoff.TestDrive) return "a test drive is the seller's car";
            if (RaceHandoff.Delivery) return "not with an order on the seat";
            return null;
        }

        /// <summary>The make a catalog car files under: the first word of its
        /// name, in capitals — the catalog writes BUICK and Buick both.</summary>
        public static string MakeOf(CarSpec spec)
        {
            if (spec == null || string.IsNullOrEmpty(spec.name)) return "?";
            string n = spec.name.Trim();
            int cut = n.IndexOf(' ');
            return (cut > 0 ? n.Substring(0, cut) : n).ToUpperInvariant();
        }

        /// <summary>Every make in the catalog, A to Z, with how many cars it
        /// has — the CAR page's index. 317 cars is a list nobody scrolls; four
        /// dozen makes is a page.</summary>
        public static List<KeyValuePair<string, int>> Makes()
        {
            var count = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
            foreach (var c in CarCatalog.All)
            {
                string m = MakeOf(c);
                count[m] = count.TryGetValue(m, out int n) ? n + 1 : 1;
            }
            return new List<KeyValuePair<string, int>>(count);
        }

        /// <summary>One make's cars, in the catalog's own (price) order.</summary>
        public static List<CarSpec> ModelsOf(string make)
        {
            var hits = new List<CarSpec>();
            foreach (var c in CarCatalog.All) if (MakeOf(c) == make) hits.Add(c);
            return hits;
        }

        public static OwnedCar Loaner(LifeState s) =>
            s == null ? null : s.cars.Find(c => c != null && c.debugLoaner);

        /// <summary>
        /// Put a catalog car in the loaner slot: factory fresh, full tank, no
        /// faults, nothing owed. The previous loaner — and anything in the
        /// save still pointing at it — goes, which is what keeps it ONE slot.
        /// The keys are NOT moved here; <see cref="DriveCar"/> does that.
        /// </summary>
        public static OwnedCar Loan(LifeState s, CarSpec spec)
        {
            if (s == null || spec == null) return null;
            var old = Loaner(s);
            if (old != null)
            {
                s.carLoans.RemoveAll(l => l.carId == old.id);
                Spares.ReturnJobsToShelf(s, old);
                s.pendingParts.RemoveAll(p => p.carId == old.id);
                s.carAds.RemoveAll(a => a.carId == old.id);
                s.cars.Remove(old);
            }
            var car = CarMarket.MakeOwnedCar(s, spec, 100, 0f, 0);
            car.debugLoaner = true;
            car.fuel = 100f;
            // MakeOwnedCar hands the keys to the first car a garage ever gets;
            // if the old loaner held them they now point at nothing.
            if (s.FindCar(s.activeCar) == null) s.activeCar = car.id;
            return car;
        }

        /// <summary>
        /// Get in <paramref name="car"/>, now. The keys, the request and —
        /// in a drive — the car under the player all move together. Returns a
        /// line for the page when the change cannot land until a restart (a
        /// car with no catalog entry has no spec to build from mid-drive), or
        /// null when the player is already sitting in it.
        /// </summary>
        public static string DriveCar(LifeState s, OwnedCar car)
        {
            if (s == null || car == null) return "no car";
            var applier = LiveApplier();

            // What is left in the tank of the car being climbed OUT of goes
            // back on its record: the result at the end of the drive is banked
            // to whichever car finishes it.
            var leaving = s.FindCar(RaceHandoff.CarId);
            var liveTank = applier != null && applier.playerCar != null
                ? applier.playerCar.GetComponent<FuelTank>() : null;
            if (leaving != null && leaving != car && liveTank != null)
                leaving.fuel = Mathf.Clamp(liveTank.percent, 0f, 100f);

            // R0a: and so does what this drive's crashes did to it - the
            // outcome its ledger rolled at the hit, banked onto the car it
            // happened to (no dice here). SwapCar then starts the car climbed
            // into clean (CrashStopGap.StartClean), so the exit stamp cannot
            // bank one car's crash onto another. Before the request is
            // rewritten, so getting back into the same car keeps its damage.
            // Only when the swap will happen (SwapCar refuses a car with no
            // catalog entry and touches nothing - the ledger then still holds
            // this crash for the exit stamp).
            var resp = applier != null && applier.playerCar != null
                ? applier.playerCar.GetComponent<CollisionResponder>() : null;
            if (leaving != null && resp != null && resp.Ledger != null && CarCatalog.Get(car) != null)
                CrashBank.ApplyOutcome(leaving, resp.Ledger.Total);

            s.activeCar = car.id;
            if (applier == null) return null;

            RaceHandoff.CarId = car.id;
            RaceHandoff.CarSpecId = car.specId ?? "";
            RaceHandoff.StartFuelPct = car.fuel;
            LifeHomeScreen.FillCarRequestFor(s, car);
            return applier.SwapCar() ? null : "no catalog entry — RESTART RACE to get in it";
        }

        // ------------------------------------------------------------------
        //  Onto the car
        // ------------------------------------------------------------------

        /// <summary>
        /// Make the car under the player the car the save now describes.
        ///
        /// The request is rewritten by the garage's own method and read back
        /// by the scene's own applier, so nothing here knows what a fault or a
        /// stage DOES — see the class comment for why that is the point. The
        /// applier is looked up rather than passed in because every drivable
        /// scene the builder makes carries exactly one, and the pause menu
        /// that opens the bench has never needed to know about it.
        ///
        /// Does NOT write the save. The page does that once, as it closes —
        /// see <see cref="DebugCarPanel"/>'s dirty flag for why.
        /// </summary>
        public static void Commit(LifeState s, OwnedCar car)
        {
            if (s == null || car == null) return;
            // Only in a drive, and only a drive the LifeSim started. The
            // garage opens this bench too, and there is no car to re-spec in a
            // menu: rewriting the request there would do nothing useful and
            // one thing harmful — FillCarRequestFor ends by setting the car
            // down off its jack stands, which is right on the way out to a
            // race and wrong for a car somebody is standing underneath.
            if (RaceHandoff.FromLifeSim)
            {
                var applier = Object.FindFirstObjectByType<RaceHandoffApplier>();
                if (applier != null)
                {
                    LifeHomeScreen.FillCarRequestFor(s, car);
                    applier.ReapplyCar();
                }
                LiveSync(car, applier != null);   // fix pass 1: the drive's own damage, re-laid on the fresh car
            }
        }

        public const string NoHandicap = "NO HANDICAP — nothing on this car is slowing it down";

        /// <summary>
        /// The handicap this car's faults add up to, through the game's own
        /// <see cref="FaultCatalog.Aggregate_"/> — the combining rule is not
        /// obvious (power and grip MULTIPLY, pull ADDS with a per-fault
        /// direction, shift takes the WORST), and what two faults do together
        /// is exactly the kind of thing the bench is for finding out. The same
        /// aggregate FillCarRequestFor hands the race, so the line and the car
        /// cannot disagree.
        /// </summary>
        public static string HandicapLine(OwnedCar car)
        {
            var a = FaultCatalog.Aggregate_(car);
            var parts = new List<string>();
            if (a.accelMult < 0.999f) parts.Add("POWER " + Pct(a.accelMult));
            if (a.gripMult < 0.999f) parts.Add("GRIP " + Pct(a.gripMult));
            if (a.brakeMult < 0.999f) parts.Add("BRAKES " + Pct(a.brakeMult));
            if (Mathf.Abs(a.steerPull) > 0.001f)
                parts.Add("PULLS " + (a.steerPull > 0f ? "RIGHT " : "LEFT ") +
                          Mathf.RoundToInt(Mathf.Abs(a.steerPull) * 100f) + "%");
            if (Mathf.Abs(a.steerPullDeg) > 0.0001f)   // R0a: alignment, road-wheel degrees
                parts.Add("PULLS " + (a.steerPullDeg > 0f ? "RIGHT " : "LEFT ") +
                          Mathf.Abs(a.steerPullDeg).ToString("0.0##") + " DEG");
            if (a.shiftMult > 1.001f) parts.Add("SHIFTS x" + a.shiftMult.ToString("0.#"));
            if (a.fuelMult > 1.001f)
                parts.Add("FUEL +" + Mathf.RoundToInt((a.fuelMult - 1f) * 100f) + "%");
            if (a.engineWearMult > 1.001f) parts.Add("COOLING " + Pct(CoolMultFor(a.engineWearMult)));
            if (a.hideGauges) parts.Add("NO GAUGES");
            if (a.rpmFlutter) parts.Add("FLUTTER");
            // Single-spaced: with everything wrong at once this is nine terms,
            // and it has one line of a phone to fit on.
            return parts.Count == 0 ? NoHandicap : string.Join(" · ", parts);
        }

        /// <summary>The build in one line: what it makes, what it weighs, and
        /// which bolt-ons are aboard.</summary>
        public static string BuildLine(OwnedCar car, CarSpec spec)
        {
            if (car == null) return "";
            if (spec == null) return "NO CATALOG ENTRY — this car takes faults but not parts";
            var sb = new System.Text.StringBuilder();
            sb.Append(CarSpec.ToHp(Upgrades.EffectiveHp(car, spec))).Append(" hp");
            if (car.supercharged) sb.Append(" + blower");
            sb.Append("  ·  ").Append(Upgrades.EffectiveKg(car, spec)).Append(" kg  ·  ")
              .Append(Upgrades.TotalStages(car)).Append("/").Append(Upgrades.KindCount * Upgrades.MaxStage)
              .Append(" stages");
            int mods = 0;
            foreach (var mod in Upgrades.AllMods) if (Upgrades.HasMod(car, mod)) mods++;
            sb.Append("  ·  ").Append(mods).Append("/").Append(Upgrades.AllMods.Length).Append(" parts");
            return sb.ToString();
        }
    }

    /// <summary>
    /// THE BENCH'S OTHER HALF: the hour and the weather, changed mid-drive.
    ///
    /// Same shape as <see cref="DebugCarOps"/> and for its reasons: the change
    /// is written to the REQUEST (<see cref="RaceHandoff.TimeOfDayIndex"/>,
    /// <see cref="RaceHandoff.WeatherOverride"/>) and the scene's own applier
    /// reads it back through the path a scene load takes
    /// (<see cref="RaceHandoffApplier.ReapplyWorld"/>). So a night made here
    /// is the night a booked night race gets — lamps, wet road, grade and all
    /// — and RESTART RACE, which reloads off those statics, comes back under
    /// the same sky. Nothing here touches the save: the calendar's day and
    /// its weather are the career's, and the home screen takes the sky back
    /// the moment it draws.
    /// </summary>
    public static class DebugWorldOps
    {
        /// <summary>The hour the drive is running at.</summary>
        public static int Hour => Mathf.Clamp(RaceHandoff.TimeOfDayIndex, 0, TimeOfDay.Count - 1);

        /// <summary>The bench's weather, or -1 when the calendar's own rolls.</summary>
        public static int ForcedWeather => RaceHandoff.WeatherOverride;

        public static readonly string[] WeatherNames = { "CLEAR", "FOG", "RAIN", "SNOW" };

        /// <summary>
        /// THE BENCH'S WEATHERS (2026-11-04): what falls (a <see cref="Weather"/>)
        /// under which sky (a <see cref="SkyKind"/>; -1 = the one that weather
        /// brings) - the four old skies plus the climate's broken and grey dry
        /// days and a storm. The road is its own row (<see cref="RoadNames"/>).
        /// </summary>
        /// (wet-look-1217, the owner on PC128: "Heavy Rain is only option for rain, even though Light rain was
        /// added for windshields". Every strength is its own button now; nothing steps when pressed again.
        /// rate = the weather's precipRate as <see cref="RaceHandoff.RainRateOverride"/>, -1 = the downpour.)
        public static readonly (string name, int weather, int sky, float rate)[] Weathers =
        {
            ("CLEAR", (int)Weather.Clear, -1, -1f),   // the bench's CLEAR is a clear sky (and the front ends' pick matches it)
            ("PARTLY CLOUDY", (int)Weather.Clear, (int)SkyKind.PartlyCloudy, -1f),
            ("OVERCAST", (int)Weather.Clear, (int)SkyKind.Overcast, -1f),
            ("FOG", (int)Weather.Fog, -1, -1f),
            ("LIGHT RAIN", (int)Weather.Rain, -1, 0.45f),
            ("RAIN", (int)Weather.Rain, -1, 0.72f),
            ("HEAVY RAIN", (int)Weather.Rain, -1, -1f),
            ("STORM", (int)Weather.Rain, (int)SkyKind.Storm, -1f),
            ("SNOW", (int)Weather.Snow, -1, -1f),
        };

        /// <summary>Which of <see cref="Weathers"/> is in force, or -1 when
        /// the calendar's own weather rolls.</summary>
        public static int ForcedWeatherIndex
        {
            get
            {
                for (int i = 0; i < Weathers.Length; i++)
                    if (Weathers[i].weather == RaceHandoff.WeatherOverride && Weathers[i].sky == RaceHandoff.SkyOverride &&
                        (Weathers[i].weather != (int)Weather.Rain || RainLevelOf(Weathers[i].rate) == RainLevelIndex)) return i;
                return -1;
            }
        }

        /// <summary>A forced weather with its rain strength (-1 = the downpour; ignored unless it rains).</summary>
        public static void SetWeather(int weather, int sky, float rate)
        {
            RaceHandoff.RainRateOverride = weather == (int)Weather.Rain ? rate : -1f;
            SetWeather(weather, sky);
        }

        static int RainLevelOf(float r) => r <= 0f || r > RainRule.MediumTop ? 0 : r < RainRule.LightTop ? 1 : 2;

        /// <summary>
        /// HOW HARD THE BENCH'S RAIN FALLS (2026-12-14; the owner, from PC122: "Too much
        /// water pools on windshield with wipers moving at low speed or light rain. That
        /// should be reserved for heavy rain"). The windscreen's water now goes by the
        /// rain's strength (<see cref="RainRule"/>), but a forced RAIN was always the
        /// downpour, so the light rain's look could not be called up. RAIN (or STORM)
        /// pressed again steps through these; the rate is the weather's precipRate, -1 =
        /// the downpour as before.
        /// </summary>
        public static readonly (string name, float rate)[] RainLevels =
        {
            ("HEAVY", -1f), ("LIGHT", 0.45f), ("MEDIUM", 0.72f),
        };

        /// <summary>Which of <see cref="RainLevels"/> a forced rain falls at.</summary>
        public static int RainLevelIndex
        {
            get { return RainLevelOf(RaceHandoff.RainRateOverride); }
        }

        /// <summary>The road conditions, a <see cref="SurfaceKind"/> each.</summary>
        public static readonly string[] RoadNames = { "DRY", "DAMP", "WET", "SLUSH", "SNOW", "FROST", "ICE" };

        /// <summary>The bench's road, or -1 for what the weather left there.</summary>
        public static int ForcedRoad => RaceHandoff.RoadOverride;

        // ---- the date (owner, 2026-10-02: "change Season/Date in Debug
        // options while driving") ------------------------------------------
        /// <summary>The calendar day the drive reads: the season's dress and
        /// the day's weather roll come off it. 0 = no calendar (the city
        /// edition, a standalone race): the fall every scene was baked as.</summary>
        public static int Day => RaceHandoff.CalendarDay;

        // ---- the five layers (weatherlayers-1223) ---------------------------
        /// <summary>The choices in force: the page's own, over a one-word weather a tool or the title screen set.</summary>
        public static WeatherPicks Picks
        {
            get
            {
                var p = RaceHandoff.Picks;
                if (RaceHandoff.WeatherOverride < 0 && RaceHandoff.SkyOverride < 0 && RaceHandoff.RoadOverride < 0) return p;
                var q = WeatherLayers.FromWord(RaceHandoff.WeatherOverride, RaceHandoff.SkyOverride, RaceHandoff.RoadOverride,
                                               RaceHandoff.RainRateOverride, Day <= 0);
                for (int a = 0; a < WeatherPicks.Axes; a++) if (p[a] >= 0) q[a] = p[a];
                return q;
            }
        }

        /// <summary>Choose the layers; what a one-word weather had set is in them already, so the word goes.</summary>
        public static void SetPicks(WeatherPicks p)
        {
            bool dress = p.season != Picks.season;
            NoWord();
            RaceHandoff.Picks = p;
            Reapply();
            var city = PSXRacing.City.CityWorld.Active;
            if (dress && city != null) city.Redress();
        }

        static void NoWord()
        {
            RaceHandoff.WeatherOverride = RaceHandoff.SkyOverride = RaceHandoff.RoadOverride = -1;
            RaceHandoff.RainRateOverride = -1f;
        }

        /// <summary>The day the AUTO layers read: the calendar's, or (no calendar) the front end's own.</summary>
        public static int AutoDay => WeatherLayers.ClimateDay(Day, RaceHandoff.ClimateDay, Picks.season);

        public static void StepAutoDay(int by)
        {
            if (Day > 0) { SetDay(Mathf.Max(1, Day + by)); return; }
            RaceHandoff.ClimateDay = WeatherLayers.StepDay(RaceHandoff.ClimateDay > 0 ? RaceHandoff.ClimateDay : DayIn(Season.Fall), by);
            Reapply();
        }

        public static readonly string[] SeasonNames = { "WINTER", "SPRING", "SUMMER", "FALL" };

        /// <summary>The 15th of a season's middle month, 1999 (the career's
        /// year): mid-January, -April, -July, -October.</summary>
        public static int DayIn(Season season)
        {
            int month = season == Season.Winter ? 1 : season == Season.Spring ? 4 : season == Season.Summer ? 7 : 10;
            return (int)(new System.DateTime(1999, month, 15) - LifeRules.DateOf(1)).TotalDays + 1;
        }

        /// <summary>Put the drive on another day: the scene's dress, the
        /// weather the day rolls (unless the bench has forced one), the
        /// engine's ambient - and Charlotte's trees, which keep the dress
        /// they were planted in otherwise. 0 goes back to no calendar.</summary>
        public static void SetDay(int day)
        {
            RaceHandoff.CalendarDay = Mathf.Max(0, day);
            // a date chosen by hand brings its own season
            var p = RaceHandoff.Picks; p.season = -1; RaceHandoff.Picks = p;
            Reapply();
            var city = PSXRacing.City.CityWorld.Active;
            if (city != null) city.Redress();
        }

        /// <summary>"FRI 15 JAN 1999  ·  WINTER", or the baked fall.</summary>
        public static string DateLine() =>
            Day <= 0 ? "NO CALENDAR  ·  " + SeasonNames[(int)Seasons.Current]
                     : LifeRules.DateLabel(Day) + "  ·  " + SeasonNames[(int)Seasons.Current];

        public static void SetHour(int hour)
        {
            RaceHandoff.TimeOfDayIndex = Mathf.Clamp(hour, 0, TimeOfDay.Count - 1);
            Reapply();
        }

        /// <param name="weather">A <see cref="Weather"/> value, or -1 to give
        /// the sky back to the calendar.</param>
        public static void SetWeather(int weather) => SetWeather(weather, -1);

        /// <param name="sky">A <see cref="SkyKind"/> over it, or -1 for the
        /// sky that weather brings.</param>
        public static void SetWeather(int weather, int sky)
        {
            RaceHandoff.WeatherOverride = weather < 0 ? -1 : Mathf.Clamp(weather, 0, (int)Weather.Snow);
            RaceHandoff.SkyOverride = weather < 0 || sky < 0 ? -1 : Mathf.Clamp(sky, 0, (int)SkyKind.Storm);
            // the word is the whole weather: what was chosen by layers goes, but for the season
            RaceHandoff.Picks = new WeatherPicks(RaceHandoff.Picks.season, -1, -1, -1, -1);
            Reapply();
        }

        /// <param name="road">A <see cref="SurfaceKind"/>, or -1 to give the
        /// road back to the weather.</param>
        public static void SetRoad(int road)
        {
            RaceHandoff.RoadOverride = road < 0 ? -1 : Mathf.Clamp(road, 0, (int)SurfaceKind.Ice);
            var p = RaceHandoff.Picks; p.road = -1; RaceHandoff.Picks = p;
            Reapply();
        }

        /// <summary>The layers as they stand, for the page: the road's grip
        /// at a typical patch and the three temperatures with their decks.</summary>
        public static string LayersLine()
        {
            var w = Seasons.Now;
            return "road grip x" + Seasons.RoadGripMult.ToString("0.00") + "  ·  " + Seasons.TempLine(w);
        }

        static void Reapply()
        {
            var applier = DebugCarOps.LiveApplier();
            if (applier != null) applier.ReapplyWorld();
        }

        /// <summary>What the weather in force costs, for the page: the same
        /// multipliers the tyres and the fog band read.</summary>
        public static string WeatherLine(Weather w)
        {
            if (w == Weather.Clear) return "dry road, full grip, the hour's own fog";
            return "road grip x" + Seasons.GripMult(w, true).ToString("0.00") +
                   " · off-road x" + Seasons.GripMult(w, false).ToString("0.00") +
                   " · fog closes to " + Mathf.RoundToInt(Seasons.FogMul(w) * 100f) + "%";
        }
    }
}
