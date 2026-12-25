using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE ROAD STOPS A RIVAL (airace2, 2026-12-25). The owner's log of 12-24, University City Circuit, every course tile
    /// standing: a Viper at 88 mph and a Charger at 82 mph "into Roads", both within 5 m of a 256 m tile border. Every hit of
    /// 5 m/s and more on the road, the ground or a curb is written down with all it takes to find the face: contact points and
    /// normals, which part of the car, the triangle that was hit, the road's height every half metre along the car's way, the
    /// tiles that stand under and ahead of it, the border's distance, on or off the course's tiles - and the car's speed one
    /// step and 0.2 s later (PHYSICS: a hit may be COUNTED without having slowed the car at all).
    /// </summary>
    internal class RoadHits
    {
        const float LeastMps = 5f; const int MaxLines = 60;
        readonly Dictionary<CarController, Queue<Vector3>> vel = new Dictionary<CarController, Queue<Vector3>>();
        readonly HashSet<long> course = new HashSet<long>();
        readonly Dictionary<string, int> what = new Dictionary<string, int>();
        readonly Dictionary<CarController, float> last = new Dictionary<CarController, float>();
        class After { public CarController c; public int n, steps; public float v0, v1; public bool first; }
        readonly List<After> after = new List<After>();
        TrackPath path; float t0; int lines, nearBorder, offCourse, all, slowed, counted;

        public void Begin(TrackPath p, float start)
        {
            path = p; t0 = start; End(); CollisionResponder.HitDetail += On;
            if (p == null || PSXRacing.City.CityWorld.Active == null) return;
            float T = PSXRacing.City.CityMeshes.TileSize;
            for (int i = 0; i < p.Count; i += 8)
            {
                var q = p.GetPoint(i); int x = Mathf.FloorToInt(q.x / T), z = Mathf.FloorToInt(q.z / T), r = PSXRacing.City.CityWorld.CourseAround;
                for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++) course.Add(Key(x + dx, z + dz));
            }
        }
        public void End() { CollisionResponder.HitDetail -= On; }
        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public void Step(IEnumerable<CarController> cars)
        {
            foreach (var c in cars)
            {
                if (c == null || c.Body == null) continue;
                if (!vel.TryGetValue(c, out var q)) vel[c] = q = new Queue<Vector3>();
                q.Enqueue(c.Body.linearVelocity); while (q.Count > 4) q.Dequeue();
            }
            for (int i = after.Count - 1; i >= 0; i--)
            {
                var a = after[i]; float v = a.c != null && a.c.Body != null ? a.c.Body.linearVelocity.magnitude : 0f;
                if (a.first) { a.first = false; a.v1 = v; }
                if (++a.steps * Time.fixedDeltaTime < 0.2f) continue;
                if (a.v0 - v > 3f) slowed++; else counted++;
                if (a.n <= MaxLines) RacePlayCheck.Note($"  road hit {a.n}, {(a.c != null ? a.c.name : "?")}: {a.v0 * 3.6f:0} km/h before, {a.v1 * 3.6f:0} one step after, {v * 3.6f:0} after 0.2 s, up.y {(a.c != null ? a.c.transform.up.y : 0f):0.00} -> {(a.v0 - v > 3f ? "the contact is REAL" : "COUNTED ONLY, the car was not slowed")}");
                after.RemoveAt(i);
            }
        }

        static bool IsGround(string s) => s.StartsWith("Road") || s.StartsWith("Ground") || s.StartsWith("Terrain") || s.Contains("Curb") || s.Contains("Kerb") || s.Contains("Walk") || s.Contains("Median") || s.Contains("Deck");

        void On(CollisionResponder who, Collision c, float speed, bool hard, Vector3 n)
        {
            if (speed < LeastMps || c.collider == null || c.rigidbody != null || !IsGround(c.collider.name)) return;
            string name = c.collider.name;
            var car = who.GetComponentInParent<CarController>(); if (car == null || car.Body == null) return;
            all++; what[name] = what.TryGetValue(name, out int k) ? k + 1 : 1;
            if (last.TryGetValue(car, out float l) && Time.time - l < 0.5f) return;   // one crash is one line
            last[car] = Time.time;
            Vector3 v = vel.TryGetValue(car, out var q) && q.Count > 0 ? q.Peek() : car.Body.linearVelocity, dir = v; dir.y = 0f; dir = dir.sqrMagnitude > 1f ? dir.normalized : car.transform.forward;
            Vector3 p = c.contactCount > 0 ? c.GetContact(0).point : car.transform.position;
            float T = PSXRacing.City.CityMeshes.TileSize; var w = PSXRacing.City.CityWorld.Active; bool city = w != null && w.Map != null;
            float bx = Mathf.Repeat(p.x, T), bz = Mathf.Repeat(p.z, T), border = Mathf.Min(Mathf.Min(bx, T - bx), Mathf.Min(bz, T - bz));
            bool on = course.Contains(Key(Mathf.FloorToInt(p.x / T), Mathf.FloorToInt(p.z / T)));
            if (city) { if (border < 10f) nearBorder++; if (!on) offCourse++; }
            after.Add(new After { c = car, n = ++lines, v0 = v.magnitude, first = true });
            if (lines > MaxLines) return;
            var sb = new StringBuilder($"  ROADHIT {lines} {car.name} {Time.time - t0:0.0} s: {speed * 3.6f:0} km/h square into {name} of {(c.collider.transform.parent != null ? c.collider.transform.parent.name : "-")} ({(hard ? "counted hard" : "glancing")}), contact x {p.x:0.00} y {p.y:0.00} z {p.z:0.00}; car {v.magnitude * 3.6f:0} km/h, heading {Mathf.Repeat(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 360f):0}, falling {-v.y:0.0} m/s, nose up {Mathf.Asin(Mathf.Clamp(car.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg:0.0} deg, up.y {car.transform.up.y:0.00}, a wheel on the ground {car.anyWheelGrounded}");
            if (path != null) { int i = path.NearestIndex(car.transform.position); Vector3 o = car.transform.position - path.GetPoint(i); sb.Append($", lap wp {i}, {Vector3.Dot(o, Vector3.Cross(Vector3.up, path.GetTangent(i)).normalized):+0.0;-0.0} m across"); }
            if (city)
            {
                sb.Append($"\n      tile {Mathf.FloorToInt(p.x / T)},{Mathf.FloorToInt(p.z / T)}, border {border:0.0} m away, {(on ? "ON" : "OFF")} the course's tiles; standing under the car and 20, 40, 80 m ahead:");
                foreach (float a in new[] { 0f, 20f, 40f, 80f }) { var s = car.transform.position + dir * a; sb.Append(w.TileLive(new Vector2(s.x, s.z)) ? " yes" : " NO"); }
            }
            for (int i = 0; i < Mathf.Min(4, c.contactCount); i++)
            {
                var ct = c.GetContact(i); Vector3 lp = car.transform.InverseTransformPoint(ct.point);
                sb.Append($"\n      contact {i}: normal ({ct.normal.x:0.00}, {ct.normal.y:0.00}, {ct.normal.z:0.00}), against its way {-Vector3.Dot(ct.normal, dir):0.00}, depth {-ct.separation:0.000}, push {ct.impulse.magnitude / Mathf.Max(car.Body.mass, 1f):0.0} m/s, on the car's {(ct.thisCollider != null ? ct.thisCollider.name : "?")} at right {lp.x:0.00} up {lp.y:0.00} ahead {lp.z:0.00}");
                var mc = c.collider as MeshCollider; if (mc == null || mc.sharedMesh == null || !mc.sharedMesh.isReadable) continue;
                foreach (var from in new[] { ct.point + ct.normal * 0.25f, ct.point - dir * 0.4f + Vector3.up * 0.02f })
                {
                    if (!mc.Raycast(new Ray(from, (ct.point - from).normalized), out var h, 1.2f)) continue;
                    var tri = mc.sharedMesh.triangles; var vs = mc.sharedMesh.vertices; int f = h.triangleIndex * 3; if (f < 0 || f + 2 >= tri.Length) continue;
                    var m = mc.transform; Vector3 A = m.TransformPoint(vs[tri[f]]), B = m.TransformPoint(vs[tri[f + 1]]), C = m.TransformPoint(vs[tri[f + 2]]);
                    sb.Append($"\n        face there (triangle {h.triangleIndex} of {c.collider.name}): ({A.x:0.00} {A.y:0.00} {A.z:0.00}) ({B.x:0.00} {B.y:0.00} {B.z:0.00}) ({C.x:0.00} {C.y:0.00} {C.z:0.00}) normal ({h.normal.x:0.00}, {h.normal.y:0.00}, {h.normal.z:0.00})");
                    break;
                }
            }
            sb.Append("\n      road height along its way against the contact, -4 to +4 m every 0.5 m:");
            for (float a = -4f; a <= 4.01f; a += 0.5f)
                sb.Append(Physics.Raycast(p + dir * a + Vector3.up * 1.5f, Vector3.down, out var h, 4f, 1 << 8, QueryTriggerInteraction.Ignore) ? $" {h.point.y - p.y:+0.000;-0.000}" : " none");
            RacePlayCheck.Note(sb.ToString());
        }

        public string Summary()
        {
            var sb = new StringBuilder($"ROAD HITS of {LeastMps:0} m/s and more: {all}");
            foreach (var kv in what) sb.Append($", {kv.Value} x {kv.Key}");
            sb.Append($"; crashes among them {lines}: slowed the car {slowed}, counted only {counted}");
            if (PSXRacing.City.CityWorld.Active != null) sb.Append($"; within 10 m of a tile border {nearBorder} (by chance about 15 in 100), off the course's tiles {offCourse}");
            return sb.ToString();
        }
    }
}
