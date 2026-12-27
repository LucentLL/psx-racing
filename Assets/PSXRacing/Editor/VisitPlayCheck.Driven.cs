using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.City;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PSX_VISIT_DRIVEN=1: the same errand with nothing put down after the start: the last 300 m of the map's own route in the lane, among
    /// the traffic; a stop at the curb (the hint), onto the drive or through the car park's entrance and its aisles; out, on foot by the
    /// stick all the way round the car; the talk; the test drive down the street and back; bought; back to his own car on foot.
    /// </summary>
    public partial class PhoneFootCheckRunner
    {
        float laneOff, laneSpeed; string laneEnd;

        /// <summary>The lanes under a stretch of the map's route.</summary>
        static List<Vector3> LanesOf(CityMap map, List<Vector2> pts, List<float> arc, float from, float to, float step = 5f)
        {
            var way = new List<Vector3>();
            for (float m = from; m <= to; m += step)
            {
                int i = 0; while (i < arc.Count - 2 && arc[i + 1] < m) i++;
                Vector2 a = pts[i], b = pts[i + 1], p = Vector2.Lerp(a, b, Mathf.InverseLerp(arc[i], arc[i + 1], m)), dir = (b - a).normalized;
                if (!map.NearestRoadPoint(p, 12f, false, out int ei, out float s, out _)) continue;
                var e = map.edges[ei]; float dot = Vector2.Dot(e.TangentAt(s), dir);
                if (Mathf.Abs(dot) < 0.8f) continue;   // (the street that crosses)
                var q = RoadSide.LanePoint(e, s, dot > 0f);
                if (way.Count > 0 && Vector2.Distance(q, Flat(way[way.Count - 1])) < 2.5f) continue;
                way.Add(new Vector3(q.x, e.YAt(s), q.y));
            }
            return way;
        }

        /// <summary>By the pad along these points: slower for a bend, behind whoever stands in the lane, to a stop at the last one.</summary>
        IEnumerator DriveAlong(CarController car, List<Vector3> way, float kmh, float limit, float stopIn = 1.2f)
        {
            laneOff = laneSpeed = 0f; laneEnd = "ran out of time";
            float t0 = Time.time, held = 0f, foot = 0.55f, told = Time.time, dead = 0f; int k = 0, backs = 0;
            while (Time.time - t0 < limit)
            {
                Vector3 at = car.transform.position; float v = car.speedKmh / 3.6f;
                // the nearest stretch from where he was, and how far off its line he is
                float best = float.MaxValue, along = 0f; int bk = k;
                for (int i = k; i < Mathf.Min(way.Count - 1, k + 8); i++)
                {
                    Vector2 a = Flat(way[i]), d = Flat(way[i + 1]) - a; float t = Mathf.Clamp01(Vector2.Dot(Flat(at) - a, d) / Mathf.Max(d.sqrMagnitude, 1e-4f)), off = Vector2.Distance(Flat(at), a + d * t);
                    if (off < best - 0.01f) { best = off; bk = i; along = t * d.magnitude; }
                }
                k = bk; laneOff = Mathf.Max(laneOff, best); laneSpeed = Mathf.Max(laneSpeed, v * 3.6f);
                float left = -along; for (int i = k; i < way.Count - 1; i++) left += Vector2.Distance(Flat(way[i]), Flat(way[i + 1]));
                if (left < stopIn) { laneEnd = "there"; break; }
                Vector3 Ahead(float m)
                {
                    float go = m + along; int i = k;
                    while (i < way.Count - 2 && go > Vector2.Distance(Flat(way[i]), Flat(way[i + 1]))) { go -= Vector2.Distance(Flat(way[i]), Flat(way[i + 1])); i++; }
                    return Vector3.LerpUnclamped(way[i], way[i + 1], Mathf.Min(1f, go / Mathf.Max(0.1f, Vector2.Distance(Flat(way[i]), Flat(way[i + 1])))));
                }
                Vector3 nose = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), to = Ahead(Mathf.Clamp(v * 0.9f, 3.5f, 14f)) - at; to.y = 0f;
                float turn = Vector3.SignedAngle(nose, to, Vector3.up), want = kmh;
                Vector3 far = Ahead(Mathf.Max(8f, v * 2.2f)) - Ahead(2f); far.y = 0f;
                float bend = far.sqrMagnitude > 1f ? Mathf.Abs(Vector3.SignedAngle(nose, far, Vector3.up)) : 0f;
                if (bend > 14f) want = Mathf.Min(want, 22f);
                if (bend > 40f) want = Mathf.Min(want, 11f);
                want = Mathf.Min(want, Mathf.Sqrt(2f * 1.8f * Mathf.Max(0f, left - stopIn * 0.5f)) * 3.6f + 2.5f);
                // somebody in the lane before him
                float look = 5f + v * 0.6f + v * v / 6f; string who = null; bool still = false;
                foreach (var hit in Physics.BoxCastAll(at + Vector3.up * 0.9f, new Vector3(0.9f, 0.35f, 0.2f), car.transform.forward, car.transform.rotation, look, ~0, QueryTriggerInteraction.Ignore))   // (the traffic is on layer 2)
                    if (!hit.collider.transform.IsChildOf(car.transform) && (hit.collider.gameObject.layer != 2 || hit.collider.GetComponentInParent<CityTrafficContact>() != null || hit.collider.name.StartsWith("CityTraffic")) && !hit.collider.name.StartsWith("Ground") && hit.collider.gameObject.layer != CityWorld.RoadLayer && (bend < 14f || hit.rigidbody != null || hit.distance < 1.5f)) { who = hit.collider.name; still = hit.rigidbody == null; break; }
                if (who != null) { want = 0f; held += Time.deltaTime; if (held > 90f) { laneEnd = "held up by " + who; break; } }
                // (nose-on to something that will not move, with the way going off to one side: back a little on the other lock, as anybody would)
                if (still && held > 2.5f && v < 0.3f && bend > 14f && backs < 4) { backs++; held = 0f; yield return BackOff(car, turn); continue; }
                float now = v * 3.6f;
                // (a man whose car does not gather speed presses further)
                dead = now < 0.5f && foot > 0.85f && who == null ? dead + Time.deltaTime : 0f;
                if (dead > 4f)
                {
                    var met = Physics.OverlapBox(at + car.transform.up * 0.75f, new Vector3(1.15f, 0.7f, 2.7f), car.transform.rotation, ~0, QueryTriggerInteraction.Ignore).Where(o => !o.transform.IsChildOf(car.transform));
                    laneEnd = "stands against " + string.Join(", ", met.Select(o => (o.transform.parent != null ? o.transform.parent.name + "/" : "") + o.name + " (" + o.gameObject.layer + ") at " + car.transform.InverseTransformPoint(o.ClosestPoint(at)).ToString("0.0")).Take(5)) + ", " + left.ToString("0") + " m before the end";
                    break;
                }
                foot = now < want - 1f ? Mathf.Min(1f, foot + Time.deltaTime * 0.15f) : 0.55f;
                if (Time.time - told > 20f) { told = Time.time; Debug.Log("[drive] " + (Time.time - t0).ToString("0") + " s, " + left.ToString("0") + " m to go, " + now.ToString("0.0") + " km/h of " + want.ToString("0") + ", pedal " + foot.ToString("0.00") + ", gear " + car.currentGear + ", " + best.ToString("0.0") + " m off" + (who != null ? ", behind " + who : "")); }
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = new Vector2(Mathf.Clamp(turn / 26f, -1f, 1f), 0f), rightTrigger = now < want - 1f ? foot : now < want ? 0.3f : 0f, leftTrigger = now > want + 3f || want <= 0f ? Mathf.Clamp((now - want) / 18f, 0.25f, 0.8f) : 0f });
                yield return null;
            }
            InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 0.8f });
            float t1 = Time.time;
            while (Mathf.Abs(car.speedKmh) > 0.6f && Time.time - t1 < 5f) yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return new WaitForSeconds(0.6f);
        }

        /// <summary>Two meters back, the nose coming round to where he wants to go; not into what stands behind.</summary>
        IEnumerator BackOff(CarController car, float turn)
        {
            Vector3 from = car.transform.position; float t0 = Time.time; string what = "";
            while (Time.time - t0 < 7f && Vector3.Distance(from, car.transform.position) < 2.2f)
            {
                if (Physics.BoxCast(car.transform.position + Vector3.up * 0.9f, new Vector3(0.9f, 0.35f, 0.2f), -car.transform.forward, out var hit, car.transform.rotation, 3.1f, ~((1 << 2) | (1 << CityWorld.RoadLayer)), QueryTriggerInteraction.Ignore)
                    && hit.collider.transform.root != car.transform.root && !hit.collider.name.StartsWith("Ground")) { what = ", " + hit.collider.name + " behind"; break; }
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = new Vector2(turn > 0f ? -1f : 1f, 0f), leftTrigger = car.speedKmh < 4f ? 0.5f : 0f });
                yield return null;
            }
            InputSystem.QueueStateEvent(pad, new GamepadState());
            Debug.Log("[drive] backed off " + Vector3.Distance(from, car.transform.position).ToString("0.0") + " m" + what);
            yield return new WaitForSeconds(0.4f);
        }

        /// <summary>Round the block from this lane and back to it: the shortest way over the street net with no turn on the spot, right turns
        /// rather than left ones, no freeway and no ramp.</summary>
        static List<Vector3> Block(CityMap map, int ei, float s, bool along, float clear, out string how)
        {
            how = "no block within 2.5 km";
            int Key(int i, bool f) => i * 2 + (f ? 1 : 0);
            Vector2 Out(CityMap.Edge e, bool f) => f ? e.TangentAt(e.length - 1f) : -e.TangentAt(1f);
            Vector2 In(CityMap.Edge e, bool f) => f ? e.TangentAt(1f) : -e.TangentAt(e.length - 1f);
            int home = Key(ei, along); var cost = new Dictionary<int, float> { { home, 0f } }; var back = new Dictionary<int, int>();
            var open = new SortedSet<(float g, int k)> { (0f, home) }; int last = -1;
            while (open.Count > 0 && last < 0)
            {
                var (g, k) = open.Min; open.Remove(open.Min);
                if (g > 2500f) break;
                var e = map.edges[k >> 1]; bool f = (k & 1) == 1; int node = f ? e.b : e.a; var dir = Out(e, f);
                foreach (int j in map.nodeEdges[node])
                {
                    var o = map.edges[j];
                    if (j == k >> 1 || o.cls > 3 || o.link || o.bridge || o.tunnel || o.layer != 0 || o.roundabout || o.length < 1f) continue;
                    bool of = o.a == node; if (o.oneway && !of) continue;
                    var into = In(o, of); float right = into.x * dir.y - into.y * dir.x;
                    float h = g + o.length + (right < -0.5f ? 120f : 0f); int ok = Key(j, of);
                    if (ok == home) { if (g + e.length > 150f) { last = k; break; } continue; }
                    if (cost.TryGetValue(ok, out float was) && was <= h) continue;
                    if (cost.TryGetValue(ok, out was)) open.Remove((was, ok));
                    cost[ok] = h; back[ok] = k; open.Add((h, ok));
                }
            }
            if (last < 0) return null;
            var keys = new List<int> { last }; while (back.TryGetValue(keys[keys.Count - 1], out int b)) keys.Add(b);
            keys.Reverse();
            if (keys[0] != home) return null;
            // the lanes, and a round corner where the street changes
            var way = new List<Vector3>(); float all = 0f;
            void Lane(int k, float from, float to)
            {
                var e = map.edges[k >> 1]; bool f = (k & 1) == 1;
                for (float d = from; ; d = Mathf.Min(d + 5f, to))
                {
                    float at = Mathf.Clamp(f ? d : e.length - d, 0f, e.length); var q = RoadSide.LanePoint(e, at, f);
                    way.Add(new Vector3(q.x, e.YAt(at), q.y));
                    if (d >= to) break;
                }
            }
            float Trim(int k, bool end)
            {
                var e = map.edges[k >> 1]; bool f = (k & 1) == 1; int node = f == end ? e.b : e.a;
                return map.nodeEdges[node].Count <= 2 ? 0f : Mathf.Min(10f, e.length * 0.4f);
            }
            var h0 = map.edges[ei]; float start = along ? s : h0.length - s;
            for (int n = 0; n <= keys.Count; n++)
            {
                int k = n < keys.Count ? keys[n] : home; var e = map.edges[k >> 1];
                float a = n == 0 ? Mathf.Min(start + clear, e.length - 0.5f) : Trim(k, false), z = n == keys.Count ? Mathf.Max(a + 1f, start - clear) : e.length - Trim(k, true);
                int c = way.Count;
                Lane(k, a, Mathf.Max(a + 0.5f, z));
                all += Mathf.Max(0f, z - a);
                if (c < 2 || way.Count - c < 2) continue;
                Vector3 p0 = way[c - 1], d0 = (p0 - way[c - 2]).normalized, p1 = way[c], d1 = (way[c + 1] - p1).normalized;
                float cross = d0.x * d1.z - d0.z * d1.x;
                if (Mathf.Abs(cross) < 0.25f) continue;
                Vector3 to = p1 - p0; float u = Mathf.Clamp((to.x * d1.z - to.z * d1.x) / cross, 0f, 20f); var mid = p0 + d0 * u;
                var arc = new List<Vector3>(); for (float t = 0.2f; t < 0.95f; t += 0.2f) arc.Add(Vector3.Lerp(Vector3.Lerp(p0, mid, t), Vector3.Lerp(mid, p1, t), t));
                way.InsertRange(c, arc);
            }
            how = keys.Count + " streets, " + all.ToString("0") + " m: " + string.Join(", ", keys.Select(k => map.edges[k >> 1].name).Where(n => !string.IsNullOrEmpty(n)).Distinct());
            return way;
        }

        /// <summary>Out of its space as a man would drive it: the car's own size, a turning circle of 6 m, forwards or back, until it goes along this
        /// way at 10 m from its beginning or further. The fewest changes of direction first. <paramref name="moves"/> 0: there is no way out.</summary>
        static List<(Vector3 p, bool back)> PullOut(Vector3 at, Vector3 nose, List<Vector3> lane, Transform not, float halfWide, out int moves)
        {
            const float Radius = 6f, Axle = 1.25f, Step = 0.8f; const int Turns = 36;
            moves = 0; nose.y = 0f; nose.Normalize();
            var hard = typeof(CityVisit).GetMethod("Hard", BindingFlags.NonPublic | BindingFlags.Static);
            var paved = new Dictionary<(int, int), float>();   // (its height; NaN: grass, a curb's island)
            float Ground(Vector2 p)
            {
                var c = (Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)); if (paved.TryGetValue(c, out float y)) return y;
                y = Physics.Raycast(new Vector3(c.Item1 + 0.5f, 600f, c.Item2 + 0.5f), Vector3.down, out var hit, 900f, (1 << 0) | (1 << CityWorld.RoadLayer), QueryTriggerInteraction.Ignore)
                    && (hit.collider.gameObject.layer == CityWorld.RoadLayer || (bool)hard.Invoke(null, new object[] { hit })) ? hit.point.y : float.NaN;
                return paved[c] = y;
            }
            bool Free(Vector2 rear, float deg)
            {
                var q = Quaternion.Euler(0f, deg, 0f); Vector3 f = q * Vector3.forward, side = q * Vector3.right; Vector2 mid = rear + Flat(f) * Axle; float y = Ground(mid);
                if (float.IsNaN(y)) return false;
                foreach (float a in new[] { 1.4f, -1.4f }) foreach (float b in new[] { 0.7f, -0.7f }) { float o = Ground(mid + Flat(f) * a + Flat(side) * b); if (float.IsNaN(o) || Mathf.Abs(o - y) > 0.5f) return false; }
                foreach (var c in Physics.OverlapBox(new Vector3(mid.x, y + 0.95f, mid.y), new Vector3(halfWide, 0.5f, 2.3f), q, ~((1 << 2) | (1 << CityWorld.RoadLayer)), QueryTriggerInteraction.Ignore))
                    if (!c.name.StartsWith("Ground") && (not == null || !c.transform.IsChildOf(not))) return false;
                return true;
            }
            var far = new List<(Vector2 p, Vector2 d)>(); float run = 0f;
            for (int i = 1; i < lane.Count; i++) { var d = Flat(lane[i]) - Flat(lane[i - 1]); run += d.magnitude; if (run > 10f && run < 30f && d.sqrMagnitude > 0.01f) far.Add((Flat(lane[i]), d.normalized)); }
            int Head(float deg) => ((Mathf.RoundToInt(deg / (360f / Turns)) % Turns) + Turns) % Turns;
            (int, int, int, bool) Key(Vector2 p, float deg, bool back) => (Mathf.RoundToInt(p.x / 0.6f), Mathf.RoundToInt(p.y / 0.6f), Head(deg), back);
            var nodes = new List<(Vector2 p, float deg, bool back, int from, float g)> { (Flat(at) - Flat(nose) * Axle, Mathf.Atan2(nose.x, nose.z) * Mathf.Rad2Deg, false, -1, 0f) };
            var seen = new HashSet<(int, int, int, bool)>(); var open = new SortedSet<(float g, int i)> { (0f, 0) }; int end = -1; var start = nodes[0].p;
            while (open.Count > 0 && nodes.Count < 400000)
            {
                var (g, i) = open.Min; open.Remove(open.Min); var n = nodes[i];
                if (!seen.Add(Key(n.p, n.deg, n.back))) continue;
                var f = new Vector2(Mathf.Sin(n.deg * Mathf.Deg2Rad), Mathf.Cos(n.deg * Mathf.Deg2Rad));
                if (!n.back && i > 0 && far.Any(o => (o.p - n.p - f * Axle).magnitude < 0.9f && Vector2.Dot(o.d, f) > 0.94f)) { end = i; break; }
                foreach (bool back in new[] { false, true }) foreach (int turn in new[] { 0, -1, 1 })
                {
                    float deg = n.deg + (back ? -1f : 1f) * turn * Step / Radius * Mathf.Rad2Deg, m = (n.deg + deg) * 0.5f * Mathf.Deg2Rad;
                    var p = n.p + new Vector2(Mathf.Sin(m), Mathf.Cos(m)) * (back ? -Step : Step);
                    if ((p - start).magnitude > 34f || seen.Contains(Key(p, deg, back)) || !Free(p, deg)) continue;
                    nodes.Add((p, deg, back, i, 0f)); open.Add((g + Step * (back ? 1.3f : 1f) + (turn != 0 ? 0.05f : 0f) + (back != n.back ? 15f : 0f), nodes.Count - 1));
                }
            }
            if (end < 0) return null;
            var way = new List<(Vector3, bool)>(); bool was = false; moves = 1;
            for (int i = end; i >= 0; i = nodes[i].from)
            {
                var n = nodes[i]; var c = n.p + new Vector2(Mathf.Sin(n.deg * Mathf.Deg2Rad), Mathf.Cos(n.deg * Mathf.Deg2Rad)) * Axle; float y = Ground(c);
                way.Add((new Vector3(c.x, float.IsNaN(y) ? at.y : y, c.y), n.back));
            }
            way.Reverse(); if (way.Count > 1) way[0] = (way[0].Item1, way[1].Item2);
            was = way[0].Item2; foreach (var w in way) if (w.Item2 != was) { was = w.Item2; moves++; }
            return way;
        }

        /// <summary>Backwards along these points, at a walk.</summary>
        IEnumerator DriveBack(CarController car, List<Vector3> way)
        {
            float t0 = Time.time, slow = 0f; Vector3 from = car.transform.position; int k = 0; string end = "ran out of time";
            while (Time.time - t0 < 30f)
            {
                Vector3 at = car.transform.position;
                while (k < way.Count - 1 && Vector2.Distance(Flat(at), Flat(way[k])) < 1.6f) k++;
                Vector3 tail = Vector3.ProjectOnPlane(-car.transform.forward, Vector3.up), to = way[k] - at; to.y = 0f;
                if (k == way.Count - 1 && (to.magnitude < 0.5f || Vector3.Dot(tail, to) < 0.2f)) { end = "there"; break; }
                float a = Vector3.SignedAngle(tail, to, Vector3.up); slow = car.speedKmh < 0.4f ? slow + Time.deltaTime : 0f;
                if (slow > 6f)
                {
                    var met = Physics.OverlapBox(at + car.transform.up * 0.75f, new Vector3(1.05f, 0.6f, 2.5f), car.transform.rotation, ~0, QueryTriggerInteraction.Ignore).Where(o => !o.transform.IsChildOf(car.transform) && !o.name.StartsWith("Ground")).Select(o => o.name + " at " + car.transform.InverseTransformPoint(o.ClosestPoint(at)).ToString("0.0"));
                    end = "does not go back: gear " + car.currentGear + ", " + car.currentRPM.ToString("0") + " rpm, throttle " + car.throttleInput.ToString("0.00") + ", brake " + car.brakeInput.ToString("0.00") + ", lever " + car.handbrakeInput + ", pull x" + car.faultAccelMult.ToString("0.00") + ", beside it: " + string.Join("; ", met.Take(5)); break;
                }
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = new Vector2(Mathf.Clamp(-a / 26f, -1f, 1f), 0f), leftTrigger = car.speedKmh < 5f ? 0.6f : 0f });
                yield return null;
            }
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 0.25f });   // (in reverse the other pedal is the brake)
            for (float t = 0f; t < 2f && car.speedKmh > 0.6f; t += Time.deltaTime) yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            Debug.Log("[drive] back " + Vector3.Distance(from, car.transform.position).ToString("0.0") + " m in " + (Time.time - t0).ToString("0") + " s: " + end);
            laneEnd = end;
            yield return new WaitForSeconds(0.4f);
        }

        /// <summary>From the street through the entrance and the aisles: only over what is paved, round what stands there, over no island.</summary>
        static List<Vector3> AisleWay(CityWorld world, Vector2 from, Vector2 to, Vector2 nose = default, Vector2? shun = null)
        {
            CityVisit.FindPlace(world, new CitySpot { number = 1, car = to, mouth = from }, out _, out _, out _);   // (names the city's materials for Hard)
            var hard = typeof(CityVisit).GetMethod("Hard", BindingFlags.NonPublic | BindingFlags.Static);
            var street = typeof(CityVisit).GetMethod("Street", BindingFlags.NonPublic | BindingFlags.Static);
            var lo = Vector2.Min(from, to) - Vector2.one * 32f; var size = Vector2.Max(from, to) + Vector2.one * 32f - lo;
            int W = Mathf.CeilToInt(size.x), H = Mathf.CeilToInt(size.y);
            var kind = new sbyte[W * H]; var high = new float[W * H];   // 0 not asked, 1 free, 2 tight, -1 no
            sbyte Ask(int c)
            {
                if (kind[c] != 0) return kind[c];
                var p = lo + new Vector2(c % W + 0.5f, c / W + 0.5f);
                sbyte k = -1;
                if (nose != default && (p - to).magnitude < 7f && Vector2.Dot(p - to, nose) < -0.8f) return kind[c] = k;   // (behind it: it goes on forwards)
                if (shun.HasValue && (p - shun.Value).magnitude < 3f) return kind[c] = k;   // (his own car, parked)
                if (Physics.Raycast(new Vector3(p.x, 600f, p.y), Vector3.down, out var hit, 900f, (1 << 0) | (1 << CityWorld.RoadLayer), QueryTriggerInteraction.Ignore))
                {
                    high[c] = hit.point.y;
                    bool paved = hit.collider.gameObject.layer == CityWorld.RoadLayer || (bool)hard.Invoke(null, new object[] { hit });
                    if (paved && ((p - from).magnitude < 9f || !(bool)street.Invoke(null, new object[] { world, p })) &&
                        !Physics.CheckSphere(hit.point + Vector3.up * 1.4f, 1.15f, (1 << 0) | (1 << CityWorld.SolidLayer), QueryTriggerInteraction.Ignore))
                        k = (sbyte)(Physics.CheckSphere(hit.point + Vector3.up * 2.3f, 2.1f, (1 << 0) | (1 << CityWorld.SolidLayer), QueryTriggerInteraction.Ignore) ? 2 : 1);
                }
                return kind[c] = k;
            }
            int Cell(Vector2 p) => Mathf.Clamp((int)(p.y - lo.y), 0, H - 1) * W + Mathf.Clamp((int)(p.x - lo.x), 0, W - 1);
            int a = Cell(from), b = Cell(to);
            if (Ask(b) < 0) return null;
            var cost = new Dictionary<int, float> { { a, 0f } }; var back = new Dictionary<int, int>(); Ask(a);
            var open = new SortedSet<(float f, int c)> { (0f, a) };
            while (open.Count > 0)
            {
                var (_, c) = open.Min; open.Remove(open.Min);
                if (c == b) break;
                int x = c % W, z = c / W;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0 || x + dx < 0 || x + dx >= W || z + dz < 0 || z + dz >= H) continue;
                    int o = (z + dz) * W + x + dx; float d = dx != 0 && dz != 0 ? 1.414f : 1f;
                    sbyte k = Ask(o); if (k < 0 || Mathf.Abs(high[o] - high[c]) > 0.3f * d) continue;
                    float g = cost[c] + d * (k == 2 ? 3f : 1f);
                    if (cost.TryGetValue(o, out float was) && was <= g) continue;
                    cost[o] = g; back[o] = c; open.Add((g + Vector2.Distance(new Vector2(x + dx, z + dz), new Vector2(b % W, b / W)), o));
                }
            }
            if (!back.ContainsKey(b)) return null;
            var cells = new List<int> { b }; while (cells[cells.Count - 1] != a) cells.Add(back[cells[cells.Count - 1]]);
            cells.Reverse();
            var raw = cells.Select(c => new Vector3(lo.x + c % W + 0.5f, high[c], lo.y + c / W + 0.5f)).ToList();
            // the stairs of the cells out of it
            var way = new List<Vector3>();
            for (int i = 0; i < raw.Count; i += 2)
            {
                var sum = Vector3.zero; int n = 0;
                for (int j = Mathf.Max(0, i - 3); j <= Mathf.Min(raw.Count - 1, i + 3); j++) { sum += raw[j]; n++; }
                way.Add(sum / n);
            }
            way.Add(raw[raw.Count - 1]);
            return way;
        }

        float walked;
        /// <summary>On foot by the sticks to a point, looking where he goes.</summary>
        IEnumerator WalkTo(Vector3 p, Action<bool> done, float limit = 14f)
        {
            float t0 = Time.time; var w = Walk; Vector3 last = w.transform.position; bool there = false;
            while (Time.time - t0 < limit)
            {
                walked += Vector2.Distance(Flat(last), Flat(w.transform.position)); last = w.transform.position;
                Vector3 to = p - w.transform.position; to.y = 0f;
                if (to.magnitude < 0.35f) { there = true; break; }
                float a = Vector3.SignedAngle(w.transform.forward, to, Vector3.up); var dir = to.normalized;
                Go(new Vector2(Vector3.Dot(dir, w.transform.right), Vector3.Dot(dir, w.transform.forward)), new Vector2(Mathf.Abs(a) > 4f ? Mathf.Clamp(a / 35f, -1f, 1f) : 0f, 0f));
                yield return null;
            }
            Let();
            yield return null;
            done?.Invoke(there);
        }

        /// <summary>The eight points round a car at which a man walks past it, in its own measure (x to its right, y to its nose).</summary>
        static Vector2[] Ring(Transform seller)
        {
            var size = seller.GetComponentsInChildren<BoxCollider>().FirstOrDefault(c => c.name == "Solid");
            float hw = (size != null ? size.size.x * 0.5f : 0.9f) + 0.75f, hl = (size != null ? size.size.z * 0.5f : 2.3f) + 0.75f;
            return new[] { new Vector2(-hw, hl), new Vector2(-hw, 0f), new Vector2(-hw, -hl), new Vector2(0f, -hl), new Vector2(hw, -hl), new Vector2(hw, 0f), new Vector2(hw, hl), new Vector2(0f, hl) };
        }

        /// <summary>All the way round this car on foot by the stick, and to its driver's side.</summary>
        IEnumerator RoundIt(Transform seller)
        {
            var ring = Ring(seller); Vector3 On(Vector2 c) => seller.TransformPoint(new Vector3(c.x, 0f, c.y));
            int near = Enumerable.Range(0, 8).OrderBy(i => Vector2.Distance(Flat(On(ring[i])), Flat(Walk.transform.position))).First();
            walked = 0f; int came = 0; string stuck = "";
            for (int i = 0; i <= 8; i++)
            {
                int c = (near + i) % 8; bool ok = false;
                yield return WalkTo(On(ring[c]), o => ok = o, 9f);
                if (!ok) PhoneFootPlayCheck.log.AppendLine("  note stuck at " + seller.InverseTransformPoint(Walk.transform.position).ToString("0.00") + " on the way to " + ring[c].ToString("0.00") + ": " +
                    string.Join(", ", Physics.OverlapSphere(Walk.transform.position + Vector3.up * 0.9f, 0.75f, ~0, QueryTriggerInteraction.Ignore).Where(o => !o.transform.IsChildOf(Walk.transform)).Select(o => o.name + " (" + LayerMask.LayerToName(o.gameObject.layer) + ")").Distinct()));
                if (ok) came++; else stuck += " " + new[] { "left front", "left side", "left rear", "rear", "right rear", "right side", "right front", "front" }[c];
            }
            Check(came >= 8, "all the way round the car on foot (" + hands + ")", came + " of 9 points, " + walked.ToString("0") + " m walked" + (stuck.Length > 0 ? "; not reached:" + stuck : ""));
            foreach (var c in near <= 4 ? new[] { 2, 1 } : new[] { 7, 0, 1 }) yield return WalkTo(On(ring[c]), null, 9f);
        }

        /// <summary>He looks at it, by the right stick.</summary>
        IEnumerator LookOver(Vector3 p)
        {
            var w = Walk; var eye = FindFirstObjectByType<FootInteractor>().eye; float t0 = Time.time;
            while (Time.time - t0 < 6f)
            {
                Vector3 to = p - eye.position; var flat = to; flat.y = 0f;
                float a = Vector3.SignedAngle(w.transform.forward, flat, Vector3.up);
                float up = Mathf.Asin(Mathf.Clamp(to.normalized.y, -1f, 1f)) * Mathf.Rad2Deg - Mathf.Asin(Mathf.Clamp(eye.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
                if (Mathf.Abs(a) < 4f && Mathf.Abs(up) < 5f) break;
                Go(Vector2.zero, new Vector2(Mathf.Abs(a) > 3f ? Mathf.Sign(a) * Mathf.Clamp(Mathf.Abs(a) / 35f, 0.2f, 1f) : 0f, Mathf.Abs(up) > 4f ? Mathf.Sign(up) * LookPrefs.PitchSign * 0.35f : 0f));
                yield return null;
            }
            Let();
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>PSX_VISIT_PLACES=1: the places at all the houses and lots, without going there; 2: that alone, with a plan of each house's
        /// ground and what stands round the car.</summary>
        IEnumerator AllPlaces(CityWorld world)
        {
            foreach (var sp in CitySpots.All)
            {
                world.EnsureRing(new Vector3(sp.car.x, 0f, sp.car.y), 1); Physics.SyncTransforms();
                yield return null;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool ok = CityVisit.FindPlace(world, sp, out var at, out var way, out string how); float ms = (float)sw.Elapsed.TotalMilliseconds;
                Check(ok && (sp.IsLot || !how.Contains("no ")), sp.Address + ": a place for the car, room for his own, a way round it", how + ", " + ms.ToString("0.0") + " ms");
                if (Env("PSX_VISIT_PLACES", 0) == 2 && !sp.IsLot)
                {
                    var near = Physics.OverlapBox(at + way * new Vector3(0f, 1f, 0f), new Vector3(2.1f, 0.45f, 3.6f), way, ~0, QueryTriggerInteraction.Ignore);
                    PhoneFootPlayCheck.log.AppendLine("  note nose " + (way.eulerAngles.y).ToString("0") + ", round it: " + string.Join(", ", near.Select(o => o.name + " (" + LayerMask.LayerToName(o.gameObject.layer) + ", " + (Quaternion.Inverse(way) * (o.ClosestPointOnBounds(at) - at)).ToString("0.0") + ")").Take(8)));
                    PhoneFootPlayCheck.log.Append(Plan(world, Flat(at), 13f, 0.65f));
                }
                if (sp.IsLot)
                {
                    // he will drive it out of there himself: in how many moves
                    world.EnsureRing(new Vector3(sp.car.x, 0f, sp.car.y), 2); Physics.SyncTransforms(); yield return null;
                    var theirs = Of(CityVisit.Here, "sellerSpot") as Transform; List<(Vector3 p, bool back)> outOf = null; int moves = 0;
                    foreach (float m in new[] { 5f, 6f, 4.5f, 5.5f, 4f, 3f, -5f, -6f })
                    {
                        var leave = AisleWay(world, CityVisit.MouthOf(world, sp), Flat(at + way * Vector3.forward * m)); if (leave == null) continue;
                        leave.Reverse(); outOf = PullOut(at, way * Vector3.forward, leave, theirs, 1.25f, out moves) ?? PullOut(at, way * Vector3.forward, leave, theirs, 1.05f, out moves); if (outOf != null) break;
                    }
                    Check(outOf != null && moves <= 2, sp.Address + ": he can pull out of the space in one or two moves", outOf != null ? moves + ", " + outOf.Count(o => o.back) * 0.8f + " m of it back" : "no way out");
                    PhoneFootPlayCheck.log.Append(Plan(world, Flat(at), 16f, 0.8f));
                }
                yield return null;
            }
        }

        IEnumerator SellersDriven()
        {
            var ad = S.newspaper[0]; var spot = CitySpots.Of(S, ad);
            string ownId = S.activeCar; int blocks = Blocks, cars = S.cars.Count, money = S.money;
            yield return There(ad);
            if (CityVisit.Here == null) { Done(); yield break; }
            var here = CityVisit.Here; var mode = CityMode.Instance; var car = mode.player; var world = mode.world; var map = world.Map;
            var resp = car.GetComponent<CollisionResponder>();
            yield return new WaitForSeconds(4f);
            if (Env("PSX_VISIT_PLACES", 0) >= 1) yield return AllPlaces(world);
            if (Env("PSX_VISIT_PLACES", 0) == 2) { Done(); yield break; }
            // ---- the last 300 m of the map's route ----
            var mini = FindFirstObjectByType<HudMinimap>(); var gps = Of(mini, "gps") as MinimapGps;
            Check(gps != null && gps.Valid && gps.Total > 400f, "the map has the way there", gps != null ? (gps.Total / 1000f).ToString("0.0") + " km" : "none");
            if (gps == null || !gps.Valid) { Done(); yield break; }
            var way = LanesOf(map, gps.pts, gps.arc, gps.Total - 300f, gps.Total);
            var mouth = CityVisit.MouthOf(world, spot);
            // up to the curb a few meters before the way in
            while (way.Count > 3 && Vector2.Distance(Flat(way[way.Count - 1]), mouth) < 13f) way.RemoveAt(way.Count - 1);
            CityWorld.Active.EnsureRing(way[0], 1);
            Vector3 first = way[1] - way[0]; first.y = 0f;
            yield return Put(car, way[0] + Vector3.up * 0.4f, Quaternion.LookRotation(first, Vector3.up), 2.5f);
            float score = resp != null ? resp.DamageScore : 0f, drove = mode.MetersDriven, t0 = Time.time;
            yield return DriveAlong(car, way, 38f, 170f, 2f);
            Check(laneEnd == "there" && laneOff < 2.2f, "the last 300 m, in the lane, by the pad", (mode.MetersDriven - drove).ToString("0") + " m in " + (Time.time - t0).ToString("0") + " s, up to " + laneSpeed.ToString("0") + " km/h, at most " + laneOff.ToString("0.0") + " m off the lane's middle; " + laneEnd);
            Check(resp == null || resp.DamageScore <= score, "and touched nothing", resp != null ? (resp.DamageScore - score).ToString("0.0") : "");
            var seller = Of(here, "sellerSpot") as Transform;
            Check(seller != null, "the car stands there before he does");
            if (seller == null || laneEnd != "there") { Done(); yield break; }
            Check(!ForecourtMode.OfferGetOut && (ForecourtMode.Prompt ?? "").StartsWith("NOT IN THE STREET"), "at the curb: he is told where", ForecourtMode.Prompt);
            // ---- off the street ----
            score = resp != null ? resp.DamageScore : 0f;
            List<Vector3> inn = null;
            if (!spot.IsLot)
            {
                Vector3 stop = seller.position + seller.forward * 6.2f, m3 = new Vector3(mouth.x, stop.y, mouth.y);
                inn = new List<Vector3> { car.transform.position, m3 + (m3 - stop).normalized * 0.5f, stop };
                float missed = 0f; bool ok = false;
                yield return DriveTo(car, inn.Skip(1).ToList(), 25f, (o, m) => { ok = o; missed = m; });
                // (the hint is still up: a driver goes on until it is gone)
                float before = Vector3.Distance(car.transform.position, seller.position), until = Time.time + 12f, push = 0.3f;
                while (!ForecourtMode.OfferGetOut && Time.time < until && Vector3.Distance(car.transform.position, seller.position) > 5.1f)
                {
                    float a = Vector3.SignedAngle(Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), Vector3.ProjectOnPlane(seller.position - car.transform.position, Vector3.up), Vector3.up);
                    InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = new Vector2(Mathf.Clamp(a / 28f, -1f, 1f), 0f), rightTrigger = car.speedKmh < 3.5f ? push : 0f });
                    push = car.speedKmh < 1f ? Mathf.Min(0.8f, push + Time.deltaTime * 0.1f) : 0.3f;
                    yield return null;
                }
                PhoneFootPlayCheck.log.AppendLine("  note up the drive: " + (ForecourtMode.OfferGetOut ? "told that he may get out" : Time.time >= until ? "not told in 12 s" : "close enough") + " at " + Vector3.Distance(car.transform.position, seller.position).ToString("0.00") + " m, gear " + car.currentGear + ", " + car.speedKmh.ToString("0.0") + " km/h, pedal " + push.ToString("0.00"));
                // (off the brake as it stands: held on, the box takes reverse)
                until = Time.time + 2f;
                while (car.speedKmh > 0.8f && Time.time < until) { InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 0.7f }); yield return null; }
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return new WaitForSeconds(0.8f);
                Check(ok, "onto the drive by the pad", missed.ToString("0.0") + " m from the middle of the place; stood " + before.ToString("0.0") + " m from the seller's car, now " + Vector3.Distance(car.transform.position, seller.position).ToString("0.0") + " m");
            }
            else
            {
                foreach (float deep in new[] { 6.5f, 8f, 5.5f })
                {
                    // (past the seller's car, where there is an aisle there: not between it and the way out)
                    foreach (float by in new[] { 8f, 10f, 13f })
                    {
                        List<Vector3> r = AisleWay(world, mouth, Flat(seller.position + seller.forward * deep + seller.right * by)), l = AisleWay(world, mouth, Flat(seller.position + seller.forward * deep - seller.right * by));
                        inn = r == null || l != null && l.Count > r.Count ? l : r;
                        if (inn != null) break;
                    }
                    if (inn != null) break;
                }
                Check(inn != null, "there is a way over the asphalt from the entrance to the car", inn != null ? inn.Count * 2 + " m" : "none");
                if (inn == null) { PhoneFootPlayCheck.log.Append(Plan(world, mouth, 30f, 1.2f)); Done(); yield break; }
                inn.Insert(0, car.transform.position);
                yield return DriveAlong(car, inn, 16f, 90f, 1.5f);
                Check(laneEnd == "there", "through the entrance and the aisles by the pad", "at most " + laneOff.ToString("0.0") + " m off the way; " + laneEnd);
            }
            Check(resp == null || resp.DamageScore <= score, "and touched nothing there", resp != null ? (resp.DamageScore - score).ToString("0.0") : "");
            Check(ForecourtMode.OfferGetOut, "parked off the street: he may get out", ForecourtMode.Prompt + ", " + Vector3.Distance(car.transform.position, seller.position).ToString("0.00") + " m from the seller's car");
            if (!ForecourtMode.OfferGetOut) { Done(); yield break; }
            // ---- the whole visit without buying, by each device; then once more, and he buys ----
            foreach (var with in (System.Environment.GetEnvironmentVariable("PSX_VISIT_HANDS") ?? "keys,finger,pad").Split(',').Where(h => h != "none"))
            {
                yield return VisitBy(with, here, car, seller);
                if (ForecourtMode.OnFoot || Of(here, "page") as LifeHomeScreen != null) { Check(false, "the visit by the " + with + " did not come back to the seat"); Done(); yield break; }
            }
            yield return Take("pad");
            yield return Until(() => ForecourtMode.OfferGetOut, 6f);   // (he has only just sat down)
            string door = ForecourtMode.Prompt;
            yield return Press(GamepadButton.West);
            yield return Until(() => ForecourtMode.OnFoot, 6f);
            Check(ForecourtMode.OnFoot, "out of the car, by the pad", door);
            if (!ForecourtMode.OnFoot) { Done(); yield break; }
            yield return Frames(20);

            // ---- all the way round it on foot ----
            yield return RoundIt(seller);
            // to its driver's side, and he looks at it
            yield return LookOver(seller.position + Vector3.up * 0.9f);
            var hand = FindFirstObjectByType<FootInteractor>();
            Check(hand != null && hand.Current != null && hand.Current.name == "SellerCar", "he is offered the seller", hand != null && hand.Current != null ? hand.Current.title + " / " + hand.Current.action + " / " + hand.Current.action2 : "nothing");
            if (hand == null || hand.Current == null) { Done(); yield break; }
            yield return Press(GamepadButton.South);
            yield return Frames(8);
            menu = Of(here, "page") as LifeHomeScreen;
            Check(menu != null, "A: he talks to the seller");
            if (menu == null) { Done(); yield break; }

            // ---- the test drive: out on the street and back ----
            var v = Viewings.ByKey(S, Viewings.KeyOf(ad)); v.driveAsked = true; v.driveRefused = false; if (v.car.fuel < 20f) v.car.fuel = 40f; Drivable(v);
            Call("Rebuild"); yield return Frames(4);
            Find("Btn_VIEW_DRIVE")?.GetComponent<Button>().onClick.Invoke();
            yield return Until(() => CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            Check(CityVisit.Driving, "the seller's keys", RaceHandoff.CarSpecId + ", " + (v.car.faults.Count == 0 ? "no faults" : string.Join(", ", v.car.faults.Select(f => f.id))) + ", pull x" + car.faultAccelMult.ToString("0.00"));
            if (!CityVisit.Driving) { Done(); yield break; }
            var plate = car.GetComponentInChildren<CarLights>(true); string ownPlate = PlateLamps.PlateOf(S.FindCar(ownId));
            Check(plate != null && plate.plateText.Length > 0 && plate.plateText != ownPlate, "on it the seller's plate, not his own", (plate != null ? plate.plateText : "no lamps") + " / " + ownPlate);
            Vector3 from = car.transform.position; var turned = car.transform.rotation; float m0 = mode.MetersDriven; score = resp != null ? resp.DamageScore : 0f;
            // out onto the street, once round the block, and back to the seller's
            Vector2 gate = spot.IsLot ? mouth : Flat(from); List<Vector3> trip = null; string round = "no street";
            if (map.NearestRoadPoint(gate, 40f, true, out int ei, out float es, out _))
            {
                var e = map.edges[ei]; var tan = e.TangentAt(es); var off = Flat(seller.position) - e.PointAt(es);
                bool along = e.oneway || tan.x * off.y - tan.y * off.x < 0f;   // (the lane on the seller's side)
                var loop = Block(map, ei, es, along, spot.IsLot ? 7f : 0f, out round);
                if (loop != null)
                {
                    trip = new List<Vector3> { from };
                    if (spot.IsLot)
                    {
                        List<Vector3> leave = null; List<(Vector3 p, bool back)> outOf = null; int moves = 0;
                        var own = Of(here, "ownSpot") as Transform; Vector2? parked = own != null ? Flat(own.position) : (Vector2?)null;
                        // (the way with the fewest moves of all of them, not the first that goes)
                        foreach (float m in new[] { 5f, 6f, 4.5f, 5.5f, 4f, 3f, -5f, -6f })
                        {
                            var l = AisleWay(world, mouth, Flat(from + car.transform.forward * m), default, parked); if (l == null) continue;
                            l.Reverse();
                            foreach (float wide in new[] { 1.25f, 1.05f })
                            {
                                var o = PullOut(from, car.transform.forward, l, car.transform, wide, out int n);
                                if (o != null && (outOf == null || n < moves)) { outOf = o; moves = n; leave = l; }
                            }
                            if (outOf != null && moves == 1) break;
                        }
                        Check(outOf != null && moves <= 2, "out of the space in one or two moves", outOf != null ? moves + (moves == 1 ? " move, " : " moves, ") + (outOf[0].back ? "backwards first, " : "forwards, ") + outOf.Count(o => o.back) * 0.8f + " m of it back" : "none");
                        if (outOf == null) { PhoneFootPlayCheck.log.Append(Plan(world, Flat(from), 16f, 0.8f)); trip = null; round = "no way out of the lot"; }
                        else
                        {
                            // the parts of it with a change of direction between them; the last one goes on into the street
                            var part = new List<Vector3>(); bool back = outOf[0].back; laneEnd = "there";
                            foreach (var o in outOf)
                            {
                                if (o.back != back)
                                {
                                    if (back) yield return DriveBack(car, part); else yield return DriveAlong(car, part, 8f, 40f, 0.6f);
                                    if (laneEnd != "there") Check(false, "out of the space", laneEnd);
                                    part = new List<Vector3> { part[part.Count - 1] }; back = o.back;
                                }
                                part.Add(o.p);
                            }
                            trip = part; int near = 0; for (int i = 1; i < leave.Count; i++) if (Vector2.Distance(Flat(leave[i]), Flat(part[part.Count - 1])) < Vector2.Distance(Flat(leave[near]), Flat(part[part.Count - 1]))) near = i;
                            trip.AddRange(leave.Skip(near + 2)); trip.AddRange(loop); trip.AddRange(inn.Skip(1).TakeWhile(p => !parked.HasValue || Vector2.Distance(Flat(p), parked.Value) > 7f));
                        }
                    }
                    else trip.AddRange(loop.Skip(1));
                }
            }
            Check(trip != null, "a way round the block", round);
            if (trip == null) { Done(); yield break; }
            t0 = Time.time;
            yield return DriveAlong(car, trip, 32f, 420f, 1.5f);
            Check(laneEnd == "there", "once round the block in the seller's car", (mode.MetersDriven - m0).ToString("0") + " m in " + (Time.time - t0).ToString("0") + " s, up to " + laneSpeed.ToString("0") + " km/h, at most " + laneOff.ToString("0.0") + " m off the way; " + laneEnd + "; " + round);
            Check(resp == null || resp.DamageScore <= score, "and touched nothing on the way", resp != null ? (resp.DamageScore - score).ToString("0.000") + (resp.DamageScore > score ? ", " + resp.LastContactName : "") : "");
            yield return new WaitForSeconds(0.8f);
            Check(ForecourtMode.OfferGetOut && (ForecourtMode.Prompt ?? "").Contains("KEYS"), "back at the seller's: the keys", ForecourtMode.Prompt + "  " + Vector3.Distance(car.transform.position, seller.position).ToString("0") + " m from its place");
            yield return Press(GamepadButton.West);
            yield return Until(() => !CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            Check(!CityVisit.Driving && RaceHandoff.CarId == ownId && ForecourtMode.OnFoot, "his own car is under him again, he stands at the seller's");
            Check(plate == null || plate.plateText.Length == 0, "with his own plate", plate != null ? plate.plateText : "");
            menu = Of(here, "page") as LifeHomeScreen;
            if (menu == null) { Check(false, "the talk is open again"); Done(); yield break; }

            // ---- bought, and on foot to his own car ----
            yield return Take(spot.IsLot ? "finger" : "keys");
            yield return Choose("Btn_PAY_CASH");
            yield return Frames(10);
            Check(S.cars.Count == cars + 1 && S.money < money, "bought", "$" + money + " -> $" + S.money);
            bool atDoor = false;
            yield return ToOwnDoor(car, seller, o => atDoor = o);
            hand = FindFirstObjectByType<FootInteractor>();
            Check(atDoor && hand != null && hand.Current != null && (hand.Current.action ?? "").StartsWith("GET IN"), "on foot to his own car's door", hand != null && hand.Current != null ? hand.Current.title + " / " + hand.Current.action : "nothing");
            yield return Do1();
            yield return Until(() => !ForecourtMode.OnFoot, 8f);
            Check(!ForecourtMode.OnFoot, "in it (" + hands + ")", CityVisit.Prompt);
            yield return Take("pad");
            yield return Home("driven all the way");
            Check(S.cars.Count == cars + 1 && S.cars.Any(c => c.specId == ad.specId) && S.FindCar(ownId) != null, "both cars are his", string.Join(", ", S.cars.Select(c => c.displayName)));
            Check(Blocks == blocks + (Environment.GetEnvironmentVariable("PSX_VISIT_HANDS") == "none" ? 1 : 2), "two blocks of the day: the visit and the inspection, however often he looked", Blocks - blocks);
            Done();
        }
    }
}
