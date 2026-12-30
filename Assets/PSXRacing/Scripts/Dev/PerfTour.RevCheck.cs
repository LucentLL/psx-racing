using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PSXRacing
{
    /// <summary>
    /// THE ENGINE FOLLOWS THE PEDAL BEFORE GO (12-30; <c>stage=BlueRidge&amp;field=1&amp;pedals=4</c>, no card). PSX_REV_DO, any of: <c>paper</c> every car of the
    /// catalog, where ten places of the pedal hold its engine, by the rule before and by today's; <c>revs</c> a front, a rear and an all-wheel drive car on its mark, the
    /// trigger at 10 to 100 % and the key: gas alone, gas and brake in a race (a burnout may come of it), gas and brake at the strip; <c>go</c> the pedal held there
    /// through GO, on the flat and up 6 %: how it leaves; <c>gear</c> the box after a stop (PerfTour.GearCheck.cs); <c>creep</c> the automatic's converter.
    /// </summary>
    public partial class PerfTour
    {
#if ENABLE_INPUT_SYSTEM
        static readonly string[] RevCars = { "honda_ballade_sports_cr_x_1_5i__83", "sileighty__98", "audi_quattro__82" };
        static readonly float[] RevPedals = { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f };

        /// <summary>A plank in the air at the car's place, 16 x 500 m.</summary>
        void PlankMake()
        {
            int layer = 0; if (Physics.Raycast(car.transform.position + Vector3.up, Vector3.down, out var hit, 6f, car.SuspensionMask, QueryTriggerInteraction.Ignore)) layer = hit.collider.gameObject.layer;
            var go = new GameObject("Gear plank") { layer = layer }; go.AddComponent<BoxCollider>().size = new Vector3(16f, 1f, 500f); gearPlank = go.transform; var f = car.transform.forward; f.y = 0f; plankAlong = f.normalized; go.transform.position = car.transform.position + Vector3.up * 60f; PlankTilt(0f);
        }
        Vector3 plankAlong; void PlankTilt(float rise) { gearRise = rise; gearPlank.rotation = Quaternion.LookRotation((plankAlong + Vector3.up * rise * 0.01f).normalized); Physics.SyncTransforms(); }
        bool CarIs(string id) { var spec = CarCatalog.Get(id); if (spec == null) { FootSay("no car " + id); return false; } var shell = car.GetComponent<CarBody>(); if (shell != null) shell.ApplySpec(spec); car.ApplySpec(spec); car.faultAccelMult = 1f; car.manualMode = false; return true; }

        IEnumerator RevStart(string id)
        {
            FootSay($"AT {id}: {(car.activeSpec != null ? car.activeSpec.id : "?")}, manual box {car.manualMode}, reverse allowed {car.allowReverse}"); FootBegin(); footKeys = false; string todo = System.Environment.GetEnvironmentVariable("PSX_REV_DO") ?? "paper,revs,go"; PlankMake();
            var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) { hand.enabled = true; hand.inputEnabled = true; } car.allowReverse = true;
            if (todo.Contains("paper")) yield return RevPaper(); if (todo.Contains("revs")) yield return RevHeld(); if (todo.Contains("go")) yield return RevGo(); if (todo.Contains("creep")) yield return CreepAll(); if (todo.Contains("gear")) yield return GearAll();
            FootSay("REV CHECK DONE"); FootEnd();
        }

        IEnumerator RevPaper()
        {
            var old = new List<float>(); int cars = 0, bent = 0, dead = 0, oldDead = 0; string worst = ""; float[] lo = new float[10], hi = new float[10], sum = new float[10]; for (int k = 0; k < 10; k++) lo[k] = 9f; bool rule = LaunchModel.FollowPedal; float apart = 9f;
            foreach (var spec in CarCatalog.All)
            {
                car.ApplySpec(spec); car.faultAccelMult = 1f; car.GridRelease(); GearPut(); yield return new WaitForFixedUpdate(); car.GridHold(); yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate(); if (car.Grid != CarController.GridPhase.Held) { FootSay("PAPER " + spec.id + ": not on its mark"); continue; }
                cars++; LaunchModel.FollowPedal = false; float from = 0f; for (int k = 0; k < 10 && from == 0f; k++) if (car.GridRevsAt(RevPedals[k], car.idleRPM) > car.idleRPM + 100f) from = RevPedals[k]; old.Add(from); if (from > 0.45f || from == 0f) oldDead++;
                LaunchModel.FollowPedal = rule; float last = car.idleRPM; string row = ""; bool ok = true; for (int k = 0; k < 10; k++)
                {
                    float up = car.GridRevsAt(RevPedals[k], car.idleRPM, 10f), down = car.GridRevsAt(RevPedals[k], car.revLimitRPM - 60f, 15f), x = up / car.revLimitRPM; row += DN(up, "0") + " "; lo[k] = Mathf.Min(lo[k], x); hi[k] = Mathf.Max(hi[k], x); sum[k] += x;
                    if (up < last + (last < car.revLimitRPM - 250f ? 60f : -120f) || Mathf.Abs(up - down) > 150f) { ok = false; row += $"({DN(down, "0")} from above) "; } if (up <= car.idleRPM + 40f) { dead++; if (k == 9) FootSay($"PAPER {spec.id} never leaves its idle ({DN(car.idleRPM, "0")}, limit {DN(car.revLimitRPM, "0")}, {spec.eng} {spec.eType})"); } last = up;
                }
                if (!ok) { bent++; if (bent <= 12) FootSay($"PAPER NOT IN STEP {spec.id}: {row}(idle {DN(car.idleRPM, "0")}, limit {DN(car.revLimitRPM, "0")})"); }
                if (System.Array.IndexOf(RevCars, spec.id) >= 0) FootSay($"PAPER {spec.id}: before, the first tenth of the pedal that lifts it: {DN(from * 100f, "0")} %; now {row}idle {DN(car.idleRPM, "0")}, limit {DN(car.revLimitRPM, "0")}");
            }
            old.Sort(); string line = ""; for (int k = 0; k < 10; k++) line += $"{DN(RevPedals[k] * 100f, "0")} %: {DN(100f * lo[k], "0")} to {DN(100f * hi[k], "0")}, mean {DN(100f * sum[k] / Mathf.Max(1, cars), "0")}; ";
            FootSay($"PAPER {cars} cars. Before: the pedal had to be at {DN(old[0] * 100f, "0")} to {DN(old[old.Count - 1] * 100f, "0")} % (middle {DN(old[old.Count / 2] * 100f, "0")}) to lift the engine off its idle, {oldDead} cars need half or more. Now, revs as a share of the limit: {line}{bent} cars not in step, {dead} places of the pedal that do nothing");
        }

        IEnumerator RevHeld()
        {
            int bad = 0;
            foreach (string id in RevCars)
            {
                if (!CarIs(id)) continue; string who = car.activeSpec.drv; PlankTilt(0f);
                foreach (var (name, brake, strip, manual) in new[] { ("gas alone", 0f, false, false), ("gas and brake, a race", 1f, false, false), ("gas and brake, the strip", 1f, true, false), ("gas and brake, the strip, MANUAL", 1f, true, true) })
                {
                    string row = ""; float last = car.idleRPM; car.manualMode = manual;
                    foreach (float g in RevPedals)
                    {
                        if (manual && g != 0.3f && g != 0.5f && g != 0.6f) continue;
                        car.GridRelease(); footKeys = false; Foot(0f, 0f); GearPut(); yield return null; car.GridHold(); car.GridNoBurn = strip; yield return FootFor(0f, brake, 0.3f); float slip = 0f, sum = 0f; int n = 0; var at = car.transform.position;
                        for (float t = Time.time; Time.time - t < 2.6f;) { car.GridHold(); Foot(g, brake); yield return null; if (Time.time - t > 2.1f) { sum += car.currentRPM; slip = Mathf.Max(slip, car.GridSlip); n++; } }
                        float rpm = sum / Mathf.Max(1, n); row += $"{DN(g * 100f, "0")} % {DN(rpm, "0")}{(slip > 1f ? " (wheels " + DN(slip) + " m/s)" : "")}; "; bool step = rpm > last + (last < car.revLimitRPM - 400f ? 60f : -250f); if (!step && slip <= 1f) { row += "<- NOT; "; bad++; } if (slip <= 1f) last = rpm; if (Vector3.Distance(at, car.transform.position) > 0.05f) { row += "<- MOVED; "; bad++; }
                    }
                    FootSay($"REVS {who}, {name}: {row}marked {DN(car.LaunchLo, "0")} to {DN(car.LaunchHi, "0")}"); car.GridNoBurn = false;
                }
                car.manualMode = false; car.GridRelease(); footKeys = false; Foot(0f, 0f); GearPut(); car.GridHold(); car.GridNoBurn = true; footKeys = true; yield return FootFor(0f, 1f, 0.3f); float most = 0f; for (float t = Time.time; Time.time - t < 2f;) { car.GridHold(); Foot(1f, 1f); yield return null; most = Mathf.Max(most, car.currentRPM); }
                float down = Time.time; while (Time.time - down < 4f && car.currentRPM > car.idleRPM + 100f) { car.GridHold(); Foot(0f, 1f); yield return null; } FootSay($"REVS {who}, the keys: held {DN(most, "0")}, let go: idle after {DN(Time.time - down, "0.00")} s"); car.GridNoBurn = false; footKeys = false; car.GridRelease();
            }
            FootSay($"REVS DONE, {bad} NOT IN STEP");
        }

        IEnumerator RevGo()
        {
            int bad = 0;
            foreach (string id in RevCars)
            {
                if (!CarIs(id)) continue; string who = car.activeSpec.drv;
                foreach (float rise in new[] { 0f, 6f })
                {
                    string row = ""; PlankTilt(rise);
                    foreach (float g in RevPedals)
                    {
                        car.GridRelease(); Foot(0f, 0f); GearPut(); yield return null; car.GridHold(); for (float t = Time.time; Time.time - t < 2.2f;) { car.GridHold(); Foot(g, 0f); yield return null; }
                        float rpm = car.currentRPM, t0 = Time.time, slow = float.NaN, walk = float.NaN, least = 0f; car.GridGo(); while (Time.time - t0 < 6f && float.IsNaN(walk)) { Foot(g, 0f); yield return null; float v = car.forwardSpeed; least = Mathf.Min(least, v); if (float.IsNaN(slow) && v > 0.5f) slow = Time.time - t0; if (v > 3f) walk = Time.time - t0; }
                        bool ok = slow < 2f && least > -0.1f; if (!ok && !(rise > 0f && g < 0.15f)) bad++; row += $"{DN(g * 100f, "0")} % from {DN(rpm, "0")}: {(float.IsNaN(slow) ? "NOT AWAY, " + DN(car.forwardSpeed, "0.00") + " m/s" : DN(slow, "0.00") + " s")}/{(float.IsNaN(walk) ? "-" : DN(walk, "0.00"))}{(least < -0.02f ? " back " + DN(least, "0.00") : "")}; ";
                    }
                    FootSay($"GO {who}, {DN(rise, "0")} %, the pedal held through GO, seconds to 0.5 and to 3 m/s: {row}");
                }
            }
            FootSay($"GO DONE, {bad} NOT AWAY CLEANLY");
        }

        /// <summary>The automatic's converter: a light foot after a stop, both feet off at a walk, both feet off after a stop.</summary>
        IEnumerator CreepAll()
        {
            int bad = 0; void Say(string name, bool ok, string s) { if (!ok) bad++; FootSay($"CREEP {name}, {DN(gearRise, "0")} %: {(ok ? "OK" : "NOT OK")}: {s}"); }
            foreach (string id in RevCars)
            {
                if (!CarIs(id)) continue; string who = car.activeSpec.drv;
                foreach (float rise in new[] { 0f, 3f, 6f, 10f, -4f })
                {
                    PlankTilt(rise);
                    // stopped on the brake (short of reverse), then nothing: it stays
                    yield return GearStop(false); yield return FootFor(0f, 0.28f, 0.7f); var at = car.transform.position; yield return FootFor(0f, 0f, 4f); float moved = GearS(at); Say(who + ", stopped, both feet off", Mathf.Abs(moved) < 0.05f, $"moved {DN(moved, "0.00")} m in 4 s");
                    // the light foot
                    foreach (float g in new[] { 0.1f, 0.2f }) { yield return GearStop(false); yield return FootFor(0f, 0.28f, 0.7f); at = car.transform.position; float least = 0f, away = float.NaN, t0 = Time.time; while (Time.time - t0 < 5f) { Foot(g, 0f); yield return null; least = Mathf.Min(least, car.forwardSpeed); if (float.IsNaN(away) && car.forwardSpeed > 0.5f) away = Time.time - t0; } Say($"{who}, {DN(g * 100f, "0")} % gas from a stop", least > -0.15f, $"0.5 m/s after {DN(away, "0.00")} s, least {DN(least, "0.00")} m/s, {DN(car.forwardSpeed, "0.00")} m/s and {DN(GearS(at), "0.00")} m after 5 s"); }
                    // both feet off at a walk
                    footKeys = false; Foot(0f, 0f); GearPut(); yield return FootFor(0f, 0.25f, 0.6f); float w = Time.time; while (Time.time - w < 5f && car.forwardSpeed < 3.2f) { Foot(0.5f, 0f); yield return null; } yield return FootFor(0f, 0f, 9f); float v = car.forwardSpeed; at = car.transform.position; yield return FootFor(0f, 0f, 2f); float now = car.forwardSpeed; Say(who + ", both feet off at 3 m/s", Mathf.Abs(rise) > 0.1f || v > 1f && v < 2.6f, $"{DN(v, "0.00")} m/s after 9 s, {DN(now, "0.00")} m/s after 11 s");
                    // and it stops on the brake, and stays when the foot comes up at once
                    w = Time.time; while (Time.time - w < 6f && Mathf.Abs(car.forwardSpeed) > 0.1f) { Foot(0f, 0.28f); yield return null; } at = car.transform.position; yield return FootFor(0f, 0f, 3f); moved = GearS(at); Say(who + ", stopped out of the creep, the foot up at once", Mathf.Abs(moved) < 0.12f, $"stopped after {DN(Time.time - 3f - w)} s, moved {DN(moved, "0.00")} m in 3 s");
                }
                car.manualMode = true; PlankTilt(0f); footKeys = false; Foot(0f, 0f); GearPut(); w0 = Time.time; while (Time.time - w0 < 5f && car.forwardSpeed < 3.2f) { Foot(0.5f, 0f); yield return null; } yield return FootFor(0f, 0f, 9f); FootSay($"CREEP {who}, MANUAL, both feet off at 3 m/s: {DN(car.forwardSpeed, "0.00")} m/s after 9 s"); car.manualMode = false;
            }
            FootSay($"CREEP DONE, {bad} NOT OK");
        }
        float w0;
#else
        IEnumerator RevStart(string id) { yield break; }
#endif
    }
}
