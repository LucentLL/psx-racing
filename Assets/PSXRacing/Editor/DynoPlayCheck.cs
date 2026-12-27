using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CHART AGAINST THE ROAD (dyno-1226): six cars driven flat out through one gear in the running game, on the flat strip
    /// of the top speed check. What the body gains in speed, with the air and the rolling put back, is what the wheels pushed
    /// with; through the gear and the wheel that is a torque at an rpm, and it has to lie on the car's dyno chart.
    ///
    /// Nothing is read off the engine: the speed and the revs of the car alone. A turbo's lag is a matter of time, not of rpm,
    /// and a gear on the road takes another time than the nine seconds on the rollers; so the chart's rule is stepped
    /// through the revs the road took (the "same sweep" column), and the printed chart itself is compared from where both have
    /// all their boost.
    ///
    ///   Unity -batchmode -nographics -executeMethod PSXRacing.EditorTools.DynoPlayCheck.Run (no -quit) -> PSXRacing_dyno_play_check.txt, .csv
    /// </summary>
    public static class DynoPlayCheck
    {
        internal static StringBuilder log, csv;
        internal static int failures;

        public static void Run()
        {
            log = new StringBuilder();
            csv = new StringBuilder("car,rpm,road_lbft,same_sweep_lbft,chart_lbft,boost\n");
            failures = 0;
            var scenes = EditorBuildSettings.scenes;
            int s = TrackCatalog.SceneIndex(TrackCatalog.CheckVenue);
            if (s < 0 || s >= scenes.Length || !File.Exists(scenes[s].path))
            {
                Check(false, "the venue " + TrackCatalog.At(TrackCatalog.CheckVenue).id + " is built");
                Finish();
                EditorApplication.Exit(1);
                return;
            }
            EditorSceneManager.OpenScene(scenes[s].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = TrackCatalog.CheckVenue;
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = true;
            RaceHandoff.CarSpecId = CarCatalog.All[0].id;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("DynoPlayCheckRunner").AddComponent<DynoPlayCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "THE ROAD LIES ON THE CHART." : failures + " FAILURE(S).");
            string at = Path.GetDirectoryName(Application.dataPath);
            File.WriteAllText(Path.Combine(at, "PSXRacing_dyno_play_check.txt"), log.ToString());
            File.WriteAllText(Path.Combine(at, "PSXRacing_dyno_play_check.csv"), csv.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class DynoPlayCheckRunner : MonoBehaviour
    {
        struct Go { public string why, name; public int stage; public bool kit, blower; public string fault; public float heat; }

        CarController car;
        bool hold;
        float heat = 1f;

        /// <summary>Nothing is looked at: without a card every camera writes a page of errors a frame.</summary>
        void Update() { foreach (var c in Camera.allCameras) c.enabled = false; }

        void FixedUpdate()
        {
            if (!hold || car == null) return;
            car.throttleInput = 1f;
            car.brakeInput = car.steerInput = 0f;
            car.handbrakeInput = false;
            car.heatAccelMult = heat;
            var tank = car.GetComponent<FuelTank>();
            if (tank != null) tank.percent = 100f;
        }

        static CarSpec Find(string name, System.Predicate<CarSpec> also)
        {
            foreach (var c in CarCatalog.All) if (c.name.Contains(name) && also(c) && CarModelLibrary.LoadFor(c) != null) return c;
            foreach (var c in CarCatalog.All) if (!c.IsRaceCar && also(c) && CarModelLibrary.LoadFor(c) != null) return c;
            return null;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            foreach (LogType kind in System.Enum.GetValues(typeof(LogType))) Application.SetStackTraceLogType(kind, StackTraceLogType.None);
            for (int i = 0; i < 25; i++) yield return null;
            var rm = RaceManager.Instance;
            car = rm != null ? rm.playerCar : null;
            var applier = DebugCarOps.LiveApplier();
            DynoPlayCheck.Check(car != null && applier != null, "there is a player car and the scene's applier");
            if (car == null || applier == null) { Done(); yield break; }
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) input.enabled = false;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var temp = car.GetComponent<EngineTemp>();
            if (temp != null) temp.enabled = false;

            var strip = new GameObject("DynoStrip") { layer = car.roadLayer };
            strip.transform.position = new Vector3(0f, 4000f, 0f);
            strip.AddComponent<BoxCollider>().size = new Vector3(2000f, 2f, 30000f);

            var runs = new[]
            {
                new Go { why = "no turbo, stock", name = "Honda CIVIC SiR-II", heat = 1f },
                new Go { why = "factory turbo, stage 1", name = "Mazda RX-7 Type RS (FD)", stage = 1, heat = 1f },
                new Go { why = "turbo kit, stage 2", name = "Honda CIVIC TYPE R", stage = 2, kit = true, heat = 1f },
                new Go { why = "Roots blower", name = "Shelby Mustang", blower = true, heat = 1f },
                new Go { why = "worn plugs", name = "Nissan 240SX", fault = "spark_plugs", heat = 1f },
                new Go { why = "overheating, 87 % left", name = "Nissan 240ZG", heat = 0.871f },
            };
            foreach (var run in runs)
            {
                var spec = Find(run.name, c => run.kit ? c.CanFitTurboKit : run.blower ? !c.IsForcedInduction && !c.IsBuiltToTune : run.why.StartsWith("factory") || run.fault != null ? c.IsTurbo : !c.IsForcedInduction);
                // the car as the garage has it, on the rollers
                var owned = new OwnedCar { id = "dyno", specId = spec.id, displayName = spec.name, turbo = run.kit, supercharged = run.blower };
                Upgrades.SetStage(owned, Upgrades.Kind.Power, run.stage);
                if (run.fault != null) owned.faults.Add(new CarFault { id = run.fault });
                float h = run.heat, fault = FaultCatalog.Aggregate_(owned).accelMult;
                var chart = Dyno.Measure(new LifeState { day = 24 }, owned, heat: (dt, load, over) => h);
                var rules = Dyno.EngineOf(owned, spec);

                // the same car on the road, as a race gets it (LifeHomeScreen.FillCarRequestFor)
                RaceHandoff.CarSpecId = spec.id;
                RaceHandoff.CarPaintSkin = null;
                RaceHandoff.UpPower = run.stage;
                RaceHandoff.UpWeight = RaceHandoff.UpBrakes = RaceHandoff.UpSuspension = RaceHandoff.UpTires = 0;
                RaceHandoff.Supercharged = run.blower;
                RaceHandoff.TurboKit = run.kit;
                RaceHandoff.Welded = false;
                RaceHandoff.Setup = null;
                RaceHandoff.StartFuelPct = 100f;
                RaceHandoff.AccelMult = fault;
                RaceHandoff.AccelShape = FaultCatalog.ShapeOf(owned);
                applier.SwapCar();
                heat = run.heat;
                car.faultAccelMult = fault;
                car.manualMode = true;
                string who = spec.name + " (" + run.why + ")";

                // the gear: high enough not to spin the wheels, low enough to pull to the limiter
                int gear = Mathf.Clamp(car.gearRatios.Length - 1, 1, car.gearRatios.Length);
                float Speed(float rpm, int g) => rpm / car.KinematicRPM(1f, g);
                float end = rules.limiter - 60f;
                while (gear > 2)
                {
                    float v = Speed(end, gear), push = Dyno.WheelLbft(rules, end, 1f, 1f, car.drivetrainEfficiency, fault, h) / Dyno.NmToLbft * car.gearRatios[gear - 1] * car.finalDrive / car.wheelRadius;
                    if (push > 1.3f * (car.dragCoefficient * v * v + car.rollingResistance)) break;
                    gear--;
                }
                float perNm = car.wheelRadius / (car.gearRatios[gear - 1] * car.finalDrive);
                car.TeleportTo(new Vector3(0f, 4001.6f, -14500f), Quaternion.identity);
                for (int f = 0; f < 10; f++) yield return new WaitForFixedUpdate();
                // rolling a little under the first point, then the pedal goes down
                car.SetRolling(Speed(chart.from - 250f, gear));
                car.currentGear = gear;
                car.currentRPM = chart.from - 250f;   // (SetRolling picked a lower gear, and its revs)
                hold = true;
                var t = new List<float>(); var rpms = new List<float>(); var v1 = new List<float>(); var boosts = new List<float>();
                float clock = 0f, step = Time.fixedDeltaTime;
                bool spun = false, moved = false;
                while (clock < 90f && car.transform.position.z < 14000f)
                {
                    yield return new WaitForFixedUpdate();
                    clock += step;
                    t.Add(clock); rpms.Add(car.currentRPM); v1.Add(Vector3.Dot(car.Body.linearVelocity, car.transform.forward)); boosts.Add(car.Boost);
                    spun |= car.wheelSpin > 0.05f && clock > 0.3f;
                    moved |= car.currentGear != gear;
                    if (car.currentRPM >= end) break;
                }
                hold = false;

                // the dyno's rule through the same revs in the same time
                var same = new float[t.Count];
                float boost = rules.HasTurbo ? boosts[0] : 1f;
                for (int i = 0; i < t.Count; i++)
                {
                    if (i > 0) boost = rules.StepBoost(boost, rpms[i], 1f, 1f, step);
                    same[i] = Dyno.WheelLbft(rules, rpms[i], 1f, boost, car.drivetrainEfficiency, fault, h);
                }
                float fullFrom = 0f;
                if (rules.HasTurbo) foreach (var m in Dyno.Pull(rules, car.drivetrainEfficiency, fault)) if (m.boost < 0.995f) fullFrom = m.rpm;
                float worst = 0f, worstChart = 0f, worstAt = 0f, chartAt = 0f;
                int points = 0, onChart = 0;
                for (float r = Mathf.Ceil((chart.from + 100f) / 250f) * 250f; r <= end - 80f; r += 250f)
                {
                    // the speed gained over the revs around this point
                    int a = rpms.FindIndex(x => x >= r - 75f), b = rpms.FindIndex(x => x >= r + 75f);
                    if (a < 1 || b < 0) continue;
                    if (b - a < 6) { int mid = (a + b) / 2; a = mid - 3; b = mid + 3; }
                    if (b >= t.Count) continue;
                    float acc = (v1[b] - v1[a]) / (t[b] - t[a]), v = 0f, rule = 0f, at = 0f;
                    for (int i = a + 1; i <= b; i++) { v += v1[i] / (b - a); rule += same[i] / (b - a); at += rpms[i] / (b - a); }
                    float road = (car.Body.mass * acc + car.dragCoefficient * v * v + car.rollingResistance) * perNm * Dyno.NmToLbft;
                    float off = road / rule - 1f, paper = chart.At(at, false);
                    points++;
                    if (Mathf.Abs(off) > Mathf.Abs(worst)) { worst = off; worstAt = r; }
                    bool full = !rules.HasTurbo || r > fullFrom && boosts[a] > 0.995f;
                    if (full && paper > 0f)
                    {
                        onChart++;
                        float o = road / paper - 1f;
                        if (Mathf.Abs(o) > Mathf.Abs(worstChart)) { worstChart = o; chartAt = r; }
                    }
                    DynoPlayCheck.csv.AppendLine(string.Format(CultureInfo.InvariantCulture, "\"{0}\",{1:0},{2:0.0},{3:0.0},{4:0.0},{5:0.00}", who, at, road, rule, paper, boosts[b]));
                }
                string P(float x) => (x * 100f).ToString("+0.00;-0.00", CultureInfo.InvariantCulture) + " %";
                DynoPlayCheck.Check(points > 10 && !spun && !moved && Mathf.Abs(worst) < 0.02f, who + ", gear " + gear + ": the road gives what the dyno's rule says",
                    points + " points, the worst " + P(worst) + " at " + worstAt + "; " + clock.ToString("0.0") + " s from " + rpms[0].ToString("0") + " to " + rpms[rpms.Count - 1].ToString("0") + (spun ? ", WHEELS SPUN" : "") + (moved ? ", CHANGED GEAR" : ""));
                DynoPlayCheck.Check(onChart > 5 && Mathf.Abs(worstChart) < 0.02f, who + ": and the printed chart" + (rules.HasTurbo ? " from " + fullFrom.ToString("0") + " rpm, where both have all their boost" : ""),
                    onChart + " points, the worst " + P(worstChart) + " at " + chartAt + "; chart " + chart.Hp + " hp, " + chart.Lbft + " lb-ft; \"" + chart.said + "\"");
                car.brakeInput = 1f;
                for (int f = 0; f < 5; f++) yield return new WaitForFixedUpdate();
            }
            Done();
        }

        void Done()
        {
            hold = false;
            RaceHandoff.ClearAll();
            DynoPlayCheck.Finish();
            EditorApplication.Exit(DynoPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
