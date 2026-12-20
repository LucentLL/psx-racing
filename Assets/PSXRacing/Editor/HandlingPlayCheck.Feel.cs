using System.Collections;
using System.Text;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// W (FEEL-1220, the owner 12-20): "Tire screech sound and tire smoke are
    /// too common" and "cars look very stiff when switching lanes, crashing".
    /// Three cars (a soft saloon, a sports coupe, a race car; PSX_W_CARS
    /// overrides), each run twice - OLD (the three LAB rows off) and NEW - on
    /// the flat strip: a steady 0.5 g bend at 80 km/h, an 80 km/h lane change,
    /// firm braking, a launch, the 40 mph skidpad ramp and a glancing hit on a
    /// wall. Logs the body's roll (the physics' and the drawn shell's), the
    /// share of time the squeal is audible and the smoke puffs emitted per
    /// phase, and the handling numbers that must not move.
    /// PSX_HANDLING_ONLY=W runs only this.
    /// </summary>
    public partial class HandlingPlayCheckRunner
    {
        const float AudibleLevel = 0.03f;
        TireAudio wAudio;
        TireSmoke wSmoke;
        CarBody wBody;

        float ShellRollDeg()
        {
            if (wBody == null || wBody.bodyRoot == null) return PhysRollDeg();
            float yaw = wBody.Def != null ? wBody.Def.bodyYaw : 0f;
            Quaternion q = wBody.bodyRoot.rotation * Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f));
            return Mathf.Asin(Mathf.Clamp((q * Vector3.right).y, -1f, 1f)) * Mathf.Rad2Deg;
        }
        float PhysRollDeg() => Mathf.Asin(Mathf.Clamp(car.transform.right.y, -1f, 1f)) * Mathf.Rad2Deg;
        float ShellPitchDeg()
        {
            if (wBody == null || wBody.bodyRoot == null) return 0f;
            float yaw = wBody.Def != null ? wBody.Def.bodyYaw : 0f;
            Quaternion q = wBody.bodyRoot.rotation * Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f));
            return Mathf.Asin(Mathf.Clamp((q * Vector3.forward).y, -1f, 1f)) * Mathf.Rad2Deg;
        }
        float LatG() => Mathf.Abs(Planar() * car.Body.angularVelocity.y) / 9.81f;
        float MaxUse()
        {
            float m = 0f;
            for (int w = 0; w < 4; w++) if (car.wheelContacts[w].grounded) m = Mathf.Max(m, car.wheelContacts[w].use);
            return m;
        }
        bool Audible() => wAudio != null && wAudio.Level > AudibleLevel;
        int Puffs() => wSmoke != null ? wSmoke.Emitted : 0;

        static void SetFeel(bool on)
        {
            TireAudio.AtLimit = on;
            TireSmoke.Held = on;
            CarBodyLean.Weight = on;
        }

        IEnumerator TestW(System.Func<string, CarSpec> pick, RaceHandoffApplier applier)
        {
            string env = System.Environment.GetEnvironmentVariable("PSX_W_CARS");
            var names = !string.IsNullOrEmpty(env) ? env.Split('|')
                : new[] { "Taurus SHO", "RX-7 Type R (FD, J) `91", "PENNZOIL" };
            float lane = -1300f;
            foreach (var name in names)
            {
                var spec = pick(name);
                HandlingPlayCheck.Check(spec != null, "W: " + name + " is in the catalog with a model");
                if (spec == null) continue;
                RaceHandoff.CarSpecId = spec.id;
                RaceHandoff.CarPaintSkin = null;
                RaceHandoff.UpPower = RaceHandoff.UpWeight = RaceHandoff.UpBrakes = RaceHandoff.UpSuspension = RaceHandoff.UpTires = 0;
                RaceHandoff.Supercharged = false; RaceHandoff.Welded = false; RaceHandoff.Setup = null;
                RaceHandoff.StartFuelPct = 100f;
                applier.SwapCar();
                for (int f = 0; f < 5; f++) yield return null;
                car = RaceManager.Instance != null && RaceManager.Instance.playerCar != null ? RaceManager.Instance.playerCar : car;
                car.manualMode = false;
                cam = Object.FindFirstObjectByType<ChaseCamera>();
                wAudio = car.GetComponent<TireAudio>();
                wSmoke = car.GetComponent<TireSmoke>();
                wBody = car.GetComponent<CarBody>();
                var sp = CarBodyLean.SprungOf(car);
                HandlingPlayCheck.Note("W " + spec.name + ": chassis " + car.massKg.ToString("0") + " kg springs " +
                    (car.springRateFront / CarController.KgfPerMm).ToString("0.0") + "/" + (car.springRateRear / CarController.KgfPerMm).ToString("0.0") +
                    " kgf/mm bars " + car.antiRollFront.ToString("0") + "/" + car.antiRollRear.ToString("0") + " N/m, CG over road " +
                    sp.hM.ToString("0.000") + " m: physics roll " + sp.rollDegPerG.ToString("0.00") + " deg/g (" + sp.rollHz.ToString("0.00") +
                    " Hz), pitch " + sp.pitchDegPerG.ToString("0.00") + " deg/g (" + sp.pitchHz.ToString("0.00") + " Hz), damping ratio " +
                    sp.zeta.ToString("0.00") + "; drawn target roll " + (sp.rollDegPerG * CarBodyLean.RollGain).ToString("0.00") +
                    " deg/g; squeal onset " + (TireAudio.OnsetFor(car) * 100f).ToString("0") + "% of grip");
                lane += 500f;
                if (lane > 1300f) lane = -800f;
                foreach (bool on in new[] { false, true })
                {
                    SetFeel(on);
                    xLane = lane + (on ? 150f : 0f);
                    yield return WRun(spec.name + (on ? " NEW" : " OLD"));
                }
            }
            SetFeel(true);
        }

        IEnumerator WRun(string who)
        {
            var sb = new StringBuilder();
            // ---- 1. a steady 0.5 g bend at 80 km/h ----
            float v80 = 80f / 3.6f;
            yield return Place(-14000f, 0f, v80);
            drive = true; steer = 0f;
            for (float t = 0f; t < 1.0f; t += step) { throttle = HoldThrottle(v80); yield return new WaitForFixedUpdate(); }
            float st = 0.05f, sumG = 0f, sumPhys = 0f, sumShell = 0f; int nAvg = 0, aud = 0, tot = 0;
            int p0 = Puffs();
            float maxUseC = 0f;
            for (float t = 0f; t < 5f; t += step)
            {
                st = Mathf.Clamp(st + (0.5f - LatG()) * 0.25f * step, 0f, 1f);
                steer = st; throttle = HoldThrottle(v80);
                yield return new WaitForFixedUpdate();
                tot++; if (Audible()) aud++;
                if (t > 3.5f) { sumG += LatG(); sumPhys += Mathf.Abs(PhysRollDeg()); sumShell += Mathf.Abs(ShellRollDeg()); nAvg++; maxUseC = Mathf.Max(maxUseC, MaxUse()); }
            }
            float g05 = sumG / Mathf.Max(1, nAvg);
            float steer05 = st;
            sb.Append(who + ": W bend 80 km/h at " + g05.ToString("0.00") + " g: physics roll " + (sumPhys / nAvg).ToString("0.00") +
                      " deg (" + (sumPhys / nAvg / Mathf.Max(0.05f, g05)).ToString("0.0") + " deg/g), DRAWN body " + (sumShell / nAvg).ToString("0.00") +
                      " deg (" + (sumShell / nAvg / Mathf.Max(0.05f, g05)).ToString("0.0") + " deg/g); tyre use " + (maxUseC * 100f).ToString("0") +
                      "%; squeal " + (100f * aud / Mathf.Max(1, tot)).ToString("0") + "% of the time, smoke " + (Puffs() - p0) + " puffs\n");

            // ---- 2. a lane change at 80 km/h (3.5 m in 2.5 s, about 0.35 g) ----
            yield return Place(-12000f, 0f, v80);
            drive = true; steer = 0f;
            for (float t = 0f; t < 1.5f; t += step) { throttle = HoldThrottle(v80); yield return new WaitForFixedUpdate(); }
            float amp = steer05 * 0.7f, pkShell = 0f, pkPhys = 0f, pkG = 0f, over = 0f, settle = 0f;
            aud = 0; tot = 0; p0 = Puffs();
            var trace = new StringBuilder();
            float nextT = 0f;
            for (float t = 0f; t < 5f; t += step)
            {
                steer = t < 2.5f ? amp * Mathf.Sin(2f * Mathf.PI * t / 2.5f) : 0f;
                throttle = HoldThrottle(v80);
                yield return new WaitForFixedUpdate();
                tot++; if (Audible()) aud++;
                float sr = ShellRollDeg();
                if (t < 2.5f) { pkShell = Mathf.Max(pkShell, Mathf.Abs(sr)); pkPhys = Mathf.Max(pkPhys, Mathf.Abs(PhysRollDeg())); pkG = Mathf.Max(pkG, LatG()); }
                else { over = Mathf.Max(over, Mathf.Abs(sr)); if (Mathf.Abs(sr) > 0.3f) settle = t - 2.5f; }
                if (t >= nextT) { trace.Append(" " + sr.ToString("+0.0;-0.0")); nextT += 0.25f; }
            }
            sb.Append(who + ": W lane change 80 km/h peak " + pkG.ToString("0.00") + " g: physics roll " + pkPhys.ToString("0.00") +
                      " deg, DRAWN body " + pkShell.ToString("0.00") + " deg; after the wheel is straight it swings to " + over.ToString("0.00") +
                      " deg and is within 0.3 deg " + settle.ToString("0.00") + " s later; squeal " + (100f * aud / Mathf.Max(1, tot)).ToString("0") +
                      "% of the time, smoke " + (Puffs() - p0) + " puffs; drawn roll every 0.25 s:" + trace + "\n");

            // ---- 3. firm braking, 0.6 pedal from 100 km/h for 2.5 s ----
            yield return Place(-10000f, 0f, 100f / 3.6f);
            drive = true; steer = 0f;
            for (float t = 0f; t < 1.0f; t += step) { throttle = HoldThrottle(100f / 3.6f); yield return new WaitForFixedUpdate(); }
            aud = 0; tot = 0; p0 = Puffs();
            float pkPitch = 0f, pkPhysPitch = 0f;
            for (float t = 0f; t < 2.5f; t += step)
            {
                throttle = 0f; brake = 0.6f;
                yield return new WaitForFixedUpdate();
                tot++; if (Audible()) aud++;
                pkPitch = Mathf.Max(pkPitch, Mathf.Abs(ShellPitchDeg()));
                pkPhysPitch = Mathf.Max(pkPhysPitch, Mathf.Abs(Mathf.Asin(Mathf.Clamp(car.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg));
            }
            brake = 0f;
            sb.Append(who + ": W firm brake (0.6 pedal) squeal " + (100f * aud / Mathf.Max(1, tot)).ToString("0") + "% of the time, smoke " +
                      (Puffs() - p0) + " puffs; dive physics " + pkPhysPitch.ToString("0.00") + " deg, DRAWN " + pkPitch.ToString("0.00") + " deg\n");

            // ---- 4. launch, full throttle 3 s ----
            yield return Place(-8000f, 0f, 0f);
            drive = true; steer = 0f; brake = 0f;
            aud = 0; tot = 0; p0 = Puffs();
            float v3 = 0f;
            for (float t = 0f; t < 3f; t += step)
            {
                throttle = 1f;
                yield return new WaitForFixedUpdate();
                tot++; if (Audible()) aud++;
                v3 = VFwd();
            }
            sb.Append(who + ": W launch 3 s full throttle: " + (v3 * 3.6f).ToString("0.0") + " km/h, squeal " + (100f * aud / Mathf.Max(1, tot)).ToString("0") +
                      "% of the time, smoke " + (Puffs() - p0) + " puffs\n");

            // ---- 5. the 40 mph skidpad ramp (as P): max g, where squeal and smoke start ----
            yield return Place(-6000f, 0f, 40f * Mph);
            drive = true;
            float best = 0f, sqG = -1f, sqUse = -1f, smG = -1f, bF = 0f, bR = 0f;
            bool past = false;
            p0 = Puffs();
            for (float t = 0f; t < 8f; t += step)
            {
                steer = Mathf.Clamp01(t / 8f); throttle = HoldThrottle(40f * Mph);
                yield return new WaitForFixedUpdate();
                float g = LatG();
                if (t > 1f && best > 0.5f && g < best - 0.03f) past = true;
                if (!past && t > 1f && g > best + 0.005f && BodySlipDeg() < 25f)
                { best = g; bF = Mathf.Abs(car.frontSlipAngle) * Mathf.Rad2Deg; bR = Mathf.Abs(car.rearSlipAngle) * Mathf.Rad2Deg; }
                if (sqG < 0f && t > 0.5f && Audible()) { sqG = g; sqUse = MaxUse(); }
                if (smG < 0f && Puffs() > p0) smG = g;
            }
            sb.Append(who + ": W skidpad 40 mph max " + best.ToString("0.00") + " g, balance " + (bF - bR).ToString("+0.0;-0.0") +
                      " deg (+ understeer); squeal starts at " + (sqG < 0f ? "never" : sqG.ToString("0.00") + " g (" + (sqG / Mathf.Max(0.1f, best) * 100f).ToString("0") +
                      "% of the max, tyre use " + (sqUse * 100f).ToString("0") + "%)") + ", smoke at " +
                      (smG < 0f ? "never" : smG.ToString("0.00") + " g") + "\n");

            // ---- 6. a glancing hit: 14 m/s at 10 deg into a wall ----
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "W wall";
            Object.Destroy(wall.GetComponent<MeshRenderer>());
            wall.transform.position = new Vector3(xLane + 4.5f, surfaceY + 0.8f, -4000f + 60f);
            wall.transform.localScale = new Vector3(0.6f, 1.6f, 120f);
            yield return Place(-4000f, 10f, 14f);
            drive = true; steer = 0f;
            float hitT = -1f, pkS = 0f, pkP = 0f, pkPitchH = 0f, setl = 0f;
            for (float t = 0f; t < 5f; t += step)
            {
                throttle = HoldThrottle(14f);
                yield return new WaitForFixedUpdate();
                if (hitT < 0f && car.transform.position.x > xLane + 4.5f - 0.3f - 1.0f) hitT = t;   // the side is about a metre off the centre
                if (hitT >= 0f && t - hitT < 2f)
                {
                    float sr = Mathf.Abs(ShellRollDeg());
                    pkS = Mathf.Max(pkS, sr); pkP = Mathf.Max(pkP, Mathf.Abs(PhysRollDeg()));
                    pkPitchH = Mathf.Max(pkPitchH, Mathf.Abs(ShellPitchDeg()));
                    if (sr > 0.5f) setl = t - hitT;
                }
            }
            Object.Destroy(wall);
            sb.Append(who + ": W hit at 14 m/s, 10 deg: " + (hitT < 0f ? "NO CONTACT" : "physics roll " + pkP.ToString("0.00") + " deg, DRAWN body " +
                      pkS.ToString("0.00") + " deg roll / " + pkPitchH.ToString("0.00") + " deg pitch, rocking under 0.5 deg after " + setl.ToString("0.00") + " s") + "\n");
            drive = false; steer = 0f; throttle = 0f;
            HandlingPlayCheck.Note(sb.ToString().TrimEnd('\n').Replace("\n", "\n  note "));
        }
    }
}
