using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A PANEL THAT CAME OFF (DAMAGE-1224): a bumper, a fender, a bonnet on its way to the road. One mesh, no rigid body
    /// and no collider, so it can touch neither a car nor a tyre: it flies, bounces, slides and lies flat by its own
    /// few lines and is then switched off. At most <see cref="Most"/> lie about; the oldest goes first.
    /// Its way is kept: a replay shows it on its car until it was thrown, then flying and lying where it did (owner,
    /// 2026-12-30: "In replays, cars start race with damage that they ended the race with." - so did the road).
    /// </summary>
    public sealed class CrashDebris : MonoBehaviour
    {
        public const int Most = 12;
        /// <summary>One that made room for a newer one is out of sight, for the replay; beyond this it is gone.</summary>
        const int Kept = 36;
        static readonly List<CrashDebris> all = new List<CrashDebris>();
        public static int Count { get { all.RemoveAll(d => d == null); int n = 0; foreach (var d in all) if (!d.Away) n++; return n; } }

        Vector3 vel, spin, thin;
        float half, flat, age;
        Mesh own;

        // ---- for a replay
        public struct Pose { public float t; public Vector3 p; public Quaternion q; }
        /// <summary>One panel's way as a tape carries it (TapeHits).</summary>
        public sealed class Flight { public int bit; public float until = float.PositiveInfinity; public readonly List<Pose> way = new List<Pose>(); public MeshFilter car; }
        readonly List<Pose> way = new List<Pose>();
        Renderer drawn;
        MeshFilter car;
        int bit;
        float until = float.PositiveInfinity;
        bool Away => until < float.PositiveInfinity;
        /// <summary>Where it sat on its car's body, and where the replay found it.</summary>
        Pose seat, live;
        bool shown;
        static bool timed;

        /// <summary>The panel's own middle and size, in its own frame.</summary>
        public Vector3 middle, size;
        /// <summary>The body it came off.</summary>
        public MeshFilter Of => car;

        /// <summary>This panel leaves its car: a copy of it as it is now (bent), with the car's speed.</summary>
        public static CrashDebris Throw(Transform panel, Rigidbody car, Transform body, MeshFilter off = null, int bit = 0)
        {
            var mf = panel != null ? panel.GetComponent<MeshFilter>() : null;
            var mr = panel != null ? panel.GetComponent<MeshRenderer>() : null;
            if (mf == null || mr == null || mf.sharedMesh == null || !Application.isPlaying) return null;
            all.RemoveAll(d => d == null);
            expected.RemoveAll(f => f.car == null);
            while (all.Count >= Kept) { var old = all[0]; all.RemoveAt(0); Destroy(old.gameObject); }
            for (int i = 0, n = Count; n >= Most && i < all.Count; i++)
                if (!all[i].Away) { all[i].until = Time.time; all[i].drawn.enabled = false; all[i].enabled = false; n--; }
            var d = Copy(panel, mf, mr, off, bit);
            var go = d.gameObject; var b = CrashBody.Rest(mf.sharedMesh).bounds;
            Vector3 at = go.transform.TransformPoint(b.center), from = body != null ? body.position : at;
            Vector3 away = at - from; away.y = 0f;
            Vector3 v = car != null ? car.GetPointVelocity(at) : Vector3.zero;
            d.vel = v * 0.85f + away.normalized * 2.2f + Vector3.up * (1.6f + 0.05f * Mathf.Min(30f, v.magnitude));
            float seed = Mathf.Repeat(at.x * 7.31f + at.z * 3.17f, 1f);
            d.spin = new Vector3(120f + 160f * seed, 90f - 180f * seed, 60f * seed) * (0.6f + 0.02f * Mathf.Min(30f, v.magnitude));
            d.Note();
            all.Add(d);
            return d;
        }

        static CrashDebris Copy(Transform panel, MeshFilter mf, MeshRenderer mr, MeshFilter off, int bit)
        {
            var m = mf.sharedMesh;
            var go = new GameObject("CrashDebris " + panel.name) { layer = panel.gameObject.layer };
            go.transform.SetPositionAndRotation(panel.position, panel.rotation);
            go.transform.localScale = panel.lossyScale;
            var d = go.AddComponent<CrashDebris>();
            // the car may straighten or drop its own bent mesh at any time
            d.own = CrashBody.Rest(m) != m ? Instantiate(m) : null;
            go.AddComponent<MeshFilter>().sharedMesh = d.own != null ? d.own : m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mr.sharedMaterials;
            r.shadowCastingMode = mr.shadowCastingMode; r.receiveShadows = mr.receiveShadows;
            r.renderingLayerMask = mr.renderingLayerMask;
            var block = new MaterialPropertyBlock();
            mr.GetPropertyBlock(block);
            r.SetPropertyBlock(block);
            // (the bent mesh's own box is a wide guess that spares a pass over its points: the panel hovered at its height, 12-25)
            var b = CrashBody.Rest(m).bounds;
            d.middle = b.center; d.size = b.size;
            Vector3 e = Vector3.Scale(b.extents, go.transform.localScale);
            d.thin = e.y <= e.x && e.y <= e.z ? Vector3.up : e.x <= e.z ? Vector3.right : Vector3.forward;
            d.half = Mathf.Min(e.x, Mathf.Min(e.y, e.z)) * 0.7f;
            d.drawn = r; d.car = off; d.bit = bit;
            if (off != null)
            {
                var f = off.transform;
                d.seat = new Pose { p = f.InverseTransformPoint(panel.position), q = Quaternion.Inverse(f.rotation) * panel.rotation };
            }
            return d;
        }

        // ---- on a tape
        static readonly List<Flight> expected = new List<Flight>();
        /// <summary>The ways of this car's panels, for the tape of the race.</summary>
        internal static void Flown(MeshFilter car, List<Flight> into)
        {
            foreach (var d in all)
                if (d != null && car != null && d.car == car && d.way.Count > 0) { var f = new Flight { bit = d.bit, until = d.until }; f.way.AddRange(d.way); into.Add(f); }
        }
        /// <summary>A tape is played on which this car loses that panel, that way: the panel itself is taken once the car stands there without it.</summary>
        internal static void Expect(MeshFilter car, Flight f) { expected.RemoveAll(x => x.car == null || x.car == car && x.bit == f.bit); f.car = car; expected.Add(f); }
        internal static bool Expected(MeshFilter car, int bit) => expected.Exists(f => f.car == car && f.bit == bit);
        internal static CrashDebris Take(Transform panel, MeshFilter car, int bit)
        {
            int i = expected.FindIndex(f => f.car == car && f.bit == bit);
            var mf = panel != null ? panel.GetComponent<MeshFilter>() : null;
            var mr = panel != null ? panel.GetComponent<MeshRenderer>() : null;
            if (i < 0 || mf == null || mr == null || mf.sharedMesh == null) return null;
            var d = Copy(panel, mf, mr, car, bit);
            d.way.AddRange(expected[i].way); d.until = expected[i].until;
            expected.RemoveAt(i);
            d.enabled = false;      // (it does not fly by itself)
            all.Add(d);
            // (this very frame: the car stands there without it already)
            if (RaceReplay.DriveClock(out float t)) d.At(true, t);
            return d;
        }

        void Note() => way.Add(new Pose { t = Time.time, p = transform.position, q = transform.rotation });

        /// <summary>From CrashReplay: the replay's moment, or that it was left.</summary>
        internal static void Clock(bool on, float t)
        {
            timed = on;
            for (int i = all.Count - 1; i >= 0; i--)
                if (all[i] == null) all.RemoveAt(i); else all[i].At(on, t);
        }

        void At(bool on, float t)
        {
            if (!on)
            {
                if (!shown) return;
                shown = false;
                transform.SetPositionAndRotation(live.p, live.q);
                drawn.enabled = !Away;
                return;
            }
            if (!shown) { shown = true; live = new Pose { p = transform.position, q = transform.rotation }; }
            bool flown = t >= way[0].t;
            // (the car stands there with the whole hit from its first touch; the panel flew a few tenths later)
            bool held = !flown && car != null && car.gameObject.activeInHierarchy && CarParts.Lost(car, bit);
            drawn.enabled = held || flown && t < until;
            if (held) transform.SetPositionAndRotation(car.transform.TransformPoint(seat.p), car.transform.rotation * seat.q);
            if (!flown || t >= until) return;
            int lo = 0, hi = way.Count - 1;
            while (lo < hi) { int m = (lo + hi + 1) / 2; if (way[m].t <= t) lo = m; else hi = m - 1; }
            var a = way[lo];
            if (lo + 1 < way.Count)
            {
                var b = way[lo + 1];
                float u = Mathf.InverseLerp(a.t, b.t, t);
                a.p = Vector3.Lerp(a.p, b.p, u); a.q = Quaternion.Slerp(a.q, b.q, u);
            }
            transform.SetPositionAndRotation(a.p, a.q);
        }

        void Update()
        {
            if (timed && RaceReplay.Playing) return;
            Fly();
            if (!enabled || Time.time - way[way.Count - 1].t >= 0.04f) Note();
        }

        void Fly()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            age += dt;
            Vector3 c = transform.TransformPoint(middle);
            vel += Physics.gravity * dt;
            vel *= 1f - Mathf.Min(0.5f, 0.12f * dt);
            Vector3 step = vel * dt;
            // a wall or a rail in its way: it drops there
            if (step.sqrMagnitude > 1e-6f && Ground(c, step.normalized, step.magnitude + 0.15f, out var wall) && wall.normal.y < 0.5f)
            {
                vel = Vector3.ProjectOnPlane(vel, wall.normal) * 0.5f - Vector3.Project(vel, wall.normal) * 0.2f;
                step = vel * dt;
            }
            c += step;
            Quaternion q = Quaternion.Euler(spin * dt) * transform.rotation;
            if (Ground(c + Vector3.up * 0.8f, Vector3.down, 0.8f + half + 0.02f, out var hit))
            {
                float down = Vector3.Dot(vel, hit.normal);
                c.y = Mathf.Max(c.y, hit.point.y + half);
                if (down < 0f) vel -= hit.normal * (down * 1.22f);
                // it scrapes to a stop and tips onto its flat side
                Vector3 along = Vector3.ProjectOnPlane(vel, hit.normal);
                vel -= along * Mathf.Min(1f, 7f * dt / Mathf.Max(0.3f, along.magnitude));
                spin *= Mathf.Exp(-3.5f * dt);
                Vector3 up = q * thin;
                if (Vector3.Dot(up, hit.normal) < 0f) up = -up;
                flat += dt;
                q = Quaternion.Slerp(q, Quaternion.FromToRotation(up, hit.normal) * q, Mathf.Clamp01((1.5f + 4f * flat) * dt));
                if (flat > 1.2f && vel.sqrMagnitude < 0.09f && Vector3.Dot(up, hit.normal) > 0.995f) enabled = false;
            }
            transform.rotation = q;
            transform.position += c - transform.TransformPoint(middle);
            if (age > 20f) enabled = false;
            if (c.y < -500f) Destroy(gameObject);
        }

        static readonly RaycastHit[] hits = new RaycastHit[8];
        /// <summary>The first thing that is no car.</summary>
        static bool Ground(Vector3 o, Vector3 d, float far, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(o, d, hits, far, ~0, QueryTriggerInteraction.Ignore);
            bool any = false;
            for (int i = 0; i < n; i++)
                if (hits[i].rigidbody == null && (!any || hits[i].distance < best.distance)) { best = hits[i]; any = true; }
            return any;
        }

        void OnDestroy()
        {
            all.Remove(this);
            if (own != null) Destroy(own);
        }
    }
}
