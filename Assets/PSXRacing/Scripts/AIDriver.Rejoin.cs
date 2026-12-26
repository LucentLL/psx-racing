using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// PUT BACK ONLY WHERE NOBODY IS COMING (airace2, 2026-12-25). A rival that spun or lay on its roof is put back on the road,
    /// standing still, at the first station with room for it; what was COMING up the road was never looked at. Uptown Loop, two
    /// races of 240 s: a Skyline put back 4 m in front of a Charger doing 85 km/h, a 180SX met one at 113, a Civic met one at 169:
    /// six of the rivals' retirements there were one car set down in front of another.
    ///
    /// Behind PSX_AI_REJOIN: a station counts only when every racer coming towards it could still stop (the player's car too),
    /// and the traffic behind it as well. When no station is free of that, the rival stays where it is and asks again four times
    /// a second: up to <see cref="RejoinHoldS"/> with the traffic, up to <see cref="RejoinRacersS"/> for the racers alone (a field goes past in
    /// that), then the old rule: no car stands there for good.
    /// The player's own reset: <see cref="PlayerRejoinOn"/>.
    /// </summary>
    public partial class AIDriver
    {
        public static bool RejoinOn = AIRoadGrip.Switch("PSX_AI_REJOIN", true);
        /// <summary>The player's own reset asks for the same gap, 2.5 s at most (RaceManager.HoldsReset), and where none came the
        /// others pass through him for a moment (<see cref="ResetPass"/>). On since 12-26: he was hit twice at 44 and 36 mph, half
        /// a second after his key.</summary>
        public static bool PlayerRejoinOn = AIRoadGrip.Switch("PSX_PLAYER_REJOIN", true);
        /// <summary>How long a rival may wait beside or on the road for a gap (s), and how often it asks.</summary>
        const float RejoinHoldS = 6f, RejoinRacersS = 12f, RejoinAgainS = 0.25f;
        /// <summary>What the car behind needs: its reaction (s), its braking (m/s2, a traffic car less), and room left over (m).</summary>
        const float RejoinReactS = 0.9f, RejoinBrake = 6.5f, RejoinTrafficBrake = 5f, RejoinRoomM = 10f;

        float rejoinSince = -1f, rejoinNext;
        /// <summary>For the harness: how often a rival waited for a gap, and how long in all (s).</summary>
        public int RejoinWaits { get; private set; }
        public float RejoinWaitedS { get; private set; }
        /// <summary>The longest of them, the last one, and how often it was set down with somebody coming after all (nothing free in <see cref="RejoinRacersS"/>).</summary>
        public float RejoinLongestS { get; private set; }
        public float RejoinLastS { get; private set; }
        public int RejoinForced { get; private set; }

        /// <summary>A wait is on and it is time to ask again. Off again when the car has got itself going meanwhile.</summary>
        bool RejoinDue(float speed, float alignment, bool flipped)
        {
            if (rejoinSince < 0f) return false;
            if (speed > 6f && alignment > 0.7f && !flipped) { rejoinSince = -1f; return false; }
            return Time.time >= rejoinNext;
        }

        /// <summary>RaceManager.RespawnOn found no station nobody is coming to: true = wait, false = it has waited long enough.
        /// <paramref name="racersToo"/>: true while traffic counts as well; afterwards the racers alone, a field long.</summary>
        internal bool RejoinWait(bool racersToo)
        {
            float now = Time.time;
            if (rejoinSince < 0f) { rejoinSince = now; RejoinWaits++; }
            if (now - rejoinSince >= (racersToo ? RejoinHoldS : RejoinRacersS)) return false;
            rejoinNext = now + RejoinAgainS;
            return true;
        }

        /// <summary>It is back on the road.</summary>
        internal void Rejoined(bool forced)
        {
            RejoinLastS = rejoinSince >= 0f ? Time.time - rejoinSince : 0f;
            RejoinWaitedS += RejoinLastS; RejoinLongestS = Mathf.Max(RejoinLongestS, RejoinLastS); if (forced) RejoinForced++;
            rejoinSince = -1f;
        }

        struct Coming { public int at; public float along; }
        static readonly List<Coming> coming = new List<Coming>(8);
        static readonly Collider[] behind = new Collider[48];

        /// <summary>Before the walk: where on this path every other racer is, and how fast along it.</summary>
        internal static void RejoinLook(CarController car, TrackPath path)
        {
            coming.Clear();
            var rm = RaceManager.Instance;
            if (rm == null) return;
            foreach (var o in rm.allCars)
            {
                if (o == null || o == car || o.Body == null) continue;
                Vector3 v = o.Body.linearVelocity;
                if (v.sqrMagnitude < 9f) continue;
                int i = path.NearestIndex(o.transform.position, -1);
                if ((path.GetPoint(i) - o.transform.position).sqrMagnitude > 25f * 25f) continue;   // not on this road
                coming.Add(new Coming { at = i, along = Vector3.Dot(v, path.GetTangent(i)) });
            }
        }

        /// <summary>Who is coming to this station too fast to stop: 2 a racer, 1 a traffic car, 0 nobody.</summary>
        internal static int RejoinDanger(CarController car, TrackPath path, int idx, Vector3 at)
        {
            int n = path.Count; float step = Mathf.Max(path.spacing, 0.5f);
            foreach (var c in coming)
            {
                int d = idx - c.at;                                        // stations it still has to go
                if (!path.HasEnds) d = (d % n + n + n / 2) % n - n / 2;
                float dist = d * step, v = c.along;
                if (v < 0f) { dist = -dist; v = -v; }                      // it comes the wrong way
                if (v > 3f && dist > -5f && dist < RejoinRoomM + v * RejoinReactS + v * v / (2f * RejoinBrake)) return 2;
            }
            const float Half = 30f;
            Vector3 t = path.GetTangent(idx);
            int hits = Physics.OverlapBoxNonAlloc(at - t * Half + Vector3.up, new Vector3(1.9f, 1.5f, Half), behind,
                                                  Quaternion.LookRotation(t, Vector3.up), ~0, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < hits; k++)
            {
                var rb = behind[k] != null ? behind[k].attachedRigidbody : null;
                if (rb == null || rb == car.Body) continue;
                float v = Vector3.Dot(rb.linearVelocity, t), dist = Vector3.Dot(at - rb.position, t);
                if (v > 2f && dist < 6f + v * RejoinReactS + v * v / (2f * RejoinTrafficBrake)) return 1;
            }
            return 0;
        }
    }
}
