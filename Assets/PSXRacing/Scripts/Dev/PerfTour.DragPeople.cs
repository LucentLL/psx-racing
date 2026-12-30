using System.Collections;
using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Part <c>people</c> (12-30; needs no card): the start as PEOPLE drive it, after the owner's evening on PC148B: "It keeps asking me to move slightly
    /// forward, then before I can stop, the tree lights start counting down. I feel like I'm not in the correct position and the opponent launched before
    /// green." The tests before this one had only drivers who knew what the tool knows. These three know what is on the screen, and that late:
    /// 1 does what the words say, half a second to a second after they changed; 2 taps the gas in the last metres and brakes to stop by himself, whatever
    /// the words say; 3 keeps the gas down, and puts his foot on the brake when he has read that he should.
    /// PSX_PEOPLE=2,3: these alone; PSX_PEOPLE_N: runs of each (3); PSX_PEOPLE_FROM: the first run's number (a run that was cut off goes on);
    /// PSX_PEOPLE_WHOLE=1: every first run of a driver down the whole track, with its slip.
    /// </summary>
    public partial class PerfTour
    {
        /// <summary>Every number and switch in which two cars differ (positions and timers too: read it with care).</summary>
        static string Differs(CarController a, CarController b)
        {
            var sb = new System.Text.StringBuilder(); const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (var f in typeof(CarController).GetFields(all))
            {
                if (f.FieldType != typeof(float) && f.FieldType != typeof(bool) && f.FieldType != typeof(int)) continue; object x = f.GetValue(a), y = f.GetValue(b); if (Equals(x, y)) continue;
                if (x is float u && y is float v && Mathf.Abs(u - v) < 0.002f * Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) continue; sb.Append($"{f.Name.Replace("<", "").Replace(">k__BackingField", "")} {System.Convert.ToString(x, DragCI)} | {System.Convert.ToString(y, DragCI)}; ");
            }
            return sb.ToString();
        }

        IEnumerator DragPeople(CityWorld world)
        {
            var run = DragRun.Active; if (run == null || run.tree == null) { DragSay("PEOPLE no tree"); yield break; }
            int Env(string n, int or) => int.TryParse(System.Environment.GetEnvironmentVariable(n), out int v) ? v : or;
            string list = System.Environment.GetEnvironmentVariable("PSX_PEOPLE"); var who = new List<int>(); foreach (string p in (string.IsNullOrEmpty(list) ? "1,2,3" : list).Split(',')) who.Add(int.Parse(p.Trim()));
            int each = Env("PSX_PEOPLE_N", 3), from = Env("PSX_PEOPLE_FROM", 1); bool wholes = Env("PSX_PEOPLE_WHOLE", 0) == 1, twin = Env("PSX_PEOPLE_TWIN", 0) == 1;
            yield return DragStand(world, 150f, -158f, 150f, 0.2f); car.manualMode = false; bool wasRev = car.allowReverse; car.allowReverse = true; { var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) hand.inputEnabled = true; }
            if (Env("PSX_PEOPLE_SOUND", 0) == 1) car.faultAccelMult = 1f;   // (the test career's cars are worn)
            float gas = 0f, brk = 1f, wheel = 0f; bool lever = false; float Revs() => !car.LaunchKnown ? 1f : car.currentRPM < 0.5f * (car.LaunchLo + car.LaunchHi) ? 1f : 0f;   // (he brings the needle into the marked band and keeps it there)
            run.Tool = () => { car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = lever; };
            DragSay($"PEOPLE {(car.activeSpec != null ? car.activeSpec.id : "?")}, {(car.activeSpec != null ? car.activeSpec.drv : "?")}, engine at {DN(car.faultAccelMult * 100f, "0")} % of its sheet; drivers {string.Join(",", who)}, {each} runs each, from run {from}");
            int good = 0, done = 0, early = 0, reds = 0, told = 0, wins = 0, over = 0; var his = new List<float>(); string bad = "";
            if (twin) run.ToolSpec = car.activeSpec;   // (the same car in both lanes: what is left between them is the driver)
            for (int k = from; k <= who.Count * each; k++)
            {
                if (DragLate("people from run " + k + " on")) break;
                int d = who[(k - 1) % who.Count]; bool whole = wholes && k <= who.Count; var dice = new System.Random(4100 + k * 17 + d); float Roll(float a, float b) => a + (b - a) * (float)dice.NextDouble();
                gas = 0f; brk = 1f; run.ToolRun(1 + (k & 1)); yield return null; while (run.Cutting) yield return null;
                if (twin && k == from) DragSay("PEOPLE the same car twice, what differs (his | the other): " + Differs(car, run.rival.car));
                int lane = run.lane; var last = run.Last; float t0 = Time.time, react = Roll(0.25f, 0.45f); string prompt = null, read = "", words = ""; float readAt = 0f; bool front = car.frontDriveShare > 0.999f;
                float enter = float.NaN, first = float.NaN, line = float.NaN, brake = float.NaN, tree = float.NaN, his0 = float.NaN, hisX = float.NaN, still = float.NaN, rivalOn = float.NaN, tapT = -9f, burn = 0f, stoodT = 0f, ended = float.NaN; int asks = 0, stops = 0; bool stopped = false, saidEarly = false, rolled = false; float beat = 0f; string end = "TIME OUT";
                while (Time.time - t0 < (whole ? 170f : 100f))
                {
                    yield return null; float t = Time.time - t0, x = (float)DragRival.FrontAxle(dragSite, car), v = car.forwardSpeed; var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); var f = car.transform.forward; lever = false;
                    wheel = v < 0f ? 0f : Mathf.Clamp((Mathf.Atan2(DragSite.Lanes[lane] - q.y, Mathf.Clamp(0.55f * v, 6f, 40f)) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f);
                    // what is on the screen, and what he has taken in of it
                    string say = DragRun.Prompt ?? "";
                    if (say != prompt)
                    {
                        if (read == (prompt ?? "")) readAt = t + Roll(0.5f, 1f); prompt = say; if (words.Length < 6000) words += $"\n        {DN(t)} s, x {DN(x, "0.00")}, {DN(v, "0.0")} m/s, his feet {DN(gas, "0.0")}/{DN(brk, "0.0")}: {(say == "" ? "-" : say.Replace("\n", " / "))}";
                        if (!float.IsNaN(first) && float.IsNaN(tree) && (say.Contains("A TOUCH FARTHER") || say.StartsWith("A LITTLE "))) asks++;   // (asked for more after he has given it)
                        if (say.StartsWith("THE OTHER CAR LEFT EARLY")) saidEarly = true;
                    }
                    if (t >= readAt) read = prompt;   // (words that flicker he takes in all the same, whatever stands there when he has looked)
                    var clock = run.clock; var me = clock.lane[lane & 1]; var him = clock.lane[(lane ^ 1) & 1]; bool mark = car.OnMark && car.GridNoBurn, onLine = mark && me.Staged; double now = Time.timeAsDouble;
                    // the figures
                    if (run.phase == DragRun.Phase.Called)
                    {
                        if (float.IsNaN(enter) && x > -4f) enter = t; if (!float.IsNaN(enter) && float.IsNaN(first) && gas > 0.05f && brk < 0.05f) first = t;
                        if (onLine) { if (float.IsNaN(line)) line = t; } else line = float.NaN; if (brk > 0.25f && onLine) { if (float.IsNaN(brake)) brake = t; } else brake = float.NaN;
                        if (run.rival.InBeams && float.IsNaN(rivalOn)) rivalOn = t;
                        if (Mathf.Abs(v) > 0.05f) { still = float.NaN; stoodT = 0f; if (x > -4f) rolled = true; stopped = false; } else { if (float.IsNaN(still)) still = t; stoodT += Time.deltaTime; if (rolled && !onLine && !stopped && stoodT > 0.25f && x > -4f && x < 0.15f) { stopped = true; stops++; } }
                    }
                    if (float.IsNaN(tree) && clock.Running) { tree = t; his0 = (float)DragRival.FrontAxle(dragSite, run.rival.car); words += $"\n        {DN(t)} s: THE TREE RUNS"; }
                    if (clock.Running && float.IsNaN(hisX) && Mathf.Abs((float)DragRival.FrontAxle(dragSite, run.rival.car) - his0) > 0.02f) hisX = (float)(now - clock.Green);
                    if (whole ? !ReferenceEquals(run.Last, last) : me.Gone && him.Gone && now > clock.Green + 1.5) { if (float.IsNaN(ended)) { ended = t; end = whole ? "RUN AND SLIP" : "BOTH AWAY"; } if (t - ended > 0.3f) break; }
                    if (run.phase == DragRun.Phase.Open && t > 5f) { end = "THROWN OUT OF THE LANE"; break; }
                    if (whole && clock.Running && now > clock.Green + beat && beat < 17f) { var o = run.rival.car; string One(CarController c) => $"{DN(c.forwardSpeed * 2.23694f, "0.0")} mph gear {c.currentGear} {DN(c.currentRPM, "0")} rpm boost {DN(c.Boost, "0.00")} gas {DN(c.throttleInput, "0.0")}"; words += $"\n        green + {DN(beat)} s: he {One(car)} | the other {One(o)}"; beat += 1f; }
                    bool holdsNow = car.OnMark && car.GridNoBurn && brk > 0.5f;
                    // his feet
                    if (run.phase == DragRun.Phase.Done) { gas = 0f; brk = 0.7f; continue; }
                    if (clock.Running)
                    {
                        bool go = now > clock.Green + react; if (go) { brk = 0f; gas = 1f; } else if (d == 3) gas = 1f; else gas = holdsNow ? Revs() : 0f;   // (brake as it is: he waits for the lamp, a person's moment after it he goes)
                        continue;
                    }
                    if (x < (d == 2 ? -3.8f : -6f))   // up to the last metres: he walks up; the first one warms his tires, as he is told
                    {
                        if (d == 1 && x > -14f && burn < 2.5f && run.ToolBurns) { if (Mathf.Abs(v) > 0.4f && !car.OnMark) { gas = 0f; brk = 0.8f; } else { gas = 1f; lever = front; brk = front ? 0f : 1f; burn += Time.deltaTime; } }
                        else { brk = 0f; gas = d == 3 && x > -12f ? 1f : v < 3.5f ? 0.45f : 0f; }
                        continue;
                    }
                    bool forward = read.Contains("A TOUCH FARTHER") || read.StartsWith("A LITTLE ") || read.StartsWith("ROLL UP") || read.Contains("THEN ROLL UP") || read == "", holds = read.Contains("HOLD THE ") || read.Contains("KEEP HOLDING") || read.Contains("ON GREEN") || read.StartsWith("GET READY") || read.StartsWith("YOU ARE ON THE LINE");
                    if (d == 1)
                    {
                        if (holds) { brk = 1f; gas = holdsNow ? Revs() : 0f; } else if (read.StartsWith("ROLLING")) { brk = 0f; gas = 0f; } else if (forward) { brk = 0f; gas = v < 1.5f ? 0.35f : 0f; } else gas = brk = 0f;
                    }
                    else if (d == 2)   // the owner: a tap, then the brake
                    {
                        if (t - tapT < 0.35f) { gas = 1f; brk = 0f; }
                        else { gas = holds && mark ? Revs() : 0f; brk = mark || holds || stoodT < 0.3f ? 1f : 0f; if (forward && Mathf.Abs(v) < 0.1f && t - tapT > 1.2f) tapT = t; }   // (stopped, he takes his foot off again: held, it is the reverse gear. In a beam the car is held and he stays on it)
                    }
                    else { gas = 1f; brk = holds ? 1f : 0f; }
                }
                float C(float a) => float.IsNaN(a) ? -1f : a; bool ran = !float.IsNaN(tree); var mine = run.clock.lane[lane & 1]; var other = run.clock.lane[(lane ^ 1) & 1]; float r = (float)run.clock.Reaction((lane ^ 1) & 1), m = (float)run.clock.Reaction(lane & 1);
                float afterLine = tree - line, afterBrake = tree - brake, calm = tree - still, held = tree - Mathf.Max(C(rivalOn), Mathf.Max(line + 2.5f, brake + 1.5f));
                bool jumped = hisX < 0f, fair = other.Red ? saidEarly : !jumped && r >= 0.4f && r <= 0.85f, ok = ran && end != "TIME OUT" && end != "THROWN OUT OF THE LANE" && asks == 0 && stops == 0 && afterLine >= 2.49f && afterBrake >= 1.49f && held < 2.5f && !mine.Red && fair;
                done++; if (ok) good++; else bad += " " + k; if (jumped) early++; if (other.Red) reds++; if (other.Red && saidEarly) told++; if (ran && other.Gone && !other.Red) his.Add(r); if (ran && mine.Gone && other.Gone) { if (mine.Red != other.Red ? other.Red : m < r) wins++; else over++; }
                var spec = run.rival.spec;
                DragSay($"PEOPLE run {k}, driver {d}: {(ok ? "AS WANTED" : "NOT AS WANTED")}: {end} after {DN(Time.time - t0)} s; in the last 4 m at {DN(enter)} s, asked to go on {asks} times after his first gas, stood short of the line {stops} times; on the line at {DN(line)} s, brake at {DN(brake)} s, at rest since {DN(still)} s, the other car on its line at {DN(rivalOn)} s; TREE at {DN(tree)} s = {DN(afterLine, "0.00")} s after the line, {DN(afterBrake, "0.00")} s after the brake, {DN(calm, "0.00")} s after he stood, {DN(held, "0.00")} s after both could; the other car moved at {hisX.ToString("+0.00;-0.00", DragCI)} s from green, reaction {DN(r, "0.000")}{(other.Red ? " RED" + (saidEarly ? ", said" : ", NOT SAID") : "")}; his own {DN(m, "0.000")}{(mine.Red ? " RED" : "")} (lamp to foot {DN(react, "0.00")}, let go at {DN(car.LaunchedAtRPM, "0")} rpm, marked {DN(car.LaunchLo, "0")} to {DN(car.LaunchHi, "0")}); against {(spec != null ? $"{spec.id} {spec.drv}" : "?")}{(whole && !ReferenceEquals(run.Last, last) ? "; " + run.Last.OneLine : "")}{words}");
                gas = 0f; brk = 1f;
            }
            his.Sort(); if (twin) DragSay("PEOPLE what differs at the end: " + Differs(car, run.rival.car)); DragSay($"PEOPLE {good} of {done} as wanted{(bad == "" ? "" : ", not:" + bad)}; the other car moved before green {early} times, red lights {reds}, said {told}; its fair reactions {(his.Count > 0 ? $"{DN(his[0], "0.000")} to {DN(his[his.Count - 1], "0.000")}, middle {DN(his[his.Count / 2], "0.000")}" : "-")}; off the line first: the player {wins}, the other car {over}");
            run.Tool = null; run.ToolSpec = null; car.allowReverse = wasRev; CrashStopGap.StartClean(car);
        }
    }
}
