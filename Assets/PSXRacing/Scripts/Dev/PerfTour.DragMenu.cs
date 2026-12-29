using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// Part <c>menu</c> (<c>there</c>: only its last leg, DRIVE THERE; dragvisit-1226; the last of a run, it changes the scene; needs no card): the strip chosen as a player chooses it. The
    /// career's TRACK FILES -> GET IN LINE: set down in the line, a run, the slip's four ways, LEAVE, and the best time in the career. The arcade's
    /// course card -> TO THE TREE, and its result. The page behind the mark on the city map -> DRIVE THERE, with the way on the round map. Every
    /// button is reached over the links that the arrow keys and the pad walk, then pressed by the event that keys, pad or a finger send.
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator DragMenu(bool all = true)
        {
            deskBad.Clear(); deskGood.Clear(); float frame = Time.captureDeltaTime; string key = "psx.arcade.best." + TrackCatalog.StripId; bool had = PlayerPrefs.HasKey(key); float best = PlayerPrefs.GetFloat(key, 0f); string bestCar = ArcadeMode.BestCar(TrackCatalog.StripId);
            bool model = PcModel.On; if (NoCard) PcModel.On = false;   // (the modelled PC cannot be put together without a card; its pages are the same)
            yield return DeskGuard(DragMenuRun(all), 1500f); PcModel.On = model;
            Time.captureDeltaTime = frame; Time.timeScale = 1f; ArcadeMode.Simulate(false);
            if (had) { PlayerPrefs.SetFloat(key, best); PlayerPrefs.SetString("psx.arcade.bestcar." + TrackCatalog.StripId, bestCar); } else { PlayerPrefs.DeleteKey(key); PlayerPrefs.DeleteKey("psx.arcade.bestcar." + TrackCatalog.StripId); }
            foreach (var g in deskGood) DragSay("  ok    " + g); foreach (var b in deskBad) DragSay("  FAULT " + b);
            DragSay("MENU " + (deskBad.Count == 0 ? "PASS, " : "FAIL, ") + deskGood.Count + " right, " + deskBad.Count + " wrong");
        }

        /// <summary>The control reached from where the page's cursor stands, over the links alone: the presses it takes, or -1.</summary>
        static int DragSteps(Button to)
        {
            var es = EventSystem.current; if (es == null || to == null) return -1; var g = es.currentSelectedGameObject; var from = g != null ? g.GetComponent<Selectable>() : null; if (from == null) return -1;
            var n = new Dictionary<Selectable, int> { [from] = 0 }; var q = new Queue<Selectable>(); q.Enqueue(from);
            while (q.Count > 0)
            {
                var s = q.Dequeue(); if (s == to) return n[s];
                foreach (var t in new[] { s.FindSelectableOnUp(), s.FindSelectableOnDown(), s.FindSelectableOnLeft(), s.FindSelectableOnRight() }) if (t != null && t.isActiveAndEnabled && !n.ContainsKey(t)) { n[t] = n[s] + 1; q.Enqueue(t); }
            }
            return -1;
        }

        /// <summary>A control pressed: by keys and pad (finger false), or by a finger or the mouse on it.</summary>
        IEnumerator DragPress(string name, bool finger)
        {
            yield return DeskUntil(() => DeskFind(name) != null, 30f, "the button " + name); yield return DeskFrames(4);
            var b = DeskFind(name); if (b == null) throw new DeskStop("the button " + name + " went away"); if (!b.IsInteractable()) throw new DeskStop("the button " + name + " is off");
            int n = DragSteps(b); DeskCheck(n >= 0, name + " can be walked to with keys and pad", n + " presses");
            var d = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            if (finger) ExecuteEvents.Execute(b.gameObject, d, ExecuteEvents.pointerClickHandler);
            else { EventSystem.current.SetSelectedGameObject(b.gameObject); ExecuteEvents.Execute(b.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler); }
        }

        /// <summary>From the press to his own hands on the wheel at the strip.</summary>
        IEnumerator DragArrive(string how, bool seated)
        {
            float t0 = Time.realtimeSinceStartup; car = null;
            yield return DeskUntil(() => CityMode.Instance != null && CityMode.Instance.player != null && SceneManager.GetActiveScene().buildIndex != 0, 400f, how + ": the city");
            car = CityMode.Instance.player; Vector3 first = car.transform.position;
            yield return DeskUntil(() => DragStrip.Open && DragRun.Active != null && DragRun.Active.tree != null, 200f, how + ": the strip stands");
            if (seated) { yield return DeskUntil(() => DragRun.Active.Cutting, 60f, how + ": it goes black"); yield return DeskUntil(() => !DragRun.Active.Cutting, 90f, how + ": he is set down"); }
            yield return DeskUntil(() => CityMode.Instance.Live, 60f, how + ": the city lets him drive"); yield return DeskFrames(20);
            var a = dragSite.Strip(first.x, first.z); deskGood.Add(how + ": " + DN(Time.realtimeSinceStartup - t0, "0") + " s after the press (no card), the city was read from s " + DN(a.x, "0") + " t " + DN(a.y, "0"));
            if (seated) DeskCheck(a.x > -700f && a.x < -500f, how + ": the city was not read Uptown first");
        }
        /// <summary>The drive loaded once more during the visit, as RESTART and the LAB's reload do it.</summary>
        IEnumerator DragAgain(string how)
        {
            var menu = FindAnyObjectByType<PauseMenu>(); if (menu == null) throw new DeskStop("no pause menu for " + how); var old = car; menu.RestartForLab();
            yield return DeskUntil(() => old == null, 60f, how + ": the old drive is gone"); yield return DragArrive(how, true);
        }
        /// <summary>Part <c>feet</c> (no card): the way to the tree as people drive it, in the car of PSX_TOUR_CAR: with a burnout from standing and rolling, without one, foot down too early.
        /// Does the help stop him in the beam, has he a run and a slip? Who rolls through does what the words say: back up, wait, again.</summary>
        IEnumerator DragFeet(CityWorld world)
        {
            var run = DragRun.Active; yield return DragStand(world, 150f, -158f, 150f, 0.2f); float gas = 0f, brk = 1f, wheel = 0f; bool lever = false, wasRev = car.allowReverse; car.allowReverse = true; var spec = car.activeSpec;
            run.Tool = () => { car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = lever; }; DragSay($"FEET {(spec != null ? spec.id : "?")}, {(spec != null ? spec.drv : "?")}, front share {DN(car.frontDriveShare, "0.00")}, help {!DragRun.ByHand}; the engine gives {DN(car.faultAccelMult * 100f, "0")} % of its sheet as the car stands"); int good = 0; if (System.Environment.GetEnvironmentVariable("PSX_FEET_SOUND") == "1") { car.faultAccelMult = 1f; DragSay("FEET a sound engine from here on"); }
            var ways = new[] { "stops, lever or brake with gas, then half gas", "walks up, foot down in the last 4 m", "walks up with a light foot", "gas with the lever while rolling, then half gas", "half gas all the way", "foot down all the way", "set down 8 m past the beam: back up", "set down 45 m past the beam, then behind the line again: SKIP", "as before, but he only waits there until he is called", "rolls into the beam, does nothing for 70 s, then goes", "comes from the line at his turn, gas with the lever while rolling", "drives into a free lane, the other car in its place, gas with the lever while rolling", "stands in a lane that a pair has already, in front of them", "from the line, but he goes 30 s after his turn came, and at 4 mph" };
            string only = System.Environment.GetEnvironmentVariable("PSX_FEET"); int asked = 0;   // PSX_FEET=4,5: these ways alone
            foreach (string one in string.IsNullOrEmpty(only) ? new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14" } : only.Split(','))
            {
                int w = int.Parse(one.Trim()) - 1; asked++;
                if (w < 10) { run.ToolRun(1); yield return null; while (run.Cutting) yield return null; }
                else
                {
                    for (int i = 0; i < 3; i++) { DragSet(1, -60f); yield return null; }   // (behind the lanes: what was before is over)
                    run.rival.Put(DragRival.WaitAt.x, DragRival.WaitAt.y, DragRival.WaitYaw, -1); if (w == 11) DragSet(1, -44f); else if (w == 12) { bool Pair13() { foreach (var d in DragLine.Active.Cars) if (d.side == 1 && d.step == DragLine.Step.ToBox && d.t < 6f) return true; return false; } DragSet(1, -110f); for (float w0 = Time.time; !Pair13() && Time.time - w0 < 90f;) yield return null; if (!Pair13()) DragSay("FEET 13: no pair came to the right side in 90 s"); DragSet(3, -9f); } else yield return DragStand(world, -53.25f, -98f, 90f, 0.2f);
                }
                Vector2[] track = null; int near = 0, left = 0; float went = float.NaN, limit = w == 10 || w == 13 ? 330f : 200f, turnAt = float.NaN; bool line = w == 10 || w == 13; string sides = ""; var steps = new Dictionary<DragLine.Duo, DragLine.Step>(); bool roll = w == 3 || w >= 10;
                var last = run.Last; int lane = run.lane >= 0 ? run.lane : 1; float t0 = Time.time, burn = 0f, most = -99f, atFour = float.NaN, pastT = 0f, backAt = float.NaN, again = float.NaN, staged = float.NaN, inBeam = float.NaN; string words = "", prev = null; bool front = car.frontDriveShare > 0.999f, stood = false; int past = 0; bool put = false; float pressed = float.NaN; int pairs = DragLine.Active != null ? DragLine.Active.Runs : 0; float called = float.NaN, heat = 0f, slip = 0f, burnt = 0f, trace = 0f; bool asked1 = false;
                while (Time.time - t0 < limit && ReferenceEquals(run.Last, last))
                {
                    yield return null; float t = Time.time - t0, x = (float)DragRival.FrontAxle(dragSite, car), v = car.forwardSpeed; var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); var f = car.transform.forward; most = Mathf.Max(most, run.phase == DragRun.Phase.Called || run.phase == DragRun.Phase.Open ? x : most);
                    wheel = v < 0f ? 0f : Mathf.Clamp((Mathf.Atan2(DragSite.Lanes[lane] - q.y, Mathf.Clamp(0.55f * v, 6f, 40f)) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f);
                    if (float.IsNaN(went) && run.phase == DragRun.Phase.Tree) went = t;
                    if (DragLine.Active != null) foreach (var d in DragLine.Active.Cars) { if (steps.TryGetValue(d, out var was) && was == DragLine.Step.Line && d.step == DragLine.Step.ToBox && run.phase == DragRun.Phase.Called && run.rival.job < DragRival.Job.PreStaged) left++; steps[d] = d.step; }
                    heat = Mathf.Max(heat, car.TireHeat); if (car.GridBurning) { slip = Mathf.Max(slip, car.GridSlip); burnt += Time.deltaTime; }
                    if (t >= trace && words.Length < 9000) { trace = t + (t < 12f ? 3f : 10f); words += $"\n          . {DN(t)} s x {DN(x, "0.00")} v {DN(v, "0.00")} gear {car.currentGear} grid {car.Grid} noburn {car.GridNoBurn} pedals {DN(car.throttleInput, "0.00")}/{DN(car.brakeInput, "0.00")}/{car.handbrakeInput} mine {DN(gas, "0.00")}/{DN(brk, "0.00")}/{lever} past {past} {run.phase} lane {run.lane} manual {car.manualMode} rpm {DN(car.currentRPM, "0")}{DragOthers(run)}"; }
                    asked1 |= run.ToolBurns; string say = DragRun.Prompt; if (say != prev) { prev = say; if (say != null && words.Length < 9000) words += $"\n        {DN(t)} s, x {DN(x, "0.00")}, {DN(v)} m/s: {say.Replace("\n", " / ")}"; }
                    if (float.IsNaN(atFour) && x > -4f && x < 0.5f) atFour = v; lever = false; bool mark = car.OnMark && car.GridNoBurn;
                    if (run.phase == DragRun.Phase.Tree || run.phase == DragRun.Phase.Run) { bool go = Time.timeAsDouble > run.clock.Green + 0.3; gas = go ? 1f : 0.5f; brk = go ? 0f : 1f; continue; }
                    if (run.phase == DragRun.Phase.Done) { gas = 0f; brk = 0.6f; continue; }
                    if (w == 9 && run.phase == DragRun.Phase.Called && mark && t < 72f) { if (float.IsNaN(staged)) { staged = t; inBeam = x; } gas = brk = 0f; continue; }
                    if (run.phase == DragRun.Phase.Called && mark) { past = 0; if (float.IsNaN(staged)) { staged = t; inBeam = x; } bool st = run.clock.lane[lane & 1].Staged; brk = st ? 1f : 0f; gas = st ? 0.5f : 0.2f; continue; }
                    if (w >= 6 && w <= 8 && !put && t > 2f)
                    {
                        put = true; DragSet(lane, w == 6 ? 8f : 45f); if (w == 7 || w == 8) { for (float w0 = Time.time; Time.time - w0 < 1.5f;) { gas = 0f; brk = 1f; yield return null; } DragSet(lane, -9f); }
                        gas = 0f; brk = 0f; lever = true; yield return null; continue;
                    }
                    if (w == 7 && put && float.IsNaN(pressed))   // he stands and reads; three seconds later he presses the button
                    {
                        gas = 0f; brk = 0f; lever = true; if (!DragRun.AtSlip || DragRun.Action != "SKIP") { pastT = t; continue; }
                        if (t - pastT < 3f) continue; pressed = t; DragRun.ToolPress = true; for (int i = 0; i < 3; i++) yield return null; while (run.Cutting) yield return null; lane = run.lane; past = 0; words += $"\n        {DN(t)} s: the button pressed, set down in lane {lane}"; continue;
                    }
                    if (w == 8 && put && float.IsNaN(called))   // he only waits
                    {
                        gas = 0f; brk = 0f; lever = true; if (run.phase == DragRun.Phase.Called) { called = t; past = 0; } continue;
                    }
                    if (w >= 10 && run.lane < 0 && run.phase == DragRun.Phase.Open && x > -20f && (DragRun.Prompt ?? "").StartsWith("A PAIR IS ON THIS SIDE")) { gas = 0f; brk = 1f; if (Mathf.Abs(v) < 0.3f) { brk = 0f; lever = true; } continue; }   // (he reads it, and waits)
                    if (w == 12 && run.lane >= 0) lane = run.lane; if (w == 12 && run.phase == DragRun.Phase.Open) { gas = brk = 0f; lever = true; continue; }
                    if (line && (run.lane < 0 || x < -15.5f))   // in the line, then by the line's own way into the lane he is given
                    {
                        Vector2 aim; float want; lever = false;
                        if (track == null)
                        {
                            float goal = -62f - 7f * Mathf.Max(0, DragLine.Active.Ahead); aim = new Vector2(-53.25f, q.y + 7f); want = Mathf.Min(4f, DragRival.Creep(goal - q.y)); string hud = DragRun.Prompt ?? "";
                            if (hud.StartsWith("YOUR TURN")) { if (float.IsNaN(turnAt)) turnAt = t; } if (hud.StartsWith("YOUR TURN") && goal - q.y < 1.5f && (w == 10 || t - turnAt > 30f)) { lane = hud.Contains("LANE 1") ? 1 : 3; track = DragFine(new List<Vector2>(DragLine.WayIn(lane))).ToArray(); near = 0; }
                        }
                        else
                        {
                            float best = 1e9f; for (int i = near; i < Mathf.Min(track.Length, near + 40); i++) { float e = (track[i] - q).sqrMagnitude; if (e < best) { best = e; near = i; } }
                            int to = near; for (float l = 0f; to + 1 < track.Length && l < 5f; to++) l += (track[to + 1] - track[to]).magnitude; aim = track[to]; want = w == 13 ? 2.2f : 5f; string sign = DragRun.Prompt ?? ""; if (sign.StartsWith("YOUR TURN") && !sides.EndsWith(sign)) sides += (sides == "" ? "" : " -> ") + sign; if (run.lane >= 0) lane = run.lane;
                        }
                        var h = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)); var g = aim - q; float turn = Mathf.Atan2(h.x * g.y - h.y * g.x, Vector2.Dot(h, g)); wheel = Mathf.Clamp(Mathf.Atan(2f * car.wheelbase * Mathf.Sin(turn) / Mathf.Max(3f, g.magnitude)) * Mathf.Rad2Deg / 26f, -1f, 1f);
                        if (want < 0.05f) { gas = 0f; brk = 0.7f; } else if (v > want + 0.2f) { gas = 0f; brk = Mathf.Clamp01((v - want) * 0.25f); } else { brk = 0f; gas = Mathf.Clamp01((want - v) * 0.3f + 0.06f); }
                        continue;
                    }
                    if (past == 0 && x > 0.15f) { past = 1; pastT = t; }
                    if (past > 0 && t - pastT > 0.4f)      // (it takes him a moment to see it)
                    {
                        if (past == 1) { gas = 0f; brk = 0.6f; if (x < -1.2f) past = 2; }                                                       // back up: the brake, held
                        else if (past == 2) { gas = v < -0.1f ? 0.6f : 0f; brk = 0f; if (v > -0.15f) { past = 3; if (float.IsNaN(backAt)) backAt = t; } }   // in reverse the gas stops him
                        else if (run.phase == DragRun.Phase.Called) { if (float.IsNaN(again)) again = t; gas = v < 1.5f ? 0.25f : 0f; brk = 0f; }          // once more, gently
                        else { gas = 0f; brk = 0f; lever = true; }                                                                              // the other lane is not ready: he waits
                        continue;
                    }
                    brk = 0f; float walk = v < 4f ? 0.45f : 0f;
                    if (w == 0) { if (x < -13f) gas = walk; else if (burn < 2.5f && x < -4.2f) { if (!stood) { gas = 0f; brk = 0.7f; if (Mathf.Abs(v) < 0.1f) stood = true; } else { gas = 1f; lever = front; brk = front ? 0f : 1f; burn += Time.deltaTime; } } else gas = 0.5f; }
                    else if (w == 1) gas = x < -4f ? walk : 1f;
                    else if (w == 2 || w >= 6 && !roll) gas = x < -6f ? walk : v < 2f ? 0.25f : 0f;
                    else if (roll) { if (x < -15f) gas = walk; else if (x < -4.2f && burn < 2.5f) { gas = 1f; lever = front; brk = front ? 0f : 1f; if (Mathf.Abs(v) < 0.6f) burn += Time.deltaTime; } else gas = v < 9f ? 0.5f : 0f; }
                    else gas = w == 4 ? 0.5f : 1f;
                }
                bool ok = !ReferenceEquals(run.Last, last); if (ok) good++;
                DragSay($"FEET {w + 1} {ways[w]}: {(ok ? "RUN AND SLIP" : "NO RUN, phase " + run.phase)} after {DN(Time.time - t0)} s; {DN(atFour)} m/s at 4 m; {(most > 0.15f ? $"THROUGH, {DN(most, "0.00")} m past; behind the line again at {DN(backAt)} s, called again at {DN(again)} s" : "stopped by the help")}{(w == 8 ? $"; called at {DN(called)} s" : "")}; {(DragLine.Active != null ? DragLine.Active.Runs : 0) - pairs} pairs ran meanwhile, {left} left the line while the other car was on its way in{(line ? $"; his turn at {DN(turnAt)} s, told on his way in: {sides}" : "")}; tree at {DN(went)} s; staged at {DN(staged)} s, {DN(inBeam * 100f, "0")} cm; burnout asked {asked1}, tires at most {DN(heat, "0.00")}, {DN(burnt)} s of burnout, wheels {DN(slip)} m/s{(ok ? "; " + run.Last.OneLine : "")}{words}");
            }
            DragSay($"FEET {good} of {asked} have their run"); run.Tool = null; car.allowReverse = wasRev;
        }

        /// <summary>Where the other lane's car and the pairs of the line are, for the log.</summary>
        string DragOthers(DragRun run)
        {
            string o = ""; var r = run.rival; if (r != null) { var q = dragSite.Strip(r.car.Body.position.x, r.car.Body.position.z); o = $"\n                other lane {r.lane} {r.job} at {DN(q.x)} {DN(q.y)} {DN(r.car.forwardSpeed)} m/s beams {r.InBeams} may {r.MayStage}; tree free {(run.lane >= 0 ? DragLine.TreeFree(run.lane >> 1) : true)} ready {run.ToolReady} staged {(run.lane >= 0 ? run.clock.lane[run.lane & 1].Staged : false)}"; }
            if (DragLine.Active != null) foreach (var d in DragLine.Active.Cars) o += $"; pair {d.step} side {d.side} {DN(d.t, "0")} s ({DN(d.car[0].Here.x, "0")} {DN(d.car[0].Here.y, "0")}, {DN(d.car[1].Here.x, "0")} {DN(d.car[1].Here.y, "0")})"; return o;
        }
        void DragSet(int lane, float s)
        {
            car.TeleportTo(DragRival.Ground(dragSite, s, DragSite.Lanes[lane]) + Vector3.up * 0.12f, Quaternion.LookRotation(dragSite.Down)); car.Body.linearVelocity = Vector3.zero; car.Body.angularVelocity = Vector3.zero;
        }

        /// <summary>Part <c>leave</c> (last of a run, needs no card): out of Charlotte 20 times while its tiles are on their way, by RESTART and by the menus in turn. The log
        /// tells how it went: "Failed to resolve instance id" = a collider was being cooked while the load took its mesh away. PSX_LEAVES: how many. SceneLeave says how long he waited.</summary>
        IEnumerator DragLeaves()
        {
            Time.captureDeltaTime = 0f; int.TryParse(System.Environment.GetEnvironmentVariable("PSX_LEAVES"), out int many); if (many <= 0) many = 20; var rng = new System.Random(148); float longest = SceneLeave.LongestS; bool halves = System.Environment.GetEnvironmentVariable("PSX_LEAVES_HALVES") == "1";   // (the first half: he waits till all is done; the second: time is up)
            for (int k = 1; k <= many; k++)
            {
                yield return DeskUntil(() => !SceneGate.Waiting && CityMode.Instance != null && CityMode.Instance.player != null && CityMode.Instance.Live, 200f, "the city"); car = CityMode.Instance.player; var world = CityMode.Instance.world;
                SceneLeave.LongestS = halves && k <= many / 2 ? 30f : longest; yield return DeskSecs(0.5f + (float)rng.NextDouble() * 3f, 10);
                // (two miles off by one jump: a ring of tiles is asked for; he presses the button some frames later)
                float a = (float)rng.NextDouble() * 6.28f; var p = car.transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1500f; p.y += 60f; car.TeleportTo(p, car.transform.rotation); car.Body.isKinematic = true; int wait = rng.Next(4, 40); for (int i = 0; i < wait; i++) yield return null;
                int jobs = CityWorker.InFlight, tiles = world.BakedPending, waits = SceneLeave.Waits, left = SceneLeave.Left; var old = car; bool menus = k % 2 == 0; Debug.Log($"[Leave] {k} {(menus ? "to the menus" : "from the start again")}: {jobs} jobs in hand, {tiles} tiles on their way");
                double t0 = Time.realtimeSinceStartupAsDouble; if (menus) { LifeHomeScreen.PendingTab = "charlotte"; SceneManager.LoadScene(0); } else FindAnyObjectByType<PauseMenu>().RestartForLab(); double call = (Time.realtimeSinceStartupAsDouble - t0) * 1000.0;
                DragSay($"LEAVE {k} {(menus ? "to the menus" : "from the start again")}: {jobs} jobs in hand, {tiles} tiles on their way; {(SceneLeave.Waits > waits ? $"waited {SceneLeave.LastMs:0} ms" : "no wait")}, {SceneLeave.Left - left} left, the press took {call:0} ms");
                yield return DeskUntil(() => old == null, 120f, "the old city to go");
            }
            yield return DeskUntil(() => !SceneGate.Waiting && CityMode.Instance != null && CityMode.Instance.player != null && CityMode.Instance.Live, 200f, "the city"); car = CityMode.Instance.player; yield return DeskSecs(5f, 60);
            SceneLeave.LongestS = longest; DragSay($"LEAVES {many} done: {SceneLeave.Waits} waits, the longest {SceneLeave.WorstMs:0} ms, {SceneLeave.Left} jobs left over in all");
        }

        /// <summary>Part <c>load</c> (the last of a run, needs no card): Charlotte loaded again and again from the pause menu, with the strip and without in turn: from the press to the
        /// frame the loading screen goes, and every frame of the first 10 s of the drive, from home. Part <c>near</c>: toward the strip at 120 mph, from the west and from the
        /// interstate's side, with the strip and without: the longest frames, and whether the cars stand before they could be seen. PSX_DRAGSTRIP must not be set: the row is flipped.</summary>
        IEnumerator DragLoads(bool loads)
        {
            DragMarks(false); Time.captureDeltaTime = 0f; var row = LabSwitches.Find(DragStrip.RowId); if (row == null || row.EnvHeld) { DragSay("LOAD: the row is held by PSX_DRAGSTRIP"); yield break; } bool was = row.chosen; float took = 0f;
            var frames = new List<float>(); bool watch = false; var own = new List<float>(); var during = new List<string>(); IEnumerator Watch() { while (true) { float t = Time.realtimeSinceStartup; double o = DragPace.Own; string d = DragLine.Doing; yield return null; if (watch) { frames.Add((Time.realtimeSinceStartup - t) * 1000f); own.Add((float)(DragPace.Own - o)); during.Add(d); } } }
            string Scripts(int n) { var l = DragPace.Took.Select(k => $"{k.Key} {k.Value / Mathf.Max(1, n):0.000}").ToList(); return l.Count == 0 ? "nothing" : string.Join(", ", l); }
            string Named(int n) => string.Join(", ", Enumerable.Range(0, own.Count).OrderByDescending(i => own[i]).Take(n).Select(i => $"{own[i]:0} {(during[i] == "" ? "-" : during[i])}")); var watcher = StartCoroutine(Watch());
            string Longest(int n) { string One(List<float> k) { var l = new List<float>(k); l.Sort(); l.Reverse(); return string.Join(" ", l.Take(n).Select(x => DN(x))) + $" (middle {DN(l.Count > 0 ? l[l.Count / 2] : 0f, "0.00")})"; } return $"by the clock {One(frames)}, the thread's own time {One(own)}, {frames.Count} frames"; }
            string Steps(int n) { var l = DragPace.All.OrderByDescending(x => x.own).Take(n).Select(x => $"{x.own:0.0} ({x.ms:0.0}) {x.what}"); return $"the strip's own steps {DragPace.All.Count}, own time {DragPace.All.Sum(x => x.own):0.0} ms, by the clock {DragPace.All.Sum(x => x.ms):0.0} ms, over 4 ms {DragPace.All.Count(x => x.own > 4.0)} ({DragPace.All.Count(x => x.ms > 4.0)}); the longest: {string.Join(", ", l)}"; }
            float Mid(List<float> l) { var m = new List<float>(l); m.Sort(); int n = m.Count; return n == 0 ? 0f : n % 2 == 1 ? m[n / 2] : 0.5f * (m[n / 2 - 1] + m[n / 2]); }
            IEnumerator Load(bool on)
            {
                LabSwitches.Set(row, on, false); var menu = FindAnyObjectByType<PauseMenu>(); if (menu == null) throw new DeskStop("no pause menu"); var old = car; System.GC.Collect(); yield return DeskSecs(1f, 10);
                float t0 = Time.realtimeSinceStartup; menu.RestartForLab(); yield return DeskUntil(() => old == null && !SceneGate.Waiting && CityMode.Instance != null && CityMode.Instance.player != null, 200f, "the city"); took = Time.realtimeSinceStartup - t0;
                DragPace.Reset(); frames.Clear(); own.Clear(); during.Clear(); watch = true; car = CityMode.Instance.player; if (DragStrip.Open != on) DragSay("LOAD: asked for the strip " + on + ", it stands " + DragStrip.Open);
            }
            if (loads)
            {
                var all = new[] { new List<float>(), new List<float>() }; var top = new[] { new List<float>(), new List<float>() }; var mine = new[] { new List<float>(), new List<float>() };
                for (int k = -2; k < 12; k++)   // (one of each first, not counted: what is read from the disk once)
                {
                    bool on = k % 4 == 0 || k % 4 == 3 || k == -2; yield return Load(on); DragPace.Took.Clear(); DragPace.Watching = true; yield return DeskSecs(10f, 10); watch = DragPace.Watching = false; if (k >= 0) { all[on ? 0 : 1].Add(took); top[on ? 0 : 1].Add(frames.Max()); mine[on ? 0 : 1].Add(own.Max()); }
                    DragSay($"LOAD {k}: strip {(on ? "on" : "off")} {DN(took, "0.00")} s; first 10 s from home, longest frames {Longest(4)}; {Steps(2)}; its scripts, ms a frame: {Scripts(frames.Count)}; cars of the line {(DragLine.Active == null ? "none" : DragLine.Filling ? "not made" : "made")}");
                }
                for (int i = 0; i < 2; i++) DragSay($"LOAD {(i == 0 ? "with the strip" : "without")}: {DN(Mid(all[i]), "0.00")} s ({DN(all[i].Min(), "0.00")} to {DN(all[i].Max(), "0.00")}); the longest frame of the first 10 s, middle of {top[i].Count}: {DN(Mid(top[i]))} ms ({DN(top[i].Min())} to {DN(top[i].Max())}), the thread's own time {DN(Mid(mine[i]))} ms ({DN(mine[i].Min())} to {DN(mine[i].Max())})");
            }
            if (!loads) foreach (var (name, from, to) in new[] { ("from the west", new Vector2(-4600f, -220f), new Vector2(-640f, -150f)), ("from the interstate's side", new Vector2(150f, 4200f), new Vector2(150f, 300f)) })
                foreach (bool on in new[] { true, false })
                {
                    yield return Load(on); yield return DeskUntil(() => CityMode.Instance.Live, 60f, "the city lets him drive"); watch = false; var world = CityMode.Instance.world; var body = car.Body; body.constraints = RigidbodyConstraints.FreezeAll; body.isKinematic = true;
                    float len = (to - from).magnitude, plane = world.ring * CityMeshes.TileSize - 12f, m = 0f, made = -1f, up = -1f, miss = 1e9f; Vector3 At(float d) { var q = Vector2.Lerp(from, to, d / len); return dragSite.World(q.x, q.y, 0f) + Vector3.up * 40f; }
                    var look = Quaternion.LookRotation(Vector3.ProjectOnPlane(At(len) - At(0f), Vector3.up)); car.TeleportTo(At(0f), look); yield return DeskSecs(12f, 60); DragPace.Reset(); frames.Clear(); own.Clear(); during.Clear(); watch = true; int lag = 0, worst = 0;
                    while (m < len)
                    {
                        yield return null; m += 53.6f * Mathf.Min(Time.unscaledDeltaTime, 0.1f); var p = At(Mathf.Min(m, len)); body.position = p; car.transform.SetPositionAndRotation(p, look); if (!on) continue;
                        var h = Vector2.Lerp(from, to, m / len); float off = Mathf.Max(Mathf.Max(-600f - h.x, h.x - 1165f), Mathf.Abs(h.y) - 240f), at = DragLine.MissingAt();
                        if (!DragLine.Filling && made < 0f) made = off; if (DragRun.Active != null && DragRun.Active.rival != null && DragRun.Active.rival.gameObject.activeSelf && up < 0f) up = off;
                        lag = at < 1e8f ? lag + 1 : 0; worst = Mathf.Max(worst, lag); if (lag > 1) miss = Mathf.Min(miss, at);   // (a tile stands in one frame, its car in the next)
                    }
                    watch = false; string line = $"NEAR {name}, 120 mph, strip {(on ? "on" : "off")}: longest frames {Longest(6)}; while: {(on ? Named(14) : "-")}";
                    if (on) line += $"; {Steps(12)}; the 8 cars made {DN(made, "0")} m before the grounds, the other lane's car up {DN(up, "0")} m before; {(miss < 1e8f ? $"ground stood without its car for {worst} frames, at the nearest {DN(miss, "0")} m from him" : "no ground stood without its car")} (drawn {DN(plane, "0")} m deep){(miss > plane && made > 0f && up > 0f ? "" : " FAULT")}";
                    DragSay(line);
                    if (on)   // what the cars cost out there, where they stand and are hardly seen: with them and without, 12 times
                    {
                        var h = new Vector2(name == "from the west" ? -1500f : 150f, name == "from the west" ? -220f : 1140f); foreach (var (where, d) in new[] { ("900 m from the grounds", h), ("where the way ends", to) })
                        {
                            var p = dragSite.World(d.x, d.y, 0f) + Vector3.up * 40f; body.position = p; car.transform.SetPositionAndRotation(p, look); yield return DeskSecs(8f, 60); DragPace.Took.Clear(); int f0 = Time.frameCount; DragPace.Watching = true; yield return DeskSecs(3f, 60); DragPace.Watching = false; string scripts = Scripts(Time.frameCount - f0); string rests = DragRun.Active.rival.Resting ? "rests" : "works"; var lineGo = DragLine.Active; var rivalGo = DragRun.Active.rival.gameObject; bool his = rivalGo.activeSelf;
                            // (the main thread's own time: with all of it; the cars there, nobody drives them; none of them)
                            var three = new[] { new List<float>(), new List<float>(), new List<float>() };
                            for (int k = 0; k < 36; k++)
                            {
                                int which = new[] { 0, 1, 2, 2, 1, 0 }[k % 6]; lineGo.gameObject.SetActive(which < 2); lineGo.enabled = which == 0; DragRun.Active.enabled = which == 0; if (his) rivalGo.SetActive(which < 2);
                                for (int i = 0; i < 8; i++) yield return null; frames.Clear(); own.Clear(); during.Clear(); watch = true; for (int i = 0; i < 90; i++) yield return null; watch = false; three[which].Add(Mid(own));
                            }
                            lineGo.enabled = true; lineGo.gameObject.SetActive(true); DragRun.Active.enabled = true; if (his) rivalGo.SetActive(true);
                            DragSay($"NEAR {name}, {where}: the main thread's own time a frame, all of it {DN(Mid(three[0]), "0.00")} ms, the cars there and nobody driving {DN(Mid(three[1]), "0.00")}, without them {DN(Mid(three[2]), "0.00")} (takes {DN(three[2].Min(), "0.00")} to {DN(three[2].Max(), "0.00")}); its scripts, ms a frame: {scripts}; the nine cars {DN(Mid(three[0]) - Mid(three[2]), "+0.00;-0.00")} ms, {lineGo.Cars.Sum(x => x.car.Count(c => c.Seen))} of 8 stand, the other lane's car {(his ? rests : "is not there")}");
                        }
                    }
                    body.isKinematic = false; body.constraints = RigidbodyConstraints.None; yield return DeskSecs(1f, 10);
                }
            if (DragStrip.Open != was) { yield return Load(was); yield return DeskUntil(() => CityMode.Instance.Live, 60f, "the city lets him drive"); watch = false; }   // (what comes after finds the strip as it was)
            LabSwitches.Set(row, was, false); StopCoroutine(watcher);
        }
        Vector2 DragHere() => dragSite.Strip(car.transform.position.x, car.transform.position.z);
        string DragSeatSaid(out Vector2 q, out float yaw)
        {
            q = DragHere(); var f = car.transform.forward; yaw = Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down)) * Mathf.Rad2Deg; var l = DragLine.Active;
            return $"s {DN(q.x)} t {DN(q.y)}, {DN(yaw, "0")} deg, {DN(car.forwardSpeed)} m/s" + (l != null ? $", in line {DragLine.InLine}, ahead {l.Ahead}" : ", no line") + $", lane {DragRun.Active.lane}";
        }
        void DragHands(bool his)
        {
            var i = car.GetComponent<PlayerCarInput>(); if (i == null) return; if (his) { DeskCheck(i.enabled && i.inputEnabled, "he has the wheel"); return; } i.inputEnabled = false; i.enabled = false; car.allowReverse = false; car.throttleInput = 0f; car.brakeInput = 1f;
        }
        /// <summary>A quarter mile by the test's own foot, from wherever he stands.</summary>
        IEnumerator DragQuarter()
        {
            DragHands(false); dragRan = default; yield return DragRace(CityMode.Instance.world, null, false, true); DeskCheck(dragRan.mine > 0f, "a run with a time", DN(dragRan.mine, "0.000"));
        }
        IEnumerator DragCutTo(string button, bool finger)
        {
            var run = DragRun.Active; run.OpenSlip(); yield return DeskFrames(6); var page = run.GetComponent<DragSlip>(); if (page == null || !page.IsOpen) throw new DeskStop("no slip before " + button);
            yield return DragPress(button, finger); yield return DeskUntil(() => run.Cutting, 10f, button + ": it goes black"); yield return DeskUntil(() => !run.Cutting, 60f, button + ": he stands again"); yield return DeskFrames(10);
        }

        IEnumerator DragMenuRun(bool all)
        {
            Time.captureDeltaTime = 0f; DragMarks(false); var s = LifeSimManager.State; DeskSeed(); s = LifeSimManager.State; s.dragBestMs = 0; s.dragBestCar = "";
            DeskCheck(DragVisit.InMenu, "the strip is on offer"); if (!DragVisit.InMenu) yield break;

            Vector2 q; float yaw; string at; if (all)
            {
            // 1. the career: TRACK FILES, into the line
            int day = s.day, slot = s.slotIndex; yield return DeskHome(); deskMenu.TourStrip(); yield return DeskFrames(10);
            yield return DragPress("Btn_strip_line", false); yield return DragArrive("career, in line", true);
            at = DragSeatSaid(out q, out yaw); DeskCheck(q.x < -48f && q.x > -58f && q.y < -66f && q.y > -90f && Mathf.Abs(yaw - 90f) < 6f && DragLine.InLine && DragLine.Active.Ahead >= 1 && DragLine.Active.Ahead <= 2, "in the line, one or two pairs before him", at); DragHands(true);
            yield return DragAgain("the LAB's reload in the line"); at = DragSeatSaid(out q, out yaw); DeskCheck(q.x < -48f && q.x > -58f && q.y < -66f && q.y > -90f && Mathf.Abs(yaw - 90f) < 6f && DragLine.InLine, "after a reload he is in the line again", at); DragHands(true);
            Time.captureDeltaTime = 0.02f;
            yield return DragQuarter(); yield return DragCutTo("Btn_RUN AGAIN", false); at = DragSeatSaid(out q, out yaw); DeskCheck(q.x > -34f && q.x < -20f && Mathf.Abs(yaw) < 5f, "RUN AGAIN: before the water box", at);
            yield return DragCutTo("Btn_BACK IN LINE", true); at = DragSeatSaid(out q, out yaw); DeskCheck(q.x < -48f && q.y < -62f && q.y > -85f && Mathf.Abs(yaw - 90f) < 6f, "BACK IN LINE: behind a pair", at);
            yield return DragCutTo("Btn_PITS", false); at = DragSeatSaid(out q, out yaw); DeskCheck(Mathf.Abs(q.x - 150f) < 3f && Mathf.Abs(q.y + 158f) < 3f, "PITS: his own place", at);
            Time.captureDeltaTime = 0f; DragRun.Active.OpenSlip(); yield return DeskFrames(6); yield return DragPress("Btn_LEAVE", false);
            yield return DeskUntil(() => SceneManager.GetActiveScene().buildIndex == 0 && (deskMenu = FindFirstObjectByType<LifeHomeScreen>()) != null, 120f, "home again after LEAVE"); yield return DeskSecs(0.5f, 30);
            s = LifeSimManager.State; DeskCheck(s.dragBestMs > 5000 && s.dragBestMs < 40000, "his best is in the career", DragVisit.Best(s)); DeskCheck(s.day * 10 + s.slotIndex > day * 10 + slot, "the visit took a block of the day", slot + " to " + s.slotIndex);
            DeskCheck(JsonUtility.ToJson(s).Contains("test and tune"), "the diary tells of it");

            // 2. the arcade: the course card, straight to the tree, and what it says afterwards
            ArcadeMode.Simulate(true); ArcadeFrontEnd.PendingPage = "course:" + TrackCatalog.StripId + ":race"; RaceHandoff.ClearAll(); RaceHandoff.ClearResult(); SceneManager.LoadScene(0); yield return null; yield return null;
            yield return DragPress("Btn_start_tree", true); yield return DragArrive("arcade, to the tree", true);
            at = DragSeatSaid(out q, out yaw); DeskCheck(q.x > -34f && q.x < -20f && Mathf.Abs(yaw) < 5f && DragRun.Active.lane >= 0, "straight before the water box", at); DragHands(true);
            yield return DragAgain("the restart at the tree"); at = DragSeatSaid(out q, out yaw); DeskCheck(q.x > -34f && q.x < -20f && Mathf.Abs(yaw) < 5f && DragRun.Active.lane >= 0, "after a restart he is before the water box again", at); DragHands(true);
            Time.captureDeltaTime = 0.02f; yield return DragQuarter(); Time.captureDeltaTime = 0f; DragRun.Active.OpenSlip(); yield return DeskFrames(6); yield return DragPress("Btn_LEAVE", true);
            yield return DeskUntil(() => SceneManager.GetActiveScene().buildIndex == 0 && FindFirstObjectByType<ArcadeFrontEnd>() != null, 120f, "the arcade again after LEAVE"); yield return DeskSecs(0.5f, 30);
            float b = ArcadeMode.Best(TrackCatalog.StripId); bool told = false; foreach (var t in FindObjectsByType<Text>()) if (t.isActiveAndEnabled && t.text != null && t.text.Contains(DragRun.Place)) told = true; DeskCheck(b > 5f && told, "the result names the strip and the time", DN(b, "0.000"));
            ArcadeMode.Simulate(false);
            }

            // 3. the city map's page: from home by himself, the way on the round map
            yield return DeskHome(); deskMenu.TourGo("computer", "site", DragVisit.PlaceId); yield return DeskFrames(10);
            yield return DragPress("Btn_strip_from_home", false); yield return DragArrive("from home", false);
            var hud = FindAnyObjectByType<RaceHUD>(); yield return DeskUntil(() => CityMode.Instance.SessionSeconds > 9f, 60f, "the map's credit has gone from the line"); yield return DeskSecs(1f, 40); q = DragHere(); bool line = false; string said = ""; foreach (var t in FindObjectsByType<Text>()) if (t.isActiveAndEnabled && t.text != null && t.text.Contains(DragRun.Place)) { line = true; said = t.text.Replace("\n", " / "); }
            DeskCheck(q.magnitude > 1500f && line, "from home the HUD points at the strip", said + ", he stands " + DN(q.magnitude, "0") + " m from it"); DragHands(true);
            float road = 0f; bool way = hud != null && hud.Minimap != null && hud.Minimap.GpsRemaining(out road); DeskCheck(way && road > q.magnitude, "the round map has a way there over the streets", DN(road, "0") + " m");
            yield return DragStand(CityMode.Instance.world, -560f, -150f, 0f, 0.5f); yield return DeskSecs(1.2f, 40); DeskCheck(!RaceHandoff.DragRoute, "on the grounds the pointing ends");
        }
        /// <summary>The check of the car's own marks belongs to the parts before: a new scene has a new car.</summary>
        void DragMarks(bool on) { dragWatching = on; }
    }
}
