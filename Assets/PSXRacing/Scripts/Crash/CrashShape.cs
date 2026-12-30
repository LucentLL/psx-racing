using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>Who keeps the incidents of a car: DamageLedger (the player, a rival) or CrashTraffic. One book per car;
    /// the shape is written into its incidents and nowhere else.</summary>
    public interface ICrashBook
    {
        /// <summary>The open incident of this place, or a new one. <paramref name="rub"/>: a scuff along something that stands, which belongs to
        /// the scrape that already runs on that flank (12-26: side, corner and tail of one scrape were billed as three hits).</summary>
        Incident BookOpen(int zone, int side, int corner, float now, bool narrow, bool glancing, string what, bool rub = false);
        /// <summary>It was at least this hard (m/s): the bands, the rows and their prices follow.</summary>
        void BookHit(Incident inc, float dv, float now);
        /// <summary>Its shape changed.</summary>
        void BookShape();
        DamageModel.Shell BookShell { get; }
        Transform BookFrame(out Vector3 centre);
        float BookMass { get; }
        bool BookUpright { get; }
    }

    /// <summary>
    /// THE BODY GIVES WAY WHERE IT WAS STRUCK (DAMAGE-1224; LAB row "crashbody", ON since PC143; PSX_CRASHBODY=0: the old dents).
    /// Turns the contacts the damage ledger already reads into the shape of its incidents (<see cref="Incident.dents"/>),
    /// finds a car being CRUSHED between two things, and answers what a car's dents are in any view: those of its
    /// banked history whose row still stands (a repaired row takes its dents with it), then this drive's.
    /// </summary>
    public static class CrashShape
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_CRASHBODY") != "0";
        /// <summary>LAB "tailtear" (12-28, the owner's picture of a struck tail): a hard hit from behind springs the trunk's lid, folds it and takes the
        /// bumper's skin off its clips at the struck end, deeper with every step of speed. Off: that tail goes in as one piece.</summary>
        public static bool Tear
        {
            get => tear;
            set
            {
                if (tear == value) return;
                tear = value; CrashBody.Recut();
                if (On && Application.isPlaying) foreach (var b in Object.FindObjectsByType<CarBody>(FindObjectsInactive.Exclude)) CrashBody.Warm(b.Def);      // (the other cut is ready before the next hit)
            }
        }
        static bool tear = System.Environment.GetEnvironmentVariable("PSX_TAILTEAR") != "0";
        /// <summary>LAB "frontpush" (12-29): from about 35 mph into the front the wheel behind the struck end is driven back in its arch and stands
        /// askew, the nose goes in as much further, and the bumper's skin comes off its clips at that end. Off: 35, 45 and 55 mph look the same, the tire
        /// stops the metal where it stood. Looks only, the car drives as before.</summary>
        public static bool Front
        {
            get => front;
            set
            {
                if (front == value) return;
                front = value; CrashBody.Recut();
                if (On && Application.isPlaying) foreach (var b in Object.FindObjectsByType<CarBody>(FindObjectsInactive.Exclude)) CrashBody.Warm(b.Def);
            }
        }
        static bool front = System.Environment.GetEnvironmentVariable("PSX_FRONTPUSH") == "1";
        /// <summary>Moves when the switch does: every view reads its car again.</summary>
        public static int Flips;
        public static void Flip()
        {
            Flips++;
            if (!On || !Application.isPlaying) return;
            CrashWarm.Once();
            // the traffic already on the road (a car made later takes its reader with its lamps, CarLights.OnEnable)
            foreach (var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Include)) CrashContact.For(l);
            foreach (var b in Object.FindObjectsByType<CarBody>(FindObjectsInactive.Exclude)) CrashBody.Warm(b.Def);
        }

        /// <summary>
        /// PSX_SHELLS=1 (REVIEW, 12-25): once, a line for every shell a player can own - which of its meshes this build can read,
        /// and whether the car takes the new shape - and how many do. An importer's flag shows only in a finished player.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CountShells()
        {
            if (System.Environment.GetEnvironmentVariable("PSX_SHELLS") != "1") return;
            var seen = new HashSet<string>(); int can = 0, all = 0;
            var t = new System.Text.StringBuilder();
            foreach (var spec in CarCatalog.All)
            {
                string key = CarModelLibrary.KeyFor(spec);
                if (key == null || !CarModelLibrary.OwnerShell(key) || !seen.Add(key)) continue;
                var def = CarModelLibrary.Load(key);
                if (def == null) { t.AppendLine("  " + key + ": no model"); continue; }
                bool ok = def.bodyMesh != null; int parts = 0, open = 0;
                string One(string word, Mesh m) { if (m == null) return ""; if (!m.isReadable) ok = false; return ", " + word + (m.isReadable ? " yes" : " NO"); }
                string s = One("body", def.bodyMesh) + One("covers", def.coverMesh) + One("lamps up", def.lampsUpMesh) + One("covers up", def.coverUpMesh)
                         + One("open", def.bodyOpenMesh) + One("open up", def.bodyOpenUpMesh);
                foreach (var l in new[] { def.openingParts, def.looseParts })
                    if (l != null) foreach (var p in l) { parts++; if (p.mesh != null && p.mesh.isReadable) open++; else ok = false; }
                bool takes = ok && CrashSource.Fits(key);
                all++; if (takes) can++;
                t.AppendLine("  " + key + ": " + (takes ? "BENDS" : ok ? "readable, not on the list" : "cannot") + s + (parts > 0 ? ", parts " + open + "/" + parts : ", no parts"));
            }
            Debug.Log("[CrashBody] readable meshes: " + can + " of " + all + " can bend\n" + t);
        }

        public const int DentsPerIncident = 4, DentsPerCar = 24;
        /// <summary>When a blow last landed anywhere (Time.time): a panel lost just now flies, one lost long ago is simply gone.</summary>
        public static float LastBlow = -100f;

        /// <summary>One collider's blow while its pulse lasts.</summary>
        public struct Blow
        {
            public bool on;
            public Vector3 p, d;
            public float a, b;
            public int ix, tint;
        }

        static readonly Vector3[] pt = new Vector3[16];

        /// <summary>The patch and the push of a contact, in the box frame. <paramref name="nL"/>: the push on the car.</summary>
        public static Blow Read(Collision c, Transform frame, Vector3 centre, Vector3 nL, bool narrow)
        {
            CrashCost.In("patch");
            var k = Patch(c, frame, centre, nL, narrow);
            CrashCost.Out();
            return k;
        }

        static Blow Patch(Collision c, Transform frame, Vector3 centre, Vector3 nL, bool narrow)
        {
            var k = new Blow { on = true, ix = -1, tint = TintOf(c) };
            int n = Mathf.Min(c.contactCount, pt.Length);
            Vector3 mid = Vector3.zero;
            for (int i = 0; i < n; i++) { pt[i] = frame.InverseTransformPoint(c.GetContact(i).point) - centre; mid += pt[i]; }
            mid /= Mathf.Max(1, n);
            k.p = mid;
            // the push leans the way the thing came, not only square to the box
            Vector3 v = frame.InverseTransformDirection(c.relativeVelocity);
            if (Vector3.Dot(v, nL) < 0f) v = -v;
            k.d = v.sqrMagnitude > 0.25f ? Vector3.Slerp(nL, v.normalized, 0.35f).normalized : nL;
            if (Mathf.Abs(nL.y) < 0.6f) { k.d.y *= 0.35f; k.d = k.d.normalized; }
            Vector3 up = Mathf.Abs(k.d.y) < 0.8f ? Vector3.up : Vector3.forward;
            Vector3 U = Vector3.Cross(up, k.d).normalized, V = Vector3.Cross(k.d, U);
            // the middle of the patch and its half width: three points at one end and one at the other are as wide as two and two
            float u0 = 0f, u1 = 0f, v0 = 0f, v1 = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = Vector3.Dot(pt[i] - mid, U), v2 = Vector3.Dot(pt[i] - mid, V);
                u0 = Mathf.Min(u0, u); u1 = Mathf.Max(u1, u); v0 = Mathf.Min(v0, v2); v1 = Mathf.Max(v1, v2);
            }
            k.p = mid + U * ((u0 + u1) * 0.5f) + V * ((v0 + v1) * 0.5f);
            float a = (u1 - u0) * 0.5f, b = (v1 - v0) * 0.5f;
            k.a = narrow ? 0.11f : Mathf.Max(0.24f, a + 0.06f);
            k.b = Mathf.Max(narrow ? 0.55f : 0.26f, b + 0.08f);
            return k;
        }

        /// <summary>What colour rubs off the thing that was hit: a car's paint, a rail's zinc, a tree's bark, else concrete.</summary>
        public static int TintOf(Collision c)
        {
            var col = c != null ? c.collider : null;
            if (col == null) return 0;
            // (asked at every step two cars press on each other: looked up once per thing and couple of seconds)
            float now = Time.time;
            for (int i = 0; i < tintCol.Length; i++) if (tintCol[i] == col && now >= tintAt[i] && now - tintAt[i] < 3f) return tintVal[i];
            int v = TintRead(c);
            tintCol[tintNext] = col; tintAt[tintNext] = now; tintVal[tintNext] = v;
            tintNext = (tintNext + 1) % tintCol.Length;
            return v;
        }
        static readonly Collider[] tintCol = new Collider[6];
        static readonly float[] tintAt = new float[6];
        static readonly int[] tintVal = new int[6];
        static int tintNext;

        static int TintRead(Collision c)
        {
            Color t = new Color(0.62f, 0.60f, 0.56f);
            if (c != null && c.collider != null)
            {
                var lights = c.rigidbody != null ? c.rigidbody.GetComponentInChildren<CarLights>() : null;
                var def = lights != null ? lights.shellDef : null;
                if (def != null) t = PaintOn(c.rigidbody, def);
                else
                {
                    string n = c.collider.name.ToLowerInvariant();
                    if (n.Contains("rail") || n.Contains("guard") || n.Contains("cable") || n.Contains("lamp") || n.Contains("sign")) t = new Color(0.56f, 0.58f, 0.59f);
                    else if (n.Contains("tree") || n.Contains("trunk") || n.Contains("wood") || n.Contains("fence")) t = new Color(0.33f, 0.25f, 0.18f);
                }
            }
            return 0x1000000 | (Mathf.RoundToInt(Mathf.Clamp01(t.r) * 255f) << 16) | (Mathf.RoundToInt(Mathf.Clamp01(t.g) * 255f) << 8) | Mathf.RoundToInt(Mathf.Clamp01(t.b) * 255f);
        }

        static Color PaintOn(Rigidbody car, CarModelDef def)
        {
            var mats = def.skinMaterials;
            if (mats == null || mats.Length == 0) return new Color(0.55f, 0.55f, 0.55f);
            int skin = 0;
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>())
            {
                int i = System.Array.IndexOf(mats, r.sharedMaterial);
                if (i >= 0) { skin = i; break; }
            }
            return LifeSim.Paint.SwatchOf(def, skin);
        }

        /// <summary>The pulse grew: so does its dent. True when the shape changed.</summary>
        public static bool Grow(Incident inc, ref Blow k, float dv, bool narrow, bool glancing)
        {
            if (!k.on || inc == null || inc.kind != DamageModel.KHit || inc.band <= 0) return false;
            float depth = DentRules.Depth(inc.zone, dv, narrow, glancing);
            if (depth < 0.006f) return false;
            return Put(inc, ref k, depth, 0f, 0);
        }

        public static bool Put(Incident inc, ref Blow k, float depth, float reach, int kind)
        {
            if (inc.dents == null) inc.dents = new List<Dent>(2);
            if (Application.isPlaying) LastBlow = Time.time;
            var l = inc.dents;
            if (k.ix < 0)
            {
                for (int i = 0; i < l.Count; i++)
                    if (l[i].kind == kind && (l[i].p - k.p).sqrMagnitude < 0.12f && Vector3.Dot(l[i].d, k.d) > 0.8f) { k.ix = i; break; }
                if (k.ix < 0)
                {
                    if (l.Count >= DentsPerIncident)
                    {
                        // the shallowest gives its place, if this one is deeper
                        int s = 0;
                        for (int i = 1; i < l.Count; i++) if (l[i].depth < l[s].depth) s = i;
                        if (l[s].depth >= depth) { k.on = false; return false; }
                        k.ix = s;
                        l[s] = default;
                    }
                    else { k.ix = l.Count; l.Add(default); }
                    l[k.ix] = new Dent { p = k.p, d = k.d, a = k.a, b = k.b, kind = kind, reach = reach, depth = 0f,
                                         seed = ((inc.hitId * 31 + k.ix * 977) & 0xffff) / 4096f };
                }
            }
            if (k.ix >= l.Count) return false;
            var o = l[k.ix];
            bool more = depth > o.depth + 0.004f;
            if (more) o.depth = depth;
            if (o.tint == 0) o.tint = k.tint;
            if (k.a > o.a + 0.02f) { o.a = k.a; more = true; }
            if (k.b > o.b + 0.02f) { o.b = k.b; more = true; }
            if (reach > o.reach) o.reach = reach;
            if (more) l[k.ix] = o;
            return more;
        }

        /// <summary>
        /// DRAGGED ALONG a car, a wall, a rail: the contact slides on over this body after its first moment. The paint and a
        /// few centimetres go for as long as the two rubbed - one long shallow groove beside the first dent, in the same
        /// incident (so its row's price and repair are its own). Called by <see cref="Press"/> while the two rub; true when it grew.
        /// </summary>
        static bool Drag(Collision c, Transform frame, Vector3 centre, Vector3 half, Incident inc, in Blow k)
        {
            if (!k.on || inc == null || inc.kind != DamageModel.KHit || inc.band <= 0 || Mathf.Abs(k.d.y) > 0.6f) return false;
            if (c.contactCount == 0 || c.impulse.sqrMagnitude < 100f || c.relativeVelocity.sqrMagnitude < 9f) return false;
            // square to the side it runs along, whichever way the first blow leaned
            Vector3 D = Mathf.Abs(k.d.x) * half.z > Mathf.Abs(k.d.z) * half.x ? new Vector3(Mathf.Sign(k.d.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(k.d.z));
            Vector3 U = Vector3.Cross(Vector3.up, D);
            float lo = float.MaxValue, hi = float.MinValue, y = 0f;
            int n = Mathf.Min(c.contactCount, pt.Length);
            for (int i = 0; i < n; i++)
            {
                Vector3 q = frame.InverseTransformPoint(c.GetContact(i).point) - centre;
                float u = Vector3.Dot(q, U);
                lo = Mathf.Min(lo, u); hi = Mathf.Max(hi, u); y += q.y / n;
            }
            if (inc.dents == null) inc.dents = new List<Dent>(2);
            var l = inc.dents;
            int at = l.FindIndex(e => e.kind == Groove && Vector3.Dot(e.d, D) > 0.5f);
            if (at < 0)
            {
                float u0 = Vector3.Dot(k.p, U);
                if (Mathf.Max(hi - u0, u0 - lo) < k.a + 0.12f || l.Count >= DentsPerIncident) return false;      // still where it first touched
                l.Add(new Dent { p = k.p, d = D, a = 0.06f, b = Mathf.Min(k.b, 0.30f), depth = Mathf.Min(0.034f, 0.016f + 0.0018f * inc.dv), reach = 0.13f,
                                 kind = Groove, tint = k.tint, seed = (inc.hitId * 17 & 0xffff) / 4096f });
                at = l.Count - 1;
            }
            var g = l[at];
            float mid = Vector3.Dot(g.p, U), a0 = Mathf.Min(mid - g.a, lo - 0.05f), a1 = Mathf.Max(mid + g.a, hi + 0.05f);
            float end = Mathf.Abs(U.x) * half.x + Mathf.Abs(U.z) * half.z - 0.08f;
            a0 = Mathf.Max(a0, -end); a1 = Mathf.Min(a1, end);
            if (a1 - a0 < 2f * g.a + 0.16f) return false;          // (a hand at a time: each step bends the body once more)
            g.p += U * ((a0 + a1) * 0.5f - mid);
            g.a = (a1 - a0) * 0.5f;
            l[at] = g;
            if (Application.isPlaying) LastBlow = Time.time;
            return true;
        }
        /// <summary><see cref="Dent.kind"/> of a scrape's groove.</summary>
        public const int Groove = 2;

        // ================= crushed between two things =================
        /// <summary>
        /// One car's contacts, held: what presses on it now and how hard. Two of them pushing against each other through
        /// the car is a CRUSH: both sides give way, the crush runs to the car's middle, and it goes on while the press
        /// lasts. A car standing against a wall and struck from the other side has no speed on the wall's side at all,
        /// so this reads the push itself (the contact's impulse, over a tenth of a second), not a closing speed.
        /// </summary>
        public sealed class Press
        {
            sealed class Touch
            {
                public int id;
                public Vector3 n;          // the push on the car, world
                public float j, t;         // its impulse over the last tenth of a second; when last felt
                public Blow k;
                public string what;
                public bool narrow, wall;
                // rubbing: where it first touched, how much so far, and the incident it is booked in
                public Blow first;
                public Vector3 nL;
                public float rub, dv, path, born;
                public Vector3 slide;      // the way the other thing goes along this body, body frame, unit
                public Incident inc;
                public bool over;
            }
            readonly List<Touch> touches = new List<Touch>();
            Blow ka, kb;
            float since = -100f, last = -100f, peak;
            Vector3 axis;
            const float Memory = 0.10f;

            /// <summary>A bench's: every contact step in words, before any rule has looked at it (null in the game).</summary>
            public static List<string> Told;
            /// <summary>Crushes found (tests, the census).</summary>
            public int Count;

            public void Feel(Collision c, float now, ICrashBook book)
            {
                CrashCost.In("press");
                Weigh(c, now, book);
                CrashCost.Out();
            }

            void Weigh(Collision c, float now, ICrashBook book)
            {
                float jj = c.impulse.magnitude, m = book.BookMass;
                if (Told != null)
                {
                    Vector3 nn = Normal(c), vv = c.relativeVelocity;
                    Told.Add($"{now:0.00} s, {(book is CrashTraffic ? "saloon" : "player")} on {(c.collider != null ? c.collider.name : "?")}: {c.contactCount} points, push {jj / m:0.000} m/s, from ({nn.x:0.0},{nn.y:0.0},{nn.z:0.0}), closing {Mathf.Abs(Vector3.Dot(vv, nn)):0.0}, slip {(vv - nn * Vector3.Dot(vv, nn)).magnitude:0.0}");
                }
                int id = c.collider != null ? c.collider.GetHashCode() : 0;
                Touch t = null;
                for (int i = touches.Count - 1; i >= 0; i--)
                {
                    if (touches[i].id == id) t = touches[i];
                    else if (now - touches[i].t > 0.4f) touches.RemoveAt(i);
                }
                if (t == null)
                {
                    if (jj < 0.05f * m && !Grazes(c)) return;            // a brush
                    Vector3 n0 = Normal(c);
                    if (n0 == Vector3.zero) return;
                    var f0 = book.BookFrame(out Vector3 c0);
                    t = new Touch { id = id, nL = f0.InverseTransformDirection(n0), what = c.collider != null ? c.collider.name : "?" };
                    CrashCost.Mark("whose touch");
                    t.first = Read(c, f0, c0, t.nL, false);
                    CrashCost.Mark("where, and what color");
                    t.born = now;
                    // (the thing came against the push it gives: that settles which way the measured speed counts)
                    Vector3 rel = c.relativeVelocity;
                    if (Vector3.Dot(rel, n0) < 0f) rel = -rel;
                    t.slide = f0.InverseTransformDirection(rel - n0 * Vector3.Dot(rel, n0)).normalized;
                    touches.Add(t);
                }
                t.j = t.j * Mathf.Exp(-(now - t.t) / Memory) + jj;
                t.t = now;
                bool only = jj < 0.02f * m;
                if (only && (t.over || !Grazes(c))) return;
                Vector3 n = Normal(c);
                if (n == Vector3.zero) return;
                t.n = n;
                Rub(t, c, jj, m, now, book);
                if (only) return;
                if (t.j < DentRules.SqueezeFrom * m) return;
                Touch o = null;
                foreach (var x in touches)
                    if (x != t && Vector3.Dot(x.n, t.n) < -0.5f && x.j * Mathf.Exp(-(now - x.t) / Memory) > DentRules.SqueezeFrom * m && (o == null || x.j > o.j)) o = x;
                var frame = book.BookFrame(out Vector3 centre);
                t.narrow = DamageModel.IsNarrow(c.collider);
                t.wall = c.rigidbody == null;
                t.k = Read(c, frame, centre, frame.InverseTransformDirection(t.n), t.narrow);
                if (o == null || !o.k.on) return;
                Squeeze(t, o, now, book, frame);
            }

            /// <summary>
            /// Side by side at speed and skin on skin, though nothing pushes (12-25, measured: 17 steps in a row with a push of
            /// 0.000 at 15.8 m/s, the wheels had taken it all): that scrapes too. The road under a car is no such thing.
            /// </summary>
            public static bool Grazes(Collision c)
            {
                if (c.relativeVelocity.sqrMagnitude < DentRules.GrazeSlip * DentRules.GrazeSlip) return false;
                // (a contact is reported a step ahead: the gap this step closes is no gap. 12-25: the saloon's first contact was 4 cm away)
                float dt = Time.fixedDeltaTime;
                for (int i = 0; i < c.contactCount; i++)
                {
                    var p = c.GetContact(i);
                    if (Mathf.Abs(p.normal.y) < 0.5f && p.separation < 0.012f + dt * Mathf.Abs(Vector3.Dot(c.relativeVelocity, p.normal))) return true;
                }
                return false;
            }

            static Vector3 Normal(Collision c)
            {
                Vector3 n = Vector3.zero;
                for (int i = 0; i < c.contactCount; i++) n += c.GetContact(i).normal;
                return n.sqrMagnitude < 1e-6f ? Vector3.zero : n.normalized;
            }

            /// <summary>
            /// A SCRAPE. The ledger reads a contact's first 0.2 s and its closing speed, and a car that brushes another at 2 m/s
            /// sideways while passing it at 16 is under every band there. What marks the metal is the rubbing: it adds up here
            /// for as long as the two touch, and once it is worth a light hit it is booked as one (glancing, its own light
            /// panel row), with a shallow dent where they met and the groove along the way (<see cref="Drag"/>).
            /// </summary>
            static void Rub(Touch t, Collision c, float jj, float m, float now, ICrashBook book)
            {
                if (t.over || Mathf.Abs(t.n.y) > 0.6f) return;        // (the road under it; its roof on the road)
                Vector3 v = c.relativeVelocity;
                float slip = (v - t.n * Vector3.Dot(v, t.n)).magnitude;
                if (slip < DentRules.RubSlip) return;
                t.rub += jj / m * slip;
                // a push that is only just there leaves its mark by the way it goes, a hard one by its work
                if (slip >= DentRules.GrazeSlip && Mathf.Abs(t.nL.y) < 0.5f) t.path = Mathf.Max(t.path, DentRules.GrazePath(slip, now - t.born));
                float dv = Mathf.Max(DentRules.RubDv(t.rub), DentRules.GrazeDv(t.path));
                if (dv < DentRules.RubFrom) return;
                if (t.inc == null || now - t.inc.tLast > DamageModel.MergeSeconds)
                {
                    if (!DamageModel.Classify(book.BookShell, t.first.p, t.nL, book.BookUpright, out int zone, out int side, out int corner, t.first.p.y - t.first.b, t.n.y) ||
                        zone == DamageModel.ZUnder || zone == DamageModel.ZRoof) { t.over = true; return; }
                    // (rubbed along its side: that side's row, whichever corner touched first)
                    if (zone == DamageModel.ZCorner && Mathf.Abs(t.nL.x) > 0.7f) { zone = DamageModel.ZSide; corner = -1; side = t.nL.x > 0f ? -1 : 1; }
                    t.inc = book.BookOpen(zone, side, corner, now, false, true, t.what, c.rigidbody == null);
                    CrashCost.Mark("incident opened");
                    if (t.inc == null) { t.over = true; return; }
                }
                bool grew = !t.inc.rubbed;
                t.inc.rubbed = true;
                book.BookHit(t.inc, grew ? Mathf.Max(dv, t.inc.dv + 0.01f) : dv, now);      // (at least once more: its row)
                CrashCost.Mark("hit booked");
                if (t.inc.band <= 0) return;
                if (grew || dv > t.dv + 0.3f)
                {
                    t.dv = dv;
                    float depth = DentRules.Depth(t.inc.zone, dv, false, true);
                    if (t.first.on && depth >= 0.006f) grew |= Put(t.inc, ref t.first, depth, 0f, 0);
                }
                var frame = book.BookFrame(out Vector3 centre);
                grew |= Drag(c, frame, centre, book.BookShell.half, t.inc, t.first);
                if (t.path >= DentRules.GrazeFrom) grew |= Along(t, book.BookShell.half);
                grew |= Deeper(t);
                CrashCost.Mark("dents");
                if (grew) book.BookShape();
                CrashCost.Mark("shape asked");
            }

            /// <summary>A graze's groove: from where the two met, along the way the other one went, as far as it got.</summary>
            static bool Along(Touch t, Vector3 half)
            {
                if (!t.first.on || t.inc.dents == null && t.inc.band <= 0) return false;
                Vector3 n = t.nL;
                Vector3 D = Mathf.Abs(n.x) * half.z > Mathf.Abs(n.z) * half.x ? new Vector3(Mathf.Sign(n.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(n.z));
                Vector3 U = Vector3.Cross(Vector3.up, D);
                float way = Vector3.Dot(t.slide, U);
                if (Mathf.Abs(way) < 0.3f) return false;
                if (t.inc.dents == null) t.inc.dents = new List<Dent>(2);
                var l = t.inc.dents;
                float end = Mathf.Abs(U.x) * half.x + Mathf.Abs(U.z) * half.z - 0.08f, from = Mathf.Clamp(Vector3.Dot(t.first.p, U), -end, end);
                float to = Mathf.Clamp(from + Mathf.Sign(way) * t.path, -end, end);
                float a0 = Mathf.Min(from, to) - 0.05f, a1 = Mathf.Max(from, to) + 0.05f;
                int at = l.FindIndex(e => e.kind == Groove && Vector3.Dot(e.d, D) > 0.5f);      // (this face's own groove: one scrape may run on two)
                if (at >= 0)
                {
                    float m0 = Vector3.Dot(l[at].p, U);
                    a0 = Mathf.Min(a0, m0 - l[at].a); a1 = Mathf.Max(a1, m0 + l[at].a);
                    if (a1 - a0 < 2f * l[at].a + 0.16f) return false;
                }
                else if (l.Count >= DentsPerIncident || a1 - a0 < 0.2f) return false;
                var g = at >= 0 ? l[at] : new Dent { p = t.first.p, d = D, b = 0.12f, depth = DentRules.GrazeDepth, reach = 0.13f, kind = Groove, tint = t.first.tint, seed = (t.inc.hitId * 17 & 0xffff) / 4096f };
                g.p += U * ((a0 + a1) * 0.5f - Vector3.Dot(g.p, U));
                g.a = (a1 - a0) * 0.5f;
                if (at >= 0) l[at] = g; else l.Add(g);
                if (Application.isPlaying) LastBlow = Time.time;
                return true;
            }

            /// <summary>Pressed on as it slid: the groove a mere brush began goes deeper and wider, down to bare metal (a door along
            /// a wall at 60 mph showed no more than two cars that touched mirrors, 12-25).</summary>
            static bool Deeper(Touch t)
            {
                if (t.inc.dents == null) return false;
                int at = t.inc.dents.FindIndex(e => e.kind == Groove && Vector3.Dot(e.d, t.nL) > 0.3f);
                if (at < 0) return false;
                var g = t.inc.dents[at]; float hard = DentRules.RubHard(t.rub), depth = Mathf.Lerp(DentRules.GrazeDepth, 0.021f, hard);
                if (depth < g.depth + 0.003f) return false;       // (a step at a time: each bends the body once more)
                g.depth = depth; g.b = Mathf.Max(g.b, Mathf.Lerp(0.12f, 0.22f, hard)); t.inc.dents[at] = g;
                return true;
            }

            void Squeeze(Touch t, Touch o, float now, ICrashBook book, Transform frame)
            {
                float m = book.BookMass;
                float sq = Mathf.Min(t.j, o.j * Mathf.Exp(-(now - o.t) / Memory)) / m;
                Vector3 ax = frame.InverseTransformDirection((t.n - o.n).normalized);
                if (now - last > 0.5f || Mathf.Abs(Vector3.Dot(ax, axis)) < 0.7f) { since = now; peak = 0f; ka = t.k; kb = o.k; axis = ax; Count++; }
                last = now;
                peak = Mathf.Max(peak, sq);
                var half = book.BookShell.half;
                float along = 2f * (Mathf.Abs(ax.x) * half.x + Mathf.Abs(ax.y) * half.y + Mathf.Abs(ax.z) * half.z);
                float depth = DentRules.SqueezeDepth(along, peak, now - since);
                if (depth < 0.01f) return;
                bool same = Vector3.Dot(ka.d, t.k.d) > 0f;
                bool a = Side(ref ka, same ? t : o, depth, along * 0.5f, sq, now, book);
                bool b = Side(ref kb, same ? o : t, depth, along * 0.5f, sq, now, book);
                if (a || b) book.BookShape();
            }

            static bool Side(ref Blow k, Touch t, float depth, float reach, float sq, float now, ICrashBook book)
            {
                k.a = Mathf.Max(k.a, t.k.a); k.b = Mathf.Max(k.b, t.k.b);
                // the ground under a car crushed from above takes no dent
                if (!DamageModel.Classify(book.BookShell, k.p, k.d, book.BookUpright, out int zone, out int side, out int corner, k.p.y - k.b, t.n.y)) return false;
                if (zone == DamageModel.ZUnder) return false;
                var inc = book.BookOpen(zone, side, corner, now, t.narrow, false, t.what);
                if (inc == null) return false;
                if (t.wall) depth *= DentRules.AgainstWall;
                book.BookHit(inc, DentRules.DvFor(zone, depth), now);
                if (inc.band <= 0) return false;
                return Put(inc, ref k, depth, reach, 1);
            }
        }

        // ================= what a car's dents are =================
        /// <summary>The panel rows: while one stands for a place, that place is bent.</summary>
        static bool Bodywork(string id) { id = VisualOnly.BaseOf(id); return id == DamageModel.PanelId || id == DamageModel.BarId || id == DamageModel.GlassId; }

        internal static bool Stands(OwnedCar car, CarEvent e) => Row(car, e) != null;

        /// <summary>The row that keeps this event's dents on the car, or null: straightened.</summary>
        static CarFault Row(OwnedCar car, CarEvent e)
        {
            if (car.faults == null) return null;
            float x = e.dents.Count > 0 ? e.dents[0].p.x : 0f;
            CarFault row = null;
            foreach (var f in car.faults)
            {
                if (f == null || !Bodywork(f.id) || f.zone1 != e.zone1) continue;
                if (e.zone1 == DamageModel.ZCorner && f.corner1 != e.corner1) continue;
                if (e.zone1 == DamageModel.ZSide && f.hitSide != 0 && f.hitSide * x < 0f) continue;
                if (f.patched && VisualOnly.BaseOf(f.id) == DamageModel.PanelId) return f;   // (life148: the metal was beaten back)
                if (row == null) row = f;
            }
            return row;
        }

        /// <summary>(life148, EventGap) A dent as it stands: beaten back at a track for the next race, it is less deep, and what hung
        /// on the metal is back on its fastenings.</summary>
        static Dent Beaten(Dent d, CarFault row) { if (row != null && row.patched && VisualOnly.BaseOf(row.id) == DamageModel.PanelId) d.depth *= EventGap.Beaten; return d; }

        /// <summary>A repair straightens for good: dents whose row is gone leave the car's history (before a new hit can
        /// bring the row back).</summary>
        public static void Prune(OwnedCar car)
        {
            if (car == null || car.history == null) return;
            foreach (var e in car.history)
                if (e != null && e.dents != null && e.dents.Count > 0 && !Stands(car, e)) e.dents.Clear();
        }

        /// <summary>Every dent of a car: its own (<paramref name="car"/>, null for none) and a drive's under way, as they
        /// stood at game time <paramref name="upTo"/> (a replay).</summary>
        public static void DentsOf(OwnedCar car, List<Incident> drive, float upTo, Vector3 half, List<Dent> into)
        {
            into.Clear();
            if (!On) return;
            if (car != null)
            {
                if (car.history != null)
                    foreach (var e in car.history)
                        if (e != null && e.dents != null && e.dents.Count > 0)
                        {
                            var row = Row(car, e);
                            if (row != null) foreach (var d in e.dents) into.Add(Beaten(d, row));
                        }
                if (car.faults != null)
                    foreach (var f in car.faults)
                        if (f != null && VisualOnly.BaseOf(f.id) == DamageModel.PanelId && !Drawn(car, f)) into.Add(Beaten(FromRow(f, half), f));
            }
            if (drive != null)
                foreach (var inc in drive)
                    if (inc.dents != null && inc.t0 <= upTo && inc.outcome.Any &&
                        (car == null || car.history == null || !car.history.Exists(e => e != null && e.hitId == inc.hitId))) into.AddRange(inc.dents);
            while (into.Count > DentsPerCar)
            {
                int s = 0;
                for (int i = 1; i < into.Count; i++) if (into[i].depth < into[s].depth) s = i;
                into.RemoveAt(s);
            }
        }

        static bool Drawn(OwnedCar car, CarFault f)
        {
            if (car.history == null) return false;
            foreach (var e in car.history)
            {
                if (e == null || e.dents == null || e.dents.Count == 0 || e.zone1 != f.zone1) continue;
                if (f.zone1 == DamageModel.ZCorner && f.corner1 != e.corner1) continue;
                if (f.zone1 == DamageModel.ZSide && f.hitSide != 0 && f.hitSide * e.dents[0].p.x < 0f) continue;
                return true;
            }
            return false;
        }

        /// <summary>A row from before this (or a car bought with it): the dent its zone, side and stage describe.</summary>
        public static Dent FromRow(CarFault f, Vector3 half)
        {
            int st = Mathf.Clamp(Mathf.RoundToInt(DamageBank.StageOf(f)), 1, 3);
            int h = f.hitId != 0 ? f.hitId : (f.zone1 * 7919 + f.hitSide * 104729 + f.corner1 * 1299709);
            float r = DentField.Noise((h & 1023) * 0.37f, 0.5f, 0.5f) * 2f - 1f;
            float depth = st == 1 ? 0.03f : st == 2 ? 0.09f : 0.20f;
            var k = new Dent { depth = depth, a = 0.30f + 0.10f * st, b = 0.28f, seed = (h & 0xffff) / 4096f };
            float low = -0.18f * half.y;
            if (f.zone1 == DamageModel.ZFront || f.zone1 == DamageModel.ZRear)
            {
                float z = f.zone1 == DamageModel.ZFront ? 1f : -1f;
                k.p = new Vector3(f.hitSide * 0.55f * half.x, low, z * half.z);
                k.d = new Vector3(-f.hitSide * 0.18f, 0f, -z).normalized;
                if (f.hitSide == 0) k.a = 0.75f * half.x;
            }
            else if (f.zone1 == DamageModel.ZCorner)
            {
                int c = Mathf.Clamp(f.corner1 - 1, 0, 3);
                float x = c % 2 == 0 ? -1f : 1f, z = c < 2 ? 1f : -1f;
                k.p = new Vector3(x * half.x, low, z * 0.66f * half.z);
                k.d = new Vector3(-x, 0f, -z * 0.5f).normalized;
            }
            else if (f.zone1 == DamageModel.ZRoof)
            {
                k.p = new Vector3(f.hitSide * 0.45f * half.x, half.y, r * 0.2f * half.z);
                k.d = Vector3.down; k.a = 0.5f; k.b = 0.6f; k.depth *= 0.8f;
            }
            else
            {
                float x = f.hitSide != 0 ? f.hitSide : r < 0f ? -1f : 1f;
                k.p = new Vector3(x * half.x, low, r * 0.35f * half.z);
                k.d = new Vector3(-x, 0f, 0f);
                k.a = 0.45f + 0.10f * st;
                k.depth *= 0.75f;
            }
            return k;
        }

        /// <summary>The dents' part of a view's "has this car changed" number.</summary>
        public static int Signature(OwnedCar car)
        {
            unchecked
            {
                int h = Flips * 131 + (On ? 7 : 0);
                if (On && car != null && car.history != null)
                    foreach (var e in car.history) if (e != null && e.dents != null) h = h * 31 + e.dents.Count + e.hitId;
                return h;
            }
        }

        /// <summary>The mesh's frame to the box frame, for a body standing in <paramref name="frame"/> (the car's own axes)
        /// with its box at <paramref name="boxCentre"/>.</summary>
        public static Matrix4x4 ToBox(Transform frame, Vector3 boxCentre, Matrix4x4 bodyToWorld) =>
            Matrix4x4.Translate(-boxCentre) * frame.worldToLocalMatrix * bodyToWorld;
    }
}
