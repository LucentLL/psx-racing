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
        sealed class BesideCase { public string name; public float row, start = -100f; public bool right, menu, leave, again; }
        IEnumerator DragBeside(CityWorld world, OffscreenView off)
        {
            var line = DragLine.Active; var run = DragRun.Active; if (line == null || run == null) { DragSay("BESIDE none: the row dragline or dragtree is off"); yield break; }
            var plan = new[]
            {
                new BesideCase { name = "right row of the line, takes the left lane", row = -53.25f }, new BesideCase { name = "right row, takes the right lane", row = -53.25f, right = true },
                new BesideCase { name = "left row, left lane", row = -50.15f }, new BesideCase { name = "left row, right lane", row = -50.15f, right = true },
                new BesideCase { name = "third row, right lane", row = -56.35f, right = true }, new BesideCase { name = "outermost row, left lane", row = -59.45f, start = -91.5f },
                new BesideCase { name = "from the menu, left lane", row = -50.15f, menu = true }, new BesideCase { name = "from the menu, right lane, then in line again", row = -50.15f, menu = true, right = true, again = true },
                new BesideCase { name = "leaves the line", row = -53.25f, leave = true }, new BesideCase { name = "right row once more", row = -53.25f },
            };
            var only = new HashSet<int>(); foreach (string p in (System.Environment.GetEnvironmentVariable("PSX_BESIDE") ?? "").Split(',')) if (int.TryParse(p.Trim(), out int v0)) only.Add(v0);
            CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit; car.manualMode = false; DebugWorldOps.SetHour(2); { var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) hand.inputEnabled = true; }
            float gas = 0f, brk = 1f, wheel = 0f; DragSay($"BESIDE: he drives {car.activeSpec?.id}, {car.activeSpec?.hp} hp, {car.activeSpec?.drv}, engine {DN(car.faultAccelMult)}"); run.Tool = () => { car.Converter = true; car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = false; }; int good = 0, done = 0;
            if (off != null) ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            yield return DragStand(world, 150f, -158f, 150f, 0.5f);
            for (int k = 0; k < plan.Length; k++)
            {
                var p = plan[k]; if (only.Count > 0 && !only.Contains(k + 1)) continue; if (DragLate("beside " + (k + 1))) break;
                for (float w0 = Time.time; (!run.rival.Waiting || DragLine.InLine || Time.time - w0 < 2f) && Time.time - w0 < 150f;) { gas = 0f; brk = 1f; wheel = 0f; yield return null; }   // (each case from a car at its place, and he out of the line)
                gas = 0f; brk = 1f; wheel = 0f; float row = p.row; if (p.menu) { run.ToolLine(); yield return null; while (run.Cutting) yield return null; } else yield return DragStand(world, row, p.start, 90f, 0.1f);
                dragHits = ""; dragHitN = 0; var log = new StringBuilder(); float t0 = Time.time, stood = float.NaN, level = float.NaN, moved = 0f, off1 = 0f, still = 0f, beside = 0f, close = 99f, hisLine = float.NaN, itsLine = float.NaN, laneAt = float.NaN, turnAt = float.NaN, leftAt = float.NaN; float toldAt = -9f; string said = null, end = "TIME OUT", job = null, step = "row"; int shot = 0, early = 0, loose = 0, second = 0; Vector2[] way = null; var was = new HashSet<DragLine.Shown>(); var last = run.Last;
                void Shot(string n) { if (off != null) DragShot(off, $"beside_{k + 1}_{++shot:00}_{n}"); }
                while (Time.time - t0 < (p.again ? 420f : 260f))
                {
                    yield return null; var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); var r = dragSite.Strip(run.rival.car.Body.position.x, run.rival.car.Body.position.z); float v = car.forwardSpeed, x = (float)DragRival.FrontAxle(dragSite, car), now = Time.time - t0; var f = car.transform.forward;
                    string words = (DragRun.Prompt ?? "").Replace("\n", " / "); if (words != said) { said = words; log.Append($"\n      {DN(now)} s, he s {DN(q.x)} t {DN(q.y)}, other car {run.rival.job} s {DN(r.x)} t {DN(r.y)}, {line.Ahead} ahead: \"{words}\""); }
                    if (run.rival.job.ToString() != job) { job = run.rival.job.ToString(); log.Append($"\n      {DN(now)} s, he s {DN(q.x)} t {DN(q.y)}: other car {job} at s {DN(r.x)} t {DN(r.y)}"); }
                    close = Mathf.Min(close, (q - r).magnitude); foreach (var d in line.Cars) foreach (var c in d.car) if (c.loose) { if (was.Add(c)) { loose++; log.Append($"\n      {DN(now)} s: {c.spec.id} knocked loose at s {DN(c.Here.x)} t {DN(c.Here.y)}, other car at s {DN(r.x)} t {DN(r.y)}"); } } else was.Remove(c);
                    void Lane(float to) => wheel = Mathf.Clamp((Mathf.Atan2(to - q.y, Mathf.Clamp(0.55f * v, 5f, 30f)) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f);
                    if (step == "row")
                    {
                        float goal = -62f - 7f * Mathf.Max(0, line.Ahead), want = Mathf.Min(4f, DragRival.Creep(Mathf.Min(goal, -62f) - q.y)), dev = Mathf.Atan2(row - q.x, 7f) - Mathf.Atan2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)); wheel = Mathf.Clamp(-dev * 1.6f, -1f, 1f);
                        if (want < 0.05f) { gas = 0f; brk = 0.7f; } else if (v > want + 0.2f) { gas = 0f; brk = Mathf.Clamp01((v - want) * 0.25f); } else { brk = 0f; gas = Mathf.Clamp01((want - v) * 0.3f + 0.06f); }
                        bool rest = Mathf.Abs(v) < 0.15f; if (rest && float.IsNaN(stood)) stood = now; if (run.rival.IsLevel && float.IsNaN(level)) { level = now; log.Append($"\n      {DN(now)} s: LEVEL, {DN(r.x - q.x)} m to the side, {DN(r.y - q.y)} m ahead"); }
                        if (rest) { still += Time.deltaTime; if (run.rival.IsLevel) beside += Time.deltaTime; } if (!float.IsNaN(level) && rest) { off1 = Mathf.Max(off1, 0f); }
                        if (off != null && !float.IsNaN(level) && now > level + 0.6f && shot == 0) Shot("level"); if (off != null && shot == 1 && !float.IsNaN(level) && now > level + 6f) Shot("wait");
                        if (p.leave && !float.IsNaN(level) && now > level + 4f) { step = "leave"; leftAt = now; continue; }
                        if (words.StartsWith("YOUR TURN") && float.IsNaN(level) && early++ == 0) log.Append($"\n      {DN(now)} s: HIS TURN before the other car is beside him ({(q - r).magnitude:0.0} m off)"); if (p.leave || !words.StartsWith("YOUR TURN") || goal - q.y > 1.5f) { turnAt = float.NaN; continue; } if (float.IsNaN(turnAt)) turnAt = now; if (now < turnAt + 1.2f || !float.IsNaN(turnAt) && !run.rival.IsLevel && now < turnAt + 25f) continue;
                        int side = words.Contains("LANE 1") ? 0 : 1; way = DragLine.WayIn(side * 2 + (p.right ? 1 : 0)); if (row < -51f || p.right) { var w = new List<Vector2> { q }; foreach (var z in way) if (z.y > q.y + 5f) w.Add(z); way = DragFine(w).ToArray(); } step = "in"; Shot("turn"); second = 0;
                    }
                    else if (step == "in")
                    {
                        if (now - toldAt > 3f) { toldAt = now; log.Append($"\n      {DN(now)} s, he s {DN(q.x)} t {DN(q.y)}, {DN(v)} m/s, asks gas {DN(gas)} brake {DN(brk)} wheel {DN(wheel)}, the car has gas {DN(car.throttleInput)} brake {DN(car.brakeInput)} lever {car.handbrakeInput}, gear {car.currentGear}, {car.currentRPM:0} rpm, grid {car.Grid}, engine {DN(car.faultAccelMult)}, its rival {(q - r).magnitude:0.0} m off"); }
                        int n = 0; float best = 1e9f; for (int i = 0; i < way.Length; i++) { float e = (way[i] - q).sqrMagnitude; if (e < best) { best = e; n = i; } } var aim = way[Mathf.Min(way.Length - 1, n + 6)] - q; var h = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)); float turn = Mathf.Atan2(h.x * aim.y - h.y * aim.x, Vector2.Dot(h, aim));
                        wheel = Mathf.Clamp(Mathf.Atan(2f * car.wheelbase * Mathf.Sin(turn) / Mathf.Max(3f, aim.magnitude)) * Mathf.Rad2Deg / 26f, -1f, 1f); gas = v < 5f ? 0.6f : 0f; brk = v > 6f ? 0.3f : 0f; if (off != null && second == 0 && q.y > -38f) { second = 1; Shot("in"); }
                        if (run.lane >= 0) { laneAt = now; step = "stage"; }
                    }
                    else if (step == "stage")
                    {
                        if (run.lane < 0) { end = "LOST THE LANE"; break; } Lane(DragSite.Lanes[run.lane]); var me = run.clock.lane[run.lane & 1];
                        if (car.OnMark && car.GridNoBurn) { if (float.IsNaN(hisLine)) hisLine = now; brk = 1f; gas = car.currentRPM < 0.5f * (car.LaunchLo + car.LaunchHi) ? 0.7f : 0f; } else if (x < -4f) { gas = v < 3f ? 0.3f : 0f; brk = 0f; } else { gas = 0.3f; brk = 0f; }
                        if (run.rival.InBeams && float.IsNaN(itsLine)) { itsLine = now; Shot("staged"); }
                        if (run.clock.Running && Time.timeAsDouble > run.clock.Green + 0.35) { brk = 0f; gas = 1f; } if (run.clock.Running && me.Gone && run.clock.lane[(run.lane & 1) ^ 1].Gone && Time.timeAsDouble > run.clock.Green + 2.0) { end = "BOTH AWAY"; if (!p.again) break; step = "again"; }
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
                float up = level - (float.IsNaN(stood) ? level : stood), share = still > 0f ? beside / still : 0f, wait = itsLine - hisLine; bool ok = dragHitN == 0 && early == 0 && loose == 0 && !float.IsNaN(level) && (p.leave ? end == "BACK AT ITS PLACE" : end == "BOTH AWAY" && level < turnAt + 25f); done++; if (ok) good++;
                DragSay($"BESIDE {k + 1}, {p.name}: {(ok ? "OK" : "NOT OK")}: {end}; level with him {DN(up)} s after he stood ({DN(level)} s), beside him {DN(share * 100f, "0")} % of his {DN(still, "0")} s at rest; his turn at {DN(turnAt)} s, in a lane at {DN(laneAt)} s, on the line at {DN(hisLine)} s, the other car {DN(wait)} s later; nearest {DN(close, "0.00")} m, {dragHitN} contacts{dragHits}, {loose} of the line knocked{log}");
                gas = 0f; brk = 1f; wheel = 0f; yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            }
            DragSay($"BESIDE: {good} of {done} -> {(good == done ? "PASS" : "FAIL")}"); CollisionResponder.HitDetail -= DragHit; run.Tool = null; CrashStopGap.StartClean(car);
        }
    }
}
