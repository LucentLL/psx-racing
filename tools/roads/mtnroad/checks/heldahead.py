# heldahead.py <AIDriver.cs> : a rival that stands behind a car or a queue is not put back for 45 s, and none is put back in the player's sight within 300 ft
import sys; f=sys.argv[1]; b=open(f,'rb').read().decode('utf-8'); bom=b.startswith('\ufeff'); crlf='\r\n' in b; s=b.lstrip('\ufeff').replace('\r\n','\n')
def rep(a,n):
    global s
    assert s.count(a)==1,(s.count(a),a[:90]); s=s.replace(a,n)
rep("""        void UpdateRecovery(float dt, float speed, bool waiting)
        {
""","""        /// <summary>
        /// A STANDING CAR AHEAD IS A REASON TO WAIT (2026-12-29, the coordinator): since a rival waits behind a stopped car instead of
        /// ramming it, its "held" clock ran out at 13 to 28 s and it was set down past the block. A car that stands within
        /// <see cref="HeldAheadM"/> (30 ft) of its nose now stops the clocks until that has lasted <see cref="HeldAheadMaxS"/>. And no
        /// rival is put back within <see cref="NoResetNearM"/> (300 ft) of the player while he can see it or the place it would go to:
        /// it asks again as soon as he looks away. Both with <see cref="BackWaitOn"/>.
        /// </summary>
        const float HeldAheadM = 9.1f, HeldAheadMaxS = 45f, NoResetNearM = 91.4f;
        float aheadHeld; int aheadIdx = -99;
        static readonly Plane[] resetView = new Plane[6];

        /// <summary>A car that stands within 30 ft of this car's nose, in its way.</summary>
        bool StandsAhead()
        {
            var rm = RaceManager.Instance;
            if (rm != null)
                foreach (var o in rm.allCars)
                    if (o != null && o != car && StandsAt(o.transform.position, o.GetComponent<Rigidbody>())) return true;
            var ts = TrafficSystem.Instance;
            if (ts != null)
                foreach (var rb in ts.Obstacles)
                    if (rb != null && StandsAt(rb.position, rb)) return true;
            return false;
        }

        bool StandsAt(Vector3 at, Rigidbody rb)
        {
            Vector3 lo = transform.InverseTransformPoint(at);
            return lo.z > 0.5f && lo.z < HeldAheadM + 2f * CarHalfLenM && Mathf.Abs(lo.x) < 2.4f && Mathf.Abs(lo.y) < 3f &&
                   (rb == null || rb.linearVelocity.sqrMagnitude < 1f);
        }

        /// <summary>The player is near and has this car, or the road it would be set down on, in his picture.</summary>
        bool PlayerWouldSeeReset()
        {
            var rm = RaceManager.Instance; var cam = Camera.main;
            if (!BackWaitOn || OldRules || rm == null || rm.playerCar == null || rm.playerCar == car || cam == null) return false;
            Vector3 p = rm.playerCar.transform.position, there = path.GetPoint(path.Wrap(nearestIdx + Mathf.CeilToInt(20f / Mathf.Max(path.spacing, 0.5f))));
            bool near = (transform.position - p).sqrMagnitude < NoResetNearM * NoResetNearM, nearThere = (there - p).sqrMagnitude < NoResetNearM * NoResetNearM;
            if (!near && !nearThere) return false;
            GeometryUtility.CalculateFrustumPlanes(cam, resetView); var size = new Vector3(5f, 3f, 5f);
            return near && GeometryUtility.TestPlanesAABB(resetView, new Bounds(transform.position, size)) ||
                   nearThere && GeometryUtility.TestPlanesAABB(resetView, new Bounds(there, size));
        }

        void UpdateRecovery(float dt, float speed, bool waiting)
        {
""")
rep("""            if (RoundStandingOn && speed < 1f) standHeld += dt; else standHeld = 0f;
            bool heldOut = RoundStandingOn && standHeld > RoundHeldMaxS;
""","""            if (RoundStandingOn && speed < 1f) standHeld += dt; else standHeld = 0f;
            if (Mathf.Abs(nearestIdx - aheadIdx) * path.spacing > 16f) { aheadIdx = nearestIdx; aheadHeld = 0f; }   // it got somewhere: a new wait
            bool queued = BackWaitOn && !OldRules && RoundStandingOn && speed < 2f && !pinned && !flipped && StandsAhead();
            if (queued)
            {
                aheadHeld += dt; standHeld = 0f;
                if (aheadHeld < HeldAheadMaxS) { stuckTimer = Mathf.Min(stuckTimer, limit * 0.5f); crawlTimer = Mathf.Min(crawlTimer, CrawlSeconds * 0.5f); }
            }
            bool heldOut = RoundStandingOn && (standHeld > RoundHeldMaxS || queued && aheadHeld >= HeldAheadMaxS);
""")
rep("""crawlTimer > CrawlSeconds || heldOut || again)
            {
""","""crawlTimer > CrawlSeconds || heldOut || again)
            {
                if (PlayerWouldSeeReset()) return;   // the clocks stand where they are: asked again next tick
""")
rep("""                standHeld = 0f;
                stuckTimer = 0f;
""","""                standHeld = 0f; aheadHeld = 0f;
                stuckTimer = 0f;
""")
o=s.replace('\n','\r\n') if crlf else s
open(f,'wb').write((('\ufeff' if bom else '')+o).encode('utf-8')); print('ok',crlf)
