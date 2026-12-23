using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Z. DO THE DRAWN WHEELS TURN AT THEIR CAR'S SPEED (owner 12-22: "the
    /// wheels/tires don't seem to rotate at the accurate speeds, matching their
    /// cars"). A front-drive, a rear-drive and a four-wheel-drive car, each with
    /// the wheels as PC136 drew them and as they are now: rolling with no slip
    /// (turns x circumference against the distance), a full-throttle launch
    /// (which axle runs ahead), a full stop with locked fronts, the lever at
    /// 60 km/h, and the numbers that must NOT move because the change is drawn
    /// only (stopping distance, skidpad). PSX_HANDLING_ONLY=Z.
    /// </summary>
    public partial class HandlingPlayCheckRunner
    {
        readonly double[] zAt = new double[4];
        void ZMark() { for (int w = 0; w < 4; w++) zAt[w] = car.WheelTurnedDeg(w); }
        /// <summary>Metres of tyre laid down by drawn wheel w since ZMark.</summary>
        float ZMetres(int w) => (float)((car.WheelTurnedDeg(w) - zAt[w]) * Mathf.Deg2Rad) * car.WheelRadiusOf(w);

        IEnumerator TestZ(System.Func<string, CarSpec> pick, RaceHandoffApplier applier)
        {
            float capWas = Time.captureDeltaTime;
            Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            Time.captureDeltaTime = 1f / 60f;
            ZReplay();
            var tsv = new StringBuilder("car\tdriven front share\twheels\troll error % FL\tFR\tRL\tRR\tlaunch: front turns/road\trear turns/road\tslippery launch: front turns/road\trear turns/road\tlocked s\tfront turned while locked, deg\tlever: rear turned, deg\tfront/road\tstop m\tskidpad g\n");
            string F(float v, string f = "0.00") => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);
            float lane = -1200f;
            RDraw(false);
            string env = System.Environment.GetEnvironmentVariable("PSX_Z_CARS");
            foreach (var name in !string.IsNullOrEmpty(env) ? env.Split('|') : new[] { "CIVIC SiR-II (EG)", "SUPRA 3.0GT Turbo A", "SKYLINE GT-R (R34)" })
            {
                var spec = pick(name);
                HandlingPlayCheck.Check(spec != null, "Z: " + name + " is in the catalog with a model");
                if (spec == null) continue;
                float stopWas = 0f, padWas = 0f;
                foreach (bool old in new[] { true, false })
                {
                    CarController.WheelTurn136 = old;
                    lane += 200f; xLane = lane;
                    yield return RSwap(spec, new RollRun { tag = "Z", rates = true, damper = 1f }, applier);
                    string who = "Z: " + spec.name + (old ? " (PC136 wheels)" : " (new wheels)");
                    float fd = car.frontDriveShare;

                    // rolling, no slip
                    float v60 = 60f / 3.6f, d = 0f;
                    yield return Place(-14000f, 0f, v60);
                    drive = true; steer = 0f;
                    for (float t = 0f; t < 1.5f; t += step) { throttle = HoldThrottle(v60); yield return new WaitForFixedUpdate(); }
                    ZMark();
                    for (float t = 0f; t < 3f; t += step) { throttle = HoldThrottle(v60); yield return new WaitForFixedUpdate(); d += VFwd() * step; }
                    var err = new float[4]; float worst = 0f;
                    for (int w = 0; w < 4; w++) { err[w] = (ZMetres(w) / Mathf.Max(1f, d) - 1f) * 100f; worst = Mathf.Max(worst, Mathf.Abs(err[w])); }
                    if (!old) HandlingPlayCheck.Check(worst < 1f, who + ": turns x circumference = distance within 1 percent when nothing slips", F(worst) + " %");

                    // full-throttle launch
                    yield return Place(-13000f, 0f, 0f);
                    drive = true; steer = 0f; throttle = 0f;
                    for (float t = 0f; t < 0.5f; t += step) yield return new WaitForFixedUpdate();
                    ZMark(); d = 0f; float spin = 0f;
                    for (float t = 0f; t < 2.5f; t += step) { throttle = 1f; yield return new WaitForFixedUpdate(); d += VFwd() * step; spin = Mathf.Max(spin, car.wheelSpin); }
                    float lf = (ZMetres(0) + ZMetres(1)) * 0.5f / Mathf.Max(1f, d), lr = (ZMetres(2) + ZMetres(3)) * 0.5f / Mathf.Max(1f, d);
                    if (!old)
                    {
                        if (fd < 0.01f) HandlingPlayCheck.Check(Mathf.Abs(lf - 1f) < 0.02f, who + ": rear drive, the fronts only roll at a launch", F(lf));
                        if (fd > 0.99f) HandlingPlayCheck.Check(Mathf.Abs(lr - 1f) < 0.02f, who + ": front drive, the rears only roll at a launch", F(lr));
                        if (spin > 0.5f) HandlingPlayCheck.Check(Mathf.Max(fd > 0.01f ? lf : 0f, fd < 0.99f ? lr : 0f) > 1.02f, who + ": the driven wheels run ahead when they spin (spin " + F(spin) + ")", F(lf) + " / " + F(lr));
                    }

                    // the same launch on a third of the grip: every layout spins its driven wheels here
                    yield return Place(-12000f, 0f, 0f);
                    float gripWas = car.gripBonus;
                    drive = true; steer = 0f; throttle = 0f;
                    for (float t = 0f; t < 0.5f; t += step) yield return new WaitForFixedUpdate();
                    car.gripBonus = gripWas * 0.35f;
                    ZMark(); d = 0f; spin = 0f;
                    for (float t = 0f; t < 2.5f; t += step) { throttle = 1f; yield return new WaitForFixedUpdate(); d += VFwd() * step; spin = Mathf.Max(spin, car.wheelSpin); }
                    car.gripBonus = gripWas; throttle = 0f;
                    float sf = (ZMetres(0) + ZMetres(1)) * 0.5f / Mathf.Max(1f, d), sr = (ZMetres(2) + ZMetres(3)) * 0.5f / Mathf.Max(1f, d);
                    if (!old)
                    {
                        HandlingPlayCheck.Check(spin > 0.5f, who + ": the slippery launch spins the driven wheels", F(spin));
                        // four driven: the axle with the most torque on the least load spins, the other may hold
                        if (fd > 0.01f && fd < 0.99f) HandlingPlayCheck.Check(Mathf.Max(sf, sr) > 1.05f && Mathf.Min(sf, sr) > 0.98f, who + ": slippery launch, four driven, the spinning axle runs ahead", F(sf) + " / " + F(sr));
                        else if (fd > 0.99f) HandlingPlayCheck.Check(sf > 1.05f, who + ": slippery launch, the driven fronts run ahead", F(sf));
                        else HandlingPlayCheck.Check(Mathf.Abs(sf - 1f) < 0.02f, who + ": slippery launch, the undriven fronts only roll", F(sf));
                        if (fd < 0.01f) HandlingPlayCheck.Check(sr > 1.05f, who + ": slippery launch, the driven rears run ahead", F(sr));
                        else if (fd > 0.99f) HandlingPlayCheck.Check(Mathf.Abs(sr - 1f) < 0.02f, who + ": slippery launch, the undriven rears only roll", F(sr));
                    }

                    // full pedal from 100 km/h
                    yield return Place(-11000f, 0f, 100f / 3.6f);
                    drive = true; steer = 0f;
                    for (float t = 0f; t < 1f; t += step) { throttle = HoldThrottle(100f / 3.6f); yield return new WaitForFixedUpdate(); }
                    float stop = 0f, lockedS = 0f, since = 0f; double turned = 0, a0 = 0;
                    throttle = 0f; brake = 1f;
                    for (float t = 0f; t < 8f && VFwd() > 0.5f; t += step)
                    {
                        a0 = car.WheelTurnedDeg(0);
                        yield return new WaitForFixedUpdate();
                        stop += VFwd() * step;
                        since = car.WheelLocked(0) ? since + step : 0f;
                        if (since > 0.12f) { lockedS += step; turned += System.Math.Abs(car.WheelTurnedDeg(0) - a0); }
                    }
                    brake = 0f;
                    if (!old && lockedS > 0f) HandlingPlayCheck.Check(turned < 0.5, who + ": a locked front wheel stands still (" + F(lockedS) + " s locked)", turned.ToString("0.0") + " deg");

                    // the lever at 60 km/h
                    yield return Place(-9000f, 0f, v60);
                    drive = true; steer = 0f; throttle = 0f;
                    for (float t = 0f; t < 0.5f; t += step) yield return new WaitForFixedUpdate();
                    hand = true;
                    for (float t = 0f; t < 0.15f; t += step) yield return new WaitForFixedUpdate();
                    ZMark(); d = 0f;
                    for (float t = 0f; t < 0.8f; t += step) { yield return new WaitForFixedUpdate(); d += VFwd() * step; }
                    float hr = (float)System.Math.Max(System.Math.Abs(car.WheelTurnedDeg(2) - zAt[2]), System.Math.Abs(car.WheelTurnedDeg(3) - zAt[3])), hf = (ZMetres(0) + ZMetres(1)) * 0.5f / Mathf.Max(0.5f, d);
                    hand = false;
                    if (!old) HandlingPlayCheck.Check(hr < 0.5f, who + ": the lever holds the rears still at 60 km/h", F(hr, "0.0") + " deg");

                    // the 40 mph skidpad
                    float best = 0f; bool past = false;
                    yield return Place(-6000f, 0f, 40f * Mph);
                    drive = true;
                    for (float t = 0f; t < 8f; t += step)
                    {
                        steer = Mathf.Clamp01(t / 8f); throttle = HoldThrottle(40f * Mph);
                        yield return new WaitForFixedUpdate();
                        float g = LatG();
                        if (t > 1f && best > 0.5f && g < best - 0.03f) past = true;
                        if (!past && t > 1f && g > best + 0.005f && BodySlipDeg() < 25f) best = g;
                    }
                    drive = false; steer = throttle = 0f;
                    if (old) { stopWas = stop; padWas = best; }
                    else
                    {
                        HandlingPlayCheck.Check(Mathf.Abs(stop - stopWas) < 0.3f, who + ": the stop from 100 km/h has not moved (drawn only)", F(stopWas) + " > " + F(stop) + " m");
                        HandlingPlayCheck.Check(Mathf.Abs(best - padWas) < 0.01f, who + ": the skidpad has not moved (drawn only)", F(padWas, "0.000") + " > " + F(best, "0.000") + " g");
                    }
                    tsv.AppendLine(string.Join("\t", spec.name, F(fd), old ? "PC136" : "NEW", F(err[0]), F(err[1]), F(err[2]), F(err[3]), F(lf), F(lr), F(sf), F(sr),
                        F(lockedS), turned.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), F(hr, "0.0"), F(hf), F(stop), F(best, "0.000")));
                    File.WriteAllText("PSXRacing_roll_wheels.tsv", tsv.ToString());
                }
            }
            CarController.WheelTurn136 = false;
            RSet(false, true);
            RDraw(true);
            Time.captureDeltaTime = capWas;
        }

        /// <summary>The replay: a wheel's turn read back whole, and between two samples it goes the way the car went.</summary>
        static void ZReplay()
        {
            var go = new GameObject("Z wheel");
            float off = 0f;
            for (float a = -175f; a <= 175f; a += 5f)
            {
                go.transform.localRotation = Quaternion.Euler(a, 0f, 0f);
                off = Mathf.Max(off, Mathf.Abs(Mathf.DeltaAngle(a, RaceReplay.RollOf(go.transform))));
            }
            Object.Destroy(go);
            HandlingPlayCheck.Check(off < 0.1f, "Z: the replay reads a wheel's turn back whole, all the way round", off.ToString("0.00") + " deg");
            const float gap = 1f / RaceReplay.SampleHz;
            float bad = 0f;
            for (float v = 2f; v <= 85f; v += 1f)
                for (int side = 0; side < 2; side++)
                {
                    float sign = side == 0 ? -1f : 1f, turn = v * gap / 0.31f * Mathf.Rad2Deg * sign, at = 40f;
                    var a = new RaceReplay.Frame { forwardSpeed = v }; var b = new RaceReplay.Frame { forwardSpeed = v };
                    float r0 = Mathf.DeltaAngle(0f, at), r1 = Mathf.DeltaAngle(0f, at + turn);
                    if (side == 0) { a.roll0 = r0; b.roll0 = r1; } else { a.roll1 = r0; b.roll1 = r1; }
                    var m = RaceReplay.Lerp(a, b, 0.5f, gap);
                    bad = Mathf.Max(bad, Mathf.Abs(Mathf.DeltaAngle(at + turn * 0.5f, side == 0 ? m.roll0 : m.roll1)));
                }
            HandlingPlayCheck.Check(bad < 1f, "Z: between two replay samples a wheel turns forwards from 5 to 190 mph", bad.ToString("0.00") + " deg off");
        }
    }
}
