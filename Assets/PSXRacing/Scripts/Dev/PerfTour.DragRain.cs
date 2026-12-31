using System.Collections;
using System.Collections.Generic;
using System.Text;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Part <c>rain</c> (12-30; needs no card): the strip in the rain (the owner's slide 11: "sanctioned doesn't happen if its raining"). He comes in the rain: nobody runs, the boards and the
    /// words say closed; it dries while he is there; the rain starts while he is in line, while he is called, while his tree runs. The rain itself is the game's own (Seasons.Forced).
    /// PSX_RAIN=2,3: these cases alone; with a card: pictures.
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator DragRain(CityWorld world, OffscreenView off)
        {
            var line = DragLine.Active; var run = DragRun.Active; if (line == null || run == null) { DragSay("RAIN none: the row dragline or dragtree is off"); yield break; }
            var only = new HashSet<int>(); foreach (string p in (System.Environment.GetEnvironmentVariable("PSX_RAIN") ?? "").Split(',')) if (int.TryParse(p.Trim(), out int v0)) only.Add(v0);
            car.manualMode = false; DebugWorldOps.SetHour(2); { var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) hand.inputEnabled = true; } if (off != null) ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            float gas = 0f, brk = 1f, wheel = 0f; run.Tool = () => { car.Converter = true; car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = false; }; int good = 0, done = 0; var dry = Seasons.BenchWeather(Weather.Clear, Seasons.Now); var wet = Seasons.BenchWeather(Weather.Rain, Seasons.Now, 0.7f);
            string log = "", said = null; float t0 = Time.time; int shots = 0; void Shot(string n) { if (off != null) DragLook(off, $"rain_{++shots:00}_{n}"); }
            void Hear() { string w = (DragRun.Prompt ?? "").Replace("\n", " / "); if (w != said) { said = w; log += $"\n      {DN(Time.time - t0)} s: \"{w}\""; } }
            IEnumerator Wait(float s) { for (float w0 = Time.time; Time.time - w0 < s;) { gas = 0f; brk = 1f; wheel = 0f; Hear(); yield return null; } }
            int Up() { int n = 0; foreach (var d in line.Cars) foreach (var c in d.car) if (c.Seen) n++; return n; }
            void Result(int k, string name, bool ok, string what) { done++; if (ok) good++; DragSay($"RAIN {k}, {name}: {(ok ? "OK" : "NOT OK")}: {what}{log}"); }
            void Begin() { log = ""; said = null; t0 = Time.time; }
            bool Do(int k) => only.Count == 0 || only.Contains(k);

            Seasons.Forced = dry; yield return DragStand(world, 150f, -158f, 150f, 0.5f); yield return Wait(3f);
            if (Do(1))
            {
                Begin(); yield return Far(world); if (off != null) DebugWorldOps.SetWeather((int)Weather.Rain, -1, 0.72f); Seasons.Forced = wet; yield return Wait(4f); yield return DragStand(world, -53.25f, off != null ? -62f : -100f, 90f, 0.5f); yield return Wait(6f);   // (for the pictures the city wears the rain too)
                bool nobody = Up() == 0 && !run.rival.gameObject.activeSelf; string words = DragRun.Prompt ?? ""; Shot("closed_line"); while (dragDrawing) yield return null;
                yield return DragStand(world, -14f, -4.68f, 0f, 0.5f); yield return Wait(5f); string lane = DragRun.Prompt ?? ""; Shot("closed_boards"); while (dragDrawing) yield return null; int held = run.lane; if (off != null) DebugWorldOps.SetWeather(-1, -1);
                Result(1, "he comes in the rain", nobody && run.shut == DragWeather.Shut.Rain && words.Contains("RAIN") && lane.Contains("CLOSED") && held < 0, $"{run.shut}, {Up()} cars of the line stand, the other car {(run.rival.gameObject.activeSelf ? "stands there" : "is not there")}, lane {held}");
                // it dries: twenty seconds, then he may run (against the tree alone until the others come back)
                Begin(); Seasons.Forced = dry; yield return Wait(12f); bool still = run.shut != DragWeather.Shut.No; yield return Wait(14f); bool open = run.shut == DragWeather.Shut.No; int pop = Up(); yield return Far(world); yield return Wait(3f); yield return DragStand(world, -45f, -140f, 60f, 0.5f); yield return Wait(5f);
                Result(1, "it dries while he is there", still && open && pop == 0 && Up() > 0 && run.rival.gameObject.activeSelf, $"closed for twenty seconds more {still}, then open {open}; {pop} cars out of thin air; when he comes again {Up()} stand, the other car {(run.rival.gameObject.activeSelf ? "stands there" : "IS NOT THERE")}");
            }
            if (Do(2))
            {
                // in line, the other car beside him
                Begin(); Seasons.Forced = dry; for (float w0 = Time.time; (!run.rival.Waiting || run.shut != DragWeather.Shut.No) && Time.time - w0 < 200f;) yield return null; run.ToolLine(); yield return null; while (run.Cutting) yield return null; yield return Wait(3f); int runs = line.Runs; int ahead = line.Ahead;
                var on = new HashSet<DragLine.Duo>(); foreach (var d in line.Cars) if (d.clock.Running) on.Add(d); Seasons.Forced = wet; log += $"\n      it begins to rain, {on.Count} pairs are on the track"; yield return Wait(1.2f); foreach (var d in line.Cars) if (d.clock.Running) on.Add(d); yield return Wait(7f); Shot("in_line"); int called = 0; for (float w0 = Time.time; Time.time - w0 < 50f;) { foreach (var d in line.Cars) if (d.clock.Running && on.Add(d)) called++; yield return Wait(0.05f); } int later = line.Runs; bool level = run.rival.IsLevel; int box = 0; foreach (var d in line.Cars) if (d.step >= DragLine.Step.ToBox && d.step <= DragLine.Step.Staged) box++;
                string words = DragRun.Prompt ?? ""; Seasons.Forced = dry; log += "\n      it stops"; yield return Wait(26f); bool open = run.shut == DragWeather.Shut.No; float w1 = Time.time; bool turn = false;
                while (Time.time - w1 < 200f && !turn) { var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); float goal = -62f - 7f * Mathf.Max(0, line.Ahead), v = car.forwardSpeed, want = Mathf.Min(3f, DragRival.Creep(goal - q.y)); var f = car.transform.forward; wheel = Mathf.Clamp(-(Mathf.Atan2(-50.15f - q.x, 7f) - Mathf.Atan2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right))) * 1.6f, -1f, 1f); gas = want < 0.05f ? 0f : Mathf.Clamp01((want - v) * 0.3f + 0.06f); brk = want < 0.05f ? 0.7f : v > want + 0.2f ? 0.2f : 0f; Hear(); turn = (DragRun.Prompt ?? "").StartsWith("YOUR TURN"); yield return null; }
                Result(2, "the rain starts while he is in line", called == 0 && box == 0 && level && words.Contains("RAIN") && open && turn, $"{ahead} ahead; {called} trees started in the rain, runs {runs} before and {later} a minute into it, {box} pairs at the trees; the other car {(level ? "still beside him" : "NOT beside him")}; dry again: open {open}, his turn {(turn ? DN(Time.time - w1) + " s later" : "NEVER")}");
                yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            }
            if (Do(3))
            {
                Begin(); Seasons.Forced = dry; for (float w0 = Time.time; (!run.rival.Waiting || run.shut != DragWeather.Shut.No) && Time.time - w0 < 260f;) yield return null; run.ToolRun(1); yield return null; while (run.Cutting) yield return null; yield return Wait(4f); int lane = run.lane; bool clock = run.clock.Running;
                Seasons.Forced = wet; log += "\n      it begins to rain"; yield return Wait(4f); int after = run.lane; Shot("called_off"); bool tree = run.clock.Running; yield return Wait(20f); var r = dragSite.Strip(run.rival.car.Body.position.x, run.rival.car.Body.position.z);
                Result(3, "the rain starts when he is called", lane >= 0 && !clock && after < 0 && !tree && r.x > 60f, $"lane {lane} before, {after} after; the tree {(tree ? "RUNS" : "is dark")}; the other car is at s {DN(r.x)}, {run.rival.job}");
                yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            }
            if (Do(5))
            {
                // sent here by a menu that did not know (the weather turned on his way): he begins in the pits
                Begin(); Seasons.Forced = wet; yield return DragStand(world, 24f, -150f, 0f, 0.2f); yield return Wait(4f); RaceHandoff.DragSeat = DragVisit.AtTree; yield return null; for (float w0 = Time.time; !run.Cutting && Time.time - w0 < 5f;) yield return null; bool cut = run.Cutting; while (run.Cutting) yield return null; yield return Wait(2f); var q = dragSite.Strip(car.Body.position.x, car.Body.position.z);
                string words = DragRun.Prompt ?? ""; bool free = DragVisit.Free; Shot("visit");
                Result(5, "a place at the tree asked for in the rain", cut && run.lane < 0 && q.y < -60f && q.x > 100f && free && words.Contains("NEXT RUNS") && words.Contains("GO HOME, IT COSTS YOU NOTHING"), $"{(cut ? "set down" : "NOT SET DOWN")}, he stands at s {DN(q.x)} t {DN(q.y)}, lane {run.lane}, going home is free: {free}"); RaceHandoff.DragSeat = 0;
            }
            if (Do(4))
            {
                Begin(); Seasons.Forced = dry; for (float w0 = Time.time; (!run.rival.Waiting || run.shut != DragWeather.Shut.No) && Time.time - w0 < 260f;) yield return null; run.ToolRun(1); yield return null; while (run.Cutting) yield return null; var last = run.Last; float w1 = Time.time; bool rained = false;
                while (Time.time - w1 < 120f)
                {
                    var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); float v = car.forwardSpeed, x = (float)DragRival.FrontAxle(dragSite, car); var f = car.transform.forward; Hear(); if (run.lane >= 0) wheel = Mathf.Clamp((Mathf.Atan2(DragSite.Lanes[run.lane] - q.y, Mathf.Clamp(0.55f * v, 5f, 30f)) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f);
                    if (run.clock.Running && !rained) { rained = true; Seasons.Forced = wet; log += $"\n      {DN(Time.time - t0)} s: his tree runs, it begins to rain"; }
                    if (run.clock.Running && Time.timeAsDouble > run.clock.Green + 0.3) { gas = 1f; brk = 0f; } else if (car.OnMark && car.GridNoBurn) { brk = 1f; gas = car.currentRPM < 0.5f * (car.LaunchLo + car.LaunchHi) ? 0.7f : 0f; } else if (x < -4f) { gas = v < 3f ? 0.3f : 0f; brk = 0f; } else { gas = 0.35f; brk = 0f; }
                    if (rained && !ReferenceEquals(run.Last, last)) break; if (q.x > 420f) { gas = 0f; brk = 0.3f; } yield return null;
                }
                bool slip = !ReferenceEquals(run.Last, last); yield return Wait(8f); Shot("run_done"); Result(4, "the rain starts when his tree runs", rained && slip && run.shut == DragWeather.Shut.Rain, slip ? "the run counts: " + run.Last.OneLine : "NO SLIP"); yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            }
            // he stays while it dries, or it rains again: he drives into the line himself and must be told that it is his turn (coordinator, 12-31)
            bool was = false, his6 = false; int up = 0; float beside = -1f, woke = -1f, w6 = 0f; float trace = 0f; void Watch() { if (Time.time - trace > 5f) { trace = Time.time; var t9 = dragSite.Strip(car.Body.position.x, car.Body.position.z); var f9 = car.transform.forward; log += $"\n      {DN(Time.time - t0)} s: he at s {DN(t9.x)} t {DN(t9.y)}, turned {DN(Mathf.Atan2(Vector3.Dot(f9, dragSite.Right), Vector3.Dot(f9, dragSite.Down)) * Mathf.Rad2Deg)}, {DN(car.forwardSpeed)} m/s; the other car {run.rival.job}; {DragLine.Tell()}"; } bool on = run.rival.gameObject.activeSelf; int n = Up(); var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); if (on != was) { log += $"\n      {DN(Time.time - t0)} s: the other car {(on ? "is there" : "is gone")}; he stands at s {DN(q.x)} t {DN(q.y)}, its place {(DragRun.Unseen(dragSite.World(DragRival.WaitAt.x, DragRival.WaitAt.y, 99f)) ? "out of sight" : "IN SIGHT")}"; was = on; if (on && woke < 0f) woke = Time.time - t0; } if (n != up) { log += $"\n      {DN(Time.time - t0)} s: {n} cars of the line"; up = n; } if (beside < 0f && run.rival.job == DragRival.Job.Beside) { beside = Time.time - t0; log += $"\n      {DN(beside)} s: it drives up beside him"; } }
            void Look() { was = run.rival.gameObject.activeSelf; up = Up(); beside = woke = -1f; his6 = false; }
            IEnumerator DriveUp()
            {
                log += $"\n      {DN(Time.time - t0)} s: he drives up"; w6 = Time.time; his6 = false;
                while (Time.time - w6 < 240f && !his6) { var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); float goal = -62f - 7f * Mathf.Max(0, line.Ahead), v = car.forwardSpeed, want = Mathf.Min(3f, DragRival.Creep(goal - q.y)); var f = car.transform.forward; wheel = Mathf.Clamp(-(Mathf.Atan2(-50.15f - q.x, 7f) - Mathf.Atan2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right))) * 1.6f, -1f, 1f); gas = want < 0.05f ? 0f : Mathf.Clamp01((want - v) * 0.3f + 0.06f); brk = want < 0.05f ? 0.7f : v > want + 0.2f ? 0.2f : 0f; Hear(); Watch(); his6 = (DragRun.Prompt ?? "").StartsWith("YOUR TURN") && run.rival.job == DragRival.Job.Beside; yield return null; }
            }
            string Came(float w) => $"YOUR TURN {his6} after {DN(w)} s of driving up; {Up()} cars of the line; the other car {(run.rival.gameObject.activeSelf ? run.rival.job.ToString() : "IS NOT THERE")}";
            bool Good() => his6 && run.rival.gameObject.activeSelf && run.rival.job == DragRival.Job.Beside && Up() > 0;
            if (Do(9))
            {
                Begin(); Seasons.Forced = dry; yield return Far(world); yield return Wait(26f); yield return DragStand(world, -52f, -132f, 80f, 0.5f); Look(); yield return DriveUp(); yield return Wait(1f);
                Result(9, "dry all the time", Good(), Came(Time.time - w6)); yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            }
            if (Do(6))
            {
                Begin(); Seasons.Forced = dry; yield return Far(world); Seasons.Forced = wet; yield return Wait(4f); yield return DragStand(world, -52f, -132f, 80f, 0.5f); yield return Wait(6f); bool nobody = Up() == 0 && !run.rival.gameObject.activeSelf; Look();
                Seasons.Forced = dry; log += "\n      it stops raining, he stays and looks"; for (float w0 = Time.time; Time.time - w0 < 86f;) { gas = 0f; brk = 1f; wheel = 0f; Hear(); Watch(); yield return null; } bool open = run.shut == DragWeather.Shut.No; int seen = Up();
                yield return DriveUp(); yield return Wait(1f); Result(6, "he comes in the rain and stays while it dries", nobody && open && Good(), $"{seen} cars of the line after a minute of looking; {Came(Time.time - w6)}");
                // and it rains a second time, while he stands there; it dries, his turn comes again
                Begin(); Seasons.Forced = wet; log += "\n      it rains again"; yield return Wait(12f); bool shut2 = run.shut == DragWeather.Shut.Rain; string words = DragRun.Prompt ?? ""; Seasons.Forced = dry; log += "\n      it stops again"; Look(); yield return Wait(24f); yield return DriveUp(); yield return Wait(1f);
                Result(6, "it rains a second time", shut2 && words.Contains("RAIN") && Good(), Came(Time.time - w6)); yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            }
            if (Do(7))
            {
                // his run is over, he is on the return road: it rains, it dries, he gets in line again
                Begin(); Seasons.Forced = dry; for (float w0 = Time.time; (!run.rival.Waiting || run.shut != DragWeather.Shut.No) && Time.time - w0 < 260f;) yield return null; run.ToolRun(1); yield return null; while (run.Cutting) yield return null; var last = run.Last; float w1 = Time.time;
                while (Time.time - w1 < 120f && ReferenceEquals(run.Last, last))
                {
                    var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); float v = car.forwardSpeed, x = (float)DragRival.FrontAxle(dragSite, car); var f = car.transform.forward; Hear(); if (run.lane >= 0) wheel = Mathf.Clamp((Mathf.Atan2(DragSite.Lanes[run.lane] - q.y, Mathf.Clamp(0.55f * v, 5f, 30f)) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.2f, -1f, 1f);
                    if (run.clock.Running && Time.timeAsDouble > run.clock.Green + 0.3) { gas = 1f; brk = 0f; } else if (car.OnMark && car.GridNoBurn) { brk = 1f; gas = car.currentRPM < 0.5f * (car.LaunchLo + car.LaunchHi) ? 0.7f : 0f; } else if (x < -4f) { gas = v < 3f ? 0.3f : 0f; brk = 0f; } else { gas = 0.35f; brk = 0f; } yield return null;
                }
                bool slip = !ReferenceEquals(run.Last, last); log += $"\n      {DN(Time.time - t0)} s: his run is over"; gas = 0f; yield return DragStand(world, 500f, -108f, 180f, 0.5f); Seasons.Forced = wet; log += "\n      he is on the return road, it begins to rain"; yield return Wait(12f); bool shut3 = run.shut == DragWeather.Shut.Rain;
                Seasons.Forced = dry; log += "\n      it stops"; yield return Wait(26f); yield return DragStand(world, -52f, -132f, 80f, 0.5f); Look(); yield return DriveUp(); yield return Wait(1f);
                Result(7, "rain on his way back after his run", slip && shut3 && Good(), $"{(slip ? run.Last.OneLine : "NO SLIP")}; {Came(Time.time - w6)}"); yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            }
            Seasons.Forced = dry; yield return Wait(26f); Seasons.Forced = null; DragSay($"RAIN: {good} of {done} -> {(good == done ? "PASS" : "FAIL")}"); run.Tool = null; CrashStopGap.StartClean(car);
        }
        /// <summary>At his house, thirteen miles away: the strip rests.</summary>
        IEnumerator Far(CityWorld world)
        {
            world.EnsureRing(dragHome, 1); yield return null; car.TeleportTo(dragHome + Vector3.up * 0.1f, dragHomeTurn); for (float t0 = Time.time; Time.time - t0 < 4f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
            for (float t0 = Time.time; !DragLine.Settled && Time.time - t0 < 20f;) yield return null;
        }
    }
}
