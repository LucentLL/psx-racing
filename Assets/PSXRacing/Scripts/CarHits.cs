using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT HIT THIS CAR, AND WHAT IT LOST (12-25). In the owner's first race of PC143 the log said "hit front, delta-V 51.7"
    /// and not what he hit. One of these per car, player and rival, fed by <see cref="CollisionResponder"/>. Two jobs:
    ///
    ///   1. THE SPEED REALLY LOST. The pushes of everything the car touches, as directions, added up over
    ///      <see cref="RealS"/>: <see cref="LostNow"/>. A closing speed is what a contact promised; this is what the car
    ///      took. DamageRules reads it (LAB "realstop").
    ///   2. THE LOG. One line for each hard hit ([Hit]), for each flight that no hit explains ([CarAir]) and for each roll
    ///      past 90 degrees ([CarRoll]). The wording and the rules of the flight and the roll are PHYSICS' (physics-1225,
    ///      CarFlight, d3815220).
    ///
    /// NOTHING IS WRITTEN WHILE HE DRIVES: a hit copies numbers and the collider's reference into <see cref="book"/>. The
    /// text is made later (<see cref="Late"/>): at the pause, at the end of the race, or in a quiet frame some seconds on,
    /// one line a frame. Without a contact and with a wheel down a step costs four reads and nothing else.
    /// </summary>
    public sealed class CarHits
    {
        /// <summary>A crash is over within this time (s); a hit spread over several steps counts whole.</summary>
        public const float RealS = 0.3f;
        /// <summary>A hit worth a line: this much speed taken off the car, m/s (9 mph), or the race.</summary>
        public const float SayMps = 4f;
        /// <summary>A flight worth a line of its own: this much air under the car's lowest point (3 ft).</summary>
        public const float SayGapM = 0.914f;
        const float TouchEndS = 0.1f, SameHitS = 1f, HitFlightS = 0.6f, RipeS = 8f, LatestS = 20f;
        const int MaxLines = 60, MaxRivalLines = 40, Size = 48;
        const float Ft = 3.28084f, Mph = 2.236936f;

        // ================= the book =================
        sealed class Rec
        {
            public int kind, id;                 // 1 hit, 2 flight, 3 roll
            public CarHits of;
            public float t, closing, since, sinceM, end;
            public Vector3 pos, v0, v1, lost, n, nLocal;
            public Collider col;
            public Rigidbody body;
            public bool ended, mistake, onRoad, putBack, noGround;
            public int fail;
            // the flight that came of it, or that it is
            public float airS, airGap, airDown, airUp, touchUp, touchNy, slip;
        }
        static readonly Rec[] book = new Rec[Size];
        static int first, count, nextId, lines, rivalLines, missed, sceneOf, wroteIn = -1;
        static float anyTouch = -100f;
        static readonly StringBuilder sb = new StringBuilder(512);

        /// <summary>Lines written since the scene began, and hits / flights / rolls booked (the checks read them).</summary>
        public static int Lines => lines;
        public static int Hits, Flights, Rolls;
        /// <summary>The checks: every line as it is written.</summary>
        public static System.Action<string> Told;

        // ================= the car =================
        readonly CarController car;
        readonly Rigidbody rb;
        readonly CollisionResponder resp;
        readonly bool rival;
        BoxCollider box;
        AIDriver ai;
        int teleports;
        Vector3 vPrev;

        struct Push { public float t; public Vector3 v; }
        readonly Push[] ring = new Push[40];
        int at;
        /// <summary>The change of speed the pushes of the last <see cref="RealS"/> gave the car, as one direction (m/s).</summary>
        public float LostNow { get; private set; }
        /// <summary>The most of it at any moment of this drive.</summary>
        public float LostMost { get; private set; }
        /// <summary>The car's speed before this physics step.</summary>
        public Vector3 Before => vPrev;

        // the hit under way
        bool open; float openAt, topJ, closing, since, sinceM; Vector3 openPos, v0, sum, topN; Collider topCol; Rigidbody topBody; int failAt;
        // the last touch
        Collider lastCol; float lastTouch = -100f, touchUp, touchNy; Vector3 lastPos;
        // the last hit booked
        Rec last; int lastId;
        // the flight
        bool flying, inOpen, landedInOpen, upside, noGround; float offAt, offVy, offY, gap, offAgo, offUp, offNy, doneS, doneGap, doneDown; Vector3 offPos, offV; Collider offCol; Rec offHit; int offId;

        public CarHits(CarController car, Rigidbody rb, CollisionResponder resp)
        {
            this.car = car; this.rb = rb; this.resp = resp;
            box = resp.GetComponent<BoxCollider>();
            ai = resp.GetComponent<AIDriver>();
            rival = ai != null;
            int s = resp.gameObject.scene.handle.GetHashCode();
            if (s != sceneOf)
            {
                sceneOf = s;
                first = count = lines = rivalLines = missed = 0; Hits = Flights = Rolls = 0;
                for (int i = 0; i < Size; i++) if (book[i] != null) Clear(book[i]);
            }
        }

        // ================= contacts =================
        /// <summary>Every contact step of the body, before anybody else reads it.</summary>
        public void Touch(Collision c)
        {
            if (rb == null || rb.isKinematic) return;
            int n = c.contactCount;
            if (n == 0) return;
            float mid = box != null ? box.bounds.center.y : rb.worldCenterOfMass.y, w = 0f, up = 0f, ny = 0f;
            Vector3 push = Vector3.zero, all = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                var p = c.GetContact(i);
                Vector3 m = p.normal;
                float j = Mathf.Abs(Vector3.Dot(p.impulse, m));
                all += m;
                if (j < 1e-4f) continue;
                push += m * j; w += j;
                float a = Mathf.Abs(m.y);
                up += (p.point.y < mid ? a : -a) * j; ny += a * j;
            }
            if (w <= 0f)
            {
                // the pair pushed but its points do not say how much (CollisionResponder.Measure has the same case)
                if (c.impulse.sqrMagnitude < 1e-6f || all.sqrMagnitude < 1e-6f) return;
                Vector3 m = all.normalized;
                w = Mathf.Abs(Vector3.Dot(c.impulse, m));
                if (w <= 1e-4f) return;
                push = m * w; ny = Mathf.Abs(m.y) * w; up = m.y * w;
            }
            float inv = 1f / Mathf.Max(1f, rb.mass), now = Time.fixedTime;
            push *= inv; up *= inv; ny /= w;

            // what it lost in the last 0.3 s
            if (ring[at].t != now) { at = (at + 1) % ring.Length; ring[at].t = now; ring[at].v = Vector3.zero; }
            ring[at].v += push;
            Vector3 lost = Vector3.zero;
            for (int i = 0; i < ring.Length; i++) if (now - ring[i].t <= RealS && ring[i].t <= now) lost += ring[i].v;
            LostNow = lost.magnitude;
            if (LostNow > LostMost) LostMost = LostNow;

            if (!open)
            {
                open = true; openAt = now; openPos = rb.position; v0 = vPrev; sum = Vector3.zero; topJ = 0f; closing = 0f; topCol = null; topBody = null;
                since = now - lastTouch; sinceM = (rb.position - lastPos).magnitude; failAt = FailNow(); landedInOpen = false; inOpen = false;
            }
            sum += push;
            float jn = push.magnitude;
            if (jn > topJ)
            {
                topJ = jn; topCol = c.collider; topBody = c.rigidbody; topN = jn > 1e-6f ? push / jn : Vector3.up;
                closing = Mathf.Max(closing, Mathf.Abs(Vector3.Dot(c.relativeVelocity, topN)));
            }
            if (now - lastTouch > 0.2f || up > touchUp) { touchUp = up; touchNy = ny; }
            lastCol = c.collider; lastTouch = now; lastPos = rb.position; anyTouch = now;
        }

        int FailNow() => resp != null && resp.Damage != null ? resp.Damage.Failed : DamageRules.FailNone;

        // ================= every physics step =================
        public void Step()
        {
            if (rb == null || car == null) return;
            if (rb.isKinematic) { open = flying = false; return; }
            float now = Time.fixedTime;
            if (car.TeleportCount != teleports)
            {
                teleports = car.TeleportCount;
                if (open) CloseHit(now, vPrev);
                if (flying) Land(now, true);
                upside = false; lastTouch = -100f; lastCol = null; LostNow = 0f;
                for (int i = 0; i < ring.Length; i++) ring[i].t = -100f;
            }
            Vector3 v = rb.linearVelocity;
            if (open && (now - openAt >= RealS || now - lastTouch > TouchEndS)) CloseHit(now, v);
            float upDot = car.transform.up.y;
            if (!upside && upDot < 0f) { upside = true; BookRoll(now, v); }
            else if (upside && upDot > 0.7f) upside = false;
            // no wheel down and nothing touched since the last step
            if (!car.anyWheelGrounded && now - lastTouch > Time.fixedDeltaTime * 1.5f) Fly(now, v);
            else if (flying) Land(now, false);
            vPrev = v;
        }

        void CloseHit(float now, Vector3 v)
        {
            open = false;
            int fail = FailNow();
            bool ends = fail != DamageRules.FailNone && failAt == DamageRules.FailNone;
            if (sum.magnitude < SayMps && !ends) { inOpen = false; return; }
            if (last != null && last.id == lastId && last.col == topCol && openAt - last.end < SameHitS)
            {
                // the same thing a moment later: the same hit
                last.lost += sum; last.v1 = v; last.end = now; last.closing = Mathf.Max(last.closing, closing);
                if (ends) { last.ended = true; last.fail = fail; }
            }
            else
            {
                Hits++;
                last = Add(1); lastId = last.id;
                last.t = openAt; last.end = now; last.pos = openPos; last.v0 = v0; last.v1 = v; last.lost = sum; last.closing = closing;
                last.n = topN; last.nLocal = car.transform.InverseTransformDirection(topN); last.col = topCol; last.body = topBody;
                last.since = since; last.sinceM = sinceM; last.ended = ends; last.fail = fail; last.mistake = Mistake(); last.onRoad = car.onRoad;
            }
            if (inOpen && flying) { offHit = last; offId = lastId; }
            else if (landedInOpen) { last.airS = doneS; last.airGap = doneGap; last.airDown = doneDown; }
            inOpen = false;
        }

        void Fly(float now, Vector3 v)
        {
            Vector3 p = rb.position;
            if (!flying)
            {
                flying = true; noGround = false; offAt = now; offPos = p; offY = p.y; offV = v; offVy = v.y; gap = 0f;
                offCol = lastCol; offAgo = now - lastTouch; offUp = touchUp; offNy = touchNy;
                inOpen = open; offHit = null;
                if (!open && last != null && last.id == lastId && now - last.end < HitFlightS) { offHit = last; offId = lastId; }
            }
            Bounds b = box != null ? box.bounds : new Bounds(p, Vector3.one);
            if (Physics.Raycast(b.center, Vector3.down, out RaycastHit h, 300f, car.SuspensionMask, QueryTriggerInteraction.Ignore)) gap = Mathf.Max(gap, b.min.y - h.point.y);
            else noGround = true;
        }

        void Land(float now, bool putBack)
        {
            flying = false;
            float s = now - offAt, down = -Mathf.Min(vPrev.y, 0f);
            if (inOpen && open) { landedInOpen = true; doneS = s; doneGap = gap; doneDown = down; return; }
            if (offHit != null && offHit.id == offId) { offHit.airS = s; offHit.airGap = gap; offHit.airDown = down; offHit.putBack = putBack; offHit.noGround = noGround; return; }
            if (gap <= SayGapM && !(putBack && s > 0.5f)) return;
            Flights++;
            var r = Add(2);
            r.t = r.end = now; r.pos = offPos; r.v0 = offV; r.airUp = offVy; r.airS = s; r.airGap = gap; r.airDown = down; r.putBack = putBack; r.noGround = noGround;
            r.col = offCol; r.since = offAgo; r.touchUp = offUp; r.touchNy = offNy; r.mistake = Mistake(); r.onRoad = car.onRoad; r.sinceM = offY - rb.position.y;
        }

        void BookRoll(float now, Vector3 v)
        {
            Rolls++;
            var r = Add(3);
            r.t = r.end = now; r.pos = rb.position; r.v0 = v; r.airS = flying ? now - offAt : 0f; r.airUp = flying ? offVy : 0f;
            r.slip = v.sqrMagnitude > 1f ? Mathf.Abs(Vector3.SignedAngle(car.transform.forward, v, car.transform.up)) : 0f;
            r.col = lastCol; r.since = now - lastTouch; r.touchUp = touchUp; r.touchNy = touchNy; r.mistake = Mistake(); r.onRoad = car.onRoad;
        }

        bool Mistake() => ai != null && ai.MistakeRecent;

        Rec Add(int kind)
        {
            Rec r;
            if (count == Size) { missed++; r = new Rec(); }          // (48 unwritten: a pile-up of the whole field)
            else
            {
                int i = (first + count) % Size;
                r = book[i] ?? (book[i] = new Rec());
                Clear(r);
                count++;
            }
            r.kind = kind; r.id = ++nextId; r.of = this;
            return r;
        }

        static void Clear(Rec r)
        {
            r.id = 0; r.kind = 0; r.of = null; r.col = null; r.body = null; r.ended = r.mistake = r.onRoad = r.putBack = r.noGround = false; r.fail = 0;
            r.airS = r.airGap = r.airDown = r.airUp = r.touchUp = r.touchNy = r.slip = r.closing = r.since = r.sinceM = 0f;
            r.v0 = r.v1 = r.lost = r.n = r.nLocal = Vector3.zero;
        }

        // ================= the text, later =================
        /// <summary>Once a frame, whichever car asks first. Nothing booked: one comparison.</summary>
        public static void Late()
        {
            if (count == 0 || wroteIn == Time.frameCount) return;
            wroteIn = Time.frameCount;
            var rm = RaceManager.Instance;
            bool stopped = Time.timeScale == 0f, over = rm != null && rm.State == RaceManager.RaceState.Finished;
            if (stopped) { WriteAll(); return; }
            var r = book[first];
            float now = Time.fixedTime, age = now - r.end;
            bool quiet = now - anyTouch > 0.1f, still = r.of != null && r.of.flying && r.of.offHit == r;
            bool ripe = age > LatestS || (quiet && !still && (age > RipeS || (age > 2f && (over || (rm != null && rm.PlayerOut)))));
            if (ripe) WriteOne();
        }

        /// <summary>All of it now: the pause, the end of the scene.</summary>
        public static void WriteAll() { while (count > 0) WriteOne(); }

        static void WriteOne()
        {
            var r = book[first];
            first = (first + 1) % Size; count--;
            var h = r.of;
            if (h != null && h.car != null && lines < MaxLines && (!h.rival || rivalLines < MaxRivalLines))
            {
                lines++; if (h.rival) rivalLines++;
                sb.Clear();
                if (r.kind == 1) h.SayHit(r); else if (r.kind == 2) h.SayAir(r); else h.SayRoll(r);
                if (missed > 0) { sb.Append(" (").Append(missed).Append(" more had no room)"); missed = 0; }
                if (lines == MaxLines) sb.Append(" (no more of these lines this drive)");
                string s = sb.ToString();
                Debug.Log(s);
                Told?.Invoke(s);
            }
            Clear(r);
        }

        StringBuilder N(float v, string f = "0") => sb.Append(v.ToString(f, System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>The object's name is the one the scene was built with; the body it wears says which car it really is.</summary>
        void Who()
        {
            sb.Append(rival ? "rival " : "player ").Append(car.name.Replace(" Player", "").Replace(" AI", ""));
            var b = car.GetComponent<CarBody>();
            if (b != null && b.Def != null) sb.Append(" (body ").Append(b.Def.key).Append(')');
        }

        /// <summary>'Trunks' of 'Forest_12'; a car by its own name.</summary>
        void What(Collider c, Rigidbody body)
        {
            if (c == null) { sb.Append("something that is gone"); return; }
            var o = body != null ? body.GetComponent<CarController>() : null;
            if (o != null) { sb.Append("the car ").Append(o.name); return; }
            if (body != null) { sb.Append("the moving '").Append(body.name).Append('\''); if (c.transform != body.transform) sb.Append(" ('").Append(c.name).Append("')"); return; }
            sb.Append('\'').Append(c.name).Append('\'');
            var p = c.transform.parent;
            if (p != null) sb.Append(" of '").Append(p.name).Append('\'');
        }

        void Where(Rec r)
        {
            sb.Append(" at ("); N(r.pos.x).Append(", "); N(r.pos.y, "0.0").Append(", "); N(r.pos.z).Append(')');
            var rm = RaceManager.Instance;
            if (rm != null && rm.path != null && rm.path.Count > 1)
            {
                int i = rm.path.NearestIndex(r.pos);
                Vector3 side = Vector3.Cross(Vector3.up, rm.path.GetTangent(i)).normalized;
                sb.Append(" wp ").Append(i).Append(", "); N(Mathf.Abs(Vector3.Dot(r.pos - rm.path.GetPoint(i), side)) * Ft).Append(" ft off the centre");
            }
            sb.Append(r.onRoad ? ", last on the road" : ", last off the road");
        }

        static string Side(Vector3 n) =>
            n.y > 0.7f ? "from below" : n.y < -0.7f ? "from above" : Mathf.Abs(n.z) >= Mathf.Abs(n.x) ? (n.z < 0f ? "front" : "rear") : n.x > 0f ? "left side" : "right side";

        void SayHit(Rec r)
        {
            sb.Append("[Hit] "); Who(); sb.Append(" hit "); What(r.col, r.body); Where(r);
            Vector3 f = Vector3.ProjectOnPlane(r.v0, Vector3.up), n = Vector3.ProjectOnPlane(r.n, Vector3.up);
            sb.Append(", ").Append(Side(r.nLocal)).Append(": "); N(r.v0.magnitude * Mph).Append(" mph before, "); N(r.v1.magnitude * Mph).Append(" mph after, lost ");
            N(r.lost.magnitude * Mph).Append(" mph (delta-V "); N(r.lost.magnitude, "0.0").Append(" m/s, closing "); N(r.closing, "0.0").Append("), contact ");
            if (f.sqrMagnitude > 1f && n.sqrMagnitude > 0.01f) N(Vector3.Angle(f, n)).Append(" degrees to travel"); else sb.Append("no direction to travel");
            sb.Append(" (180 = square on, 90 = along it), normal "); N(r.n.y, "0.00").Append(" up");
            if (r.since < 60f) { sb.Append(", last touch "); N(r.since, "0.0").Append(" s and "); N(r.sinceM * Ft).Append(" ft before"); }
            else sb.Append(", nothing touched before");
            if (r.airS > 0.1f)
            {
                sb.Append("; then off the ground for "); N(r.airS, "0.0").Append(" s, "); N(r.airGap * Ft, "0.0").Append(" ft high").Append(r.noGround ? ", NO GROUND UNDER IT" : "");
                if (r.putBack) sb.Append(", put back on the road in the air"); else { sb.Append(", down at "); N(r.airDown * Ft, "0.0").Append(" ft/s"); }
            }
            else sb.Append(flying && offHit == r ? "; in the air as this was written" : "; stayed on the ground");
            if (r.mistake) sb.Append("; planned mistake: YES");
            sb.Append("; race over: ");
            if (r.ended) sb.Append("yes (").Append(DamageRules.FailName(r.fail)).Append(')'); else sb.Append("no");
        }

        void SayAir(Rec r)
        {
            sb.Append("[CarAir] "); Who(); sb.Append(" left the ground"); Where(r);
            sb.Append(" at "); N(r.v0.magnitude * Mph).Append(" mph, going up "); N(r.airUp * Ft, "0.0").Append(" ft/s; "); Touched(r);
            sb.Append("; planned mistake: ").Append(r.mistake ? "YES" : "no").Append(". Highest "); N(r.airGap * Ft, "0.0").Append(" ft over the ground").Append(r.noGround ? ", NO GROUND UNDER IT" : "");
            sb.Append(r.putBack ? "; put back on the road in the air after " : "; landed after "); N(r.airS, "0.0").Append(" s, "); N(r.sinceM * Ft, "0.0").Append(" ft lower, coming down "); N(r.airDown * Ft, "0.0").Append(" ft/s");
        }

        void SayRoll(Rec r)
        {
            sb.Append("[CarRoll] "); Who(); sb.Append(" went over past 90 degrees"); Where(r);
            sb.Append(" at "); N(r.v0.magnitude * Mph).Append(" mph, ");
            if (r.airS > 0f) { N(r.airS, "0.0").Append(" s in the air, up "); N(r.airUp * Ft, "0.0").Append(" ft/s at take-off"); } else sb.Append("no flight before it");
            sb.Append(", "); N(r.slip).Append(" deg sideways, "); Touched(r);
            sb.Append("; planned mistake: ").Append(r.mistake ? "YES" : "no");
        }

        void Touched(Rec r)
        {
            if (r.since > 60f) { sb.Append("touched nothing before"); return; }
            sb.Append("last touched "); What(r.col, null); sb.Append(' '); N(r.since, "0.00").Append(" s before (normal "); N(r.touchNy, "0.00").Append(" up, pushed it up "); N(r.touchUp * Ft, "0.0").Append(" ft/s)");
        }
    }
}
