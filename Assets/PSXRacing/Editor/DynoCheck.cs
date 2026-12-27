using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DYNO MEASURES WHAT THE CAR DRIVES WITH (dyno-1226).
    ///
    /// 1. The engine's numbers moved out of CarController into <see cref="EngineCurve"/>, for the drive, the start and the dyno
    ///    together. <see cref="Old"/> is the code as it stood before that (8873e32d), frozen here: every car in the catalog, at
    ///    every power stage, as it is, with a blower, with a turbo kit, must give the same numbers to the last bit.
    /// 2. The folder, the discs, the sheet and the words keep their own rules.
    ///
    ///   Unity -batchmode -nographics -executeMethod PSXRacing.EditorTools.DynoCheck.Run -> PSXRacing_dyno_check.txt
    /// </summary>
    public static class DynoCheck
    {
        const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static StringBuilder log;
        static int failures;

        static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
            bool was = Dyno.On;
            foreach (var part in new Action[] { Numbers, Shape, Words, Folder, Off })
            {
                log.AppendLine(part.Method.Name.ToUpperInvariant());
                try { part(); }
                catch (Exception e) { failures++; log.AppendLine("  FAIL " + part.Method.Name + " THREW " + e); }
            }
            Dyno.On = was;
            log.AppendLine(failures == 0 ? "DYNO CHECK: ALL PASSED." : "DYNO CHECK: " + failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_dyno_check.txt"), log.ToString());
            Debug.Log(log.ToString());
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        // =================== 1. old against new ===================

        /// <summary>CarController's engine as it was before EngineCurve, line for line.</summary>
        sealed class Old
        {
            public float[] curveRPM, curveNm;
            public float powerScale, idleRPM, redlineRPM, revLimitRPM, turboOffBoost, Boost, drivetrainEfficiency, wheelRadius, finalDrive;
            public bool supercharged;
            public int turboStage;
            public bool HasTurbo => turboOffBoost < 0.999f;

            public Old(CarSpec spec, CarTune.Stages tune, bool blower, bool turboKit)
            {
                supercharged = blower;
                tune = CarTune.BoughtOf(spec.IsBuiltToTune, tune);
                if (spec.IsBuiltToTune) { supercharged = false; turboKit = false; }
                if (!spec.CanFitTurboKit) turboKit = false;
                if (turboKit) supercharged = false;
                spec.Decode();
                redlineRPM = spec.redline; revLimitRPM = spec.RevLimitRPM; idleRPM = spec.idleRPM;
                if (spec.curveRPM != null && spec.curveRPM.Length >= 2)
                {
                    curveRPM = spec.curveRPM;
                    powerScale = spec.hp > 0
                        ? spec.HpAtStage(tune.power, turboKit) / (float)spec.hp
                        : 1f;
                    if (Mathf.Abs(powerScale - 1f) < 1e-4f) curveNm = spec.curveNm;
                    else
                    {
                        curveNm = new float[spec.curveNm.Length];
                        for (int i = 0; i < curveNm.Length; i++) curveNm[i] = spec.curveNm[i] * powerScale;
                    }
                }
                turboStage = CarTune.Clamp(tune.power);
                turboOffBoost = spec.OnTurboPath(turboKit)
                    ? CarTune.TurboOffBoost(spec.hp, spec.HpAtStage(tune.power, turboKit), spec.IsTurbo)
                    : 1f;
                Boost = HasTurbo ? 0f : 1f;
            }

            public float GetTorqueAtRPM(float rpm) => RawTorqueAtRPM(rpm) * (supercharged ? CarTune.BlowerBoost(rpm, idleRPM, redlineRPM) : 1f);

            float RawTorqueAtRPM(float rpm)
            {
                if (rpm <= curveRPM[0])
                    return curveNm[0] * Mathf.InverseLerp(0f, curveRPM[0], rpm);
                for (int i = 0; i < curveRPM.Length - 1; i++)
                {
                    if (rpm > curveRPM[i + 1]) continue;
                    float f = Mathf.InverseLerp(curveRPM[i], curveRPM[i + 1], rpm);
                    return Mathf.Lerp(curveNm[i], curveNm[i + 1], f);
                }
                return curveNm[curveNm.Length - 1];
            }

            public float TurboTorqueMult(float currentRPM, float pedal, float dt)
            {
                if (!HasTurbo) { Boost = 1f; return 1f; }
                float frac = Mathf.Clamp01((currentRPM - idleRPM) / Mathf.Max(redlineRPM - idleRPM, 1f));
                float target = pedal > 0.1f ? CarTune.BoostAvailable(frac, turboStage) * Mathf.Clamp01(pedal * 1.25f) : 0f;
                float rate = target > Boost ? CarTune.SpoolRate(frac, turboStage) : CarTune.BoostBleedRate;
                Boost = Mathf.MoveTowards(Boost, target, rate * dt);
                return turboOffBoost + (1f - turboOffBoost) * Boost;
            }

            public float TractionForce(float currentRPM, float accelPedal, float turboMult, float ratio, float faultAccelMult, float heatAccelMult)
            {
                float torque = GetTorqueAtRPM(currentRPM) * accelPedal * turboMult;
                return torque * ratio * finalDrive * drivetrainEfficiency /
                                wheelRadius * faultAccelMult * heatAccelMult;
            }

            public float GridTorque(float rpm, float pedal, bool loaded, float dt, float faultAccelMult, float heatAccelMult)
            {
                float mult = 1f;
                if (!HasTurbo) Boost = 1f;
                else
                {
                    float frac = Mathf.Clamp01((rpm - idleRPM) / Mathf.Max(redlineRPM - idleRPM, 1f));
                    float target = pedal > 0.1f ? CarTune.BoostAvailable(frac, turboStage) * Mathf.Clamp01(pedal * 1.25f) * (loaded ? 1f : CarController.GridFreeBoost) : 0f;
                    Boost = Mathf.MoveTowards(Boost, target, (target > Boost ? CarTune.SpoolRate(frac, turboStage) : CarTune.BoostBleedRate) * dt);
                    mult = turboOffBoost + (1f - turboOffBoost) * Boost;
                }
                return GetTorqueAtRPM(rpm) * mult * faultAccelMult * heatAccelMult;
            }

            public float GridOldTorque(float r, float pedal, float faultAccelMult, float heatAccelMult)
            {
                float mult = HasTurbo ? turboOffBoost + (1f - turboOffBoost) * Boost : 1f;
                return r >= revLimitRPM - 50f ? 0f : GetTorqueAtRPM(r) * pedal * mult * faultAccelMult * heatAccelMult;
            }

            public float GridSettledTorque(float rpm, float faultAccelMult, float heatAccelMult)
            {
                float mult = 1f;
                if (HasTurbo)
                    mult = turboOffBoost + (1f - turboOffBoost) *
                           CarTune.BoostAvailable(Mathf.Clamp01((rpm - idleRPM) / Mathf.Max(redlineRPM - idleRPM, 1f)), turboStage);
                return GetTorqueAtRPM(rpm) * mult * faultAccelMult * heatAccelMult;
            }
        }

        static CarController Bench()
        {
            var go = new GameObject("DynoCheckCar") { hideFlags = HideFlags.HideAndDontSave };
            go.AddComponent<Rigidbody>();
            var car = go.AddComponent<CarController>();
            typeof(CarController).GetMethod("Awake", Inst)?.Invoke(car, null);
            return car;
        }

        static T Of<T>(CarController car, string method) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), car, typeof(CarController).GetMethod(method, Inst));

        static void Numbers()
        {
            var car = Bench();
            var turbo = Of<Func<float, float, float>>(car, "TurboTorqueMult");
            var settled = Of<Func<float, float>>(car, "GridSettledTorque");
            var oldStart = Of<Func<float, float>>(car, "GridOldTorque");
            var start = Of<Func<float, bool, float, float>>(car, "GridTorque");
            var gridState = typeof(CarController).GetField("gridState", Inst);
            var scale = typeof(CarController).GetField("powerScale", Inst);
            var gridCar = typeof(CarController).GetField("gridCar", Inst);
            float worst = 0f;
            string where = "";
            long compared = 0, unlike = 0;
            void Same(float a, float b, string what)
            {
                compared++;
                if (a.Equals(b)) return;
                unlike++;
                float d = Mathf.Abs(a - b) / Mathf.Max(1e-3f, Mathf.Abs(a));
                if (float.IsNaN(d) || d > worst) { worst = float.IsNaN(d) ? 1e9f : d; where = what + ": " + a.ToString("R") + " / " + b.ToString("R"); }
            }
            int builds = 0, kits = 0, blowers = 0, turbos = 0;
            // the flat pedal, a half one, one lifted: the boost climbs, holds less, bleeds
            float[] pedals = { 1f, 1f, 1f, 0.5f, 1f, 0f, 0.09f, 1f };
            const float Fault = 0.85f * 0.93f, Heat = 0.871f, Dt = 0.02f;
            foreach (var spec in CarCatalog.All)
                for (int stage = 0; stage <= CarTune.MaxStage; stage++)
                    for (int kind = 0; kind < 3; kind++)
                    {
                        var tune = new CarTune.Stages { power = stage };
                        car.supercharged = kind == 1;
                        car.turboKit = kind == 2;
                        car.ApplySpec(spec, tune);
                        car.faultAccelMult = Fault;
                        car.heatAccelMult = Heat;
                        var old = new Old(spec, tune, kind == 1, kind == 2) { finalDrive = car.finalDrive, drivetrainEfficiency = car.drivetrainEfficiency, wheelRadius = car.wheelRadius };
                        var menu = EngineCurve.Of(spec, tune, kind == 1, kind == 2);
                        string who = spec.name + " stage " + stage + (kind == 1 ? " + blower" : kind == 2 ? " + turbo kit" : "");
                        builds++;
                        if (car.supercharged) blowers++; else if (kind == 2 && car.HasTurbo && !spec.IsTurbo) kits++; else if (car.HasTurbo) turbos++;
                        Same(old.powerScale, (float)scale.GetValue(car), who + " power scale");
                        Same(old.powerScale, menu.scale, who + " power scale, dyno");
                        Same(old.turboOffBoost, car.turboOffBoost, who + " off boost");
                        Same(old.turboOffBoost, menu.offBoost, who + " off boost, dyno");
                        Same(old.turboStage, menu.stage, who + " stage, dyno");
                        Same(old.revLimitRPM, menu.limiter, who + " limiter, dyno");
                        Same(old.Boost, car.Boost, who + " boost at rest");
                        float dynoBoost = old.Boost, ratio = car.gearRatios[Mathf.Min(1, car.gearRatios.Length - 1)];
                        int k = 0;
                        for (float r = 0f; r <= old.revLimitRPM + 200f; r += 100f, k++)
                        {
                            float pedal = pedals[k % pedals.Length];
                            Same(old.GetTorqueAtRPM(r), car.GetTorqueAtRPM(r), who + " torque at " + r);
                            Same(old.GetTorqueAtRPM(r), menu.Steady(r), who + " dyno's torque at " + r);
                            Same(old.GridSettledTorque(r, Fault, Heat), settled(r), who + " start, settled, at " + r);
                            // the drive: the boost first, then the push
                            car.currentRPM = r;
                            float a = old.TurboTorqueMult(r, pedal, Dt), b = turbo(pedal, Dt);
                            Same(a, b, who + " turbo share at " + r);
                            Same(old.Boost, car.Boost, who + " boost at " + r);
                            var e = car.Engine;
                            float push = old.TractionForce(r, pedal, a, ratio, Fault, Heat);
                            Same(push, EngineCurve.Push(e.Crank(r, pedal, b), ratio, car.finalDrive, car.drivetrainEfficiency, car.wheelRadius, e.Faults(r, Fault), Heat), who + " push at " + r);
                            // and the dyno's own steps
                            dynoBoost = menu.StepBoost(dynoBoost, r, pedal, 1f, Dt);
                            Same(old.Boost, dynoBoost, who + " dyno's boost at " + r);
                            Same(push, EngineCurve.Push(menu.Crank(r, pedal, menu.Share(dynoBoost)), ratio, car.finalDrive, car.drivetrainEfficiency, car.wheelRadius, menu.Faults(r, Fault), Heat), who + " dyno's push at " + r);
                            // the start
                            var g = new LaunchModel.Car { gear = 10f, radius = 0.3f, oldHold = r, idle = 0f, limit = 1e6f };
                            gridCar.SetValue(car, g);
                            car.forwardSpeed = 0f;
                            Same(old.GridOldTorque(r, pedal, Fault, Heat), oldStart(pedal), who + " old start at " + r);
                            gridState.SetValue(car, new LaunchModel.State { rpm = r });
                            Same(old.GridTorque(r, pedal, k % 3 != 0, Dt, Fault, Heat), start(pedal, k % 3 != 0, Dt), who + " start at " + r);
                            dynoBoost = car.Boost;
                        }
                    }
            UnityEngine.Object.DestroyImmediate(car.gameObject);
            Check(CarCatalog.All.Count > 300, "the whole catalog", CarCatalog.All.Count + " cars, " + builds + " builds: " + turbos + " with a factory turbo, " + kits + " with a kit, " + blowers + " with a blower");
            Check(unlike == 0 || worst < 1e-6f, "the old formula and the shared one give the same: drive, start, dyno, every 100 rpm",
                  compared + " numbers compared, " + unlike + " differ" + (unlike > 0 ? ", the most by " + (worst * 100f).ToString("G3") + " % at " + where : ""));
        }

        /// <summary>The place for the faults' shape: flat today; a shape moves the power along the revs.</summary>
        static void Shape()
        {
            var spec = CarCatalog.All[0];
            var e = EngineCurve.Of(spec, default, false, false);
            var car = Car(spec, "spark_plugs");
            Check(FaultCatalog.ShapeOf(car) == null, "no fault has a shape yet: flat, as before");
            Check(e.Faults(e.idle, 0.8f) == 0.8f && e.Faults(e.redline, 0.8f) == 0.8f, "with no shape the share is the same at every rpm");
            e.faultShape = new[] { 1.1f, 1f, 0.9f };
            Check(Mathf.Abs(e.Faults(e.idle, 0.8f) - 0.88f) < 1e-5f && Mathf.Abs(e.Faults(0.5f * (e.idle + e.redline), 0.8f) - 0.8f) < 1e-5f && Mathf.Abs(e.Faults(e.redline + 500f, 0.8f) - 0.72f) < 1e-5f,
                  "a shape put there is used: more at the bottom, less at the top");
        }

        // =================== 2. the rules ===================

        static OwnedCar Car(CarSpec spec, string fault = null, float miles = 98200f)
        {
            var c = new OwnedCar { id = "c1", specId = spec.id, displayName = spec.name, odoMiles = miles };
            if (fault != null) c.faults.Add(new CarFault { id = fault });
            return c;
        }

        static CarSpec Named(Predicate<CarSpec> p) { foreach (var c in CarCatalog.All) if (p(c)) return c; return CarCatalog.All[0]; }

        /// <summary>What the operator says is on the paper, never the reason.</summary>
        static void Words()
        {
            var s = new LifeState { day = 24 };
            var na = Named(c => c.name.Contains("240SX") && !c.IsForcedInduction);
            var sound = Dyno.Measure(s, Car(na));
            log.AppendLine("  note " + sound.car + ", " + sound.engine + ": " + sound.Hp + " hp at " + sound.hpRpm + ", " + sound.Lbft + " lb-ft at " + sound.tqRpm + "   " + sound.said);
            Check(sound.name == "BASELINE" && sound.said.StartsWith("Pulls clean"), "a sound car's first run", sound.name + ": " + sound.said);
            Check(sound.Hp < na.hp * 0.9863f && sound.Hp > na.hp * 0.80f, "at the wheels it is under the catalog's figure", sound.Hp + " of " + na.hp);
            var names = new HashSet<string>();
            string bad = null;
            foreach (var id in new[] { "spark_plugs", "timing_belt", "intake_manifold", "o2_sensor", "exhaust_rust", FaultIds.UsedEngineWorn })
            {
                var r = Dyno.Measure(s, Car(na, id));
                float share = FaultCatalog.Aggregate_(Car(na, id)).accelMult;
                log.AppendLine("  note " + id + " x" + share.ToString("0.00") + ": " + r.Hp + " hp, " + r.Lbft + " lb-ft   " + r.said);
                names.Add(r.said);
                if (share < 0.985f && !(r.said.Contains("everywhere"))) bad = id + ": " + r.said;
                foreach (var w in new[] { "plug", "leak", "miss", "slip", "clutch", "worn", "timing", "spark", "fuel" }) if (r.said.ToLowerInvariant().Contains(w)) bad = id + ": " + r.said;
                if (Mathf.Abs(r.hp10 - sound.hp10 * share) > 2f) bad = id + ": " + r.hp10 + " is not " + share + " of " + sound.hp10;
            }
            Check(bad == null, "faults cost the same at every rpm, and he says just that and no reason", bad ?? names.Count + " different lines");
            // the lines are true for every car: the peak he names is the chart's
            int lines = 0, wide = 0;
            string far = null, long_ = "";
            foreach (var c in CarCatalog.All)
                foreach (bool kit in new[] { false, true })
                {
                    if (kit && !c.CanFitTurboKit) continue;
                    var oc = Car(c);
                    oc.turbo = kit;
                    if (kit) Upgrades.SetStage(oc, Upgrades.Kind.Power, CarTune.MaxStage);
                    var r = Dyno.Measure(s, oc);
                    lines++;
                    if (!r.said.StartsWith("Pulls clean")) far = c.name + ": " + r.said;
                    if (r.said.Contains("tails off") && r.HpAt(r.Count - 1) > 0.99f * r.hp10 * 0.1f) far = c.name + ": " + r.said;
                    if (r.said.Contains("at the limiter") && r.HpAt(r.Count - 1) < 0.96f * r.hp10 * 0.1f) far = c.name + ": " + r.said;
                    int best = 0;
                    for (int i = 0; i < r.Count; i++) if (r.HpAt(i) > r.HpAt(best)) best = i;
                    if (Mathf.Abs(r.RpmAt(best) - r.hpRpm) > 101f || Mathf.Abs(r.HpAt(best) - r.hp10 * 0.1f) > 0.01f * r.hp10 * 0.1f + 0.2f) far = c.name + ": the peak " + r.hpRpm + " is not the chart's " + r.RpmAt(best);
                    if (r.engine.Length > long_.Length) long_ = r.engine;
                    if (r.Hp >= 1000) wide++;
                }
            Check(far == null, "every car, stock and with a big turbo kit: the peak and the words agree with the points", far ?? lines + " runs, longest engine line: " + long_ + ", " + wide + " over 1,000 hp");
        }

        /// <summary>Names, the forty places, the discs, the sheet.</summary>
        static void Folder()
        {
            var s = new LifeState { day = 24 };
            var na = Named(c => c.name.Contains("240SX") && !c.IsForcedInduction);
            var car = Car(na, "spark_plugs");
            DynoRun Go() { var r = Dyno.Measure(s, car); Dyno.Keep(s, r); return r; }
            var one = Go();
            var two = Go();
            car.faults.Clear();
            s.day++;
            var three = Go();
            Upgrades.SetStage(car, Upgrades.Kind.Power, 1);
            var four = Go();
            s.day++;
            var five = Go();
            string got = string.Join(" / ", new[] { one.name, two.name, three.name, four.name, five.name });
            Check(one.name == "BASELINE" && two.name == "REPEAT" && three.name == "AFTER REPAIR" && four.name == "AFTER " + Upgrades.PowerStageName(na, false, 1) && five.name == "CHECKUP", "a run is named by what was done", got);
            Check(one.lbft10.Count == two.lbft10.Count && one.hp10 == two.hp10, "the same car gives the same run");
            Check(three.hp10 > one.hp10 && four.hp10 > three.hp10, "the repair and the part show", one.Hp + ", " + three.Hp + ", " + four.Hp + " hp");
            log.AppendLine("  note 1 to 3: " + Dyno.Difference(one, three) + "   3 to 4: " + Dyno.Difference(three, four) + "   3 to 1: " + Dyno.Difference(three, one));

            var disc = Dyno.Burn(s, new List<DynoRun> { one, three }, out _);
            var sheet = Dyno.Sheet(s, new List<DynoRun> { one, three });
            DynoRun gone = null;
            for (int i = 0; i < 40; i++) gone = Dyno.Keep(s, Dyno.Measure(s, car)) ?? gone;
            Check(s.dynoRuns.Count == Dyno.RunsKept && !s.dynoRuns.Contains(one) && gone != null, "the computer keeps " + Dyno.RunsKept + ", the oldest goes", s.dynoRuns.Count);
            Check(disc.runs.Count == 2 && disc.runs[0].lbft10.Count == one.lbft10.Count && !ReferenceEquals(disc.runs[0], one), "the disc still has it");
            var paper = Dyno.OnPaper(sheet);
            Check(sheet.kind == "dyno" && sheet.edition == 1 && paper.Count == 2 && paper[0].hp10 == one.hp10 && paper[1].said == three.said, "so has the sheet of paper", sheet.title);
            Check(s.discs.Count == 0, "the dyno's disc is not among the discs the video store buys");
            for (int i = 0; i < 60; i++) Dyno.Burn(s, new List<DynoRun> { three }, out _);
            Check(s.dynoDiscs.Count == Dyno.DiscsKept && Dyno.Burn(s, new List<DynoRun> { three }, out string why) == null && why.Length > 0, "the rack holds " + Dyno.DiscsKept, s.dynoDiscs.Count);
            Check(Dyno.Burn(s, new List<DynoRun>(), out _) == null, "nothing picked, nothing burned");

            s.prints.Add(sheet);
            string json = JsonUtility.ToJson(s);
            var back = JsonUtility.FromJson<LifeState>(json);
            Check(JsonUtility.ToJson(back) == json && back.dynoRuns.Count == Dyno.RunsKept && back.dynoDiscs[0].runs[0].hp10 == one.hp10 && Dyno.OnPaper(back.prints[0]).Count == 2, "all of it comes back from the save",
                  "a run " + JsonUtility.ToJson(three).Length + " letters, forty " + JsonUtility.ToJson(new Box { r = s.dynoRuns }).Length);
            var before = JsonUtility.FromJson<LifeState>("{\"day\":5,\"money\":70}");
            Check(before.dynoRuns != null && before.dynoRuns.Count == 0 && before.dynoDiscs.Count == 0, "a save from before the dyno has an empty folder");
        }
        [Serializable] class Box { public List<DynoRun> r; }

        /// <summary>The row is OFF as delivered, and off nothing of the dyno is on the computer.</summary>
        static void Off()
        {
            Check(!LabDefault(), "the row DYNO SHOP is OFF as delivered");
            Dyno.On = false;
            Check(!Dyno.Up, "off: no folder on the computer");
        }

        static bool LabDefault()
        {
            foreach (var row in LabSwitches.Rows()) if (row.id == "dyno") return row.Default;
            throw new Exception("there is no row dyno");
        }
    }
}
