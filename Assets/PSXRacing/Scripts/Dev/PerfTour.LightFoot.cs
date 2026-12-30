using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace PSXRacing
{
    /// <summary>
    /// A LIGHT FOOT AFTER A STOP (12-30). At the drag strip a brake held at rest put the box into reverse, and a light gas did not get it out again. Is that so on
    /// the road as well? Pad and keyboard pressed as devices, through PlayerCarInput: drive, stop, stand on the brake as at a red light, then a little gas. And
    /// reversing by the held brake, that must stay what it was. <c>drag=light</c>: in the city; <c>stage=BlueRidge&amp;field=1&amp;pedals=2</c>: at the start of a race
    /// (PSX_RACEFLOW=1, PSX_LAUNCHREVS=1), the brake held through GO.
    /// </summary>
    public partial class PerfTour
    {
#if ENABLE_INPUT_SYSTEM
        Gamepad footPad; bool footKeys; InputSettings.BackgroundBehavior footWas;

        void FootBegin()
        {
            footWas = InputSystem.settings.backgroundBehavior; InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            if (footPad == null) footPad = InputSystem.AddDevice<Gamepad>("LightFootPad"); footPad.MakeCurrent();
        }

        void FootEnd() { Foot(0f, 0f); if (footPad != null) InputSystem.RemoveDevice(footPad); footPad = null; InputSystem.settings.backgroundBehavior = footWas; }

        void Foot(float gas, float brake)
        {
            if (!footKeys) { InputSystem.QueueStateEvent(footPad, new GamepadState { rightTrigger = gas, leftTrigger = brake }); PedalKeys(); return; }
            InputSystem.QueueStateEvent(footPad, new GamepadState()); if (gas > 0f && brake > 0f) PedalKeys(Key.W, Key.S); else if (gas > 0f) PedalKeys(Key.W); else if (brake > 0f) PedalKeys(Key.S); else PedalKeys();
        }

        /// <summary>The whole car by the hands: the pad's stick and triggers, or W S A D pressed and let go four times a second for as long as the foot and the wheel ask for.</summary>
        void Hands(float gas, float brake, float wheel)
        {
            if (brake > 0f && car.forwardSpeed < 0.3f && !car.OnMark) brake = 0f;   // (the brake held in a car that stands is reverse, as in the game: he lets go of it, except on the line)
            if (!footKeys) { InputSystem.QueueStateEvent(footPad, new GamepadState { rightTrigger = gas, leftTrigger = brake, leftStick = new Vector2(wheel, 0f) }); PedalKeys(); return; }
            InputSystem.QueueStateEvent(footPad, new GamepadState()); float at = Mathf.Repeat(Time.time, 0.25f) * 4f; bool Down(float x) => x > 0.03f && at < x; var keys = new System.Collections.Generic.List<Key>();
            if (Down(gas)) keys.Add(Key.W); if (Down(brake)) keys.Add(Key.S); if (Down(-wheel)) keys.Add(Key.A); if (Down(wheel)) keys.Add(Key.D); PedalKeys(keys.ToArray());
        }

        IEnumerator FootFor(float gas, float brake, float s) { float t = Time.time; while (Time.time - t < s) { Foot(gas, brake); yield return null; } }

        /// <summary>One stop and one start.</summary>
        IEnumerator FootCase(string name, bool keys, float gas, float hold, float off, bool roll)
        {
            footKeys = keys; float T(float a) => Time.time - a; Vector3 at;
            if (roll) { yield return FootFor(keys ? 1f : 0.6f, 0f, 1.3f); float w = Time.time; while (T(w) < 6f && car.forwardSpeed > 0.1f) { Foot(0f, 1f); yield return null; } }
            at = car.transform.position; yield return FootFor(0f, 1f, hold); int gear = car.currentGear; if (off > 0f) yield return FootFor(0f, 0f, off);
            float back = Vector3.Dot(car.transform.position - at, car.transform.forward), v0 = car.forwardSpeed, t0 = Time.time, first = float.NaN, went = float.NaN, least = v0; string trace = "";
            for (int k = 0; T(t0) < 6f && float.IsNaN(went);)
            {
                Foot(gas, 0f); yield return null; float v = car.forwardSpeed; least = Mathf.Min(least, v); if (float.IsNaN(first) && car.currentGear >= 1) first = T(t0); if (v > 0.5f) went = T(t0);
                if (T(t0) >= k * 0.5f) { trace += $"{DN(v, "0.00")}/{car.currentGear} "; k++; }
            }
            Foot(0f, 0f); FootSay($"FOOT {name}: gear {gear} after the brake, moved {DN(back, "0.00")} m on it, the ground rises {DN(100f * car.transform.forward.y, "0.0")} %, {DN(v0, "0.00")} m/s; then {DN(gas * 100f, "0")} % gas: {(float.IsNaN(went) ? "NOT AWAY in 6 s" : "away after " + DN(went, "0.00") + " s")}, a forward gear after {DN(first, "0.00")} s, least speed {DN(least, "0.00")}; v/gear each half second {trace}");
            float s0 = Time.time; footKeys = false; while (T(s0) < 5f && Mathf.Abs(car.forwardSpeed) > 0.1f) { Foot(0f, 0.25f); yield return null; }
            yield return FootFor(0f, 0f, 0.4f);
        }

        /// <summary>Backing up by the held brake: how far and how fast, then a light and a full foot on the gas.</summary>
        IEnumerator FootBack(string name, bool keys, float brake, float gas)
        {
            footKeys = keys; var at = car.transform.position; float t0 = Time.time, rev = float.NaN; string trace = ""; int k = 1; float T() => Time.time - t0; float S() => Vector3.Dot(car.transform.position - at, car.transform.forward);
            while (T() < 3f) { Foot(0f, brake); yield return null; if (float.IsNaN(rev) && car.currentGear < 0) rev = T(); if (T() >= k * 0.5f) { trace += $"{DN(car.forwardSpeed, "0.00")} "; k++; } }
            float back = S(), v = car.forwardSpeed, t1 = Time.time, stop = float.NaN; string then = ""; k = 0;
            while (Time.time - t1 < 5f) { Foot(gas, 0f); yield return null; float t = Time.time - t1; if (float.IsNaN(stop) && car.forwardSpeed > -0.1f) stop = t; if (t >= k * 0.5f) { then += $"{DN(car.forwardSpeed, "0.00")}/{car.currentGear} "; k++; } }
            Foot(0f, 0f); FootSay($"BACK {name}: brake {DN(brake * 100f, "0")} % held: reverse gear after {DN(rev, "0.00")} s, speeds each half second {trace}, {DN(back, "0.00")} m in 3 s; then {DN(gas * 100f, "0")} % gas at {DN(v, "0.00")} m/s: stands after {DN(stop, "0.00")} s; v/gear {then}");
            float s0 = Time.time; footKeys = false; while (Time.time - s0 < 6f && Mathf.Abs(car.forwardSpeed) > 0.1f) { if (car.currentGear < 0) Foot(0.25f, 0f); else Foot(0f, 0.25f); yield return null; }
            yield return FootFor(0f, 0f, 0.4f);
        }

        readonly System.Text.StringBuilder footLog = new System.Text.StringBuilder(); void FootSay(string s) { footLog.AppendLine(s); Say("light foot: " + s); Post("lightfoot.txt", footLog.ToString()); }

        /// <summary>In the city, on flat ground: every foot from the same place.</summary>
        IEnumerator DragLight(PSXRacing.City.CityWorld world)
        {
            var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) { hand.enabled = true; hand.inputEnabled = true; } bool rev = car.allowReverse; car.allowReverse = true; car.manualMode = false; FootBegin(); if (DragRun.Active != null) DragRun.Active.Tool = null;
            FootSay($"IN THE CITY: {(car.activeSpec != null ? car.activeSpec.id : "?")}, automatic, engine at {DN(car.faultAccelMult * 100f, "0")} %");
            IEnumerator At() { Foot(0f, 0f); yield return DragStand(world, 150f, -158f, 150f, 0.4f); car.currentGear = 1; }
            foreach (float g in new[] { 0.05f, 0.1f, 0.2f, 0.3f, 0.4f, 1f }) { yield return At(); yield return FootCase($"pad, {DN(g * 100f, "0")} %, stood 0.6 s", false, g, 0.6f, 0.3f, true); }
            yield return At(); yield return FootCase("pad, 10 %, stood 0.25 s (never in reverse)", false, 0.1f, 0.25f, 0.3f, true); yield return At(); yield return FootCase("pad, 20 %, stood 0.25 s", false, 0.2f, 0.25f, 0.3f, true); yield return At(); yield return FootCase("pad, 20 %, stood 1.5 s, one foot to the other", false, 0.2f, 1.5f, 0f, true);
            yield return At(); yield return FootCase("keys, stood 0.6 s", true, 1f, 0.6f, 0.3f, true); yield return At(); yield return FootCase("keys, stood 1.5 s, one finger to the other", true, 1f, 1.5f, 0f, true);
            yield return At(); yield return FootBack("pad, light gas to stop", false, 1f, 0.2f); yield return At(); yield return FootBack("pad, full gas to stop", false, 1f, 1f); yield return At(); yield return FootBack("pad, half brake", false, 0.5f, 0.1f); yield return At(); yield return FootBack("keys", true, 1f, 1f);
            // (as LaunchGrid does it, by the same two calls: held on the mark every frame of the countdown, let go at GO; the brake stays down through it)
            yield return At(); footKeys = false; for (float t = Time.time; Time.time - t < 3f;) { car.GridHold(); Foot(0f, 1f); yield return null; }
            FootSay($"ON A GRID: grid {car.Grid}, gear {car.currentGear}, {DN(car.forwardSpeed, "0.00")} m/s with the brake held; GO"); car.GridGo(); yield return FootCase("the grid's calls, pad, 20 %, brake held 1 s after GO", false, 0.2f, 1f, 0.1f, false);
            foreach (float g in new[] { 0.1f, 0.2f, 0.4f, 0.55f, 0.7f, 1f })
            {
                yield return At(); for (float t = Time.time; Time.time - t < 2f;) { car.GridHold(); Foot(0f, 0f); yield return null; }
                car.GridGo(); yield return FootCase($"the grid's calls, pad, from idle, {DN(g * 100f, "0")} % at GO, no brake", false, g, 0f, 0f, false);
            }
            // what a pedal held half way does to the revs while the brake holds the car
            string revs = ""; foreach (float g in new[] { 0.3f, 0.5f, 0.6f, 0.7f, 0.85f, 1f }) { yield return At(); for (float t = Time.time; Time.time - t < 3f;) { car.GridHold(); car.GridNoBurn = true; Foot(g, 1f); yield return null; } revs += $"{DN(g * 100f, "0")} % {DN(car.currentRPM, "0")}; "; }
            car.GridNoBurn = false; car.GridRelease(); FootSay("REVS after 3 s of gas with the brake held: " + revs + $"marked {DN(car.LaunchLo, "0")} to {DN(car.LaunchHi, "0")}");
            FootEnd(); car.allowReverse = rev;
        }

        /// <summary>From the staging on: the brake is held through GO and a second longer, then a light foot; then a stop and a start on the race's own road.</summary>
        void FootHold(RaceManager rm) { if (footPad == null) FootBegin(); footKeys = false; Foot(FootHeld, FootGo > 0f ? 0f : 1f); if (FootHeld > 0f && rm != null && rm.playerCar != null) { var c = rm.playerCar; footRevs = c.currentRPM; footTop = Mathf.Max(footTop, footRevs); footSlip = Mathf.Max(footSlip, c.GridSlip); } }
        /// <summary>PSX_FOOT_HOLD=0.5: before GO this much gas with the brake held; at GO the brake is let go, the gas stays.</summary>
        static float FootHeld => float.TryParse(System.Environment.GetEnvironmentVariable("PSX_FOOT_HOLD") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float g) ? g : 0f;
        float footRevs, footTop, footSlip;
        /// <summary>PSX_FOOT_GO=0.2: at a race's start no brake, and at GO this much gas from idle.</summary>
        static float FootGo => float.TryParse(System.Environment.GetEnvironmentVariable("PSX_FOOT_GO") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float g) ? g : 0f;

        IEnumerator FootStart(string id)
        {
            FootSay($"RACE START {id}: {(car.activeSpec != null ? car.activeSpec.id : "?")}, the brake held through GO, grid {car.Grid}, gear {car.currentGear}, manual box {car.manualMode}, reverse allowed {car.allowReverse}");
            if (FootHeld > 0f)
            {
                FootSay($"HELD BEFORE GO: {DN(FootHeld * 100f, "0")} % gas and the brake: {DN(footRevs, "0")} rpm at the end, {DN(footTop, "0")} most (idle {DN(car.idleRPM, "0")}, limit {DN(car.revLimitRPM, "0")}), wheels {DN(footSlip, "0.0")} m/s on the spot");
                yield return FootCase($"race, pad, {DN(FootHeld * 100f, "0")} % held, the brake let go at GO", false, FootHeld, 0f, 0f, false); FootEnd(); yield break;
            }
            if (FootGo > 0f) { yield return FootCase($"race, pad, from idle, {DN(FootGo * 100f, "0")} % at GO, no brake", false, FootGo, 0f, 0f, false); FootEnd(); yield break; }
            yield return FootCase("race, pad, 20 %, brake held 1 s after GO", false, 0.2f, 1f, 0.1f, false); yield return FootCase("race, pad, 10 %, a stop on the road", false, 0.1f, 0.6f, 0.3f, true); yield return FootCase("race, keys, a stop on the road", true, 1f, 0.6f, 0.3f, true); FootEnd();
        }
#else
        IEnumerator DragLight(PSXRacing.City.CityWorld world) { yield break; }
        void FootHold(RaceManager rm) { }
        IEnumerator FootStart(string id) { yield break; }
#endif
    }
}
