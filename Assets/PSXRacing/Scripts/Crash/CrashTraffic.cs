using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A TRAFFIC CAR'S BOOK (DAMAGE-1224, LAB row "crashbody"). Traffic has no CarController and so no DamageLedger; this
    /// reads its hits by the same tables (DamageModel.Classify / Band / Resolve), keeps them while the car stands on the
    /// road, and shows them: the bent body, the scrapes, the glass, the dark lamps - the drive's own look, by the
    /// drive's own code (DamageLook.Read / WriteBlock). Nothing is saved and nothing costs money. Added to a car at its
    /// first real hit; the pool putting the car away heals it. A replay of the drive shows each hit from the moment it came,
    /// also on a car that was put away and healed since (owner, 2026-12-30: "In replays, cars start race with damage that they
    /// ended the race with."), and leaves the book as it is.
    /// </summary>
    public sealed class CrashTraffic : MonoBehaviour, ICrashBook
    {
        readonly List<Incident> incidents = new List<Incident>();
        readonly DamageModel.Shell shell = new DamageModel.Shell();
        readonly CrashShape.Press press = new CrashShape.Press();
        readonly List<Dent> dents = new List<Dent>();
        readonly List<Renderer> rends = new List<Renderer>();
        sealed class Pulse { public int id; public float t0, jn, closing, ratio; public Vector3 n; public Incident inc; public CrashShape.Blow k; public bool narrow, glancing; }
        readonly List<Pulse> pulses = new List<Pulse>();
        System.Random rng;
        Rigidbody rb;
        CarLights lights;
        CarModelDef def;
        MeshFilter body;
        CarModelLibrary.ShellFit fit;
        Vector3 centre;
        bool dirty;
        float seed, nextShow;
        int held;

        // ---- for a replay: the hits of a car the pool has put away since, and what the replay shows of this one (-1: none runs)
        struct Life { public float until; public List<Incident> hits; }
        List<Life> lives;
        int shown = -1;
        static readonly List<CrashTraffic> all = new List<CrashTraffic>();

        public List<Incident> Incidents => incidents;
        public MeshFilter Body => body;

        /// <summary>From the car's <see cref="CrashContact"/>: every contact step of a traffic car while the row is on; a
        /// brush returns at the first test.</summary>
        public static void Feel(MonoBehaviour car, Collision c, bool enter)
        {
            if (!CrashShape.On || c == null || c.contactCount == 0 || RaceReplay.Playing) return;      // (a replay poses it: no hit)
            CrashCost.In("traffic contact");
            try { Take(car, c, enter); }
            finally { CrashCost.Out(); }
        }

        static void Take(MonoBehaviour car, Collision c, bool enter)
        {
            var t = car.GetComponent<CrashTraffic>();
            if (t == null)
            {
                CrashShape.Press.Told?.Add($"{Time.time:0.00} s, the saloon's first: impulse {c.impulse.magnitude:0}, gap {c.GetContact(0).separation:0.000}, {c.relativeVelocity.magnitude:0.0} m/s, grazes {CrashShape.Press.Grazes(c)}");
                // 0.35 m/s of a 1,400 kg car; another car that brushes past at speed, whatever it pushes
                float j2 = c.impulse.sqrMagnitude;
                if (j2 < 500f * 500f && (c.rigidbody == null || !CrashShape.Press.Grazes(c))) return;
                t = car.gameObject.AddComponent<CrashTraffic>();
                if (!t.Bind()) { t.enabled = false; return; }
            }
            if (t.body != null) t.Contact(c, enter, Time.time);
        }

        /// <summary>Tools: the same for a car that stands in an edit-mode bench.</summary>
        public bool Bind()
        {
            rb = GetComponent<Rigidbody>();
            lights = GetComponent<CarLights>();
            def = lights != null ? lights.shellDef : null;
            if (def == null) return false;
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true)) if (def.IsBodyOf(mf.sharedMesh)) { body = mf; break; }
            if (body == null) return false;
            fit = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.WidthOnly(0));
            var m = DamageModel.Shell.FromDef(def);
            shell.half = new Vector3(def.colliderSize.x * fit.sx, def.colliderSize.y, def.colliderSize.z * fit.sz) * 0.5f;
            for (int i = 0; i < 4; i++) shell.hubs[i] = m.hubs[i];
            shell.tyreR = m.tyreR; shell.beltY = m.beltY;
            centre = new Vector3(0f, def.colliderCenter.y + fit.dy, 0f);   // (CarShell slides the body's middle onto the car's)
            rng = new System.Random(gameObject.GetHashCode() ^ incidents.Count);
            seed = (gameObject.GetHashCode() & 1023) * 0.0137f;
            if (!all.Contains(this)) all.Add(this);
            return true;
        }

        /// <summary>For CrashWarm: a box takes a blow as a car would.</summary>
        internal void Rehearse(Collision c, bool enter, float now, Vector3 half)
        {
            if (body == null)
            {
                rb = GetComponent<Rigidbody>(); body = GetComponent<MeshFilter>();
                shell.half = half; fit.sx = fit.sz = 1f; rng = new System.Random(1);
            }
            Contact(c, enter, now);
        }

        void Contact(Collision c, bool enter, float now)
        {
            press.Feel(c, now, this);
            int id = c.collider != null ? c.collider.GetHashCode() : 0;
            Pulse p = null;
            foreach (var x in pulses) if (x.id == id) p = x;
            if (!enter)
            {
                if (p == null || now - p.t0 > DamageModel.PulseSeconds) return;
                p.jn += Mathf.Abs(Vector3.Dot(c.impulse, p.n));
                Grow(p, now);
                return;
            }
            Vector3 sum = Vector3.zero;
            float minY = float.PositiveInfinity;
            for (int i = 0; i < c.contactCount; i++)
            {
                var cp = c.GetContact(i);
                sum += cp.normal;
                minY = Mathf.Min(minY, (transform.InverseTransformPoint(cp.point) - centre).y);
            }
            if (sum.sqrMagnitude < 1e-4f) return;
            Vector3 n = sum.normalized;
            float closing = Mathf.Abs(Vector3.Dot(c.relativeVelocity, n)), v = c.relativeVelocity.magnitude;
            if (closing * DamageModel.CapFactor < 1f) return;
            Vector3 nL = transform.InverseTransformDirection(n);
            bool narrow = DamageModel.IsNarrow(c.collider);
            var k = CrashShape.Read(c, transform, centre, nL, narrow);
            if (!DamageModel.Classify(shell, k.p, nL, BookUpright, out int zone, out int side, out int corner, minY, n.y)) return;
            if (p == null) { p = new Pulse { id = id }; pulses.Add(p); if (pulses.Count > 12) pulses.RemoveAt(0); }
            var orb = c.rigidbody;
            p.ratio = orb != null ? orb.mass / Mathf.Max(1f, orb.mass + BookMass) : 1f;
            p.t0 = now; p.closing = closing; p.n = n; p.k = k; p.narrow = narrow;
            p.glancing = v > 0.01f && closing / v < DamageModel.GlancingIncidence;
            p.jn = Mathf.Abs(Vector3.Dot(c.impulse, n));
            p.inc = BookOpen(zone, side, corner, now, narrow, p.glancing, c.collider != null ? c.collider.name : "?");
            Grow(p, now);
        }

        void Grow(Pulse p, float now)
        {
            float dv = Mathf.Min(p.jn / BookMass, p.closing * p.ratio * DamageModel.CapFactor);
            BookHit(p.inc, dv, now);
            if (CrashShape.Grow(p.inc, ref p.k, dv, p.narrow, p.glancing)) BookShape();
        }

        // ---- the book
        public DamageModel.Shell BookShell => shell;
        public Transform BookFrame(out Vector3 c) { c = centre; return transform; }
        public float BookMass => rb != null ? Mathf.Max(1f, rb.mass) : DamageModel.TrafficKg;
        public bool BookUpright => transform.up.y > 0.25f;
        public void BookShape() { dirty = true; enabled = true; }

        public Incident BookOpen(int zone, int side, int corner, float now, bool narrow, bool glancing, string what, bool rub = false)      // (rub: nobody pays for a traffic car)
        {
            for (int i = incidents.Count - 1; i >= 0; i--)
            {
                var o = incidents[i];
                if (o.zone != zone || o.corner != corner || o.side * side < 0 || now - o.tLast > DamageModel.MergeSeconds) continue;
                o.narrow |= narrow; o.glancing &= glancing;
                return o;
            }
            if (incidents.Count >= 12) return null;
            var inc = new Incident
            {
                hitId = rng.Next(1, int.MaxValue), kind = DamageModel.KHit, zone = zone, side = side, corner = corner, t0 = now, tLast = now,
                pos = transform.position, narrow = narrow, glancing = glancing, what = what, draws = DamageModel.Draw(rng),
            };
            incidents.Add(inc);
            return inc;
        }

        public void BookHit(Incident inc, float dv, float now)
        {
            if (inc == null) return;
            inc.tLast = now;
            if (dv <= inc.dv) return;
            inc.dv = dv;
            inc.band = Mathf.Max(inc.band, DamageModel.Band(inc.zone, dv, CrashStopGap.Bumper.Plastic, inc.narrow, inc.glancing, false));
            DamageModel.Resolve(inc, CrashStopGap.Bumper.Plastic);
            BookShape();
        }

        /// <summary>Show it: only after a change, the first at once and then at most twenty times a second (a press that goes on).</summary>
        void Update()
        {
            if (shown >= 0) return;      // (a replay shows it, Clock)
            if (!dirty) { enabled = false; return; }
            if (Time.time < nextShow || CrashCost.Full(ref held)) return;
            nextShow = Time.time + 0.05f;
            dirty = false;
            CrashCost.In("traffic look");
            try { Show(false); }
            finally { CrashCost.Out(); }
        }

        Vector4 panes;

        public void Show(bool now) => Show(now, incidents, float.PositiveInfinity, now);

        /// <param name="quiet">No glass flies: it did when it broke.</param>
        void Show(bool now, List<Incident> incidents, float upTo, bool quiet)
        {
            if (body == null) return;
            var look = DamageLook.Read(null, incidents, upTo);
            PaintGloss.Collect(body.transform, rends);
            Vector3 cW = transform.TransformPoint(centre);
            Vector4 cabin = DamageGlass.Cabin(def, fit.sz, shell.half);
            foreach (var r in rends)
            {
                if (r == null) continue;
                DamageLook.WriteBlock(r, look, look.Any, r.transform.localToWorldMatrix, r.transform.rotation, cW, shell.half,
                                      transform.forward, transform.right, transform.up, seed, cabin, def);
            }
            if (!quiet && DamageGlass.ByTouch && look.panes != panes) CrashGlass.Gone(transform, def, panes, look.panes);
            panes = look.panes;
            if (lights != null) lights.SetLampOut(look.lampOut);
            CrashShape.DentsOf(null, incidents, upTo, shell.half, dents);
            CrashBody.Apply(body, CrashShape.ToBox(transform, centre, body.transform.localToWorldMatrix), dents, false, now, def);
        }

        /// <summary>The pool put the car away: the next driver's car is whole.</summary>
        public void Heal()
        {
            if (RaceReplay.Playing || incidents.Count == 0) return;      // (a replay puts cars away and brings them out as they were recorded: none of them is another car)
            if (RaceReplay.Instance != null)
            {
                if (lives == null) lives = new List<Life>();
                lives.Add(new Life { until = Time.time, hits = new List<Incident>(incidents) });
                if (lives.Count > 8) lives.RemoveAt(0);
            }
            incidents.Clear(); pulses.Clear(); dents.Clear();
            Show(true);
            dirty = false;
        }

        void OnDestroy() => all.Remove(this);

        /// <summary>From CrashReplay: the replay's moment, or that it was left.</summary>
        internal static void Clock(bool on, float t)
        {
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var c = all[i];
                if (c == null) { all.RemoveAt(i); continue; }
                if (on) c.At(t);
                else if (c.shown >= 0) { c.shown = -1; c.Show(false, c.incidents, float.PositiveInfinity, true); }
            }
        }

        void At(float t)
        {
            if (!gameObject.activeInHierarchy) return;      // (not on the road at this moment)
            var hits = incidents; int life = 0;
            for (; lives != null && life < lives.Count; life++) if (t < lives[life].until) { hits = lives[life].hits; break; }
            int n = 0;
            foreach (var i in hits) if (i.t0 <= t) n++;
            int key = n == 0 ? 0 : (life + 1) * 64 + n;
            if (key == shown) return;
            shown = key;
            Show(false, hits, t, true);
        }
    }

    /// <summary>The reader on a traffic car (race and city): there only while the LAB row is or has been on. It has no
    /// Update; the car's own pool and its rules never hear of it.</summary>
    public sealed class CrashContact : MonoBehaviour
    {
        /// <summary>A car of the pools (a shell with lamps and a rigid body, no CarController) gets its reader, once.</summary>
        public static void For(CarLights lights)
        {
            if (lights == null || lights.shellDef == null || lights.GetComponent<CrashContact>() != null) return;
            if (lights.GetComponent<Rigidbody>() == null || lights.GetComponent<CarController>() != null) return;
            lights.gameObject.AddComponent<CrashContact>();
            CrashBody.Warm(lights.shellDef);
        }

        void OnCollisionEnter(Collision c) { if (CrashShape.On) CrashTraffic.Feel(this, c, true); }
        void OnCollisionStay(Collision c) { if (CrashShape.On) CrashTraffic.Feel(this, c, false); }
        void OnDisable() { if (TryGetComponent<CrashTraffic>(out var t)) t.Heal(); }
    }
}
