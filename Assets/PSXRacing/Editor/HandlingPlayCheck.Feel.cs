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

        /// <summary>PSX_W_SNAP=dir: the chase camera's picture, as the
        /// camera draws it (EDITOR), to dir/tag.png.</summary>
        void WSnap(string tag)
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_W_SNAP");
            if (string.IsNullOrEmpty(dir) || cam == null) return;
            var c = cam.GetComponent<Camera>();
            if (c == null) return;
            System.IO.Directory.CreateDirectory(dir);
            var tex = CarDotsShots.Render(c, null, false);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, tag + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }
        string wTag;
        /// <summary>A front three-quarter view of the car (outside front corner), for the arch gaps.</summary>
        void WSnapQuarter(string tag)
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_W_SNAP");
            if (string.IsNullOrEmpty(dir) || car == null) return;
            var go = new GameObject("W quarter cam");
            var c = go.AddComponent<Camera>();
            c.fieldOfView = 40f; c.nearClipPlane = 0.1f; c.farClipPlane = 3000f;
            Vector3 at = car.transform.TransformPoint(new Vector3(0f, 0.55f, 0.3f));
            go.transform.position = car.transform.TransformPoint(new Vector3(-4.2f, 1.1f, 5.6f));
            go.transform.LookAt(at, Vector3.up);
            System.IO.Directory.CreateDirectory(dir);
            var tex = CarDotsShots.Render(c, null, false);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, tag + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            Object.Destroy(go);
        }
        readonly System.Collections.Generic.List<GameObject> posts = new System.Collections.Generic.List<GameObject>();
        /// <summary>Upright posts beside this lane (a vertical to read the lean against).</summary>
        void WPosts(float z0)
        {
            for (int k = 0; k < posts.Count; k++)
            {
                posts[k].SetActive(true);
                posts[k].transform.position = new Vector3(xLane + (k % 2 == 0 ? -6f : 6f), surfaceY + 0.6f, z0 + (k / 2) * 8f);
            }
        }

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
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_W_SNAP")))
            {
                // Something to see the lean against: a drawn ground on the strip
                // (no collider - the strip's own box carries the car).
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "W ground";
                CarDotsShots.W = 1600; CarDotsShots.H = 860;
                Object.Destroy(ground.GetComponent<Collider>());
                ground.transform.position = new Vector3(0f, surfaceY + 0.01f, -8000f);
                ground.transform.localScale = new Vector3(300f, 1f, 1500f);
                for (int k = -40; k <= 40; k++)
                {
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.Destroy(post.GetComponent<Collider>());
                    post.transform.localScale = new Vector3(0.15f, 1.2f, 0.15f);
                    post.name = "W post";
                    post.SetActive(false);
                    posts.Add(post);
                }
            }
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
                    wTag = spec.id + (on ? "_NEW" : "_OLD");
                    yield return WRun(spec.name + (on ? " NEW" : " OLD"));
                }
            }
            SetFeel(true);
        }

        IEnumerator WRun(string who)
        {
            var sb = new StringBuilder();
            // ---- 1. a steady bend at 80 km/h: 0.5 g, then a brisk 0.8 g ----
            float v80 = 80f / 3.6f;
            float steer05 = 0.1f;
            int aud, tot, p0;
            var lean = car.GetComponent<CarBodyLean>();
            foreach (float gWant in new[] { 0.5f, 0.8f })
            {
                yield return Place(gWant < 0.6f ? -14000f : -13000f, 0f, v80);
                drive = true; steer = 0f;
                for (float t = 0f; t < 1.0f; t += step) { throttle = HoldThrottle(v80); yield return new WaitForFixedUpdate(); }
                float st = 0.05f, sumG = 0f, sumPhys = 0f, sumShell = 0f, sumLean = 0f, sumLift = 0f; int nAvg = 0;
                aud = 0; tot = 0; p0 = Puffs();
                float maxUseC = 0f, held = 0f, camTilt = 0f, camShell = 0f; int nCam = 0;
                bool cockpit = gWant > 0.6f;
                for (float t = 0f; t < 6.5f; t += step)
                {
                    st = Mathf.Clamp(st + (gWant - LatG()) * 0.25f * step, 0f, 1f);
                    steer = st; throttle = HoldThrottle(v80);
                    yield return new WaitForFixedUpdate();
                    tot++; if (Audible()) aud++;
                    if (gWant < 0.6f && Mathf.Abs(t - 4.5f) < step * 0.5f) WSnap(wTag + "_bend");
                    if (cockpit && Mathf.Abs(t - 4.4f) < step * 0.5f) WSnapQuarter(wTag + "_quarter");
                    if (cockpit && Mathf.Abs(t - 5.0f) < step * 0.5f) ChaseCamera.SetView(ChaseCamera.View.Cockpit);
                    if (cockpit && t > 5.6f && cam != null)
                    {
                        camTilt += Mathf.Asin(Mathf.Clamp(cam.transform.right.y, -1f, 1f)) * Mathf.Rad2Deg; camShell += ShellRollDeg(); nCam++;
                        if (Mathf.Abs(t - 6.2f) < step * 0.5f) WSnap(wTag + "_cockpit");
                    }
                    if (lean != null) held = Mathf.Max(held, lean.HubHeldM);
                    if (t > 3.5f && t < 5.0f)
                    {
                        sumG += LatG(); sumPhys += PhysRollDeg(); sumShell += ShellRollDeg(); nAvg++;
                        sumLean += lean != null ? lean.LeanRollDeg : 0f;
                        sumLift += wBody != null && wBody.bodyRoot != null ? wBody.bodyRoot.localPosition.y - wBody.SeatPosition.y : 0f;
                        maxUseC = Mathf.Max(maxUseC, MaxUse());
                    }
                }
                nAvg = Mathf.Max(1, nAvg);
                float gAt = sumG / nAvg;
                if (gWant < 0.6f) steer05 = st;
                sb.Append(who + ": W bend 80 km/h (right) at " + gAt.ToString("0.00") + " g: physics roll " + (sumPhys / nAvg).ToString("+0.00;-0.00") +
                          " deg (" + (Mathf.Abs(sumPhys) / nAvg / Mathf.Max(0.05f, gAt)).ToString("0.0") + " deg/g), lean layer " + (sumLean / nAvg).ToString("+0.00;-0.00") +
                          ", DRAWN body " + (sumShell / nAvg).ToString("+0.00;-0.00") + " deg (" + (Mathf.Abs(sumShell) / nAvg / Mathf.Max(0.05f, gAt)).ToString("0.0") +
                          " deg/g), shell lifted " + (sumLift / nAvg * 100f).ToString("0.0") + " cm; tyre use " + (maxUseC * 100f).ToString("0") +
                          "%; squeal " + (100f * aud / Mathf.Max(1, tot)).ToString("0") + "% of the time, smoke " + (Puffs() - p0) + " puffs; drawn hub held under an arch max " +
                          (held * 100f).ToString("0.0") + " cm" +
                          (nCam > 0 ? "; COCKPIT horizon tilt " + (camTilt / nCam).ToString("+0.00;-0.00") + " deg against the body's " + (camShell / nCam).ToString("+0.00;-0.00") : "") + "\n");
                if (cockpit) ChaseCamera.SetView(ChaseCamera.View.Chase);
            }

            // ---- 1b. a keyboard lane change at 100 km/h (full key 0.35 s each way, as test P) ----
            {
                float v100 = 100f / 3.6f;
                yield return Place(-11000f, 0f, v100);
                drive = true; steer = 0f;
                for (float t = 0f; t < 1.5f; t += step) { throttle = HoldThrottle(v100); yield return new WaitForFixedUpdate(); }
                aud = 0; tot = 0; p0 = Puffs();
                float pk = 0f, pkUse = 0f, pkSlide = 0f, pkCam = 0f;
                ChaseCamera.SetView(ChaseCamera.View.Cockpit);
                for (float t = 0f; t < 4f; t += step)
                {
                    steer = t < 0.35f ? 1f : t < 0.7f ? -1f : 0f;
                    throttle = 0.35f;
                    yield return new WaitForFixedUpdate();
                    tot++; if (Audible()) aud++;
                    pk = Mathf.Max(pk, Mathf.Abs(ShellRollDeg())); pkUse = Mathf.Max(pkUse, MaxUse()); pkSlide = Mathf.Max(pkSlide, MaxSlide());
                    if (cam != null && t > 0.1f) pkCam = Mathf.Max(pkCam, Mathf.Abs(Mathf.Asin(Mathf.Clamp(cam.transform.right.y, -1f, 1f)) * Mathf.Rad2Deg));
                }
                ChaseCamera.SetView(ChaseCamera.View.Chase);
                sb.Append(who + ": W keyboard lane change 100 km/h: drawn roll peak " + pk.ToString("0.00") + " deg, COCKPIT horizon tilt peak " + pkCam.ToString("0.00") +
                          " deg, tyre use peak " + (pkUse * 100f).ToString("0") +
                          "%, slide peak " + pkSlide.ToString("0.0") + " m/s; squeal " + (100f * aud / Mathf.Max(1, tot)).ToString("0") +
                          "% of the time, smoke " + (Puffs() - p0) + " puffs\n");
            }

            // ---- 2. a lane change at 80 km/h (3.5 m in 2.5 s, about 0.35 g) ----
            yield return Place(-12000f, 0f, v80);
            WPosts(-11990f);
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
                if (Mathf.Abs(t - 0.75f) < step * 0.5f) WSnap(wTag + "_lane1");
                if (Mathf.Abs(t - 2.0f) < step * 0.5f) WSnap(wTag + "_lane2");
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
            if (posts.Count == 0) Object.Destroy(wall.GetComponent<MeshRenderer>());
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
                    if (Mathf.Abs(t - hitT - 0.2f) < step * 0.5f) WSnap(wTag + "_hit");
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
