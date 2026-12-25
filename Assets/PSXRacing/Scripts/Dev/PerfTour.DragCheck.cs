using System.Collections;
using System.Collections.Generic;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE STRIP'S FIRST MINUTE AND A HALF (dragstrip-1225; the coordinator: "a fault there stops the rest"). Part <c>check</c> of
    /// <c>-perftour "drag=check,..."</c>: one line PASS or FAIL each for the ground, both entrances, the stop in the beam, the other
    /// car's whole run and one round of the waiting line. Its last line says GO or STOP; after a STOP no other part runs.
    ///
    /// It needs no picture and no graphics card (-nographics): game time goes on one physics step a frame, as fast as the machine draws or skips
    /// frames. The same holds for race, line and drive there; what they would photograph or time is left out.
    ///   dragmax=240   seconds after which no further part, run or drive begins (without a card 240, with one no limit)
    /// </summary>
    public partial class PerfTour
    {
        static bool NoCard => SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
        /// <summary>The null device cannot draw a particle's billboards: nothing is drawn at all.</summary>
        static void DragBlind(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams) { foreach (var c in cams) if (c != null) c.cullingMask = 0; }

        float dragT0, dragMax; bool dragGo = true; int dragThrown; string dragThrew = "";
        float DragSecs => Time.realtimeSinceStartup - dragT0;
        /// <summary>The time is up: what has not begun does not begin.</summary>
        bool DragLate(string what)
        {
            if (dragMax <= 0f || DragSecs < dragMax) return false;
            DragSay($"NOT RUN: {what} ({DN(DragSecs, "0")} s of {DN(dragMax, "0")} are gone)"); return true;
        }
        void DragThrew(string what, string stack, LogType type)
        {
            if (type != LogType.Exception || dragThrown++ >= 5) return; string at = ""; foreach (var l in (stack ?? "").Split('\n')) if (l.Contains("PSXRacing")) { at = l.Trim(); break; }
            dragThrew += "\n      " + what + " " + at;
        }
        /// <summary>A part that throws ends itself, says so, and the run goes on to its end: nobody waits for a dead one.</summary>
        IEnumerator DragSafe(string part, IEnumerator it)
        {
            var st = new Stack<IEnumerator>(); st.Push(it);
            while (st.Count > 0)
            {
                object cur = null; bool more = false;
                try { more = st.Peek().MoveNext(); if (more) cur = st.Peek().Current; }
                catch (System.Exception e)
                {
                    string at = ""; foreach (var l in (e.StackTrace ?? "").Split('\n')) if (l.Contains("PSXRacing")) { at = l.Trim(); break; }
                    dragGo = false; DragSay($"FAIL {part} threw {e.GetType().Name}: {e.Message} {at}"); Debug.LogException(e); yield break;
                }
                if (!more) { st.Pop(); continue; }
                if (cur is IEnumerator inner) { st.Push(inner); continue; }
                yield return cur;
            }
        }
        readonly List<string> dragBad = new List<string>();
        void DragPass(string what, bool ok, string said) { if (!ok) { dragGo = false; dragBad.Add(what); } DragSay($"CHECK {(ok ? "PASS" : "FAIL")}  {what}: {said}  [{DN(DragSecs, "0")} s]"); }

        /// <summary>What the last drive and the last run found (DragDrive, DragRace).</summary>
        struct DragDrove { public string end; public int hits, air, ticks; public float jolt, off, tilt; }
        struct DragRan { public string end, his; public bool staged, inLamps, home; public float cm, after, et, rule, wander, mine, mineWander; public int hits; }
        DragDrove dragDrove; DragRan dragRan;

        IEnumerator DragCheck(CityWorld world)
        {
            dragBad.Clear(); float t0 = DragSecs; DebugWorldOps.SetHour(2);
            if (!DragStrip.Open || DragStrip.Root == null) { DragPass("the strip stands", false, "closed: " + DragStrip.Why); yield break; }
            var line = DragLine.Active; var run = DragRun.Active; dragWatching = line != null && run != null; if (dragWatching) StartCoroutine(DragWatch(line, run));

            // 1. the ground, first from the pits, a tile from the start, then again at the entrances with the city round them
            yield return DragStand(world, 150f, -158f, 150f, 0.2f);
            bool ok = DragGround(world, out string said); DragPass("the ground at the start", ok, said);
            if (!ok) { dragWatching = false; yield break; }   // (nothing to drive on)

            // 2. the two entrances, from the boulevard's own lane
            CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit;
            string Drove() { var d = dragDrove; return $"{d.end}, {d.hits} contacts, fewer than 3 wheels down {d.air} of {d.ticks} steps, worst jolt {DN(d.jolt)} m/s2, tilt {DN(d.tilt)} deg, {DN(d.off)} m off its way{dragHits}"; }
            bool Fine() { var d = dragDrove; return d.end == "arrived" && d.hits == 0 && d.air <= 3 && d.jolt < 30f && d.tilt < 9f && d.off < 4f; }
            yield return DragDrive(world, "into the service drive", DragWay(-586.5f, -108f, -586.5f, -128f, -584f, -140f, -577f, -147f, -560f, -148.5f, -530f, -147.4f), 11f, false); DragPass("the service entrance", Fine(), Drove());
            yield return DragDrive(world, "into the main drive", DragWay(-586.5f, 42f, -586.5f, 22f, -585f, 8f, -579f, -1f, -568f, -4.5f, -530f, -4.5f), 11f, false); DragPass("the main entrance", Fine(), Drove());
            if (!DragGround(world, out said)) DragPass("the ground at the entrances", false, said);
            CollisionResponder.HitDetail -= DragHit;

            // 3. the stop in the beam, and the other car's run from there to the return road
            if (run == null || run.tree == null) DragSay("CHECK left out: the beam and the other car (the row dragtree is off)");
            else
            {
                dragRan = default; yield return DragRace(world, null, false, true); var r = dragRan;
                DragPass("the stop in the beam", r.staged && r.inLamps && Mathf.Abs(r.cm + 5f) < 12f, r.staged ? $"both lamps {(r.inLamps ? "on" : "NOT ON")}, front axle {DN(r.cm, "0")} cm from the beam, {DN(r.after)} s after the cut" : "NEVER STAGED: " + r.end);
                DragPass("the other car's run", r.et > 0f && r.rule > 0f && Mathf.Abs(r.et / r.rule - 1f) < 0.3f && r.wander < 3.7f && r.home, $"{r.his} {(r.et > 0f ? DN(r.et, "0.000") + " s" : "NO TIME")} (rule of thumb {DN(r.rule)} s), {DN(r.wander, "0.00")} m off the middle of its lane, {(r.home ? "off the track by the exit" : "STILL ON THE TRACK")}");
                DragPass("the player's run", r.mine > 0f && r.mineWander < 3.7f && r.hits == 0, $"{(r.mine > 0f ? DN(r.mine, "0.000") + " s" : "NO TIME")}, {DN(r.mineWander, "0.00")} m off the middle of his lane, {r.hits} contacts; {r.end}");
            }

            // 4. one round of the line: it has been going since the car came
            if (line == null || run == null) DragSay("CHECK left out: the waiting line (the row dragline is off)");
            else
            {
                if (dragRound == null || !dragMoved || line.Runs < 1) yield return DragStand(world, 150f, -158f, 150f, 0.1f);   // (he waits in the pits: both sides of the track are theirs)
                for (float w0 = Time.time; Time.time - w0 < 100f && DragSecs - t0 < 150f && (dragRound == null || !dragMoved || line.Runs < 1);) yield return null;
                string steps = ""; foreach (var d in line.Cars) steps += (steps.Length > 0 ? ", " : "") + d.step;
                DragPass("a round of the line", line.Cars.Count == DragLine.Pairs && line.Runs > 0 && dragRound != null && dragMoved && dragLoose == null && dragNear > 2.2f,
                    $"{line.Cars.Count} pairs, {line.Runs} runs with times (last: {line.LastRun}); {(dragRound != null ? dragRound + " went from the line down the track to the return road" : "NO PAIR GOT ROUND, now " + steps)}; those behind {(dragMoved ? "moved up" : "DID NOT MOVE UP")}; two cars never nearer than {DN(dragNear, "0.00")} m from middle to middle{(dragNear > 2.2f ? "" : " (" + dragNearWho + ")")}{(dragLoose != null ? "; " + dragLoose + " WAS KNOCKED LOOSE" : "")}");
            }
            dragWatching = false;
            if (dragThrown > 0) DragPass("no errors", false, dragThrown + " thrown" + dragThrew);
            DragSay($"CHECK {(dragBad.Count == 0 ? "GO" : "STOP: " + string.Join(", ", dragBad))} after {DN(DragSecs - t0, "0")} s");
        }

        // ---- the line, watched from the first step to the end ---------------------------------------------------------------------
        bool dragWatching, dragMoved; string dragRound, dragLoose, dragNearWho; float dragNear;
        IEnumerator DragWatch(DragLine line, DragRun run)
        {
            dragMoved = false; dragRound = dragLoose = dragNearWho = null; dragNear = 99f; var raced = new HashSet<DragLine.Duo>(); var stood = new Dictionary<DragLine.Duo, float>(); var all = new List<(Vector3 p, string who)>();
            while (dragWatching && line != null && run != null)
            {
                yield return null; if (!line.isActiveAndEnabled || line.Cars.Count < DragLine.Pairs) continue;
                all.Clear(); if (run.rival != null && run.rival.gameObject.activeSelf) all.Add((run.rival.car.transform.position, "the other car")); all.Add((car.transform.position, "the player"));
                foreach (var d in line.Cars)
                {
                    if (d.step == DragLine.Step.Race) raced.Add(d);
                    if (d.step == DragLine.Step.Line) { if (!stood.TryGetValue(d, out float l)) stood[d] = d.car[0].Left; else if (l - d.car[0].Left > 5f) dragMoved = true; } else stood.Remove(d);
                    bool off = d.step == DragLine.Step.Home && raced.Contains(d);
                    foreach (var c in d.car) { if (c == null || !c.go.activeSelf) { off = false; continue; } var q = c.Here; off &= Mathf.Abs(q.y) > 20f && q.x > 380f; all.Add((c.go.transform.position, c.spec.id)); if (c.loose && dragLoose == null) dragLoose = $"{c.spec.id} at s {DN(q.x)} t {DN(q.y)} ({d.step})"; }
                    if (off && dragRound == null) dragRound = d.car[0].spec.id + " and " + d.car[1].spec.id;
                }
                for (int i = 0; i < all.Count; i++) for (int k = i + 1; k < all.Count; k++) { float m = (all[i].p - all[k].p).magnitude; if (m < dragNear) { dragNear = m; dragNearWho = all[i].who + " and " + all[k].who; } }
            }
        }

        // ---- the ground, by rays ------------------------------------------------------------------------------------------------------
        static readonly RaycastHit[] dragRay = new RaycastHit[32];
        /// <summary>The lanes, every way and the pits from above: the site's own paving where the map of heights has it, and nothing of the city on it.</summary>
        bool DragGround(CityWorld world, out string said)
        {
            int n = 0, up = 0, holes = 0, steps = 0, over = 0; float worst = 0f; string first = ""; var root = DragStrip.Root.transform;
            void Look(float s, float t)
            {
                if (dragSite.Dist(s, t) > -0.6f) return; float want = DragTree.Foot(dragSite, s, t); var at = dragSite.World(s, t, want + 14f); n++; if (world.TileLive(new Vector2(at.x, at.z))) up++;
                int hits = Physics.RaycastNonAlloc(at, Vector3.down, dragRay, 15f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore); float near = float.NaN; string city = null;
                for (int i = 0; i < hits; i++)
                {
                    var h = dragRay[i]; if (h.collider.attachedRigidbody != null) continue; bool own = h.collider.transform.IsChildOf(root);
                    if (own) { float e = h.point.y - want; if (Mathf.Abs(e) < 0.5f && (float.IsNaN(near) || Mathf.Abs(e) < Mathf.Abs(near))) near = e; } else if (h.point.y > want - 0.01f) city = h.collider.name;
                }
                string where = $" at s {DN(s, "0")} t {DN(t, "0")}";
                if (float.IsNaN(near)) { holes++; if (holes == 1) first += "; first hole" + where; }
                else { if (Mathf.Abs(near) > Mathf.Abs(worst)) worst = near; if (Mathf.Abs(near) > 0.06f && ++steps == 1) first += $"; first off by {DN(near * 100f)} cm" + where; }
                if (city != null && ++over == 1) first += $"; the city's {city}" + where;
            }
            foreach (float t in DragSite.Lanes) for (float s = -40f; s < 815f; s += 8f) Look(s, t);
            foreach (var p in dragSite.Paths) for (int i = 0; i + 1 < p.stY.Length; i++) { Vector2 a = new Vector2(p.stY[i].x, p.stY[i].y), b = new Vector2(p.stY[i + 1].x, p.stY[i + 1].y); int k = Mathf.Max(1, (int)((b - a).magnitude / 6f)); for (int j = 0; j < k; j++) { var q = Vector2.Lerp(a, b, j / (float)k); Look(q.x, q.y); } }
            for (float s = 20f; s < 580f; s += 28f) for (float t = -205f; t < -110f; t += 15f) Look(s, t);
            said = $"{n} places on the paving, {up} of them with the city standing round: {holes} without ground, {steps} more than 6 cm off (worst {DN(worst * 100f)} cm), {over} with something of the city on them{first}";
            return n > 400 && holes == 0 && steps == 0 && over == 0;
        }
    }
}
