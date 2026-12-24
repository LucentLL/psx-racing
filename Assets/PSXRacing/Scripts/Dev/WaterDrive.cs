using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE WATER, DRIVEN (water3-1221). The shared water physics (WaterBodies, LAB waterphys) with the real player car on
    /// its own pedals, the race's rivals under their own drivers and traffic on the road:
    ///   LAKE LURE     into the lake from beside the road; through a ford of the Rocky Broad on the throttle; parked in
    ///                 its current with the brake on; a rival into the lake (is it back in the race, does it block, does
    ///                 it blow up); a traffic car knocked into the lake
    ///   EMERALD ISLE  off the beach into the sea, twice; along the wash with the wheels wet
    /// Every spot comes from the registered water surfaces and the ground's colliders, never from a typed coordinate, and
    /// every drive must first prove the car was in the water: water-1221's run said ALL HOLD with a dry car.
    ///
    /// Two callers step it: the editor (Editor/WaterPlayCheck.cs) and the built game's own test tour, hidden and muted:
    ///   -batchmode -perftour "stage=LakeLure,EmeraldIsle&amp;probe=water&amp;field=1&amp;traffic=2&amp;hour=Noon&amp;weather=Clear&amp;loadwait=900"
    /// with PSX_WATERPHYS=1 in the environment (PerfTour.Stage.cs): &lt;tag&gt;_&lt;stage&gt;_water.txt and frames of the game's camera.
    /// Dev only: nothing of it runs in a race anybody plays.
    /// </summary>
    public class WaterDrive : MonoBehaviour
    {
        public static readonly StringBuilder Log = new StringBuilder();
        public static int Failures;
        /// <summary>The log grew (the editor writes its file each time: a run that dies still says how far it came).</summary>
        public static System.Action Changed;
        /// <summary>A frame of the game's camera, by name (null: none are taken).</summary>
        public static System.Action<string, byte[]> Picture;

        public static void Check(bool ok, string what) { if (!ok) Failures++; Log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what); Changed?.Invoke(); }
        public static void Note(string s) { Log.AppendLine("  " + s); Changed?.Invoke(); }

        /// <summary>Drive the water of the stage that is up (its race running or counting down). One drive that throws ends
        /// that drive, not the run.</summary>
        public static IEnumerator Stage(string id, float wallLimitS = 1500f)
        {
            var go = new GameObject("WaterDrive");
            var d = go.AddComponent<WaterDrive>();
            float wall0 = Time.realtimeSinceStartup, keep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;   // the readbacks take real time; the game's clock does not follow them
            var stack = new Stack<IEnumerator>();
            stack.Push(id == "EmeraldIsle" ? d.Beach() : d.Lure());
            while (stack.Count > 0)
            {
                object cur = null; bool more;
                try { more = stack.Peek().MoveNext(); if (more) cur = stack.Peek().Current; }
                catch (System.Exception e)
                {
                    Check(false, "THREW " + e.GetType().Name + ": " + e.Message);
                    Debug.LogException(e);
                    d.rec = null; stack.Pop(); continue;
                }
                if (Time.realtimeSinceStartup - wall0 > wallLimitS) { Check(false, "the drive took over " + wallLimitS + " s: stopped"); break; }
                if (!more) { stack.Pop(); continue; }
                if (cur is IEnumerator inner) { stack.Push(inner); continue; }
                yield return cur;
            }
            Time.captureDeltaTime = keep;
            Destroy(go);
        }

        // ------------------------------------------------------------------ the world, read
        static CarController Player()
        {
            foreach (var c in FindObjectsByType<CarController>()) if (c.GetComponent<PlayerCarInput>() != null) return c;
            return null;
        }

        static readonly RaycastHit[] hits = new RaycastHit[32];
        static readonly Collider[] cols = new Collider[32];

        /// <summary>The highest standing surface under (x, fromY, z), cars and loose bodies ignored.</summary>
        static bool Ground(float x, float fromY, float z, float reach, out float y)
        {
            y = float.NegativeInfinity;
            int n = Physics.RaycastNonAlloc(new Vector3(x, fromY, z), Vector3.down, hits, reach, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (hits[i].collider.attachedRigidbody == null && hits[i].point.y > y) y = hits[i].point.y;
            return !float.IsNegativeInfinity(y);
        }

        /// <summary>Anything solid (not a car) in a car-sized box over the ground there?</summary>
        static bool Solid(Vector3 on, Vector3 dir, float halfLen = 1.2f)
        {
            int n = Physics.OverlapBoxNonAlloc(on + Vector3.up * 1.15f, new Vector3(0.95f, 0.5f, halfLen), cols, Quaternion.LookRotation(dir, Vector3.up), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (cols[i].attachedRigidbody == null) return true;
            return false;
        }

        /// <summary>A run a car can take from <paramref name="a"/>: ground under every 2 m of it that falls and rises no
        /// faster than a car rolls, and nothing solid in the way.</summary>
        static bool ClearRun(Vector3 a, Vector3 dir, float len, out float drop)
        {
            drop = 0f;
            if (!Ground(a.x, a.y + 3f, a.z, 8f, out float y)) return false;
            float y0 = y;
            for (float m = 0f; m <= len; m += 2f)
            {
                Vector3 p = a + dir * m;
                if (!Ground(p.x, y + 3f, p.z, 9f, out float g)) return false;
                if (g - y > 0.8f || y - g > 1.8f) return false;
                y = g; p.y = g;
                if (Solid(p, dir)) return false;
            }
            drop = y0 - y;
            return true;
        }

        struct Spot { public bool ok; public Vector3 at, dir; public string what; public float score; }

        // ------------------------------------------------------------------ Lake Lure
        IEnumerator WaitForRace()
        {
            float t = 0f;
            while (!DriveSession.Live && t < 25f) { t += Time.deltaTime; yield return null; }
            Check(DriveSession.Live, $"the race is under way ({t:0.0} s of countdown)");
        }

        IEnumerator Lure()
        {
            yield return WaitForRace();
            var car = Player();
            Check(car != null, "LAKE LURE: a player car");
            if (car == null) yield break;
            var path = FindAnyObjectByType<TrackPath>();
            var ais = new List<CarController>();
            foreach (var c in FindObjectsByType<CarController>()) if (c != car && c.GetComponent<AIDriver>() != null) ais.Add(c);
            ArmLedger(car);
            int dead = 0; foreach (var s in WaterBodies.All) if (s == null) dead++;
            var ts = TrafficSystem.Instance;
            Note($"rivals {ais.Count}, traffic {(ts != null ? ts.Obstacles.Count + " cars near, level " + RaceHandoff.TrafficLevel : "none on this stage")}; water surfaces {WaterBodies.Count} ({dead} dead); physics {(WaterBodies.PhysicsOn ? "ON" : "OFF")}; damage ledger {(LedgerOf(car) != null ? (LedgerOf(car).Acts ? "acts" : "census") : "none")}");
            Check(WaterBodies.PhysicsOn && dead == 0, "the water physics is on and its surfaces are alive");

            var lake = LakeSpot(path);
            Spot ford = default, current = default;
            RiverSpots(ref ford, ref current);
            Check(lake.ok, "a run into the lake from beside the road: " + (lake.ok ? lake.what : "NONE FOUND"));
            Check(ford.ok, "a ford of the Rocky Broad a car can reach: " + (ford.ok ? ford.what : "NONE FOUND"));
            Check(current.ok, "a stand in the Rocky Broad's current: " + (current.ok ? current.what : "NONE FOUND"));

            if (lake.ok)
            {
                yield return Drive(car, "lake60", "PLAYER into Lake Lure at 60 km/h, throttle down", lake.at, lake.dir, 60f / 3.6f, 1f, false, 9f, 0.5f, 1, true);
                yield return Drive(car, "lake120", "PLAYER into Lake Lure again at 120 km/h, nobody puts it back (a career)", lake.at, lake.dir, 120f / 3.6f, 1f, false, 12f, 1.0f, 0, true, true);
            }
            if (ford.ok)
            {
                yield return Drive(car, "ford40", "PLAYER across the ford at 40 km/h, throttle down", ford.at, ford.dir, 40f / 3.6f, 1f, false, 7f, 0.05f, -1, true);
                yield return Drive(car, "ford80", "PLAYER across the ford at 80 km/h, throttle down", ford.at, ford.dir, 80f / 3.6f, 1f, false, 5f, 0.05f, -1, false);
            }
            if (current.ok) yield return Drive(car, "current", "PLAYER parked in the current, brake on, nobody puts it back (0.9 m is over the half metre a race takes back)", current.at, current.dir, 0f, 0f, true, 9f, 0.2f, -1, true, true);
            if (lake.ok && ais.Count > 0) yield return Rival(ais, lake, path);
            if (lake.ok && ts != null) yield return KnockedTraffic(ts, lake, path);
        }

        static Spot LakeSpot(TrackPath path)
        {
            var best = new Spot { score = 1e9f };
            int still = 0, deep = 0, tried = 0;
            for (int i = 4; i < path.Count - 4; i += 3)
            {
                Vector3 p = path.GetPoint(i);
                Vector3 f = path.GetTangent(i); f.y = 0f; f.Normalize();
                foreach (float side in new[] { 1f, -1f })
                {
                    Vector3 r = Vector3.Cross(Vector3.up, f) * side;
                    for (float m = 8f; m <= 130f && m < best.score; m += 3f)
                    {
                        Vector3 q = p + r * m;
                        if (!WaterBodies.SurfaceAt(q, out float wy, out Vector2 fl) || fl.sqrMagnitude > 0.01f || wy > p.y) continue;
                        still++;
                        if (!Ground(q.x, wy + 1f, q.z, 12f, out float gy) || wy - gy < 1.5f) continue;
                        deep++; tried++;
                        // from beside the road, else from the last dry 26 m of bank before the water
                        float edge = path.roadWidth * 0.5f + 1.5f;
                        foreach (float from in new[] { edge, Mathf.Max(edge, m - 34f) })
                        {
                            Vector3 a = p + r * from;
                            if (!Ground(a.x, p.y + 4f, a.z, 40f, out float ay)) continue;
                            a.y = ay;
                            if (WaterBodies.SurfaceAt(a, out float awy) && awy > ay) continue;
                            if (!ClearRun(a, r, m - from + 4f, out float drop)) continue;
                            float score = m + (from > edge ? 40f : 0f);
                            if (score < best.score)
                                best = new Spot { ok = true, at = a, dir = r, score = score, what = $"station {i} ({side:+0;-0}), starts {from:0} m from the centreline, water {wy - gy:0.0} m deep at {m:0} m, {drop:0.0} m down" };
                            break;
                        }
                        break;   // the first deep water on this side is the one a car reaches
                    }
                }
            }
            if (!best.ok) Note($"  (lake search: {still} still-water samples, {deep} over 1.5 m deep, {tried} runs tried)");
            return best;
        }

        static void RiverSpots(ref Spot ford, ref Spot current)
        {
            ford.score = 1e9f; current.score = 1e9f;
            int cells = 0, shallow = 0, strong = 0;
            foreach (var s in WaterBodies.All)
            {
                if (s == null || s.flow == null) continue;
                for (int k = 0; k < s.cols * s.rows; k += 5)
                {
                    float x = s.ox + (k % s.cols + 0.5f) * s.cell, z = s.oz + (k / s.cols + 0.5f) * s.cell;
                    if (!s.Sample(x, z, out float wy, out Vector2 fl) || fl.magnitude < 0.3f) continue;
                    if (!Ground(x, wy + 1.2f, z, 6f, out float gy)) continue;
                    cells++;
                    float d = wy - gy;
                    Vector3 down = new Vector3(fl.x, 0f, fl.y).normalized;
                    if (d > 0.18f && d < 0.55f && Mathf.Abs(d - 0.32f) < ford.score)
                    {
                        shallow++;
                        Vector3 across = Vector3.Cross(Vector3.up, down);
                        foreach (float side in new[] { 1f, -1f })
                        {
                            Vector3 a = new Vector3(x, gy, z) - across * (side * 14f);
                            if (!Ground(a.x, gy + 8f, a.z, 14f, out float ay)) continue;
                            a.y = ay;
                            if (!ClearRun(a, across * side, 26f, out _)) continue;
                            ford = new Spot { ok = true, at = a, dir = across * side, score = Mathf.Abs(d - 0.32f), what = $"({x:0}, {z:0}), {d:0.00} m deep, runs {fl.magnitude:0.0} m/s across the car" };
                            break;
                        }
                    }
                    if (d > 0.5f && d < 1.0f && fl.magnitude > 1.0f && -fl.magnitude < current.score)
                    {
                        strong++;
                        Vector3 on = new Vector3(x, gy, z);
                        Vector3 side = Vector3.Cross(Vector3.up, down);
                        if (Solid(on, side, 2.4f)) continue;   // parked broadside: what the current has most of
                        current = new Spot { ok = true, at = on, dir = side, score = -fl.magnitude, what = $"({x:0}, {z:0}), {d:0.00} m deep, runs {fl.magnitude:0.0} m/s against its side" };
                    }
                }
            }
            if (!ford.ok || !current.ok) Note($"  (river search: {cells} running cells, {shallow} ford-deep, {strong} strong and deep)");
        }

        // ------------------------------------------------------------------ Emerald Isle
        IEnumerator Beach()
        {
            yield return WaitForRace();
            var car = Player();
            Check(car != null, "EMERALD ISLE: a player car");
            if (car == null) yield break;
            var path = FindAnyObjectByType<TrackPath>();
            Note($"water surfaces {WaterBodies.Count}; physics {(WaterBodies.PhysicsOn ? "ON" : "OFF")}; sea at y {(car.GetComponent<StuckRecovery>() != null ? car.GetComponent<StuckRecovery>().SeaY : float.NaN):0.00}");
            ArmLedger(car);
            // THE BEACH: south of the road, the first water that stays water; where the run to it is clearest
            Spot sea = new Spot { score = 1e9f };
            for (int i = 10; i < path.Count - 10; i += 8)
            {
                Vector3 p = path.GetPoint(i);
                float edge = -1f, wy = 0f;
                for (float m = 40f; m < 700f; m += 4f)
                {
                    Vector3 q = p + Vector3.back * m;
                    if (!WaterBodies.SurfaceAt(q, out wy) || !Ground(q.x, wy + 12f, q.z, 24f, out float gy)) continue;
                    if (gy < wy - 0.02f) { edge = m; break; }
                }
                if (edge < 0f || edge >= sea.score) continue;
                Vector3 a = p + Vector3.back * (edge - 26f);
                if (!Ground(a.x, wy + 14f, a.z, 24f, out float ay)) continue;
                a.y = ay;
                if (!ClearRun(a, Vector3.back, 40f, out float drop)) continue;
                sea = new Spot { ok = true, at = a, dir = Vector3.back, score = edge, what = $"station {i}, the water {edge:0} m south of the road; the run starts 26 m up the beach, {drop:0.0} m down over 40 m" };
            }
            Check(sea.ok, "a run down the beach into the sea: " + (sea.ok ? sea.what : "NONE FOUND"));
            if (!sea.ok) yield break;
            {
                // the beach's own profile, along the run: what the car and the surf stand on
                var sb = new StringBuilder("beach profile (m from the start: ground over the sea):");
                for (float m = 0f; m <= 90f; m += 6f)
                {
                    Vector3 q = sea.at + sea.dir * m;
                    if (WaterBodies.SurfaceAt(q, out float wy) && Ground(q.x, wy + 12f, q.z, 24f, out float gy)) sb.Append($" {m:0}:{gy - wy:+0.00;-0.00}");
                }
                Note(sb.ToString());
            }
            yield return Drive(car, "sea60", "PLAYER off the beach into the sea at 60 km/h, throttle down", sea.at, sea.dir, 60f / 3.6f, 1f, false, 9f, 0.4f, 1, true);
            yield return Drive(car, "sea110", "PLAYER off the beach into the sea again at 110 km/h, nobody puts it back (a career)", sea.at, sea.dir, 110f / 3.6f, 1f, false, 12f, 0.6f, 0, true, true);
            // ALONG THE WASH: two wheels in a hand's depth of water
            {
                Vector3 along = Vector3.right; bool found = false; Vector3 at = default; float wash = 0f;
                for (float m = 0f; m < 60f && !found; m += 0.5f)
                {
                    Vector3 q = sea.at + sea.dir * m;
                    if (!WaterBodies.SurfaceAt(q, out float wy) || !Ground(q.x, wy + 12f, q.z, 24f, out float gy)) continue;
                    if (wy - gy > 0.10f) { at = new Vector3(q.x, gy, q.z); wash = wy - gy; found = true; }
                }
                if (found) yield return Drive(car, "wash", $"PLAYER along the wash at 70 km/h ({wash:0.00} m of water under it)", at - along * 30f, along, 70f / 3.6f, 1f, false, 5f, 0.02f, -1, true);
                Rec with = found ? lastRec : null;
                if (found) yield return Drive(car, "washoff", "THE SAME WASH WITH THE WATER'S FORCE OFF: same line, same speed", at - along * 30f, along, 70f / 3.6f, 1f, false, 5f, 0f, -1, false, false, true);
                if (found)
                {
                    var off = lastRec;
                    Note($"  slope or water? with the water's force: {with.peakWetG:0.0} g, up {with.peakUp:0.0} m/s, {with.flewOverWater:0.00} m of air over water, {with.climbed:0.0} m up the sand | force off: {off.peakWetG:0.0} g, up {off.peakUp:0.0} m/s, {off.flewOverWater:0.00} m of air over water, {off.climbed:0.0} m up the sand");
                    Check(with.flewOverWater <= off.flewOverWater + 0.25f && with.peakUp <= off.peakUp + 1.5f, $"wash: the water throws the car no higher than the ground alone does ({with.flewOverWater:0.00} m against {off.flewOverWater:0.00} m of air, up {with.peakUp:0.0} against {off.peakUp:0.0} m/s)");
                }
                else Check(false, "a hand's depth of water along the beach: NONE FOUND");
            }
        }

        // ------------------------------------------------------------------ one drive
        sealed class Rec
        {
            public CarController car; public Rigidbody rb; public float mass;
            public float t, peakWaterG, peakWetG, peakYaw, maxWheel, maxBody, wetFor, firstWet = -1f, topOverWater = float.NegativeInfinity, peakUp, minUp = 1f, lowestV = 1e9f;
            public bool finite = true; public int jumps; public float next;
            public Vector3 v0, p0, p1; public bool started;
            public readonly StringBuilder lines = new StringBuilder();
            // (water4-1223) the hardest moment and what touched then; the height reached over water with every wheel off the bed,
            // apart from the height the car reached by driving up the beach (the wash drive's "1.4 m over the water")
            public string hard = "none"; public float flewOverWater, climbed; public bool twin;
        }

        /// <summary>What the shell touched last, for the hardest moment's line.</summary>
        sealed class Touch : MonoBehaviour
        {
            public string what = ""; public float at = -9f, into;
            void OnCollisionEnter(Collision c) => Take(c);
            void OnCollisionStay(Collision c) { if (Time.fixedTime - at > 0.1f) Take(c); }
            void Take(Collision c) { what = c.collider != null ? c.collider.name : "?"; at = Time.fixedTime; into = c.contactCount > 0 ? Mathf.Abs(Vector3.Dot(c.relativeVelocity, c.GetContact(0).normal)) : 0f; }
        }
        Rec rec, lastRec;

        void FixedUpdate()
        {
            var k = rec;
            if (k == null || k.rb == null) return;
            float dt = Time.fixedDeltaTime;
            Vector3 v = k.rb.linearVelocity, p = k.rb.position;
            if (!k.started) { k.started = true; k.v0 = v; k.p1 = p; return; }
            k.t += dt;
            var r = k.twin ? default : WaterBodies.LastFor(k.car);   // (with the force off its last reading is an old one)
            bool wet = Mathf.Max(r.wheelDepth, r.bodyDepth) > 0.02f;
            float lowest = float.PositiveInfinity; int down = 0;
            for (int i = 0; i < 4; i++)
            {
                var hub = k.car.wheelHubs != null && i < k.car.wheelHubs.Length ? k.car.wheelHubs[i] : null;
                if (hub != null) lowest = Mathf.Min(lowest, hub.position.y - k.car.WheelRadiusOf(i));
                if (k.car.wheelContacts[i].grounded) down++;
            }
            bool overSea = WaterBodies.SurfaceAt(p, out float sea), bedUnder = Ground(p.x, p.y + 1.5f, p.z, 30f, out float bed) && overSea && bed < sea - 0.02f;
            if (k.twin) wet = overSea && sea - lowest > 0.02f;   // (the water's force is off: by where the wheels are, not by what the water did)
            if (wet && k.firstWet < 0f) k.firstWet = k.t;
            if (wet) k.wetFor += dt;
            k.maxWheel = Mathf.Max(k.maxWheel, r.wheelDepth); k.maxBody = Mathf.Max(k.maxBody, r.bodyDepth);
            float wg = r.dragN / (k.mass * 9.81f);
            k.peakWaterG = Mathf.Max(k.peakWaterG, wg);
            bool jump = (p - k.p1).magnitude > 8f;
            if (jump) k.jumps++;
            float g = (v - k.v0).magnitude / dt / 9.81f;
            // (water3-1222) only until it is put back on the road: ford80 read 174 deg/s and 52.8 g from the wall the test's own
            // full throttle found 4 s after the car had left the water
            if (!jump && k.jumps == 0 && k.firstWet >= 0f) {
                if (g > k.peakWetG)
                {
                    var touch = k.car.GetComponent<Touch>(); bool hull = touch != null && Time.fixedTime - touch.at < 0.05f;
                    k.hard = $"{g:0.0} g at {k.t:0.00} s: vertical speed {k.v0.y:+0.0;-0.0} to {v.y:+0.0;-0.0} m/s, forward {new Vector2(k.v0.x, k.v0.z).magnitude * 3.6f:0} to {new Vector2(v.x, v.z).magnitude * 3.6f:0} km/h, {down} wheels on the ground, " +
                             (hull ? $"the shell on '{touch.what}' at {touch.into:0.0} m/s" : "the shell on nothing") + $", the ground there {(overSea ? (bed - sea).ToString("+0.00;-0.00") + " m against the water" : "without water")}, the water's own force {wg:0.00} g";
                }
                k.peakWetG = Mathf.Max(k.peakWetG, g); k.peakYaw = Mathf.Max(k.peakYaw, Mathf.Abs(k.rb.angularVelocity.y) * Mathf.Rad2Deg); k.peakUp = Mathf.Max(k.peakUp, v.y); }
            if (k.jumps == 0) k.minUp = Mathf.Min(k.minUp, k.car.transform.up.y);
            if (k.firstWet >= 0f && k.jumps == 0 && overSea)
            {
                k.topOverWater = Mathf.Max(k.topOverWater, p.y - sea);
                if (bedUnder && down == 0) k.flewOverWater = Mathf.Max(k.flewOverWater, lowest - sea);
                else if (!bedUnder && down > 0) k.climbed = Mathf.Max(k.climbed, p.y - sea);
            }
            if (float.IsNaN(p.x + p.y + p.z) || float.IsInfinity(p.x + p.y + p.z)) k.finite = false;
            if (k.jumps == 0 && k.firstWet >= 0f) k.lowestV = Mathf.Min(k.lowestV, v.magnitude);
            if (k.t >= k.next)
            {
                k.next += 0.5f;
                k.lines.AppendLine($"      {k.t:0.0} s  {v.magnitude * 3.6f,5:0} km/h  wheels {r.wheelDepth:0.00} body {r.bodyDepth:0.00} m under  water {wg:0.00} g  lift {r.liftN / (k.mass * 9.81f):0.00}  up {v.y:+0.0;-0.0} m/s  yaw {k.rb.angularVelocity.y * Mathf.Rad2Deg:0} deg/s  tilt {k.car.transform.up.y:0.00}{(k.jumps > 0 ? "  (back on the road)" : "")}");
            }
            k.v0 = v; k.p1 = p;
        }

        /// <summary>A ledger that acts, as an arcade race with FULL damage arms it (ArcadeDamage.Arm), so the flooding rule runs.</summary>
        static void ArmLedger(CarController car)
        {
            var resp = car.GetComponent<CollisionResponder>();
            if (resp == null || resp.Damage != null && resp.Damage.Acts) return;
            resp.Damage = new DamageLedger(car, resp, false, 1221) { LiveFx = true };
        }

        /// <summary>At the end of a drive with no rescue: is the car at rest, or still bobbing, sliding, climbing?</summary>
        static bool Settled(Rec k, out string how)
        {
            Vector3 v = k.rb.linearVelocity; float yaw = k.rb.angularVelocity.magnitude * Mathf.Rad2Deg;
            float deep = WaterBodies.DepthAt(k.rb.position);
            how = $"{v.magnitude * 3.6f:0.0} km/h, up {v.y:+0.0;-0.0} m/s, turning {yaw:0} deg/s, its middle {deep:0.0} m under";
            return v.magnitude < 2.5f && Mathf.Abs(v.y) < 0.6f && yaw < 40f;
        }

        static DamageLedger LedgerOf(CarController car)
        {
            var resp = car != null ? car.GetComponent<CollisionResponder>() : null;
            return resp != null ? resp.Damage : null;
        }

        static int CountWater(DamageLedger L)
        {
            if (L == null) return 0;
            int n = 0; foreach (var i in L.incidents) if (i.kind == DamageModel.KWater) n++;
            return n;
        }

        /// <summary><paramref name="incidents"/>: water incidents this drive must add (-1: at most one, it depends how deep).</summary>
        IEnumerator Drive(CarController car, string id, string what, Vector3 at, Vector3 dir, float v, float throttle, bool brake, float seconds, float needDepth, int incidents, bool pictures, bool stays = false, bool twin = false)
        {
            // twin: the same line and speed with the water's force off (WaterBodies.PhysicsOn, a field: no saved row is touched)
            bool forceWas = WaterBodies.PhysicsOn; if (twin) WaterBodies.PhysicsOn = false;
            if (!car.TryGetComponent<Touch>(out _)) car.gameObject.AddComponent<Touch>();
            var input = car.GetComponent<PlayerCarInput>();
            var stuck = car.GetComponent<StuckRecovery>();
            if (input != null) input.enabled = false;    // no hands on the pad: the pedals below
            // a race puts the car back on the road once it is half a metre under; a career leaves it there for the tow truck
            // (CareerDrive.Strict): "stays" is the career's water, all of it
            bool rescue = stuck == null || stuck.enabled;
            if (stuck != null && stays) stuck.enabled = false;
            Ground(at.x, at.y + 3f, at.z, 10f, out float gy);
            var pos = new Vector3(at.x, gy + 0.45f, at.z);
            Vector3 up = Vector3.up;
            if (Ground(at.x + dir.x * 2f, at.y + 4f, at.z + dir.z * 2f, 12f, out float gy2)) up = Vector3.Cross(new Vector3(dir.x * 2f, gy2 - gy, dir.z * 2f), Vector3.Cross(Vector3.up, dir)).normalized;
            if (up.y < 0f) up = -up;
            var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(dir, up), up);
            var temp = car.GetComponent<EngineTemp>();
            int before = CountWater(LedgerOf(car));
            car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = false;
            car.TeleportTo(pos, rot);
            for (int i = 0; i < 20; i++) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }   // it settles on its springs
            car.TeleportTo(car.Body.position, rot);
            car.Body.linearVelocity = (rot * Vector3.forward) * v; car.Body.angularVelocity = Vector3.zero;
            Vector3 from = car.Body.position;
            var k = new Rec { car = car, rb = car.Body, mass = car.Body.mass, twin = twin };
            rec = k; lastRec = k;
            string prompt = null; bool shotWet = false, shotIn = false;
            float t = 0f; int respawnAt = -1;
            while (t < seconds)
            {
                car.throttleInput = throttle; car.brakeInput = brake ? 1f : 0f; car.steerInput = 0f; car.handbrakeInput = brake;
                yield return null;
                t += Time.deltaTime;
                if (stuck != null && !string.IsNullOrEmpty(stuck.Prompt)) prompt = stuck.Prompt;
                if (pictures && !shotWet && k.firstWet >= 0f && k.t - k.firstWet > 0.16f) { shotWet = true; Png("play_" + id + "_1_in"); }
                if (pictures && !shotIn && k.firstWet >= 0f && k.t - k.firstWet > 0.7f && k.jumps == 0) { shotIn = true; Png("play_" + id + "_2_after"); }
                if (k.jumps > 0 && respawnAt < 0) { respawnAt = Mathf.RoundToInt(t * 10f); if (t > 1f) break; }
            }
            rec = null;
            // a car that was put back: the lens has a second to follow it there (the first run's picture was the lens on its way)
            if (k.jumps > 0) for (float w = 0f; w < 1.2f; w += Time.deltaTime) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
            var lens = Camera.main;
            if (k.jumps > 0 && lens != null) Check(Vector3.Distance(lens.transform.position, car.Body.position) < 15f, id + $": the camera is with the car after it is put back ({Vector3.Distance(lens.transform.position, car.Body.position):0.0} m)");
            if (pictures) Png("play_" + id + "_3_end");
            var L = LedgerOf(car);
            int added = CountWater(L) - before;
            Vector3 end = car.Body.position;
            Note($"{what}");
            Log.Append(k.lines);
            Note($"  the hardest moment: {k.hard}");
            Note($"  height: {k.flewOverWater:0.00} m of air under the wheels over water at most; on the sand it drove up to {k.climbed:0.0} m over the water");
            Note($"  = in the water {k.wetFor:0.0} s (first at {k.firstWet:0.0} s), wheels {k.maxWheel:0.00} m, body {k.maxBody:0.00} m under; water's own force at most {k.peakWaterG:0.00} g, " +
                                $"everything together {k.peakWetG:0.0} g; turned at most {k.peakYaw:0} deg/s; rose at most {k.peakUp:0.0} m/s, never more than {k.topOverWater:0.0} m over the water; tilt {k.minUp:0.00}; " +
                                $"moved {Vector3.Distance(new Vector3(end.x, 0, end.z), new Vector3(from.x, 0, from.z)):0} m; put back on the road {k.jumps}; prompt '{prompt?.Replace('\n', ' ')}'; " +
                                $"water incidents +{added}{(L != null ? "" : " (no ledger)")}; engine {(temp != null && temp.Seized ? "SEIZED" : "runs")}");
            if (twin)
            {
                WaterBodies.PhysicsOn = forceWas;
                Check(k.finite, id + ": every position finite");
                if (stuck != null) stuck.enabled = rescue;
                if (temp != null && temp.Seized) temp.StartCold(20f);
                if (input != null) input.enabled = true;
                yield break;
            }
            Check(Mathf.Max(k.maxWheel, k.maxBody) >= needDepth, id + $": the car really was in the water (needs {needDepth:0.00} m, had {Mathf.Max(k.maxWheel, k.maxBody):0.00})");
            Check(k.finite, id + ": every position finite");
            Check(k.peakWaterG <= 3.0f, id + $": under 3 g from the water alone ({k.peakWaterG:0.00})");
            // (water4-1223) a launch is air under every wheel over water; the height it stands at after driving up the beach is not
            Check(k.flewOverWater < 0.6f && k.peakUp < 5f, id + $": no launch (up {k.peakUp:0.0} m/s, {k.flewOverWater:0.00} m of air under the wheels over water)");
            Check(k.peakYaw < 140f, id + $": no spin ({k.peakYaw:0} deg/s)");
            if (incidents >= 0 && L != null) Check(added == incidents, id + $": the engine floods {(incidents == 1 ? "once" : "no second time")} (+{added})");
            var spl = car.GetComponent<WaterSplash>();
            Note($"  {id}: water thrown so far: {(spl != null ? spl.Bursts + " bursts, " + spl.Thrown + " sheets and patches of foam" : "NONE")}");
            if (stays)
            {
                bool still = Settled(k, out string how);
                // (the current may carry it off: that is what running water does; it must not be tumbling)
                if (id == "current") Check(car.transform.up.y > 0.5f, id + ": the river does not roll it over (" + how + $"; tilt {car.transform.up.y:0.00})");
                else Check(still, id + ": it settles in the water (" + how + ")");
                Check(car.transform.up.y > 0.5f || id == "current", id + $": it sinks on its wheels, not on its roof (tilt {car.transform.up.y:0.00})");
            }
            if (stuck != null) stuck.enabled = rescue;
            // the next drive starts with a running engine and the car on the road
            if (temp != null && temp.Seized) temp.StartCold(20f);
            if (input != null) input.enabled = true;
        }

        // ------------------------------------------------------------------ a rival, and a traffic car
        IEnumerator Rival(List<CarController> ais, Spot lake, TrackPath path)
        {
            CarController ai = null;
            foreach (var c in ais) if (c != null && !c.GetComponent<AIDriver>().Retired) { ai = c; break; }
            if (ai == null) { Check(false, "a rival still in the race"); yield break; }
            var drv = ai.GetComponent<AIDriver>();
            Ground(lake.at.x, lake.at.y + 3f, lake.at.z, 10f, out float gy);
            var rot = Quaternion.LookRotation(lake.dir, Vector3.up);
            ai.TeleportTo(new Vector3(lake.at.x, gy + 0.5f, lake.at.z), rot);
            ai.Body.linearVelocity = lake.dir * (90f / 3.6f);
            var k = new Rec { car = ai, rb = ai.Body, mass = ai.Body.mass };
            rec = k;
            float t = 0f, back = -1f, wetEnd = -1f; Vector3 backAt = default; float drove = 0f; bool shot = false;
            while (t < 24f)
            {
                yield return null; t += Time.deltaTime;
                if (!shot && k.firstWet >= 0f && k.t - k.firstWet > 1.5f) { shot = true; }
                if (back < 0f && k.jumps > 0) { back = t; wetEnd = k.t; backAt = ai.Body.position; rec = null; }
                if (back >= 0f)
                {
                    drove = Vector3.Distance(ai.Body.position, backAt);
                    if (drove > 60f) break;
                }
            }
            rec = null;
            Note($"RIVAL ({ai.name}) into the lake at 90 km/h, its own driver at the wheel");
            Log.Append(k.lines);
            Note($"  = wheels {k.maxWheel:0.00} m, body {k.maxBody:0.00} m under, water at most {k.peakWaterG:0.00} g, all {k.peakWetG:0.0} g, turned at most {k.peakYaw:0} deg/s, up {k.peakUp:0.0} m/s; " +
                                (back >= 0f ? $"back on the road after {back:0.0} s ({drv.LastRecoveryWhy}), then drove {drove:0} m" : "NEVER BACK ON THE ROAD") + $"; retired {drv.Retired}");
            Check(k.maxBody > 0.4f, "rival: it really was in the lake");
            Check(k.finite && k.peakUp < 5f && k.peakWaterG <= 3f && k.topOverWater < 1.3f, "rival: no launch, no explosion, under 3 g from the water");
            Check(back >= 0f || drv.Retired, "rival: it does not stay in the lake as an obstacle");
            if (!drv.Retired) Check(drove > 40f, $"rival: it races on after ({drove:0} m)");
        }

        IEnumerator KnockedTraffic(TrafficSystem ts, Spot lake, TrackPath path)
        {
            // a pool car stood as a wreck (what a hard knock makes of one), then sent down the same run
            var had = new HashSet<Rigidbody>(ts.Obstacles);
            int near = path.NearestIndex(lake.at, -1);
            float perM = path.TotalLength / Mathf.Max(1, path.Count - 1);
            if (!ts.StageWreck(near * perM, 0f)) { Note("traffic: no free pool car to knock into the lake (not tested)"); yield break; }
            yield return new WaitForFixedUpdate(); yield return null;
            Rigidbody rb = null; foreach (var o in ts.Obstacles) if (o != null && !had.Contains(o)) rb = o;
            if (rb == null) { Note("traffic: the staged wreck did not appear (not tested)"); yield break; }
            Ground(lake.at.x, lake.at.y + 3f, lake.at.z, 10f, out float gy);
            rb.position = new Vector3(lake.at.x, gy + 0.4f, lake.at.z); rb.rotation = Quaternion.LookRotation(lake.dir, Vector3.up);
            rb.transform.SetPositionAndRotation(rb.position, rb.rotation);
            rb.linearVelocity = lake.dir * 18f; rb.angularVelocity = Vector3.zero;
            float t = 0f, deepest = 0f, peakG = 0f, up = 0f, yaw = 0f; bool finite = true, wet = false; Vector3 pv = rb.linearVelocity;
            var lines = new StringBuilder(); float next = 0f;
            while (t < 7f)
            {
                yield return new WaitForFixedUpdate(); t += Time.fixedDeltaTime;
                Vector3 p = rb.position, v = rb.linearVelocity;
                float d = WaterBodies.DepthAt(p);
                if (d > 0.05f) wet = true;
                deepest = Mathf.Max(deepest, d);
                if (wet) { peakG = Mathf.Max(peakG, (v - pv).magnitude / Time.fixedDeltaTime / 9.81f); up = Mathf.Max(up, v.y); yaw = Mathf.Max(yaw, Mathf.Abs(rb.angularVelocity.y) * Mathf.Rad2Deg); }
                if (float.IsNaN(p.x + p.y + p.z)) finite = false;
                pv = v;
                if (t >= next) { next += 0.5f; lines.AppendLine($"      {t:0.0} s  {v.magnitude * 3.6f,5:0} km/h  {d:0.00} m under  up {v.y:+0.0;-0.0} m/s  yaw {rb.angularVelocity.y * Mathf.Rad2Deg:0} deg/s"); }
            }
            Note("TRAFFIC CAR knocked into the lake at 65 km/h");
            Log.Append(lines);
            Note($"  = {deepest:0.00} m under, all together {peakG:0.0} g, up {up:0.0} m/s, turned {yaw:0} deg/s");
            Check(deepest > 0.4f, "traffic: it really was in the lake");
            Check(finite && up < 5f, "traffic: no launch, no explosion");
        }

        // ------------------------------------------------------------------ standing at the water, for a picture
        /// <summary>(PerfTour.Stage's &amp;spot=) Stand the car on the ocean beach: "beach8" = 8 m inland of the waterline, driving
        /// east along it; "sea24" = 24 m inland, turned to the sea. A place a player can drive to; the chase camera and
        /// the driver's seat follow the car there as they always do.</summary>
        public static bool StandOnBeach(string spot, CarController car, TrackPath path, out string where)
        {
            where = "";
            bool face = spot.StartsWith("sea");
            if (!float.TryParse(spot.Substring(face ? 3 : 5), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float inland)) return false;
            var sea = GameObject.Find("Sea")?.GetComponent<Renderer>();
            if (sea == null || path == null || car == null) return false;
            float seaY = sea.bounds.center.y;
            foreach (float share in new[] { 0.34f, 0.62f, 0.5f })
            {
                Vector3 p = path.GetPoint(Mathf.RoundToInt(path.Count * share));
                for (float m = 60f; m < 640f; m += 0.5f)
                {
                    Vector3 q = p + Vector3.back * m;
                    if (!Ground(q.x, seaY + 60f, q.z, 120f, out float gy) || gy > seaY + 0.02f) continue;
                    Vector3 on = p + Vector3.back * (m - inland);
                    if (!Ground(on.x, seaY + 60f, on.z, 120f, out float y)) break;
                    on.y = y;
                    Stand(car, on, face ? (Vector3.back + Vector3.right * 0.8f).normalized : Quaternion.Euler(0f, 6f, 0f) * Vector3.right);
                    where = $"{inland:0} m up the beach from the waterline ({m:0} m south of the road), {y - seaY:0.0} m over the sea, {(face ? "turned to the sea" : "facing east along it")}";
                    return true;
                }
            }
            return false;
        }

        /// <summary>The beach's picture, judged on the picture (ShoreCheck): white on dry sand, the white line's longest straight
        /// piece, the waterline's sharpest corner. The picture is the game's own camera's, as it stands now.</summary>
        public static string ShoreLook(byte[] png, CarController car)
        {
            var cam = Camera.main; var sea = GameObject.Find("Sea")?.GetComponent<Renderer>();
            if (cam == null || sea == null || png == null) return "FAIL shore: no camera, no sea or no picture";
            float shore = 0f;
            foreach (var r in FindObjectsByType<MeshRenderer>()) { var m = r.sharedMaterial; if (m != null && m.HasProperty("_Shore")) shore = Mathf.Max(shore, m.GetFloat("_Shore")); }
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false); tex.LoadImage(png);
            int w = tex.width, h = tex.height; var px = tex.GetPixels32(); Destroy(tex);
            Matrix4x4 vp = cam.projectionMatrix * cam.worldToCameraMatrix;
            // the car stands in the picture: its box, and its shadow beside it
            float x0 = 2f, x1 = -1f, y0 = 2f, y1 = -1f;
            foreach (var r in car.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer) continue;
                Bounds b = r.bounds; if (b.size.magnitude > 9f) continue;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 q = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, ((i & 4) >> 1) - 1));
                    Vector3 v = cam.WorldToViewportPoint(q); if (v.z < 0.1f) continue;
                    x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                }
            }
            float seaY = sea.bounds.center.y;
            var s = ShoreCheck.Look(px, w, h, vp, cam.transform.position, seaY, shore > 1.5f, Shader.GetGlobalVector("_Time").y,
                (x, z) => Ground(x, seaY + 12f, z, 24f, out float y) ? y : float.NaN, v => v.x > x0 - 0.02f && v.x < x1 + 0.02f && v.y > y0 - 0.02f && v.y < y1 + 0.02f);
            return $"shore {shore:0}: {(s.DryOk ? "ok   " : "FAIL ")}{s.Dry()} | {(s.LineOk ? "ok   " : "FAIL ")}{s.Line()} | {(s.CornerOk ? "ok   " : "FAIL ")}{s.Corner()}";
        }

        /// <summary>(PerfTour's &amp;spot=creek in the city) Stand the car on the bank of the nearest creek within 260 m, looking
        /// down it.</summary>
        public static bool StandAtCreek(City.CityMap map, CarController car, out string where)
        {
            where = "";
            if (map == null || car == null) return false;
            var me = new Vector2(car.transform.position.x, car.transform.position.z);
            City.CityMap.Water w = null; int at = -1; float best = 260f;
            foreach (var c in map.waters)
            {
                if (c.lake || c.ravine || c.pts == null || c.pts.Length < 4) continue;
                for (int i = 1; i + 1 < c.pts.Length; i++) { float d = Vector2.Distance(c.pts[i], me); if (d < best) { best = d; w = c; at = i; } }
            }
            if (w == null) return false;
            Vector2 a = w.pts[at], down = (w.pts[at + 1] - w.pts[at - 1]).normalized, side = new Vector2(down.y, -down.x);
            if (Vector2.Dot(side, me - a) < 0f) side = -side;
            Vector2 b = a + side * (w.width * 0.5f + 7.5f);
            if (!Ground(b.x, car.transform.position.y + 60f, b.y, 160f, out float y)) return false;
            Stand(car, new Vector3(b.x, y, b.y), new Vector3(down.x - side.x * 0.45f, 0f, down.y - side.y * 0.45f).normalized);
            where = $"the bank of '{w.name}' at ({a.x:0}, {a.y:0}), {w.width:0.0} m wide";
            return true;
        }

        static void Stand(CarController car, Vector3 on, Vector3 fwd)
        {
            Vector3 up = Vector3.up, r = Vector3.Cross(Vector3.up, fwd);
            if (Ground(on.x + fwd.x * 1.4f, on.y + 3f, on.z + fwd.z * 1.4f, 8f, out float f) && Ground(on.x - fwd.x * 1.4f, on.y + 3f, on.z - fwd.z * 1.4f, 8f, out float b) &&
                Ground(on.x + r.x * 0.8f, on.y + 3f, on.z + r.z * 0.8f, 8f, out float rr) && Ground(on.x - r.x * 0.8f, on.y + 3f, on.z - r.z * 0.8f, 8f, out float l))
            {
                up = Vector3.Cross(fwd * 2.8f + Vector3.up * (f - b), r * 1.6f + Vector3.up * (rr - l)).normalized;
                if (up.y < 0f) up = -up;
            }
            car.TeleportTo(on + up * 0.45f, Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, up), up));
        }

        // ------------------------------------------------------------------ frames in a row
        /// <summary>
        /// (seaspeed-1223) A moving thing is judged moving: the player's car stands at the water, brake on, and the game's own camera
        /// takes <paramref name="frames"/> pictures 0.1 s apart from the chase view ("chase"), from the seat ("cockpit") and, for
        /// the way the waves run, from 12 m over the car ("high": a tool's view, no player's).
        /// place: "x/z/heading", "beach8" or "sea24" (StandOnBeach), "river" (the bank at the Rocky Broad's strongest boulder), "creek".
        /// count: "12", "10x27" (27 thirtieths of a second apart instead of 3), "12p" (the old sand and the new one at the same moment).
        /// others: the same again with the water drawn by other shaders (old ones held against it), or "sand": with the wash on the
        /// shore behind the island as it was. His saved view is not touched.
        /// </summary>
        public static IEnumerator Row(string tag, string place, string count, string[] views, string[] others)
        {
            bool pair = count.EndsWith("p"); var cf = count.TrimEnd('p').Split('x'); int frames = int.Parse(cf[0]), apart = cf.Length > 1 ? int.Parse(cf[1]) : 3;
            int calmId = Shader.PropertyToID("_PSXShoreCalm"); bool oldSand = false; foreach (var o in others) if (o.Trim() == "sand") oldSand = true;
            float t = 0f, keep = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 30f;
            while (!DriveSession.Live && t < 25f) { t += Time.deltaTime; yield return null; }
            var car = Player();
            Check(car != null, tag + ": a player car"); if (car == null) yield break;
            IEnumerator Wait(float s) { for (float w = 0f; w < s; w += Time.deltaTime) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = true; yield return null; } }
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.enabled = false;
            if (car.TryGetComponent<StuckRecovery>(out var stuck)) stuck.enabled = false;
            car.allowReverse = false;
            string where = ""; bool stands = false;
            if (place.Contains("/"))
            {
                var f = place.Split('/'); float G(int i) => float.Parse(f[i], System.Globalization.CultureInfo.InvariantCulture);
                stands = Ground(G(0), 80f, G(1), 160f, out float gy);
                if (stands) { Stand(car, new Vector3(G(0), gy, G(1)), new Vector3(Mathf.Sin(G(2) * Mathf.Deg2Rad), 0f, Mathf.Cos(G(2) * Mathf.Deg2Rad))); where = $"({G(0):0}, {gy:0.0}, {G(1):0}), heading {G(2):0}"; }
            }
            else if (place == "river") { for (var w = Wait(1f); w.MoveNext();) yield return null; stands = StandAtRiver(car, out where); }
            else if (place == "creek")
            {
                var world = FindAnyObjectByType<City.CityWorld>();
                for (float r0 = Time.realtimeSinceStartup; world != null && world.Map == null && Time.realtimeSinceStartup - r0 < 60f;) yield return null;
                if (world != null && world.Map != null)
                {
                    // the nearest creek to where the drive starts, however far: over there first, so that its tiles come in
                    var me = new Vector2(car.transform.position.x, car.transform.position.z); float best = 1e9f; var to = Vector2.zero;
                    foreach (var c in world.Map.waters) if (!c.lake && !c.ravine && c.pts != null && c.pts.Length > 3 && c.width >= 5f) foreach (var p in c.pts) { float d = Vector2.Distance(p, me); if (d < best) { best = d; to = p; } }
                    var up = new Vector3(to.x, 0f, to.y);
                    world.EnsureRing(up, 1);
                    for (float r0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - r0 < 60f;)
                    {
                        if (Ground(to.x, 400f, to.y, 500f, out float gy)) up.y = gy;
                        car.TeleportTo(up + Vector3.up * 6f, Quaternion.identity); car.Body.linearVelocity = Vector3.zero;
                        yield return null;
                        if (Time.realtimeSinceStartup - r0 > 12f && world.LiveTiles >= 9 && world.TreesPending == 0 && !world.TreeJobOpen) break;
                    }
                    stands = StandAtCreek(world.Map, car, out where);
                }
                else where = "no city here";
            }
            else stands = StandOnBeach(place, car, FindAnyObjectByType<TrackPath>(), out where);
            Check(stands, $"{tag}: the car stands at {place} - {where}"); if (!stands) yield break;
            var was = ChaseCamera.Current;
            var own = Shader.Find(WaterLook.ShaderName);
            for (var w = Wait(3f); w.MoveNext();) yield return null;
            var mats = new List<Material>();
            foreach (var r in FindObjectsByType<MeshRenderer>()) if (r.sharedMaterial != null && r.sharedMaterial.shader == own && !mats.Contains(r.sharedMaterial)) mats.Add(r.sharedMaterial);
            Note($"{tag}: {mats.Count} water materials; wind on it {Shader.GetGlobalVector("_PSXWaterWind"):0.00}; car up {car.transform.up.y:0.00}, wheels {WaterBodies.DepthAt(car.Body.position):0.00} m under");
            var all = new List<Shader>(); foreach (var o in others) if (o.Trim() != "" && o.Trim() != "sand") all.Add(Shader.Find(o.Trim())); all.Add(own);
            Png(""); yield return null;   // (the scene is looked over at its first picture)
            var calm = Shader.GetGlobalVector(calmId); if (oldSand && !pair) all.Insert(0, own);
            int strips = 0; foreach (var r in FindObjectsByType<MeshRenderer>()) if (r.name.StartsWith("SeaSurf")) strips++;
            if (oldSand) Check(calm.w > 0.5f == strips >= 3, $"{tag}: {strips} surf strips here, the calm shore behind them {(calm.w > 0.5f ? $"known (z = {calm.x:0.000} x {calm.y:+0;-0})" : "not known")}");
            for (int a = 0; a < all.Count; a++)
            {
                var shader = all[a]; bool sand = oldSand && !pair && a == 0;
                Shader.SetGlobalVector(calmId, sand ? Vector4.zero : calm);
                if (shader == null) { Check(false, "a shader is missing: " + string.Join(", ", others)); continue; }
                string say = sand ? "sandold" : shader == own ? "now" : shader.name.Substring(shader.name.IndexOf("Water") + 5).ToLowerInvariant();
                foreach (var m in mats) { int q = m.renderQueue; m.shader = shader; m.renderQueue = q; }
                foreach (var view in views)
                {
                    bool high = view == "high"; var rig = FindAnyObjectByType<ChaseCamera>(); var lens = Camera.main;
                    ChaseCamera.PreviewView(view == "cockpit" ? ChaseCamera.View.Cockpit : ChaseCamera.View.Chase);
                    for (var w = Wait(1.5f); w.MoveNext();) yield return null;
                    if (high && rig != null && lens != null)
                    {
                        rig.enabled = false; var fwd = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized;
                        lens.transform.SetPositionAndRotation(car.Body.position - fwd * 10f + Vector3.up * 12f, Quaternion.LookRotation(fwd) * Quaternion.Euler(14f, 0f, 0f));
                    }
                    // (in batch mode no camera draws by itself: what the picture carries over from frame to frame settles first)
                    for (int k = 0; k < 4; k++) { Png(""); for (var w = Wait(0.09f); w.MoveNext();) yield return null; }
                    for (int k = 0; k < frames; k++)
                    {
                        if (pair && oldSand) { Shader.SetGlobalVector(calmId, Vector4.zero); Png($"row_{tag}_sandold_{view}_{k:00}"); Shader.SetGlobalVector(calmId, calm); }
                        Png($"row_{tag}_{say}_{view}_{k:00}");
                        for (int f = 0; f < apart; f++) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; yield return null; }
                    }
                    if (high && rig != null) rig.enabled = true;
                }
                Note($"{tag} {say}: {frames} frames, {apart / 30f:0.0} s apart, {string.Join(" and ", views)}; car at {car.Body.position:0.0}");
            }
            ChaseCamera.PreviewView(was);
            Time.captureDeltaTime = keep;
        }

        /// <summary>The player's car on the bank beside the river's strongest boulder that has a bank to stand on, looking up along the water.</summary>
        static bool StandAtRiver(CarController car, out string where)
        {
            if (StageWater.Breaks.Count == 0) StageWater.DrawRiver(true);   // (the first picture would: none is drawn yet)
            where = $"no bank to stand on ({StageWater.Breaks.Count} boulders with white water)";
            float best = 0f; Vector3 on = default, way = default;
            foreach (var b in StageWater.Breaks)
            {
                if (b.w <= best || !WaterBodies.SurfaceAt(b, out float wy, out Vector2 flow) || flow.sqrMagnitude < 0.04f) continue;
                Vector3 down = new Vector3(flow.x, 0f, flow.y).normalized, side = Vector3.Cross(Vector3.up, down);
                foreach (float s in new[] { 1f, -1f })
                    for (float m = 3f; m < 30f; m += 1f)
                    {
                        Vector3 q = (Vector3)b + side * (s * m) + down * 4f;
                        if (!Ground(q.x, wy + 6f, q.z, 9f, out float gy) || gy < wy + 0.35f) continue;
                        // the first dry metre: two metres further there must be room for a car, level enough to stand
                        Vector3 c = q + side * (s * 2.2f);
                        if (gy < wy + 2.5f && Ground(c.x, wy + 8f, c.z, 11f, out float cy) && cy < wy + 3.5f && Mathf.Abs(cy - gy) < 1f && !Solid(new Vector3(c.x, cy, c.z), down, 2.6f))
                        { best = b.w; on = new Vector3(c.x, cy, c.z); way = (-down - side * (s * 0.5f)).normalized; where = $"the bank at ({c.x:0}, {c.z:0}), {cy - wy:0.0} m over the river, which runs {flow.magnitude * Mph:0.0} mph here"; }
                        break;
                    }
            }
            if (best <= 0f) return false;
            Stand(car, on, way);
            return true;
        }
        const float Mph = 2.23694f;

        // ------------------------------------------------------------------ what the player sees
        static void Png(string name)
        {
            if (Picture == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var cam = Camera.main;
            if (cam == null) return;
            const int w = 1920, h = 1080;
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            var keep = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = keep;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            var png = tex.EncodeToPNG();
            Destroy(tex); rt.Release(); Destroy(rt);
            if (name != "") Picture(name, png);
        }
    }
}
