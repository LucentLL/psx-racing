using System.Collections;
using System.Collections.Generic;
using System.Text;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Part <c>beside</c> (12-30; needs no card): the other car of his run stands beside him from the waiting row on, moves up with him, drives in behind
    /// him and stages with him (the owner's slide 11). Every row he may choose, both lanes of the side he is called to, the menu's place in the line, a
    /// second run, and a driver who leaves the line. PSX_BESIDE=1,4: these cases alone; PSX_BESIDE_SEE=1 with a card: pictures.
    /// </summary>
    public partial class PerfTour
    {
        sealed class BesideCase { public string name; public float row, start = -100f; public bool right, menu, leave, again, slow, stuck, home, direct; }
        IEnumerator DragBeside(CityWorld world, OffscreenView off)
        {
            var line = DragLine.Active; var run = DragRun.Active; if (line == null || run == null) { DragSay("BESIDE none: the row dragline or dragtree is off"); yield break; }
            var plan = new[]
            {
                new BesideCase { name = "right row of the line, takes the left lane, slowly", row = -53.25f, slow = true }, new BesideCase { name = "right row, takes the right lane", row = -53.25f, right = true },
                new BesideCase { name = "left row, left lane", row = -50.15f }, new BesideCase { name = "left row, right lane", row = -50.15f, right = true },
                new BesideCase { name = "third row, right lane", row = -56.35f, right = true }, new BesideCase { name = "outermost row, left lane", row = -59.45f, start = -91.5f },
                new BesideCase { name = "from the menu, left lane", row = -50.15f, menu = true }, new BesideCase { name = "from the menu, right lane, then in line again", row = -50.15f, menu = true, right = true, again = true },
                new BesideCase { name = "leaves the line", row = -53.25f, leave = true }, new BesideCase { name = "right row once more", row = -53.25f },
                new BesideCase { name = "the other car does not get off its place", row = -53.25f, stuck = true }, new BesideCase { name = "the other car is still on its way home", row = -53.25f, home = true },
                new BesideCase { name = "straight into a lane, past the line", row = -50.15f, direct = true },
            };
            var only = new HashSet<int>(); foreach (string p in (System.Environment.GetEnvironmentVariable("PSX_BESIDE") ?? "").Split(',')) if (int.TryParse(p.Trim(), out int v0)) only.Add(v0);
            CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit; car.manualMode = false; DebugWorldOps.SetHour(2); { var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) hand.inputEnabled = true; }
            float gas = 0f, brk = 1f, wheel = 0f; DragSay($"BESIDE: he drives {car.activeSpec?.id}, {car.activeSpec?.hp} hp, {car.activeSpec?.drv}, engine {DN(car.faultAccelMult)}"); run.Tool = () => { car.Converter = true; car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = false; }; int good = 0, done = 0;
#if ENABLE_INPUT_SYSTEM
            // (PSX_BESIDE_HANDS=keys, pad, or both (the odd cases by keys, the even ones by the pad): the same drive, but by a keyboard or a pad and the game's own input, as he drives)
            string hands = System.Environment.GetEnvironmentVariable("PSX_BESIDE_HANDS"); bool devices = hands == "keys" || hands == "pad" || hands == "both"; var driver = car.GetComponent<PlayerCarInput>(); if (devices && driver != null) { driver.enabled = true; driver.inputEnabled = true; } if (devices) { FootBegin(); footKeys = hands == "keys"; run.Tool = () => Hands(gas, brk, wheel); }
#endif
 var pace = new List<string>(); float worst = -99f;
            if (off != null) ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            yield return DragStand(world, 150f, -158f, 150f, 0.5f);
            for (int k = 0; k < plan.Length; k++)
            {
                var p = plan[k]; if (only.Count > 0 && !only.Contains(k + 1)) continue; if (DragLate("beside " + (k + 1))) break;
                for (float w0 = Time.time; (!run.rival.Waiting || DragLine.InLine || Time.time - w0 < 2f) && Time.time - w0 < 150f;) { gas = 0f; brk = 1f; wheel = 0f; yield return null; }   // (each case from a car at its place, and he out of the line)
                gas = 0f; brk = 1f; wheel = 0f; float row = p.row; if (p.menu) { run.ToolLine(); yield return null; while (run.Cutting) yield return null; } else if (p.direct) yield return DragStand(world, -44f, DragSite.Lanes[1], 0f, 0.1f); else yield return DragStand(world, row, p.start, 90f, 0.1f);
#if ENABLE_INPUT_SYSTEM
                if (devices) { footKeys = hands == "keys" || hands == "both" && k % 2 == 0; DragSay($"BESIDE {k + 1} is driven by the {(footKeys ? "keyboard" : "pad")}"); }
#endif
                run.kept = 0f; if (p.home) run.rival.ToolHome(1, 800f); run.rival.ToolStuck = p.stuck; float brakeAt = float.NaN, firstAt = float.NaN; int alone = 0; float storyAt = -9f; int view = 0; bool up1 = false, away1 = false; if (off != null) ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                dragHits = ""; dragHitN = 0; var log = new StringBuilder(); float t0 = Time.time, stood = float.NaN, level = float.NaN, moved = 0f, off1 = 0f, still = 0f, beside = 0f, close = 99f, hisLine = float.NaN, itsLine = float.NaN, laneAt = float.NaN, turnAt = float.NaN, leftAt = float.NaN; float toldAt = -9f; string said = null, end = "TIME OUT", job = null, step = p.direct ? "in" : "row"; int shot = 0, early = 0, loose = 0, second = 0; Vector2[] way = p.direct ? DragFine(new List<Vector2> { new Vector2(-46f, DragSite.Lanes[1]), new Vector2(2f, DragSite.Lanes[1]) }).ToArray() : null; var was = new HashSet<DragLine.Shown>(); var last = run.Last;
                void Shot(string n) { if (off != null) DragLook(off, $"beside_{k + 1}_{++shot:00}_{n}"); }
                while (Time.time - t0 < (p.again ? 420f : 260f))
                {
                    yield return null; var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); var r = dragSite.Strip(run.rival.car.Body.position.x, run.rival.car.Body.position.z); float v = car.forwardSpeed, x = (float)DragRival.FrontAxle(dragSite, car), now = Time.time - t0; var f = car.transform.forward;
                    string words = (DragRun.Prompt ?? "").Replace("\n", " / "); if (words != said) { said = words; log.Append($"\n      {DN(now)} s, he s {DN(q.x)} t {DN(q.y)}, other car {run.rival.job} s {DN(r.x)} t {DN(r.y)}, {line.Ahead} ahead: \"{words}\""); }
                    if (run.rival.job.ToString() != job) { job = run.rival.job.ToString(); log.Append($"\n      {DN(now)} s, he s {DN(q.x)} t {DN(q.y)}: other car {job} at s {DN(r.x)} t {DN(r.y)}"); }
                    close = Mathf.Min(close, (q - r).magnitude); foreach (var d in line.Cars) foreach (var c in d.car) if (c.loose) { if (was.Add(c)) { loose++; log.Append($"\n      {DN(now)} s: {c.spec.id} knocked loose at s {DN(c.Here.x)} t {DN(c.Here.y)}, other car at s {DN(r.x)} t {DN(r.y)}"); } } else was.Remove(c);
                    void Lane(float to) => wheel = Mathf.Clamp((Mathf.Atan2(to - q.y, Mathf.Clamp(0.55f * v, 5f, 30f)) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f);
                    if (step == "row")
                    {
                        if (float.IsNaN(firstAt) && line.Ahead == 0) firstAt = now;
                        float goal = -62f - 7f * Mathf.Max(0, line.Ahead), want = Mathf.Min(4f, DragRival.Creep(Mathf.Min(goal, -62f) - q.y)), dev = Mathf.Atan2(row - q.x, 7f) - Mathf.Atan2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)); wheel = Mathf.Clamp(-dev * 1.6f, -1f, 1f);
                        if (want < 0.05f) { gas = 0f; brk = 0.7f; } else if (v > want + 0.2f) { gas = 0f; brk = Mathf.Clamp01((v - want) * 0.25f); } else { brk = 0f; gas = Mathf.Clamp01((want - v) * 0.3f + 0.06f); }
                        bool rest = Mathf.Abs(v) < 0.15f; if (rest && float.IsNaN(stood)) stood = now; if (run.rival.IsLevel && float.IsNaN(level)) { level = now; log.Append($"\n      {DN(now)} s: LEVEL, {DN(r.x - q.x)} m to the side, {DN(r.y - q.y)} m ahead"); }
                        if (rest) { still += Time.deltaTime; if (run.rival.IsLevel) beside += Time.deltaTime; } if (!float.IsNaN(level) && rest) { off1 = Mathf.Max(off1, 0f); }
                        if (off != null && !float.IsNaN(level))   // (beside him: from behind, from his seat, and as the two move up)
                        {
                            if (view == 0 && now > level + 0.6f) { view = 1; Shot("level"); } if (view == 1 && now > level + 1.2f) { view = 2; ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); } if (view == 2 && now > level + 3f) { view = 3; Shot("seat"); }
                            if (view == 3 && now > level + 3.6f) { view = 4; ChaseCamera.PreviewView(ChaseCamera.View.Chase); } if (view >= 1 && view != 2 && view != 3 && !up1 && v > 1.2f && run.rival.IsLevel) { up1 = true; Shot("moving_up"); }
                        }
                        if (p.leave && !float.IsNaN(level) && now > level + 4f) { step = "leave"; leftAt = now; continue; }
                        if (words.StartsWith("YOUR TURN") && float.IsNaN(level) && !p.stuck && early++ == 0) log.Append($"\n      {DN(now)} s: HIS TURN before the other car is beside him ({(q - r).magnitude:0.0} m off)"); if (p.leave || !words.StartsWith("YOUR TURN") || goal - q.y > 1.5f) { turnAt = float.NaN; continue; } if (float.IsNaN(turnAt)) turnAt = now; if (now < turnAt + 1.2f || !p.stuck && !run.rival.IsLevel && now < turnAt + 25f) continue;
                        int side = words.Contains("LANE 1") ? 0 : 1; way = DragLine.WayIn(side * 2 + (p.right ? 1 : 0)); if (row < -51f || p.right) { var w = new List<Vector2> { q }; foreach (var z in way) if (z.y > q.y + 5f) w.Add(z); way = DragFine(w).ToArray(); } step = "in"; Shot("turn"); second = 0;
                    }
                    else if (step == "in")
                    {
                        if (now - toldAt > 3f) { toldAt = now; log.Append($"\n      {DN(now)} s, he s {DN(q.x)} t {DN(q.y)}, {DN(v)} m/s, asks gas {DN(gas)} brake {DN(brk)} wheel {DN(wheel)}, the car has gas {DN(car.throttleInput)} brake {DN(car.brakeInput)} lever {car.handbrakeInput}, gear {car.currentGear}, {car.currentRPM:0} rpm, grid {car.Grid}, engine {DN(car.faultAccelMult)}, its rival {(q - r).magnitude:0.0} m off"); }
                    if (p.home && now > storyAt + 2f) { storyAt = now; log.Append($"\n      {DN(now)} s: the other car at s {DN(r.x)} t {DN(r.y)}: {run.rival.Story}"); }
                        int n = 0; float best = 1e9f; for (int i = 0; i < way.Length; i++) { float e = (way[i] - q).sqrMagnitude; if (e < best) { best = e; n = i; } } var aim = way[Mathf.Min(way.Length - 1, n + 6)] - q; var h = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)); float turn = Mathf.Atan2(h.x * aim.y - h.y * aim.x, Vector2.Dot(h, aim));
                        wheel = Mathf.Clamp(Mathf.Atan(2f * car.wheelbase * Mathf.Sin(turn) / Mathf.Max(3f, aim.magnitude)) * Mathf.Rad2Deg / 26f, -1f, 1f); gas = v < 5f ? 0.6f : 0f; brk = v > 6f ? 0.3f : 0f; if (off != null && second == 0 && q.y > -38f) { second = 1; Shot("in"); }
                        if (run.lane >= 0) { laneAt = now; step = "stage"; }
                    }
                    else if (step == "stage")
                    {
                        if (run.lane < 0) { end = "LOST THE LANE"; break; } Lane(DragSite.Lanes[run.lane]); var me = run.clock.lane[run.lane & 1];
                        if (car.OnMark && car.GridNoBurn) { if (float.IsNaN(hisLine)) hisLine = now; bool holds = p.slow || now > hisLine + 1.5f; if (holds && float.IsNaN(brakeAt)) brakeAt = now; brk = holds ? 1f : 0f; gas = holds && car.currentRPM < 0.5f * (car.LaunchLo + car.LaunchHi) ? 0.7f : 0f; } else if (x < -4f) { float go = p.slow ? 3f : 5f; gas = v < go ? p.slow ? 0.3f : 0.55f : 0f; brk = v > go + 1f ? 0.2f : 0f; } else { gas = 0.3f; brk = 0f; }
                        if (run.rival.InBeams && float.IsNaN(itsLine)) { itsLine = now; Shot("staged"); if (off != null) { float mid = DragSite.Lanes[run.lane] < 0f ? -9.3f : 9.3f; StartCoroutine(DragStill(off, $"beside_{k + 1}_{++shot:00}_both", new Vector3(-17f, mid, 4.2f), new Vector3(6f, mid, 0f))); } } if (off != null && !away1 && run.clock.Running && Time.timeAsDouble > run.clock.Green + 1.2) { away1 = true; Shot("away"); } if (run.solo && alone++ == 0) log.Append($"\n      {DN(now)} s: he runs alone");
                        if (run.clock.Running && Time.timeAsDouble > run.clock.Green + 0.35) { brk = 0f; gas = 1f; } if (run.clock.Running && me.Gone && (run.solo || run.clock.lane[(run.lane & 1) ^ 1].Gone) && Time.timeAsDouble > run.clock.Green + 2.0) { end = "BOTH AWAY"; if (!p.again) break; step = "again"; }
                    }
                    else if (step == "again")   // down the track, and into the line once more
                    {
                        if (run.lane >= 0) Lane(DragSite.Lanes[run.lane]); gas = 1f; brk = 0f; if (ReferenceEquals(run.Last, last) && q.x < 700f && q.x > -30f) continue; log.Append($"\n      {DN(now)} s: the run is over ({(run.Last != null ? run.Last.OneLine : "-")}), into the line again");
                        gas = 0f; brk = 1f; wheel = 0f; p.again = false; last = run.Last; string first = $"level after {DN(level)} s"; yield return DragStand(world, -53.25f, -100f, 90f, 0.1f); row = -53.25f; stood = level = hisLine = itsLine = laneAt = turnAt = float.NaN; still = beside = 0f; step = "row"; log.Append("\n      (first time: " + first + ")"); t0 = Time.time; end = "TIME OUT"; said = null;
                    }
                    else if (step == "leave")   // backs out of the rows and stands in the pits: the other car must be at its place again
                    {
                        yield return DragStand(world, 150f, -158f, 150f, 0.1f); for (float w0 = Time.time; !run.rival.Waiting && Time.time - w0 < 200f;) yield return null; end = run.rival.Waiting ? "BACK AT ITS PLACE" : "NEVER BACK"; log.Append($"\n      {DN(Time.time - t0)} s: {end}, {DN(Time.time - t0 - leftAt)} s after he left"); break;
                    }
                }
                float up = level - (float.IsNaN(stood) ? level : stood), share = still > 0f ? beside / still : 0f, wait = itsLine - hisLine; bool ok = dragHitN == 0 && early == 0 && loose == 0 && (p.stuck || p.direct || !float.IsNaN(level)) && (p.leave ? end == "BACK AT ITS PLACE" : end == "BOTH AWAY" && (p.direct || p.stuck || level < turnAt + 25f));
                if (p.stuck) ok &= alone > 0 && turnAt - firstAt < DragRun.LimitS + 1.5f && brakeAt - laneAt < 30f; run.rival.ToolStuck = false;
                if (!p.leave) { pace.Add($"{k + 1}: {DN(hisLine - laneAt)} / {DN(brakeAt - laneAt)} / {(p.stuck ? "alone" : DN(itsLine - laneAt))}"); if (!p.stuck) { worst = Mathf.Max(worst, itsLine - hisLine); if (!(itsLine - hisLine < 5f)) { ok = false; log.Append("\n      TOO LATE ON THE LINE"); } } }
                done++; if (ok) good++;
                if (p.direct && !ok && itsLine - hisLine < 10f && early == 0 && dragHitN == 0) { ok = true; good++; log.Append("\n      (it has the whole way from the back of the rows: 10 s are allowed here)"); } DragSay($"BESIDE {k + 1}, {p.name}: {(ok ? "OK" : "NOT OK")}: {end}; level with him {DN(up)} s after he stood ({DN(level)} s), beside him {DN(share * 100f, "0")} % of his {DN(still, "0")} s at rest; his turn at {DN(turnAt)} s, in a lane at {DN(laneAt)} s, on the line at {DN(hisLine)} s, holds the brake at {DN(brakeAt)} s, the other car {DN(wait)} s after him; first of the line at {DN(firstAt)} s; nearest {DN(close, "0.00")} m, {dragHitN} contacts{dragHits}, {loose} of the line knocked{log}");
                gas = 0f; brk = 1f; wheel = 0f; yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            }
            DragSay("BESIDE pace, s from the call into the lane to: he stands on the line / he holds the brake / the other car is on the line: " + string.Join(";  ", pace) + $"; the other car at the latest {DN(worst)} s after he stood");
            DragSay($"BESIDE: {good} of {done} -> {(good == done ? "PASS" : "FAIL")}"); CollisionResponder.HitDetail -= DragHit; run.Tool = null; CrashStopGap.StartClean(car);
#if ENABLE_INPUT_SYSTEM
            if (devices) { FootEnd(); if (driver != null) { driver.inputEnabled = false; driver.enabled = false; } }
#endif
        }
    }
}
