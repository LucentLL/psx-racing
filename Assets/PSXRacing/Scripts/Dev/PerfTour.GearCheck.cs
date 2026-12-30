using System.Collections;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Part <c>gear</c> (12-30; needs no card): THE BOX AFTER A STOP, for the cure that every drive in the game feels. A front, a rear and an all-wheel drive car
    /// on a plank that is flat, rises 6 % and falls 6 %; pad and keyboard, pressed as devices: stop, stand on the brake one second and five, then a light or a full
    /// foot; the same without ever having been in reverse, to compare; backing up by the held brake; into a parking place and out; and the manual box.
    /// PSX_GEAR_FROM: the first case (a run that was cut off goes on).
    /// </summary>
    public partial class PerfTour
    {
#if ENABLE_INPUT_SYSTEM
        int gearCase, gearFrom, gearBad; Transform gearPlank; float gearRise;

        void GearPut()
        {
            var up = gearPlank.up; var p = gearPlank.position + up * 0.5f - gearPlank.forward * 20f; car.TeleportTo(p + up * 0.12f, Quaternion.LookRotation(gearPlank.forward, up)); car.currentGear = 1; car.currentRPM = car.idleRPM;
            if (car.Body != null) { car.Body.linearVelocity = Vector3.zero; car.Body.angularVelocity = Vector3.zero; }
        }
        bool GearDue(string kind) { var only = System.Environment.GetEnvironmentVariable("PSX_GEAR_ONLY"); return ++gearCase >= gearFrom && (string.IsNullOrEmpty(only) || only == kind) && !DragLate("gear from case " + gearCase + " on"); }
        void GearSay(string name, bool ok, string s) { if (!ok) gearBad++; FootSay($"GEAR {gearCase} {name}, {DN(gearRise, "0")} %: {(ok ? "OK" : "NOT OK")}: {s}"); }
        float GearS(Vector3 at) => Vector3.Dot(car.transform.position - at, gearPlank.forward);

        /// <summary>He comes to a stop on the brake.</summary>
        IEnumerator GearStop(bool keys)
        {
            footKeys = false; Foot(0f, 0f); GearPut(); yield return FootFor(0f, 0.25f, 0.6f); footKeys = keys; yield return FootFor(keys ? 1f : 0.6f, 0f, 1.2f);
            float w = Time.time; while (Time.time - w < 6f && car.forwardSpeed > 0.1f) { Foot(0f, 1f); yield return null; }
        }

        IEnumerator GearGo(string who, bool keys, float gas, float hold, float pedal)
        {
            if (!GearDue("go")) yield break; yield return GearStop(keys); yield return FootFor(0f, pedal, hold); int gear = car.currentGear; float v0 = car.forwardSpeed; yield return FootFor(0f, 0f, 0.3f);
            float t0 = Time.time, rest = float.NaN, first = float.NaN, least = float.MaxValue, away = float.NaN, v = 0f; Vector3 at = Vector3.zero;
            while (Time.time - t0 < 9f && (float.IsNaN(rest) || Time.time - rest < 4f) && float.IsNaN(away))
            {
                Foot(gas, 0f); yield return null; v = car.forwardSpeed; if (float.IsNaN(rest) && v > -0.12f) { rest = Time.time; at = car.transform.position; }
                if (float.IsNaN(first) && car.currentGear >= 1) first = Time.time; if (!float.IsNaN(first) && !float.IsNaN(rest)) least = Mathf.Min(least, v); if (v > 0.5f) away = Time.time;
            }
            if (float.IsNaN(rest)) { Foot(0f, 0f); FootSay($"GEAR {gearCase} {who}, brake for {DN(hold, "0")} s, then {DN(gas * 100f, "0")} %, {DN(gearRise, "0")} %: NOT JUDGED, still rolling back at {DN(v, "0.0")} m/s after 9 s of this gas"); yield break; }
            float moved = float.IsNaN(rest) ? float.NaN : GearS(at), late = first - rest; bool reversed = pedal > 0.3f && hold > 0.5f;
            bool came = !float.IsNaN(first) && !float.IsNaN(rest) && late < 0.1f, flat = Mathf.Abs(gearRise) < 0.1f, ok = came && (gear < 0) == reversed && (!flat || least > -0.13f && moved > -0.02f && (gas < 0.15f || !float.IsNaN(away)));
            Foot(0f, 0f); GearSay($"{who}, {(keys ? "keys" : "pad")}, brake {DN(pedal * 100f, "0")} % for {DN(hold, "0")} s, then {DN(gas * 100f, "0")} %", ok, $"gear {gear} and {DN(v0, "0.00")} m/s on the brake; stands {DN(rest - t0, "0.00")} s after the gas, a forward gear {DN(late, "0.00")} s after that; {(float.IsNaN(away) ? $"after {DN(Time.time - rest)} s {DN(v, "0.00")} m/s" : $"away in {DN(away - rest, "0.00")} s")}, least {DN(least, "0.00")} m/s, moved {DN(moved, "0.00")} m");
        }

        IEnumerator GearBack(string who, bool keys)
        {
            if (!GearDue("back")) yield break; yield return GearStop(keys); var at = car.transform.position; float t0 = Time.time, rev = float.NaN;
            while (Time.time - t0 < 3f) { Foot(0f, 1f); yield return null; if (float.IsNaN(rev) && car.currentGear < 0) rev = Time.time - t0; }
            float back = GearS(at), v = car.forwardSpeed, t1 = Time.time, stop = float.NaN; while (Time.time - t1 < 4f && float.IsNaN(stop)) { Foot(1f, 0f); yield return null; if (car.forwardSpeed > 0f) stop = Time.time - t1; }
            Foot(0f, 0f); GearSay($"{who}, {(keys ? "keys" : "pad")}, the brake kept for reverse", rev < 0.55f && back < -8f && stop < 3f, $"reverse after {DN(rev, "0.00")} s, {DN(back, "0.00")} m and {DN(v, "0.00")} m/s after 3 s, full gas stops it in {DN(stop, "0.00")} s");
        }

        /// <summary>Into a parking place and out: forward, back, forward, back, each by the pedal alone.</summary>
        IEnumerator GearPark(string who, bool keys)
        {
            if (!GearDue("park")) yield break; footKeys = false; GearPut(); yield return FootFor(0f, 0.25f, 0.6f); footKeys = keys; string way = ""; bool ok = true;
            for (int k = 0; k < 4; k++)
            {
                bool on = k % 2 == 0; var at = car.transform.position; float t0 = Time.time, wrong = 0f, turn = float.NaN, again = 0f; float g = keys ? 1f : 0.3f, b = keys ? 1f : 0.45f;
                while (Time.time - t0 < 8f) { float s = GearS(at); wrong = on ? Mathf.Min(wrong, s) : Mathf.Max(wrong, s); float go = on ? car.forwardSpeed : -car.forwardSpeed; if (float.IsNaN(turn) && go > 0.02f) turn = Time.time - t0; if (!float.IsNaN(turn)) again = Mathf.Min(again, go); if (on ? s > 1.2f : s < -1.2f) break; Foot(on ? g : 0f, on ? 0f : b); yield return null; }
                float took = Time.time - t0; ok &= took < 7.9f && again > -0.05f; way += $"{(on ? "forward" : "back")} 1.2 m in {DN(took)} s (first {DN(wrong, "0.00")} m rolled on, turned after {DN(turn)} s); ";
            }
            float w = Time.time; footKeys = false; while (Time.time - w < 4f && Mathf.Abs(car.forwardSpeed) > 0.1f) { if (car.currentGear < 0) Foot(0.28f, 0f); else Foot(0f, 0.28f); yield return null; }
            Foot(0f, 0f); GearSay($"{who}, {(keys ? "keys" : "pad")}, into a parking place", ok, way);
        }

        IEnumerator DragGear(CityWorld world)
        {
            int.TryParse(System.Environment.GetEnvironmentVariable("PSX_GEAR_FROM") ?? "", out gearFrom); gearCase = gearBad = 0; yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) { hand.enabled = true; hand.inputEnabled = true; } bool rev = car.allowReverse; car.allowReverse = true; car.manualMode = false; if (DragRun.Active != null) DragRun.Active.Tool = null; FootBegin(); var was = car.activeSpec; float worn = car.faultAccelMult;
            var go = new GameObject("Gear plank") { layer = CityWorld.RoadLayer }; go.AddComponent<BoxCollider>().size = new Vector3(16f, 1f, 500f); gearPlank = go.transform; var mid = dragSite.World(300f, -158f, 0f); mid.y = dragSite.Lawn(150f, -158f) + 45f; go.transform.position = mid;
            foreach (string id in new[] { "honda_ballade_sports_cr_x_1_5i__83", "sileighty__98", "audi_quattro__82" })
            {
                var spec = CarCatalog.Get(id); if (spec == null) { FootSay("GEAR no car " + id); continue; } var shell = car.GetComponent<CarBody>(); if (shell != null) shell.ApplySpec(spec); car.ApplySpec(spec); car.faultAccelMult = 1f; car.manualMode = false; string who = spec.drv;
                foreach (float rise in new[] { 0f, 6f, -6f })
                {
                    gearRise = rise; go.transform.rotation = Quaternion.LookRotation((dragSite.Down + Vector3.up * rise * 0.01f).normalized); Physics.SyncTransforms(); yield return null;
                    foreach (float g in new[] { 0.1f, 0.2f, 0.3f, 1f }) { yield return GearGo(who, false, g, 1f, 1f); yield return GearGo(who, false, g, 5f, 1f); yield return GearGo(who, false, g, 1f, 0.28f); }
                    yield return GearGo(who, true, 1f, 1f, 1f); yield return GearGo(who, true, 1f, 5f, 1f); yield return GearBack(who, false); yield return GearBack(who, true); yield return GearPark(who, false); yield return GearPark(who, true);
                    if (rise != 0f) continue; car.manualMode = true; int bad = gearBad;   // (the manual box is as it was: a light foot leaves its reverse gear no sooner than before)
                    yield return GearGo(who + " MANUAL", false, 0.2f, 1f, 1f); yield return GearGo(who + " MANUAL", false, 1f, 1f, 1f); yield return GearBack(who + " MANUAL", false); car.manualMode = false; gearBad = bad;
                }
            }
            FootSay($"GEAR DONE {gearCase} cases, {gearBad} NOT OK (the manual box is only shown)"); FootEnd(); Destroy(go); car.allowReverse = rev; var own = car.GetComponent<CarBody>(); if (was != null) { if (own != null) own.ApplySpec(was); car.ApplySpec(was); } car.faultAccelMult = worn; CrashStopGap.StartClean(car);
        }
#else
        IEnumerator DragGear(CityWorld world) { yield break; }
#endif
    }
}
