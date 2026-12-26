using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>A car as the loose things meet it: its box, and where it is and moves this step.</summary>
    public sealed class KnockCar
    {
        public Rigidbody rb;
        public Transform tr;
        public BoxCollider box;
        /// <summary>Null for a car of the traffic.</summary>
        public CarController car;
        public CollisionResponder resp;
        public bool player;
        /// <summary>A car of the traffic in its lane: it may push what lies about, it knocks nothing down.</summary>
        public bool lane;
        public Vector3 half, centre;
        /// <summary>This step: the pose of the box's middle, its velocity over the ground.</summary>
        public Vector3 pos, vel, was;
        public Quaternion rot;
        public bool hasWas;

        /// <summary>
        /// The top of the body along its length (its own frame, from the box's middle), as heights a thing slides up: the nose, the
        /// hood, the windshield, the roof, the back glass, the trunk. The box is the whole car's, so its top is the roof.
        /// </summary>
        public float Top(float z, out float slope)
        {
            float l = half.z, belt = -half.y + 2f * half.y * 0.60f, nose = -half.y + 2f * half.y * 0.46f, roof = half.y;
            float a = z / l;
            if (a > 0.92f) { slope = 0f; return nose; }
            if (a > 0.36f) { slope = (nose - belt) / ((0.92f - 0.36f) * l); return Mathf.Lerp(belt, nose, (a - 0.36f) / 0.56f); }
            if (a > 0.04f) { slope = (belt - roof) / ((0.36f - 0.04f) * l); return Mathf.Lerp(roof, belt, (a - 0.04f) / 0.32f); }
            if (a > -0.42f) { slope = 0f; return roof; }
            if (a > -0.72f) { slope = (roof - belt) / (0.30f * l); return Mathf.Lerp(belt, roof, (a + 0.72f) / 0.30f); }
            slope = 0f; return belt;
        }
    }

    /// <summary>
    /// An empty body to draw a loose piece with, made while the place loads and used again and again: at the hit nothing is created,
    /// only filled in. Two sorts, because what casts the sun's shadow is settled once for a renderer: the signs' (no) and the kit's (yes).
    /// </summary>
    public sealed class KnockShell
    {
        public GameObject go;
        public Transform inner;
        public MeshFilter filter;
        public MeshRenderer view;
        /// <summary>The sign's own triangles (the kit's pieces draw the kit's mesh).</summary>
        public Mesh mesh;
        public bool kit;
    }

    /// <summary>
    /// A KNOCKED THING ON THE MOVE (knock-1226): a small rigid body of its own, not one of the engine's. It meets the ground (a ray or
    /// three a step), a wall or a rail in its way (one ray) and the cars' bodies, and nothing ever meets IT: a car cannot be thrown,
    /// stopped or turned over by something that is no collider, whatever order the engine takes a pair in.
    /// </summary>
    public sealed class KnockPiece
    {
        public KnockThing thing;
        public GameObject go;
        public Transform tr;
        public Mesh mesh;
        /// <summary>What it is drawn with, lent by <see cref="KnockWorld"/>'s pool.</summary>
        public KnockShell shell;
        public bool moving;
        public float mass, born, still, drag;
        public int voice;
        /// <summary>Its mass, shape and motion: the points it touches with (its own frame), how hard it is to turn (its own axes).</summary>
        public Vector3[] pts;
        public Vector3 inertia;
        public Vector3 p, p0, v, w;
        public Quaternion q, q0;
        public float size, highest;
        public Vector3 start;
        /// <summary>
        /// UNDER A CAR (coordinator, 12-26: driving over the lying sign threw it above the roof line). What lies in the road when a car
        /// comes goes under it: while that car stands over it the body does not lift it, it is held low and dragged a little, and behind
        /// the tail it skids and spins on, close to the ground. <see cref="by"/>: the car that broke it off or ran over it last (the
        /// first had it on its hood and roof: it meets it as before).
        /// </summary>
        public Rigidbody under, by;
        float underT, down, low; bool held, ridden, slim;
        /// <summary>For the tests (<see cref="Watch"/>): its highest corner over the ground since it was last set going.</summary>
        public float tall, tallUnder;
        /// <summary>For the tests: off = as before 12-26, the body lifts it.</summary>
        public static bool GoesUnder = true;
        Vector3 markP; Quaternion markQ = Quaternion.identity; float markT;
        /// <summary>The scrape: how fast it slides on the ground now; the bounce this step (m/s), for the sound.</summary>
        public float slide, bounce;
        public bool onRoad, onGround;
        /// <summary>For the tests (<see cref="Watch"/>): how often a wall, a curb, a trunk stood in its way, and what the last one was.</summary>
        public int walls; public string wall = "";
        public static bool Watch;

        const float G = 9.81f, Rest = 0.22f;
        /// <summary>Road, land, walls: not the traffic (Ignore Raycast), leaves or the far hills.</summary>
        public const int Ground = ~((1 << 2) | (1 << 10) | (1 << 11));
        static readonly RaycastHit[] hits = new RaycastHit[8];
        static Vector3[] r = new Vector3[32];
        static float[] gy = new float[32];

        /// <summary>The highest thing under a point that is no car: its height, the way it faces, whether it is road.</summary>
        public static bool Under(Vector3 at, float up, float down, out RaycastHit best)
        {
            best = default; bool got = false;
            int n = Physics.RaycastNonAlloc(at + Vector3.up * up, Vector3.down, hits, up + down, Ground, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (hits[i].rigidbody != null || hits[i].normal.y < 0.35f) continue;
                if (!got || hits[i].point.y > best.point.y) { best = hits[i]; got = true; }
            }
            return got;
        }

        /// <summary>One step. False when it has left the world (no ground under it for a long fall).</summary>
        public bool Step(float dt, List<KnockCar> cars)
        {
            p0 = p; q0 = q; slide = 0f; bounce = 0f; onGround = false; held = false;
            v += Vector3.down * (G * dt);
            float sp = v.magnitude;
            if (sp > 0.5f) v *= 1f / (1f + drag * sp * dt);
            w *= 1f / (1f + 0.35f * dt);
            // a wall, a rail, a tree in its way
            Vector3 flat = new Vector3(v.x, 0f, v.z); float fs = flat.magnitude;
            if (fs > 1f)
            {
                Vector3 d = flat / fs;
                if (Physics.Raycast(p, d, out var hit, fs * dt + size * 0.3f, Ground, QueryTriggerInteraction.Ignore) && hit.rigidbody == null && hit.normal.y < 0.5f)
                {
                    Vector3 n = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
                    float vn = Vector3.Dot(v, n);
                    if (vn < 0f) { v -= n * (vn * 1.25f); v = new Vector3(v.x * 0.7f, v.y, v.z * 0.7f); w += Vector3.Cross(Vector3.up, n) * (vn * 0.2f); bounce = Mathf.Max(bounce, -vn); }
                    walls++; if (Watch) wall = hit.collider.name + "/" + hit.collider.gameObject.layer + " at " + (hit.point.y - p.y).ToString("0.00") + " m from its middle, " + (-vn).ToString("0.0") + " m/s into it";
                }
            }
            p += v * dt;
            Turn(w * dt);
            int np = pts.Length;
            for (int i = 0; i < np; i++) r[i] = q * pts[i];
            Cars(cars, dt, np);
            // the ground: under its middle, and under its two ends when it is long
            if (!Under(p, 1.6f + size, 40f, out var mid)) { onRoad = false; return start.y - p.y < 60f; }
            onRoad = mid.collider != null && mid.collider.gameObject.layer == 8;
            float mu = onRoad ? 0.42f : 0.62f;
            Vector3 gn = mid.normal, gp = mid.point;
            float lowest = 0f;
            for (int i = 0; i < np; i++)
            {
                float x = p.x + r[i].x - gp.x, z = p.z + r[i].z - gp.z;
                gy[i] = gp.y - (gn.x * x + gn.z * z) / gn.y;
                lowest = Mathf.Min(lowest, p.y + r[i].y - gy[i]);
            }
            if (lowest < 0f && size > 0.8f)
            {
                // where the plane under its middle does not hold (a curb, a ditch): the far ends ask for themselves
                int a = 0, b = 0;
                for (int i = 1; i < np; i++) { if (Flat(r[i]) > Flat(r[a])) a = i; }
                for (int i = 0; i < np; i++) if ((r[i] - r[a]).sqrMagnitude > (r[b] - r[a]).sqrMagnitude) b = i;
                if (Under(p + r[a], 0.9f, 3f, out var ha)) gy[a] = ha.point.y;
                if (Under(p + r[b], 0.9f, 3f, out var hb)) gy[b] = hb.point.y;
                lowest = 0f;
                for (int i = 0; i < np; i++) lowest = Mathf.Min(lowest, p.y + r[i].y - gy[i]);
            }
            if (lowest < 0.01f)
            {
                onGround = true;
                float hit = 0f;
                for (int pass = 0; pass < 4; pass++)
                    for (int i = 0; i < np; i++)
                    {
                        if (p.y + r[i].y - gy[i] > 0.012f) continue;
                        Vector3 u = v + Vector3.Cross(w, r[i]);
                        float vn = Vector3.Dot(u, gn);
                        if (vn > 0f) continue;
                        float e = pass == 0 && vn < -1.2f ? Rest : 0f;
                        float jn = -(1f + e) * vn * Eff(r[i], gn);
                        Vector3 t = u - gn * vn; float ts = t.magnitude;
                        Vector3 J = gn * jn;
                        if (ts > 0.02f) { t /= ts; J -= t * Mathf.Min(mu * jn, ts * Eff(r[i], t)); }
                        Push(J, r[i]);
                        hit = Mathf.Max(hit, -vn);
                    }
                bounce = Mathf.Max(bounce, hit);
                p.y -= Mathf.Max(lowest * 0.6f, -0.35f);
                slide = new Vector2(v.x, v.z).magnitude;
                w *= 1f / (1f + 1.6f * dt);
                // slow and on the ground: it settles, it does not creep down a slope or rock for ever (12-26: one still crept at half a metre a second after 14 s)
                if (v.sqrMagnitude < 0.8f * 0.8f && w.sqrMagnitude < 2f * 2f) { float s = 1f / (1f + 6f * dt); v *= s; w *= s; }
            }
            Limit();
            low = p.y - gp.y; highest = Mathf.Max(highest, low); down = onGround ? down + dt : 0f;
            if (Watch) for (int i = 0; i < np; i++) { float h = p.y + r[i].y - gy[i]; if (held) tallUnder = Mathf.Max(tallUnder, h); else tall = Mathf.Max(tall, h); }
            bool quiet = onGround && v.sqrMagnitude < 0.3f * 0.3f && w.sqrMagnitude < 0.6f * 0.6f;
            still = quiet ? still + dt : 0f;
            // or it gets nowhere: half a second on the ground and hardly a hand's breadth on (a long post on uneven ground trembles between
            // two of its ends for ever and is never "quiet": three of thirty in the drives of 12-26)
            if (!onGround) { markT = 0f; markP = p; markQ = q; }
            else if ((markT += dt) >= 0.5f)
            {
                if ((p - markP).sqrMagnitude < 0.12f * 0.12f && Quaternion.Angle(q, markQ) < 8f) still = 1f;
                markT = 0f; markP = p; markQ = q;
            }
            return true;
        }

        static float Flat(Vector3 a) => a.x * a.x + a.z * a.z;

        /// <summary>The cars' bodies push it: up the hood, over the roof, aside. The cars feel none of it (they paid when it broke off).</summary>
        void Cars(List<KnockCar> cars, float dt, int np)
        {
            for (int c = 0; c < cars.Count; c++)
            {
                var k = cars[c];
                if (under != null && k.rb == under)
                {
                    underT += dt;
                    if (underT < 0.1f || Over(k, np, dt)) { held = true; continue; }
                    under = null; Out(); continue;
                }
                float reach = size + k.half.z + 0.5f;
                if ((p - k.pos).sqrMagnitude > reach * reach) continue;
                var inv = Quaternion.Inverse(k.rot);
                // where the body will stand at the end of this step: the engine moves it after us
                Vector3 at = k.pos + k.vel * dt;
                float deep = 0f; Vector3 dn = Vector3.up;
                for (int i = 0; i < np; i++)
                {
                    Vector3 l = inv * (p + r[i] - at);
                    if (Mathf.Abs(l.x) > k.half.x || Mathf.Abs(l.z) > k.half.z || l.y < -k.half.y - 0.1f) continue;
                    float top = k.Top(l.z, out float slope), depth = top - l.y;
                    if (depth <= 0f) continue;
                    // it slides along the road by now and another car catches it up: under that one too
                    if (GoesUnder && down > 0.3f && low < 0.5f && k.rb != by && (k.vel - v).sqrMagnitude > 9f) { Go(k); held = true; deep = 0f; for (int j = 0; j < np; j++) r[j] = q * pts[j]; break; }
                    Vector3 n; float pen;
                    float front = k.half.z - l.z, back = k.half.z + l.z, edge = k.half.x - Mathf.Abs(l.x);
                    // low on the nose: ahead; else up the slope it lies on; right at a flank: aside
                    if (l.y < top - 0.18f && front < 0.55f && front < edge) { n = Vector3.forward; pen = front; }
                    else if (l.y < top - 0.18f && back < 0.35f && back < edge) { n = Vector3.back; pen = back; }
                    else if (l.y < top - 0.25f && edge < 0.30f) { n = new Vector3(Mathf.Sign(l.x), 0f, 0f); pen = edge; }
                    else { n = new Vector3(0f, 1f, -slope).normalized; pen = depth * n.y; }
                    n = k.rot * n;
                    Vector3 u = v + Vector3.Cross(w, r[i]) - k.vel;
                    float vn = Vector3.Dot(u, n);
                    if (vn < 0f)
                    {
                        float jn = -1.1f * vn * Eff(r[i], n);
                        Vector3 t = u - n * vn; float ts = t.magnitude; Vector3 J = n * jn;
                        if (ts > 0.05f) { t /= ts; J -= t * Mathf.Min(0.12f * jn, ts * Eff(r[i], t)); }
                        Push(J, r[i]);
                    }
                    if (pen > deep) { deep = pen; dn = n; }
                }
                if (deep > 0f) p += dn * Mathf.Min(deep, 0.6f);
            }
        }

        /// <summary>A car comes over it as it lies: a drag along the road and a turn about the upright, nothing upward.</summary>
        public void Go(KnockCar k)
        {
            under = k.rb; by = k.rb; underT = 0f; ridden = true; slim = false; if (Watch) tall = tallUnder = 0f;
            Flatten(0.35f);
            float h = Mathf.Repeat(p.x * 0.37f + p.z * 0.61f, 1f);
            v += new Vector3(k.vel.x, 0f, k.vel.z) * (0.18f + 0.15f * h);
            w += Vector3.up * ((h - 0.5f) * 5f);
        }

        static readonly List<Vector3> flat = new List<Vector3>();
        /// <summary>
        /// The wheels press it flat: a street name set across a stop sign lies on three of its corners, the fourth at 0.88 m, and came
        /// through the hood of the car above it. Its own copy of the triangles is squeezed toward the road, once; it lies flat from then on.
        /// </summary>
        void Flatten(float most)
        {
            if (mesh == null || shell == null || shell.kit || !Under(p, 1.6f + size, 40f, out var g)) return;
            Vector3 n = Quaternion.Inverse(q) * g.normal; float mid = Vector3.Dot(p - g.point, g.normal), top = 0f;
            foreach (var a in pts) top = Mathf.Max(top, mid + Vector3.Dot(a, n));
            if (top <= most) return;
            float less = 1f - most / top;
            mesh.GetVertices(flat); for (int i = 0; i < flat.Count; i++) flat[i] -= n * (Vector3.Dot(flat[i], n) * less);
            mesh.SetVertices(flat); mesh.RecalculateBounds();
            for (int i = 0; i < pts.Length; i++) pts[i] -= n * (Vector3.Dot(pts[i], n) * less);
            p -= g.normal * (mid * less); p0 = p;
        }

        bool Over(KnockCar k, int np, float dt)
        {
            var inv = Quaternion.Inverse(k.rot); Vector3 at = k.pos + k.vel * dt;
            for (int i = 0; i < np; i++) { Vector3 l = inv * (p + r[i] - at); if (Mathf.Abs(l.x) < k.half.x && Mathf.Abs(l.z) < k.half.z) return true; }
            return false;
        }

        /// <summary>
        /// Out behind the tail: a slim one (a mailbox, a bare post) rolls about its own post, a wide face only rocks and spins flat: on
        /// its edge it would stand higher than a bumper.
        /// </summary>
        void Out()
        {
            float s = new Vector2(v.x, v.z).magnitude; Vector3 post = q * Vector3.up; if (s < 1f || Mathf.Abs(post.y) > 0.7f) return;
            float wide = 0f; for (int i = 0; i < pts.Length; i++) wide = Mathf.Max(wide, pts[i].x * pts[i].x + pts[i].z * pts[i].z);
            slim = wide < 0.27f * 0.27f; if (Vector3.Dot(post, Vector3.Cross(Vector3.up, v)) < 0f) post = -post;
            w += post * (slim ? Mathf.Min(5f, 1.5f + 0.4f * s) : 0.5f); v.y = Mathf.Max(v.y, slim ? 0.7f : 0.35f);
        }

        /// <summary>For the tests: how high its highest corner stands over the road as it is now.</summary>
        public float High()
        {
            if (!Under(p, 1.6f + size, 40f, out var g)) return 0f; float h = 0f;
            foreach (var a in pts) { Vector3 b = p + q * a; h = Mathf.Max(h, b.y - g.point.y + (g.normal.x * (b.x - g.point.x) + g.normal.z * (b.z - g.point.z)) / g.normal.y); }
            return h;
        }

        /// <summary>The mass a push along n at r finds (kg).</summary>
        float Eff(Vector3 at, Vector3 n)
        {
            Vector3 a = Vector3.Cross(at, n), l = Quaternion.Inverse(q) * a;
            float k = 1f / mass + l.x * l.x / inertia.x + l.y * l.y / inertia.y + l.z * l.z / inertia.z;
            return 1f / k;
        }

        public void Push(Vector3 J, Vector3 at)
        {
            v += J / mass;
            Vector3 l = Quaternion.Inverse(q) * Vector3.Cross(at, J);
            w += q * new Vector3(l.x / inertia.x, l.y / inertia.y, l.z / inertia.z);
        }

        /// <summary>The first push: <paramref name="J"/> at a point of the world.</summary>
        public void Strike(Vector3 n, float closing, Vector3 at)
        {
            Vector3 a = at - p;
            Push(n * (closing * Eff(a, n)), a);
            Limit();
        }

        void Limit()
        {
            float s = w.magnitude; if (s > 16f) w *= 16f / s;
            if (v.y > 5.5f) v.y = 5.5f;
            if (!ridden) return;
            // under the car no end of it comes up into the floor; and what was run over stays low till it rests: at 70 mph the flat sign caught
            // an edge as it slid out and stood up 1.2 m behind the tail (a slim one may still roll about its own post)
            v.y = Mathf.Min(v.y, held ? 0.2f : 0.7f);
            Vector3 tip = new Vector3(w.x, 0f, w.z); if (slim) { Vector3 post = q * Vector3.up; tip -= post * Vector3.Dot(tip, post); }
            float t = tip.magnitude; if (t > 0.5f) w -= tip * (1f - 0.5f / t);
        }

        void Turn(Vector3 a)
        {
            float m = a.magnitude;
            if (m > 1e-6f) q = Quaternion.AngleAxis(m * Mathf.Rad2Deg, a / m) * q;
        }

        public void Show(float alpha)
        {
            if (tr != null) tr.SetPositionAndRotation(Vector3.Lerp(p0, p, alpha), Quaternion.Slerp(q0, q, alpha));
        }

        /// <summary>The points a body touches with: the ones farthest out in 26 directions, and three up its post.</summary>
        public static Vector3[] Points(List<Vector3> verts, Vector3 middle, Vector3 foot, float height)
        {
            var o = new List<Vector3>();
            void Add(Vector3 a) { foreach (var b in o) if ((a - b).sqrMagnitude < 0.05f * 0.05f) return; if (o.Count < 32) o.Add(a); }
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && y == 0 && z == 0) continue;
                        var d = new Vector3(x, y, z).normalized; float best = float.MinValue; Vector3 at = middle;
                        foreach (var a in verts) { float s = Vector3.Dot(a, d); if (s > best) { best = s; at = a; } }
                        Add(at - middle);
                    }
            if (height > 1.4f) for (int k = 1; k <= 3; k++) Add(foot + Vector3.up * (height * k * 0.22f) - middle);
            return o.ToArray();
        }
    }
}
