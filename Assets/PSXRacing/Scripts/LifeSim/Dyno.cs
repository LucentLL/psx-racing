using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>One full-throttle pull on the rollers, frozen: nothing in it is worked out again later. Saved with the career.</summary>
    [Serializable]
    public class DynoRun
    {
        public string id = "", carId = "";
        /// <summary>The car as the sheet prints it, its engine and drive, the pull's name, the engine parts on the car.</summary>
        public string car = "", engine = "", name = "", parts = "";
        /// <summary>The shop, and what its man said about the curve.</summary>
        public string shop = "", said = "";
        public int day, slot, miles, airF, gear;
        /// <summary>The curve: torque at the wheels in tenths of a pound-foot, every <see cref="step"/> rpm from <see cref="from"/>. Horsepower is torque x rpm / 5,252.</summary>
        public int from, step = Dyno.Step;
        public List<int> lbft10 = new List<int>();
        /// <summary>The two peaks, measured between those points as well: tenths, and the rpm to the nearest fifty.</summary>
        public int hp10, hpRpm, tq10, tqRpm;
        /// <summary>What the next pull's name is made from: the engine's parts, and what the car lost, in thousandths.</summary>
        public int stage, loss;
        public bool kit, blower;
        /// <summary>The engine was too hot at the end to give all it has.</summary>
        public bool heated;

        public int Count => lbft10 != null ? lbft10.Count : 0;
        public float RpmAt(int i) => from + step * i;
        public float LbftAt(int i) => lbft10[i] * 0.1f;
        public float HpAt(int i) => LbftAt(i) * RpmAt(i) / Dyno.HpDivisor;
        public int Hp => Mathf.RoundToInt(hp10 * 0.1f);
        public int Lbft => Mathf.RoundToInt(tq10 * 0.1f);
        /// <summary>Horsepower (or torque) at any rpm, straight between the points; -1 outside the pull.</summary>
        public float At(float rpm, bool hp)
        {
            float at = (rpm - from) / Mathf.Max(1, step);
            if (Count < 2 || at < -0.001f || at > Count - 1 + 0.001f) return -1f;
            int i = Mathf.Clamp((int)at, 0, Count - 2);
            float nm = Mathf.Lerp(LbftAt(i), LbftAt(i + 1), Mathf.Clamp01(at - i));
            return hp ? nm * rpm / Dyno.HpDivisor : nm;
        }
    }

    /// <summary>A burned disc with runs on it: copies, so it still has them when the computer has let them go. It is the player's own
    /// paper trail, not a film: the video store has nothing to do with it (its discs are LifeState.discs).</summary>
    [Serializable]
    public class DynoDisc
    {
        public string id = "", title = "";
        public int day;
        public List<DynoRun> runs = new List<DynoRun>();
    }

    /// <summary>
    /// THE DYNO (owner, 2026-12-26: "The game needs a Dyno. Can be called, used for tuning, or just testing baselines (give
    /// printouts of charts or data to be stored on CD/PC)").
    ///
    /// The numbers are the car's as it drives: <see cref="EngineCurve"/> is what TireForces pushes with, and
    /// <see cref="Pull"/> holds the pedal down while the rollers let the engine climb. Checked two ways (Editor/DynoCheck: the
    /// old formula against the shared one for every car; Editor/DynoPlayCheck: the car driven, its own acceleration against
    /// the chart).
    ///
    /// Units are the American ones: horsepower of 745.7 W and pound-feet, both at the WHEELS (the catalog's figure is metric
    /// and at the crank).
    ///
    /// LAB "dyno" (PSX_DYNO=0: off), ON since PC146. Off: no folder, no discs, nothing is measured.
    /// </summary>
    public static class Dyno
    {
        static int on = -1;
        public static bool On
        {
            get
            {
                if (on < 0) on = Environment.GetEnvironmentVariable("PSX_DYNO") != "0" ? 1 : 0;
                return on == 1;
            }
            set => on = value ? 1 : 0;
        }
        /// <summary>The row is on and the computer has a desk to put the folder on.</summary>
        public static bool Up => On && DeskSet.On && PcWindows.On && PcSites.On && HomeMenu.On;

        public const string PlaceId = "dyno", ShopName = "QUEEN CITY DYNO";

        // ---------------- the numbers, all of them ----------------

        /// <summary>Pound-feet x rpm / this = horsepower.</summary>
        public const float HpDivisor = 5252.113f;
        public const float NmToLbft = 0.7375621f;
        /// <summary>The pull: from here, or a little over the idle of a lumpy one, in so many seconds to the limiter.</summary>
        public const int StartRpm = 1500, Step = 100;
        public const float Seconds = 9f, Tick = 0.02f;
        /// <summary>The computer keeps so many runs (the oldest one goes), a disc and a sheet hold so many.</summary>
        public const int RunsKept = 40, DiscsKept = 24, OnDisc = 12, OnSheet = 3;

        /// <summary>One moment of a pull.</summary>
        public struct Moment { public float t, rpm, boost, heat, lbft, hp; }

        // ---------------- the measuring ----------------

        /// <summary>What the rollers read: the push that TireForces would give the road, turned back into the engine's own revs.</summary>
        public static float WheelLbft(in EngineCurve e, float rpm, float pedal, float boost, float drivetrain, float fault, float heat) =>
            EngineCurve.Push(e.Crank(rpm, pedal, e.Share(boost)), 1f, 1f, drivetrain, 1f, e.Faults(rpm, fault), heat) * NmToLbft;

        /// <summary>Where a pull starts and where it ends: 50 under the limiter, where the engine's cut begins.</summary>
        public static float From(in EngineCurve e) => Mathf.Max(StartRpm, Mathf.Ceil((e.idle + 300f) / Step) * Step);
        public static float To(in EngineCurve e) => Mathf.Max(From(e) + 5f * Step, e.limiter - 50f);

        /// <summary>
        /// One pull, moment by moment: the pedal down at <see cref="From"/> with no boost, the revs climbing evenly to
        /// <see cref="To"/>. <paramref name="heat"/>: what the engine's temperature leaves of the power after this step
        /// (seconds, load, over-rev), null = the engine keeps its proper heat.
        /// </summary>
        public static List<Moment> Pull(in EngineCurve e, float drivetrain, float fault, Func<float, float, float, float> heat = null, float seconds = Seconds)
        {
            var roll = new Roll(e, drivetrain, fault, heat, seconds);
            while (!roll.Done) roll.Next();
            return roll.made;
        }

        /// <summary>The same pull a step at a time: what the shop's page turns while the pedal is down.</summary>
        public sealed class Roll
        {
            readonly EngineCurve e;
            readonly float a, z, drivetrain, fault, seconds;
            readonly Func<float, float, float, float> heat;
            readonly int n;
            int i;
            float boost, hot = 1f;
            public readonly List<Moment> made;

            public Roll(in EngineCurve e, float drivetrain, float fault, Func<float, float, float, float> heat = null, float seconds = Seconds)
            {
                this.e = e; this.drivetrain = drivetrain; this.fault = fault; this.heat = heat; this.seconds = seconds;
                a = From(e); z = To(e);
                boost = e.HasTurbo ? 0f : 1f;
                n = Mathf.CeilToInt(seconds / Tick);
                made = new List<Moment>(n + 1);
            }

            public bool Done => i > n;
            /// <summary>When the next step is due, seconds from the start of the pull.</summary>
            public float Due => i * seconds / n;
            public Moment Last => made[made.Count - 1];

            public void Next()
            {
                float rpm = Mathf.Lerp(a, z, i / (float)n), dt = i == 0 ? 0f : seconds / n;
                boost = e.StepBoost(boost, rpm, 1f, 1f, dt);
                if (heat != null)
                {
                    float revs = Mathf.InverseLerp(e.idle, e.redline, rpm);
                    hot = heat(dt, EngineTemp.Load(1f, revs), EngineTemp.OverRev(1f, revs));
                }
                float lbft = WheelLbft(e, rpm, 1f, boost, drivetrain, fault, hot);
                made.Add(new Moment { t = i * seconds / n, rpm = rpm, boost = boost, heat = hot, lbft = lbft, hp = lbft * rpm / HpDivisor });
                i++;
            }
        }

        /// <summary>The engine of an owned car with everything that is on it, the same request the race is built from (LifeHomeScreen.FillCarRequestFor).</summary>
        public static EngineCurve EngineOf(OwnedCar car, CarSpec spec)
        {
            var e = EngineCurve.Of(spec, Upgrades.StagesOf(car), car.supercharged, car.turbo);
            e.faultShape = FaultCatalog.ShapeOf(car);
            return e;
        }

        /// <summary>The gear a pull is made in: the one under top, as near one to one as most boxes have it.</summary>
        public static int GearOf(CarSpec spec) => Mathf.Clamp(spec.gears - 1, 1, 8);

        /// <summary>A pull of this car now, written down. It is not in any folder yet: <see cref="Keep"/>. Null for a car the game has no sheet of.</summary>
        public static DynoRun Measure(LifeState s, OwnedCar car, string shop = ShopName, Func<float, float, float, float> heat = null)
        {
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            if (s == null || spec == null) return null;
            return Paper(s, car, spec, Pull(EngineOf(car, spec), CarController.DefaultDrivetrainEfficiency, FaultCatalog.Aggregate_(car).accelMult, heat), Last(s, car.id), shop);
        }

        /// <summary>A pull written down. <paramref name="last"/>: the car's pull before it, which gives this one its name.</summary>
        public static DynoRun Paper(LifeState s, OwnedCar car, CarSpec spec, List<Moment> pull, DynoRun last, string shop = ShopName)
        {
            var e = EngineOf(car, spec);
            float fault = FaultCatalog.Aggregate_(car).accelMult;
            var run = new DynoRun
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 10), carId = car.id, car = CarWord(car), engine = EngineWord(spec, car.turbo, car.supercharged),
                parts = PartsWord(spec, car), shop = shop, day = s.day, slot = s.slotIndex, miles = Mathf.RoundToInt(car.odoMiles), gear = GearOf(spec),
                airF = Mathf.RoundToInt(CoolingModel.AmbientC(s.day, TimeOfDay.ForSlot(s.slotIndex, s.day)) * 1.8f + 32f),
                stage = e.stage, kit = spec.OnTurboPath(car.turbo) && !spec.IsTurbo, blower = e.blown, loss = Mathf.RoundToInt(fault * 1000f),
            };
            Write(run, pull);
            run.heated = pull[pull.Count - 1].heat < 0.995f;
            run.name = NameOf(spec, car, run, last);
            run.said = Says(pull, Pull(Sound(e), CarController.DefaultDrivetrainEfficiency, 1f));
            return run;
        }

        static EngineCurve Sound(EngineCurve e) { e.faultShape = null; return e; }

        /// <summary>The moments onto the sheet's points, every hundred rpm, and the two peaks.</summary>
        internal static void Write(DynoRun run, List<Moment> pull)
        {
            run.from = Mathf.RoundToInt(pull[0].rpm);
            run.step = Step;
            run.lbft10.Clear();
            int k = 0;
            float end = pull[pull.Count - 1].rpm;
            for (int rpm = run.from; rpm <= end + 0.5f; rpm += Step)
            {
                while (k < pull.Count - 2 && pull[k + 1].rpm < rpm) k++;
                run.lbft10.Add(Mathf.RoundToInt(Mathf.Lerp(pull[k].lbft, pull[k + 1].lbft, Mathf.InverseLerp(pull[k].rpm, pull[k + 1].rpm, rpm)) * 10f));
            }
            Moment hp = pull[0], tq = pull[0];
            foreach (var m in pull) { if (m.hp > hp.hp) hp = m; if (m.lbft > tq.lbft) tq = m; }
            run.hp10 = Mathf.RoundToInt(hp.hp * 10f); run.hpRpm = Mathf.RoundToInt(hp.rpm / 50f) * 50;
            run.tq10 = Mathf.RoundToInt(tq.lbft * 10f); run.tqRpm = Mathf.RoundToInt(tq.rpm / 50f) * 50;
        }

        // ---------------- the words ----------------

        /// <summary>"240SX '94": the car as every sheet prints it.</summary>
        static string CarWord(OwnedCar car) => LifeHomeScreen.ShortCar(car.displayName).Replace('`', '\'');

        /// <summary>"2.0 L TURBO, 5-SPEED, REAR DRIVE". A rotary's sheet has one chamber's size.</summary>
        public static string EngineWord(CarSpec spec, bool kit, bool blower)
        {
            string type = spec.eType ?? "";
            bool rotary = type.Contains("Rotary");
            float litres = spec.dispCc * 0.001f * (rotary ? type.Contains("4") ? 4f : type.Contains("3") ? 3f : 2f : 1f);
            string air = spec.OnTurboPath(kit) ? " TURBO" : spec.IsSupercharged || blower && !spec.IsBuiltToTune ? " SUPERCHARGED" : "";
            string head = litres > 0f ? litres.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " L" + (rotary ? " ROTARY" : "") + air : air.Length > 0 ? air.Trim() : "ENGINE";
            return head + ", " + spec.gears + "-SPEED, " + (spec.drv == "4WD" ? "ALL-WHEEL DRIVE" : spec.drv == "FF" ? "FRONT DRIVE" : "REAR DRIVE");
        }

        /// <summary>The engine parts on the car, as the parts shop calls them.</summary>
        static string PartsWord(CarSpec spec, OwnedCar car)
        {
            if (spec.IsBuiltToTune) return "BUILT TO RACE";
            int stage = Upgrades.GetStage(car, Upgrades.Kind.Power);
            string s = stage > 0 ? Upgrades.PowerStageName(spec, car.turbo, stage) : "";
            if (car.supercharged && !car.turbo) s += (s.Length > 0 ? ", " : "") + "ROOTS BLOWER";
            return s.Length > 0 ? s : "STOCK ENGINE";
        }

        /// <summary>A pull is named by what was done since this car's last one, and by nothing else: never by what is wrong with it.</summary>
        static string NameOf(CarSpec spec, OwnedCar car, DynoRun now, DynoRun last)
        {
            if (last == null) return "BASELINE";
            if (now.stage != last.stage || now.kit != last.kit || now.blower != last.blower)
            {
                if (now.stage == 0 && !now.blower) return "BACK TO STOCK";
                if (now.blower && !last.blower && now.stage == last.stage) return "AFTER ROOTS BLOWER";
                if (now.stage == 0) return "PARTS CAME OFF";
                string part = Upgrades.PowerStageName(spec, car.turbo, now.stage);
                int cut = part.LastIndexOf(" + ", StringComparison.Ordinal);
                return "AFTER " + (part.Length > 18 && cut > 0 ? part.Substring(0, cut) : part);   // (a row in the list is 26 letters wide)
            }
            if (now.loss > last.loss) return "AFTER REPAIR";
            return now.day == last.day && now.slot == last.slot ? "REPEAT" : "CHECKUP";
        }

        /// <summary>
        /// WHAT THE OPERATOR SAYS: only what the paper in his hand shows, against the paper a sound car of this kind gives him. He
        /// says where it is down, never why, and he does not say what he cannot see. Every fault costs the same at all revs
        /// today, so today it is "the same everywhere"; the other words are there for the day the faults get a shape.
        /// </summary>
        internal static string Says(List<Moment> pull, List<Moment> sound)
        {
            int n = Mathf.Min(pull.Count, sound.Count);
            float R(int i) => sound[i].lbft > 0.01f ? pull[i].lbft / sound[i].lbft : 1f;
            float lo = 2f, hi = 0f, low = 0f, top = 0f, all = 0f;
            int third = Mathf.Max(1, n / 3);
            for (int i = 0; i < n; i++)
            {
                float r = R(i);
                lo = Mathf.Min(lo, r); hi = Mathf.Max(hi, r); all += r / n;
                if (i < third) low += r / third;
                if (i >= n - third) top += r / third;
            }
            string first;
            if (lo > 0.985f) first = "Pulls clean from bottom to top.";
            else if (hi - lo < 0.03f) first = all > 0.93f ? "A little down, and the same everywhere." : all > 0.7f ? "Down everywhere, bottom to top." : "Way down everywhere, bottom to top.";
            else if (low < top - 0.04f) first = "Lazy down low, then it wakes up.";
            else
            {
                int k = 0;
                while (k < n - 1 && R(k) > hi - 0.5f * (hi - lo)) k++;
                first = "Good down low. From " + Thousands(Mathf.RoundToInt(pull[k].rpm / 100f) * 100) + " it lets go.";
            }
            int peak = 0;
            for (int i = 1; i < n; i++) if (pull[i].hp > pull[peak].hp) peak = i;
            string second = "";
            if (sound[0].boost < 0.5f)
            {
                int k = 0;
                while (k < n - 1 && pull[k].boost < 0.98f) k++;
                if (pull[k].boost >= 0.98f && k > 0) second = "Full boost by " + Thousands(Mathf.RoundToInt(pull[k].rpm / 100f) * 100) + ".";
            }
            if (second.Length == 0)
                second = pull[n - 1].hp > 0.985f * pull[peak].hp ? "Still pulling at the limiter."
                                                                  : "It peaks at " + Thousands(Mathf.RoundToInt(pull[peak].rpm / 100f) * 100) + ", then it tails off.";
            return first + " " + second;
        }

        public static string Thousands(int n) => n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);
        /// <summary>"MAR 24".</summary>
        public static string DayWord(int day) => LifeRules.LogDate(day);

        // ---------------- the folder, the discs, the paper ----------------

        public static List<DynoRun> RunsOf(LifeState s, string carId)
        {
            var list = new List<DynoRun>();
            if (s != null && s.dynoRuns != null) foreach (var r in s.dynoRuns) if (r != null && (carId == null || r.carId == carId)) list.Add(r);
            return list;
        }

        /// <summary>This car's last pull.</summary>
        public static DynoRun Last(LifeState s, string carId)
        {
            if (s != null && s.dynoRuns != null) for (int i = s.dynoRuns.Count - 1; i >= 0; i--) if (s.dynoRuns[i] != null && s.dynoRuns[i].carId == carId) return s.dynoRuns[i];
            return null;
        }

        /// <summary>A run into the folder. Past the fortieth the oldest one goes; it is given back so that the page can say so.</summary>
        public static DynoRun Keep(LifeState s, DynoRun run)
        {
            if (s == null || run == null) return null;
            if (s.dynoRuns == null) s.dynoRuns = new List<DynoRun>();
            s.dynoRuns.Add(run);
            if (s.dynoRuns.Count <= RunsKept) return null;
            var old = s.dynoRuns[0];
            s.dynoRuns.RemoveAt(0);
            return old;
        }

        static DynoRun Copy(DynoRun r) => JsonUtility.FromJson<DynoRun>(JsonUtility.ToJson(r));

        /// <summary>The runs onto a disc of their own.</summary>
        public static DynoDisc Burn(LifeState s, List<DynoRun> runs, out string why)
        {
            why = "";
            if (s == null || runs == null || runs.Count == 0) { why = "PICK A RUN FIRST"; return null; }
            if (s.dynoDiscs == null) s.dynoDiscs = new List<DynoDisc>();
            if (s.dynoDiscs.Count >= DiscsKept) { why = "THE RACK IS FULL: THROW A DYNO CD AWAY FIRST"; return null; }
            var d = new DynoDisc { id = Guid.NewGuid().ToString("N").Substring(0, 10), day = s.day, title = TitleOf(runs) };
            foreach (var r in runs) if (d.runs.Count < OnDisc) d.runs.Add(Copy(r));
            s.dynoDiscs.Add(d);
            return d;
        }

        /// <summary>"240SX '94, AFTER ECU + BOOST and 1 more".</summary>
        static string TitleOf(List<DynoRun> runs) => runs[0].car + ", " + (runs.Count == 1 ? runs[0].name : runs.Count + " runs");

        /// <summary>The runs on one sheet of paper: their own numbers go with it, so it stays true whatever becomes of the files.</summary>
        public static Printout Sheet(LifeState s, List<DynoRun> runs)
        {
            var p = new Printout { kind = "dyno", title = runs[0].car + "  -  " + runs[runs.Count - 1].name, day = s.day, edition = ++s.dynoSheets };
            foreach (var r in runs) if (p.lines.Count < OnSheet) p.lines.Add(JsonUtility.ToJson(r));
            return p;
        }

        /// <summary>The runs a sheet of paper carries.</summary>
        public static List<DynoRun> OnPaper(Printout p)
        {
            var list = new List<DynoRun>();
            foreach (var l in p.lines) { var r = JsonUtility.FromJson<DynoRun>(l); if (r != null && r.Count > 1) list.Add(r); }
            return list;
        }

        /// <summary>
        /// What two runs over each other show, in one line: where the second one is up and where it is down. Read off the points,
        /// a hundredth of the peak or a pound-foot is no difference.
        /// </summary>
        public static string Difference(DynoRun a, DynoRun b)
        {
            int lo = Mathf.Max(a.from, b.from), hi = Mathf.Min(a.from + a.step * (a.Count - 1), b.from + b.step * (b.Count - 1));
            float none = Mathf.Max(1.5f, 0.01f * Mathf.Max(a.tq10, b.tq10) * 0.1f), best = 0f, worst = 0f;
            int bestAt = 0, worstAt = 0, up = 0, down = 0, n = 0, firstUp = -1, lastDown = -1;
            for (int r = lo; r <= hi; r += Step, n++)
            {
                float d = b.At(r, false) - a.At(r, false);
                if (d > none) { up++; if (firstUp < 0) firstUp = r; }
                if (d < -none) { down++; lastDown = r; }
                if (d > best) { best = d; bestAt = r; }
                if (d < worst) { worst = d; worstAt = r; }
            }
            if (n == 0) return "";
            string B() => Mathf.RoundToInt(best) + " lb-ft at " + Thousands(bestAt);
            string W() => Mathf.RoundToInt(-worst) + " lb-ft at " + Thousands(worstAt);
            if (up == 0 && down == 0) return "The two runs lie on each other.";
            if (down == 0) return (up > n * 0.9f ? "Up all the way" : "Up from " + Thousands(firstUp)) + ", most by " + B() + ".";
            if (up == 0) return "Down" + (down > n * 0.9f ? " all the way" : "") + ", most by " + W() + ".";
            return lastDown < bestAt ? "Down by " + W() + ", up from " + Thousands(lastDown + Step) + ", most by " + B() + "."
                                     : "Up by " + B() + ", down by " + W() + ".";
        }
    }
}
