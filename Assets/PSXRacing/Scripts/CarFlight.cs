using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CARS IN THE AIR AND CARS ON THEIR ROOFS (physics-1225). The owner, 2026-12-25: "a lot of AI cars flip randomly
    /// only open road for no apparent reason" and "sometimes my car launches unrealistically high on a collision (like
    /// 40ft into the air when hitting a curb)". Two jobs, on every car, player and rival:
    ///
    ///   1. THE LOG. One line for every flight that takes the car more than <see cref="SayGapM"/> off the ground
    ///      ([CarAir]) and for every roll past 90 degrees ([CarRoll]): where, how fast, how fast upward at take-off, what
    ///      it touched last and how hard that pushed it up, a planned mistake or not, put back on the road in the air or
    ///      not. His next log says by itself what threw a car.
    ///   2. THE NET. A contact of the body may stop a fall, and it may lift the car by a hop
    ///      (<see cref="NetUpMps"/>, about 3 ft); what it gives beyond that is taken off again, and said ([CarNet]).
    ///      The causes are cured where they are (GhostContactFilter's chin rule and its cap on upward push-outs, the rivals'
    ///      sweep in CarController.Awake); this only has to act when something new turns up. Wheels are not contacts: a
    ///      jump over a crest, off a ramp or a bank the tyres climbed is never touched.
    /// PSX_CARNET=0 switches the net off, the log stays.
    /// </summary>
    [DefaultExecutionOrder(-150)]   // before CarController: it sees the velocity the last step left
    public class CarFlight : MonoBehaviour
    {
        /// <summary>A flight worth a line: this much air under the car's lowest point (3 ft).</summary>
        public const float SayGapM = 0.914f;
        /// <summary>The most upward speed the body's contacts may add in one touch, m/s: a hop of 1.0 m (3.3 ft).</summary>
        public const float NetUpMps = 4.5f;
        /// <summary>Touches closer together than this are one touch (s).</summary>
        const float SameTouchS = 0.2f;
        /// <summary>A car grinding uphill along a wall gains climb the hill gives it, m/s per s.</summary>
        const float NetDriftMps2 = 6f;
        const int MaxLines = 60;
        const float Ft = 3.28084f, Mph = 2.236936f;

        public static bool NetOn = System.Environment.GetEnvironmentVariable("PSX_CARNET") != "0";
        /// <summary>Lines written and times the net acted since the scene began (the checks read them).</summary>
        public static int Flights, Rolls, NetActed;
        static int lines, sceneOf;

        CarController car; Rigidbody rb; BoxCollider box; AIDriver ai;
        int teleports;

        // the last touch of the body
        // (the collider is kept, not its name: Unity makes a new string for every name asked, at every touch of every step)
        Collider touchBy; string touchNone = "nothing yet"; float touchAt = -100f, touchUp, touchNy;
        string Touch0 => touchBy != null ? touchBy.name : touchNone;
        // this step's touches
        float stepUp; Collider stepBy; bool stepTouch; float stepNy;
        float vyBefore, netBase, netSaidAt = -100f;
        // the flight
        bool flying, saidLong, upsideSaid; float offAt, offVy, offSpeed, peakGap, peakY, offY; Vector3 offPos; string offTouch; float offTouchAgo, offTouchUp, offTouchNy;
        bool nothingUnder;

        /// <summary>The highest gap under the car in the flight it is in, or the last one (m).</summary>
        public float PeakGapM => peakGap;

        void Awake()
        {
            car = GetComponent<CarController>(); rb = GetComponent<Rigidbody>(); box = GetComponent<BoxCollider>();
            int s = gameObject.scene.handle.GetHashCode();
            if (s != sceneOf) { sceneOf = s; lines = 0; }
        }

        void OnCollisionEnter(Collision c) => Touch(c);
        void OnCollisionStay(Collision c) => Touch(c);

        void Touch(Collision c)
        {
            if (rb == null || rb.isKinematic) return;
            int n = c.contactCount; if (n == 0) return;
            // the upward part of what this pair pushed: a point under the middle of the car pushes it up, one over it down
            float mid = box != null ? box.bounds.center.y : rb.worldCenterOfMass.y, up = 0f, w = 0f, ny = 0f;
            for (int i = 0; i < n; i++)
            {
                var p = c.GetContact(i); float j = p.impulse.magnitude; if (j < 1e-4f) continue;
                float a = Mathf.Abs(p.normal.y);
                up += (p.point.y < mid ? a : -a) * j; ny += a * j; w += j;
            }
            if (w <= 0f) return;                       // (dropped by the filter, or a predicted one that never closed)
            up /= rb.mass; ny /= w;
            float now = Time.fixedTime;
            if (now - touchAt > SameTouchS || up > touchUp) { touchUp = up; touchNy = ny; touchBy = c.collider; touchNone = "?"; }
            touchAt = now;
            stepUp += up;
            if (!stepTouch || up > 0f) { stepBy = c.collider; stepNy = ny; }
            stepTouch = true;
        }

        void FixedUpdate()
        {
            if (car == null || rb == null || rb.isKinematic) { flying = false; stepUp = 0f; stepTouch = false; stepBy = null; return; }
            float now = Time.fixedTime, dt = Time.fixedDeltaTime;
            if (car.TeleportCount != teleports)
            {
                teleports = car.TeleportCount;
                if (flying) Land(now, true);
                stepUp = 0f; stepTouch = false; stepBy = null; netBase = 0f; upsideSaid = false; touchAt = -100f; touchBy = null; touchNone = "nothing since it was put back";
            }
            Net(now, dt);
            vyBefore = rb.linearVelocity.y;

            // THE ROLL: once per time it goes over
            float upDot = transform.up.y;
            if (!upsideSaid && upDot < 0f) { upsideSaid = true; Rolls++; SayRoll(now); }
            else if (upsideSaid && upDot > 0.7f) upsideSaid = false;

            // THE FLIGHT: no wheel down and nothing touched since the last step
            bool air = !car.anyWheelGrounded && now - touchAt > dt * 1.5f;
            if (air)
            {
                Vector3 p = rb.position;
                if (!flying)
                {
                    flying = true; saidLong = false; nothingUnder = false;
                    offAt = now; offPos = p; offY = peakY = p.y; offVy = rb.linearVelocity.y; offSpeed = rb.linearVelocity.magnitude; peakGap = 0f;
                    offTouch = Touch0; offTouchAgo = now - touchAt; offTouchUp = touchUp; offTouchNy = touchNy;
                }
                peakY = Mathf.Max(peakY, p.y);
                Bounds b = box != null ? box.bounds : new Bounds(p, Vector3.one);
                if (Physics.Raycast(b.center, Vector3.down, out RaycastHit h, 300f, car.SuspensionMask, QueryTriggerInteraction.Ignore))
                    peakGap = Mathf.Max(peakGap, b.min.y - h.point.y);
                else nothingUnder = true;
                if (!saidLong && now - offAt > 5f) { saidLong = true; SayAir(now, "still in the air", false); }
            }
            else if (flying) Land(now, false);
        }

        void Net(float now, float dt)
        {
            float vy = rb.linearVelocity.y;
            if (stepTouch)
            {
                // a new touch starts from the climb the car already had (a hill's, a jump's)
                if (now - lastNetTouch > SameTouchS) netBase = Mathf.Max(vyBefore, 0f);
                else netBase = Mathf.MoveTowards(netBase, Mathf.Max(vy, 0f), NetDriftMps2 * dt);
                lastNetTouch = now;
                float over = Mathf.Min(vy - netBase - NetUpMps, stepUp);
                if (over > 0f)
                {
                    NetActed++;
                    if (NetOn) { var v = rb.linearVelocity; v.y -= over; rb.linearVelocity = v; }
                    if (now - netSaidAt > 1f)
                    {
                        netSaidAt = now;
                        Say($"[CarNet] {Who()} {Where(rb.position)}, {rb.linearVelocity.magnitude * Mph:0} mph: '{(stepBy != null ? stepBy.name : "?")}' threw it up at {vy * Ft:0.0} ft/s (normal {stepNy:0.00} up, {stepUp * Ft:0.0} ft/s in one step), " +
                            (NetOn ? $"cut to {(vy - over) * Ft:0.0}" : "left (PSX_CARNET=0)"));
                    }
                }
            }
            stepUp = 0f; stepTouch = false; stepBy = null;
        }
        float lastNetTouch = -100f;

        void Land(float now, bool putBack)
        {
            flying = false;
            if (peakGap > SayGapM || (putBack && now - offAt > 0.5f)) SayAir(now, putBack ? "put back on the road in the air" : "landed", putBack);
        }

        void SayAir(float now, string how, bool putBack)
        {
            if (!saidLong || how != "still in the air") Flights++;
            Say($"[CarAir] {Who()} left the ground {Where(offPos)} at {offSpeed * Mph:0} mph, going up {offVy * Ft:0.0} ft/s; {Touched(offTouch, offTouchAgo, offTouchUp, offTouchNy)}; planned mistake: {Mistake()}. " +
                $"Highest {peakGap * Ft:0.0} ft over the ground, {(peakY - offY) * Ft:0.0} ft over its take-off{(nothingUnder ? ", NO GROUND UNDER IT" : "")}; {how} after {now - offAt:0.0} s, {(offY - rb.position.y) * Ft:0.0} ft lower, " +
                $"coming down {-Mathf.Min(vyBefore, 0f) * Ft:0.0} ft/s; respawn: {(putBack ? "yes" : "no")}");
        }

        void SayRoll(float now)
        {
            Vector3 v = rb.linearVelocity; float slip = v.sqrMagnitude > 1f ? Mathf.Abs(Vector3.SignedAngle(transform.forward, v, transform.up)) : 0f;
            Say($"[CarRoll] {Who()} went over past 90 degrees {Where(rb.position)} at {v.magnitude * Mph:0} mph, {(flying ? $"{now - offAt:0.0} s in the air, up {offVy * Ft:0.0} ft/s at take-off" : "no flight before it")}, " +
                $"{slip:0} deg sideways, {Touched(Touch0, now - touchAt, touchUp, touchNy)}; planned mistake: {Mistake()}");
        }

        static string Touched(string what, float ago, float up, float ny) =>
            ago > 60f ? "touched nothing before" : $"last touched '{what}' {ago:0.00} s before (normal {ny:0.00} up, pushed it up {up * Ft:0.0} ft/s)";

        string Mistake() { if (ai == null) ai = GetComponent<AIDriver>(); return ai != null && ai.MistakeRecent ? "YES" : "no"; }

        string Who() { if (ai == null) ai = GetComponent<AIDriver>(); return (ai != null ? "rival " : "player ") + name.Replace(" Player", "").Replace(" AI", ""); }

        string Where(Vector3 p)
        {
            string s = $"at ({p.x:0}, {p.y:0.0}, {p.z:0})";
            var rm = RaceManager.Instance;
            if (rm != null && rm.path != null && rm.path.Count > 1)
            {
                int i = rm.path.NearestIndex(p);
                Vector3 r = Vector3.Cross(Vector3.up, rm.path.GetTangent(i)).normalized;
                s += $" wp {i}, {Mathf.Abs(Vector3.Dot(p - rm.path.GetPoint(i), r)) * Ft:0} ft off the centre, {(p.y - rm.path.GetPoint(i).y) * Ft:0} ft over the road's height";
            }
            return s + (car.onRoad ? ", last on the road" : ", last off the road");
        }

        static void Say(string line)
        {
            if (++lines > MaxLines) return;
            Debug.Log(lines == MaxLines ? line + " (no more of these lines this drive)" : line);
        }
    }
}
