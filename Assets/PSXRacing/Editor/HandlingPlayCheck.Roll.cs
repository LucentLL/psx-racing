using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// R (ROLL-1222, the owner 12-22, slide 1): "Side to side weight transfer
    /// ... way too sensitive. Could probably be tuned down at least 50%. Then
    /// should be based on stock suspension ratings, and suspension upgrades."
    /// Five cars (a soft saloon, a 60s-70s muscle car, HIS Supra Mk3, a Miata,
    /// an R34; PSX_R_CARS="a|b" overrides) on the flat strip: PC136's lean, the
    /// new one, each suspension stage, worn struts, and one setup change at a
    /// time. Per run: the lean held at 0.5 and 0.8 g, an 80 km/h lane change,
    /// four small steering taps, a flick, and the skidpad (which must not move
    /// on a stock car). Writes PSXRacing_roll_runs.tsv, PSXRacing_roll_cars.tsv
    /// (every catalogue car's figure by stage) and, with PSX_R_SNAP=dir, a rear
    /// view of each at the same g. PSX_HANDLING_ONLY=R runs only this.
    /// </summary>
    public partial class HandlingPlayCheckRunner
    {
        struct RollRun
        {
            public string car, tag;
            public bool pc136, rates, full, snap;
            public int stage;
            public float damper;
            public CarSetup setup;
        }

        /// <summary>The body's lean on this step, both ways it can be read.</summary>
        struct RollStat { public float phys, seen, g, lift; public int n; }

        void RSnap(string tag)
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_R_SNAP");
            if (string.IsNullOrEmpty(dir) || car == null) return;
            // From behind, a level horizon, the owner's own angle (slide 1).
            var go = new GameObject("R rear cam");
            var c = go.AddComponent<Camera>();
            c.fieldOfView = 34f; c.nearClipPlane = 0.1f; c.farClipPlane = 3000f;
            Vector3 f = car.transform.forward; f.y = 0f; f.Normalize();
            Vector3 at = car.transform.position; at.y = surfaceY;
            go.transform.position = at - f * 6.6f + Vector3.up * 1.75f;
            go.transform.LookAt(at + Vector3.up * 0.62f, Vector3.up);
            Directory.CreateDirectory(dir);
            var tex = CarDotsShots.Render(c, null, false);
            File.WriteAllBytes(Path.Combine(dir, tag + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            Object.Destroy(go);
        }

        readonly List<Camera> rCams = new List<Camera>();
        /// <summary>The scene's own cameras draw only around a picture: on a
        /// loaded machine the drawing is most of the run's time, and nothing
        /// measured here looks at it.</summary>
        void RDraw(bool on)
        {
            if (rCams.Count == 0) foreach (var c in Camera.allCameras) rCams.Add(c);
            foreach (var c in rCams) if (c != null) c.enabled = on;
        }

        static void RSet(bool pc136, bool rates)
        {
            CarBodyLean.Pc136 = pc136;
            CarTune.SuspStageRates = rates;
        }

        IEnumerator RSwap(CarSpec spec, RollRun r, RaceHandoffApplier applier)
        {
            RSet(r.pc136, r.rates);
            RaceHandoff.CarSpecId = spec.id;
            RaceHandoff.CarPaintSkin = null;
            RaceHandoff.UpPower = RaceHandoff.UpWeight = RaceHandoff.UpBrakes = RaceHandoff.UpTires = 0;
            RaceHandoff.UpSuspension = r.stage;
            RaceHandoff.Supercharged = false; RaceHandoff.Welded = false; RaceHandoff.Setup = r.setup;
            RaceHandoff.DamperMult = r.damper;
            RaceHandoff.StartFuelPct = 100f;
            applier.SwapCar();
            for (int f = 0; f < 5; f++) yield return null;
            car = RaceManager.Instance != null && RaceManager.Instance.playerCar != null ? RaceManager.Instance.playerCar : car;
            car.manualMode = false;
            car.faultDamperMult = r.damper;
            cam = Object.FindFirstObjectByType<ChaseCamera>();
            wAudio = car.GetComponent<TireAudio>();
            wSmoke = car.GetComponent<TireSmoke>();
            wBody = car.GetComponent<CarBody>();
        }

        IEnumerator RBend(float gWant, float z, System.Action<RollStat> done, string snap)
        {
            float v80 = 80f / 3.6f, st = 0.05f;
            var s = new RollStat();
            yield return Place(z, 0f, v80);
            drive = true; steer = 0f;
            for (float t = 0f; t < 0.7f; t += step) { throttle = HoldThrottle(v80); yield return new WaitForFixedUpdate(); }
            for (float t = 0f; t < 4f; t += step)
            {
                if (snap != null && Mathf.Abs(t - 3.4f) < step * 0.5f) RDraw(true);
                st = Mathf.Clamp(st + (gWant - LatG()) * 0.25f * step, 0f, 1f);
                steer = st; throttle = HoldThrottle(v80);
                yield return new WaitForFixedUpdate();
                if (snap != null && Mathf.Abs(t - 3.7f) < step * 0.5f) { RSnap(snap); RDraw(false); }
                if (t < 3f) continue;
                s.phys += PhysRollDeg(); s.seen += ShellRollDeg(); s.g += LatG(); s.n++;
                s.lift += wBody != null && wBody.bodyRoot != null ? wBody.bodyRoot.localPosition.y - wBody.SeatPosition.y : 0f;
            }
            int n = Mathf.Max(1, s.n);
            s.phys /= n; s.seen /= n; s.g /= n; s.lift /= n;
            done(s);
        }

        /// <summary>
        /// A real bend of the stage at 50 km/h, on its own road and through the
        /// game's own chase camera: the lean must still be there to feel (the
        /// owner loves the feature). The car follows the road's right lane; the
        /// picture is taken at the bend's middle.
        /// </summary>
        IEnumerator RRoad(string who, string file, System.Action<string> line)
        {
            var path = RaceManager.Instance != null ? RaceManager.Instance.path : null;
            if (path == null || path.curvatures == null || cam == null) { HandlingPlayCheck.Note("R road: no path or no chase camera"); yield break; }
            // The bend: the longest run of waypoints that asks 0.4-0.7 g at 50 km/h.
            float v = 50f / 3.6f, kLo = 0.4f * 9.81f / (v * v), kHi = 0.7f * 9.81f / (v * v);
            int at = -1, bestLen = 0, run = 0;
            for (int i = 40; i < path.Count - 40; i++)
            {
                float k = Mathf.Abs(path.curvatures[i]);
                run = k >= kLo && k <= kHi ? run + 1 : 0;
                if (run > bestLen) { bestLen = run; at = i - run / 2; }
            }
            if (at < 0) { HandlingPlayCheck.Note("R road: no bend of 0.4-0.7 g at 50 km/h on this stage"); yield break; }
            float off = path.oneWayAt == null ? Mathf.Min(2.2f, path.roadWidth * 0.25f) : 0f;
            Vector3 Lane(int i) { Vector3 t = path.GetTangent(i); return path.GetPoint(i) + new Vector3(t.z, 0f, -t.x).normalized * off; }
            int from = path.Wrap(at - Mathf.RoundToInt(55f / Mathf.Max(1f, path.spacing)));
            drive = false; hand = false; throttle = brake = steer = 0f;
            RDraw(true);
            car.TeleportTo(Lane(from) + Vector3.up * 0.6f, path.GetRotation(from));
            for (int f = 0; f < 45; f++) yield return new WaitForFixedUpdate();
            car.SetRolling(v);
            cam.ForgetAim();
            drive = true;
            int near = from;
            bool shot = false;
            float pk = 0f, pkG = 0f, atShot = 0f, gShot = 0f;
            for (float t = 0f; t < 9f; t += step)
            {
                near = path.NearestIndex(car.transform.position, near, 8);
                Vector3 aim = car.transform.InverseTransformPoint(Lane(path.Wrap(near + Mathf.Max(2, Mathf.RoundToInt(9f / path.spacing)))));
                float ld = Mathf.Max(4f, new Vector2(aim.x, aim.z).magnitude), want = 2f * VFwd() * (aim.x / ld) / ld;
                float lockDeg = Mathf.Lerp(car.maxSteerLowSpeedDeg, car.maxSteerHighSpeedDeg, Mathf.Clamp01(VFwd() / car.steerSpeedFalloff));
                float ff = Mathf.Atan(car.wheelbase * want / Mathf.Max(3f, VFwd())) * Mathf.Rad2Deg / Mathf.Max(3f, lockDeg);
                steer = Mathf.Clamp(ff + (want - car.Body.angularVelocity.y) * 0.25f, -1f, 1f);
                throttle = HoldThrottle(v);
                yield return new WaitForFixedUpdate();
                pk = Mathf.Max(pk, Mathf.Abs(ShellRollDeg() - RoadRollDeg())); pkG = Mathf.Max(pkG, LatG());
                if (!shot && near >= at && LatG() > 0.3f)
                {
                    shot = true; atShot = ShellRollDeg() - RoadRollDeg(); gShot = LatG();
                    string dir = System.Environment.GetEnvironmentVariable("PSX_R_SNAP");
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                        var tex = CarDotsShots.Render(cam.GetComponent<Camera>(), Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                        File.WriteAllBytes(Path.Combine(dir, file + "_road50.png"), tex.EncodeToPNG());
                        Object.Destroy(tex);
                    }
                }
                if (near > at + 12) break;
            }
            RDraw(false);
            drive = false; steer = 0f; throttle = 0f;
            HandlingPlayCheck.Note("R road: " + who + " at 50 km/h through a bend of radius " + (1f / Mathf.Max(1e-4f, Mathf.Abs(path.curvatures[at]))).ToString("0") + " m (waypoint " + at + "): lean " +
                Mathf.Abs(atShot).ToString("0.00") + " deg against the road at " + gShot.ToString("0.00") + " g in the picture" + (shot ? "" : " - NO PICTURE, it did not get there") +
                ", most " + pk.ToString("0.00") + " deg at up to " + pkG.ToString("0.00") + " g");
            line(who + "\t" + gShot.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "\t" + Mathf.Abs(atShot).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>The road's own cross slope under the car, deg, signed like the shell's lean.</summary>
        float RoadRollDeg()
        {
            Vector3 n = Vector3.zero;
            for (int w = 0; w < 4; w++) if (car.wheelContacts[w].grounded) n += car.wheelContacts[w].normal;
            if (n.sqrMagnitude < 0.1f) return 0f;
            Vector3 r = Vector3.ProjectOnPlane(car.transform.right, n.normalized).normalized;
            return Mathf.Asin(Mathf.Clamp(r.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        IEnumerator TestR(System.Func<string, CarSpec> pick, RaceHandoffApplier applier)
        {
            string env = System.Environment.GetEnvironmentVariable("PSX_R_CARS");
            var names = !string.IsNullOrEmpty(env) ? env.Split('|')
                : new[] { "SUPRA 3.0GT Turbo A", "Taurus SHO", "Charger 440", "MX-5 Miata (NA) `89", "SKYLINE GT-R (R34)" };
            bool snaps = !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_R_SNAP"));
            float capWas = Time.captureDeltaTime;
            Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            Time.captureDeltaTime = 1f / 60f;   // game time by the frame, whatever this machine is doing
            if (snaps)
            {
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "R ground";
                CarDotsShots.W = 1920; CarDotsShots.H = 1080;
                Object.Destroy(ground.GetComponent<Collider>());
                ground.transform.position = new Vector3(0f, surfaceY + 0.005f, -8000f);
                ground.transform.localScale = new Vector3(300f, 1f, 1500f);
            }
            RCatalogue();
            File.Delete("PSXRacing_roll_road.tsv");

            var tsv = new StringBuilder("car\trun\tstage\tspring F\tspring R\tbar F\tbar R\tdamper F\tdamper R\tCG over road m\tstatic deg/g\troll Hz\troll damping" +
                "\tg A\tphys A\tseen A\tseen deg/g A\tg B\tphys B\tseen B\tseen deg/g B\tshell lift B cm" +
                "\tlane peak g\tlane seen peak\tlane swing back\ttaps peak g\ttaps seen p-p\ttaps seen deg/s max\tflick peak g\tflick phys peak\tflick seen peak\tflick deg/s max\tflick settle s" +
                "\tskidpad g\tbalance deg\tdive phys\tdive seen\n");
            // A shared sandbox is held for a set time: PSX_R_UNTIL (local
            // clock, "18:59:30") ends the driving, what is written stands and
            // the rest is named.
            string lim = System.Environment.GetEnvironmentVariable("PSX_R_UNTIL");
            var tEnd = string.IsNullOrEmpty(lim) ? System.DateTime.MaxValue : System.DateTime.Today + System.TimeSpan.Parse(lim, System.Globalization.CultureInfo.InvariantCulture);
            float lane = -1300f;
            RDraw(false);
            foreach (var name in names)
            {
                if (System.DateTime.Now > tEnd) { HandlingPlayCheck.Note("R: out of time before " + name + " (run it with PSX_R_CARS)"); continue; }
                var spec = pick(name);
                HandlingPlayCheck.Check(spec != null, "R: " + name + " is in the catalog with a model");
                if (spec == null) continue;
                var runs = new List<RollRun>
                {
                    new RollRun { tag = "PC136", pc136 = true, rates = false, full = true, damper = 1f, snap = true },
                    new RollRun { tag = "NEW", rates = true, full = true, damper = 1f, snap = true },
                };
                for (int k = 1; k <= CarTune.MaxStage; k++)
                    runs.Add(new RollRun { tag = "NEW stage " + k, rates = true, stage = k, damper = 1f, snap = k == 1 || k == 4 });
                runs.Add(new RollRun { tag = "PC136 stage 4", pc136 = true, rates = false, stage = 4, damper = 1f });
                runs.Add(new RollRun { tag = "NEW worn struts", rates = true, damper = FaultCatalog.DamperMultOf("strut_wear") });
                if (spec.name.Contains("SUPRA"))
                {
                    runs.Add(new RollRun { tag = "NEW front bar +", rates = true, damper = 1f, setup = new CarSetup { arbFront = 1f } });
                    runs.Add(new RollRun { tag = "NEW springs +", rates = true, damper = 1f, setup = new CarSetup { springFront = 1f, springRear = 1f } });
                    runs.Add(new RollRun { tag = "NEW height -", rates = true, damper = 1f, setup = new CarSetup { rideHeight = -1f } });
                }
                float was = 0f, now = 0f, wasPad = 0f, nowPad = 0f, wasTap = 0f, nowTap = 0f, last = 99f;
                foreach (var r in runs)
                {
                    if (System.DateTime.Now > tEnd) { HandlingPlayCheck.Note("R: out of time before " + spec.name + " " + r.tag); continue; }
                    lane += 160f;
                    if (lane > 1300f) lane = -1300f;
                    xLane = lane;
                    yield return RSwap(spec, r, applier);
                    var ride = BodyRoll.Of(car);
                    if (!r.pc136)
                    {
                        // The garage's figure (no car in the scene) is the race's.
                        var g0 = BodyRoll.Of(spec, new CarTune.Stages { suspension = r.stage }, r.setup);
                        HandlingPlayCheck.Check(Mathf.Abs(g0.rollDegPerG / ride.rollDegPerG - 1f) < 0.03f, "R: " + spec.name + " " + r.tag + ": the garage quotes the lean the road shows",
                                                g0.rollDegPerG.ToString("0.00") + " / " + ride.rollDegPerG.ToString("0.00") + " deg/g");
                    }
                    string file = spec.id + "_" + r.tag.Replace(" ", "_").Replace("+", "plus").Replace("-", "minus");
                    RollStat a = default, b = default;
                    if (r.full) yield return RBend(0.5f, -14000f, s => a = s, null);
                    yield return RBend(0.8f, -13000f, s => b = s, r.snap ? file + "_0.8g" : null);
                    float lanePk = 0f, laneG = 0f, laneBack = 0f, dive = 0f, divePhys = 0f;
                    if (r.full || r.damper < 1f)
                    {
                        float v80 = 80f / 3.6f;
                        yield return Place(-12000f, 0f, v80);
                        drive = true; steer = 0f;
                        for (float t = 0f; t < 1f; t += step) { throttle = HoldThrottle(v80); yield return new WaitForFixedUpdate(); }
                        for (float t = 0f; t < 4f; t += step)
                        {
                            steer = t < 2.5f ? 0.035f * Mathf.Sin(2f * Mathf.PI * t / 2.5f) : 0f;
                            throttle = HoldThrottle(v80);
                            yield return new WaitForFixedUpdate();
                            float sr = Mathf.Abs(ShellRollDeg());
                            if (t < 2.5f) { lanePk = Mathf.Max(lanePk, sr); laneG = Mathf.Max(laneG, LatG()); } else laneBack = Mathf.Max(laneBack, sr);
                        }
                    }
                    // four small corrections at 100 km/h: the key down for a tenth of a second, left and right
                    float tapHi = 0f, tapLo = 0f, tapRate = 0f, tapG = 0f, v100 = 100f / 3.6f, prev;
                    yield return Place(-11000f, 0f, v100);
                    drive = true; steer = 0f;
                    for (float t = 0f; t < 1f; t += step) { throttle = HoldThrottle(v100); yield return new WaitForFixedUpdate(); }
                    prev = ShellRollDeg();
                    for (float t = 0f; t < 2.6f; t += step)
                    {
                        int k = Mathf.FloorToInt(t / 0.5f);
                        steer = k < 4 && t - k * 0.5f < 0.1f ? (k % 2 == 0 ? 0.35f : -0.35f) : 0f;
                        throttle = HoldThrottle(v100);
                        yield return new WaitForFixedUpdate();
                        float sr = ShellRollDeg();
                        tapHi = Mathf.Max(tapHi, sr); tapLo = Mathf.Min(tapLo, sr);
                        tapRate = Mathf.Max(tapRate, Mathf.Abs(sr - prev) / step); prev = sr;
                        tapG = Mathf.Max(tapG, LatG());
                    }
                    // the flick: full key left, full key right, let go
                    float fkPk = 0f, fkPhys = 0f, fkRate = 0f, fkSettle = 0f, fkG = 0f;
                    yield return Place(-10000f, 0f, v100);
                    drive = true; steer = 0f;
                    for (float t = 0f; t < 1f; t += step) { throttle = HoldThrottle(v100); yield return new WaitForFixedUpdate(); }
                    prev = ShellRollDeg();
                    if (r.full && r.snap) RDraw(true);
                    for (float t = 0f; t < 3f; t += step)
                    {
                        steer = t < 0.35f ? 1f : t < 0.7f ? -1f : 0f;
                        throttle = 0.35f;
                        yield return new WaitForFixedUpdate();
                        float sr = ShellRollDeg();
                        fkPk = Mathf.Max(fkPk, Mathf.Abs(sr)); fkPhys = Mathf.Max(fkPhys, Mathf.Abs(PhysRollDeg())); fkG = Mathf.Max(fkG, LatG());
                        fkRate = Mathf.Max(fkRate, Mathf.Abs(sr - prev) / step); prev = sr;
                        if (Mathf.Abs(sr) > 0.3f) fkSettle = t;
                        if (r.full && r.snap && (Mathf.Abs(t - 0.42f) < step * 0.5f || Mathf.Abs(t - 0.80f) < step * 0.5f))
                            RSnap(file + (t < 0.6f ? "_flick1" : "_flick2"));
                        if (t > 0.85f && t < 0.9f) RDraw(false);
                    }
                    // the 40 mph skidpad: most g, balance (what must not move)
                    float best = 0f, bF = 0f, bR = 0f;
                    if (r.full || r.stage == 4)
                    {
                        yield return Place(-6000f, 0f, 40f * Mph);
                        drive = true;
                        bool past = false;
                        for (float t = 0f; t < 8f; t += step)
                        {
                            steer = Mathf.Clamp01(t / 8f); throttle = HoldThrottle(40f * Mph);
                            yield return new WaitForFixedUpdate();
                            float g = LatG();
                            if (t > 1f && best > 0.5f && g < best - 0.03f) past = true;
                            if (!past && t > 1f && g > best + 0.005f && BodySlipDeg() < 25f)
                            { best = g; bF = Mathf.Abs(car.frontSlipAngle) * Mathf.Rad2Deg; bR = Mathf.Abs(car.rearSlipAngle) * Mathf.Rad2Deg; }
                        }
                    }
                    if (r.full)
                    {
                        yield return Place(-9000f, 0f, v100);
                        drive = true; steer = 0f;
                        for (float t = 0f; t < 0.8f; t += step) { throttle = HoldThrottle(v100); yield return new WaitForFixedUpdate(); }
                        for (float t = 0f; t < 1.8f; t += step)
                        {
                            throttle = 0f; brake = 0.6f;
                            yield return new WaitForFixedUpdate();
                            dive = Mathf.Max(dive, Mathf.Abs(ShellPitchDeg()));
                            divePhys = Mathf.Max(divePhys, Mathf.Abs(Mathf.Asin(Mathf.Clamp(car.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg));
                        }
                        brake = 0f;
                    }
                    if (spec.name.Contains("SUPRA") && (r.full || r.stage == 4 && !r.pc136))
                        yield return RRoad(spec.name + " " + r.tag, file, s => File.AppendAllText("PSXRacing_roll_road.tsv", s + "\n"));
                    drive = false; steer = 0f; throttle = 0f;
                    float perA = Mathf.Abs(a.seen) / Mathf.Max(0.05f, a.g), perB = Mathf.Abs(b.seen) / Mathf.Max(0.05f, b.g);
                    string N(float v, string f = "0.00") => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);
                    tsv.Append(string.Join("\t", new[]
                    {
                        spec.name, r.tag, r.stage.ToString(), N(car.springRateFront / CarController.KgfPerMm), N(car.springRateRear / CarController.KgfPerMm),
                        N(car.antiRollFront, "0"), N(car.antiRollRear, "0"), N(car.damperFront * car.faultDamperMult, "0"), N(car.damperRear * car.faultDamperMult, "0"),
                        N(ride.cgOverRoad, "0.000"), N(ride.rollDegPerG), N(ride.rollHz), N(ride.rollDamping),
                        N(a.g), N(a.phys), N(a.seen), N(perA), N(b.g), N(b.phys), N(b.seen), N(perB), N(b.lift * 100f, "0.0"),
                        N(laneG), N(lanePk), N(laneBack), N(tapG), N(tapHi - tapLo), N(tapRate, "0.0"), N(fkG), N(fkPhys), N(fkPk), N(fkRate, "0.0"), N(fkSettle),
                        N(best, "0.000"), N(bF - bR, "0.0"), N(divePhys), N(dive),
                    })).Append('\n');
                    HandlingPlayCheck.Note("R " + spec.name + " " + r.tag + ": 0.8 g " + N(b.seen) + " deg (" + N(perB) + " deg/g, physics " + N(b.phys) + ", shell up " +
                        N(b.lift * 100f, "0.0") + " cm); taps " + N(tapHi - tapLo) + " deg p-p; flick " + N(fkPk) + " deg, " + N(fkRate, "0") + " deg/s; skidpad " + N(best, "0.000") + " g");
                    File.WriteAllText("PSXRacing_roll_runs.tsv", tsv.ToString());
                    if (r.tag == "PC136") { was = perB; wasPad = best; wasTap = tapHi - tapLo; }
                    if (r.tag == "NEW") { now = perB; nowPad = best; nowTap = tapHi - tapLo; last = perB; }
                    if (r.tag.StartsWith("NEW stage"))
                    {
                        HandlingPlayCheck.Check(perB <= last + 0.03f, "R: " + spec.name + " leans no more at suspension stage " + r.stage + " than one below", N(last) + " > " + N(perB) + " deg/g");
                        last = perB;
                    }
                    if (r.setup != null)
                        HandlingPlayCheck.Check(perB < now - 0.05f, "R: " + spec.name + " with " + r.tag.Substring(4) + " leans less than stock", N(now) + " > " + N(perB) + " deg/g");
                }
                if (was <= 0f || now <= 0f) continue;   // out of time
                HandlingPlayCheck.Check(now <= was * 0.5f + 0.01f, "R: " + spec.name + " leans at most half of PC136's at the same g", was.ToString("0.00") + " > " + now.ToString("0.00") + " deg/g");
                HandlingPlayCheck.Check(nowTap <= wasTap * 0.5f + 0.02f, "R: ...and at most half as much under small corrections", wasTap.ToString("0.00") + " > " + nowTap.ToString("0.00") + " deg peak to peak");
                HandlingPlayCheck.Check(Mathf.Abs(nowPad - wasPad) < 0.015f, "R: ...on the same grip", wasPad.ToString("0.000") + " / " + nowPad.ToString("0.000") + " g");
            }
            RDraw(true);
            RSet(false, true);
            RaceHandoff.Setup = null; RaceHandoff.UpSuspension = 0; RaceHandoff.DamperMult = 1f;
            Time.captureDeltaTime = capWas;
        }

        /// <summary>Every catalogue car's drawn lean by suspension stage, and
        /// the traffic's by class: no driving, the one derivation read out.</summary>
        static void RCatalogue()
        {
            var sb = new StringBuilder("id\tname\tyear\tdrive\tkg\tspring F\tspring R\tbuilt car\tstatic deg/g\tseen stock\tstage 1\tstage 2\tstage 3\tstage 4\troll Hz\troll damping\n");
            int none = 0, odd = 0;
            string oddOnes = "";
            foreach (var s in CarCatalog.All)
            {
                if (s.springF <= 0f || s.springR <= 0f || s.wdFront <= 0) none++;
                var r0 = BodyRoll.Of(s, default);
                sb.Append(s.id + "\t" + s.name + "\t" + s.modelYear + "\t" + s.drv + "\t" + s.kg + "\t" + s.springF + "\t" + s.springR + "\t" + (s.IsBuiltToTune ? 1 : 0) +
                          "\t" + r0.rollDegPerG.ToString("0.00") + "\t" + r0.DrawnDegPerG.ToString("0.00"));
                float prev = r0.DrawnDegPerG;
                bool up = false;
                for (int k = 1; k <= 4; k++)
                {
                    float d = BodyRoll.Of(s, new CarTune.Stages { suspension = k }).DrawnDegPerG;
                    if (d > prev + 0.005f) up = true;
                    prev = d;
                    sb.Append("\t" + d.ToString("0.00"));
                }
                if (up) { odd++; if (odd < 6) oddOnes += " " + s.name; }
                sb.Append("\t" + r0.rollHz.ToString("0.00") + "\t" + r0.rollDamping.ToString("0.00") + "\n");
            }
            sb.Append("\nTRAFFIC (derived from class and size)\tkind\twidth\theight\tdeg/g\n");
            var seen = new HashSet<string>();
            for (int i = 0; i < 48; i++)
            {
                string key = TrafficModels.CityKey(i);
                if (!seen.Add(key)) continue;
                var def = TrafficModels.Load(key);
                if (def == null) continue;
                float w = def.colliderSize.x * CarModelLibrary.WidthScale(def, 0), h = def.colliderCenter.y + def.colliderSize.y * 0.5f;
                sb.Append(key + "\t" + TrafficModels.KindNames[TrafficModels.KindOf(key)] + "\t" + w.ToString("0.00") + "\t" + h.ToString("0.00") + "\t" +
                          BodyRoll.TrafficDegPerG(TrafficModels.KindOf(key), w, h).ToString("0.00") + "\n");
            }
            File.WriteAllText("PSXRacing_roll_cars.tsv", sb.ToString());
            HandlingPlayCheck.Check(odd == 0, "R: no catalogue car leans more on a better suspension stage", odd + oddOnes);
            HandlingPlayCheck.Note("R: " + CarCatalog.All.Count + " catalogue cars, " + none + " without spring or weight data of their own");
        }
    }
}
