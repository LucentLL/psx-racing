using System.Threading;
using Unity.Collections;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// PUSHED AT THE BUMPER, NOT AT THE ROOF (physics-1226, step two of the crashes; LAB row CRASHES: PUSHED AT BUMPER HEIGHT).
    /// A car's body is a plain box, 1 m high, with an upright front. When the nose is 2 or 3 degrees down (he brakes), only its
    /// UPPER front edge meets a wall or a wreck, 1.3 m above the road, and his centre of mass is at 0.47 m. The push is
    /// level, but its lever is 85 cm: it turns him nose up, the tail is slammed down, and the hard stop of the rear springs
    /// throws him up (4.8 m/s in one step; 834 kg car, braking into a wall at 80 mph: 3 of 64 on the roof, 5.4 ft). The thing he hits
    /// is turned over the same way. A real car meets a wall with its bumper beam, and folds.
    /// So a level push that is a crash acts no higher than LeverM above the centre of mass (the higher one of two racers).
    /// Its place across and its strength stay the engine's own; a lower one stays where it is, and so does every push that
    /// is not level: a car that comes down on another, a road, a ramp, a landing, and every push of a front that meets the wall as a whole. A scrape along a wall is no crash and keeps its place.
    /// </summary>
    public static partial class GhostContactFilter
    {
        /// <summary>How many contacts were lowered since the program began.</summary>
        public static int LowCount;
        /// <summary>LevelN: more upright than this is no level push. CrashMps: what the contact could give in this step (closing speed
        /// and push-out) from which on it is a crash. MovedMm: two contacts above each other stay two.</summary>
        const float LeverM = 0.10f, LevelN = 0.5f, CrashMps = 5f, MovedMm = 0.001f;

        struct Moved { public EntityId a, b; public Vector3 now, was; }
        static readonly Moved[] moved = new Moved[256];
        static int movedNext = -1;

        /// <summary>Worker thread, after the rules that turn a push.</summary>
        static void LowPush(NativeArray<ModifiableContactPair> pairs, Entry[] reg, int n, bool ccd)
        {
            for (int p = 0, len = pairs.Length; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p]; EntityId ia = pair.colliderEntityId, ib = pair.otherColliderEntityId; float top = float.NegativeInfinity;
                bool slot = false; int racers = 0;
                for (int k = 0; k < n; k++) if (reg[k].id == ia || reg[k].id == ib) { racers++; top = Mathf.Max(top, reg[k].comY + LeverM); slot |= reg[k].step < reg[k].slotTo; }
                if (float.IsNegativeInfinity(top) || slot && (pair.bodyEntityId == EntityId.None || pair.otherBodyEntityId == EntityId.None)) continue;   // (between two barriers: the engine's own, as with step one)
                Vector3 v = (pair.bodyEntityId != EntityId.None ? pair.bodyVelocity : Vector3.zero) - (pair.otherBodyEntityId != EntityId.None ? pair.otherBodyVelocity : Vector3.zero);
                // The whole front against it, a point under his centre of mass as well: the engine balances the two itself, and the upper one is what
                // stops a tail that a curb has just thrown up (100 mph, a curb 4 m before a parked car: 6 of 64 over 3 ft without this line, none with it).
                // A traffic car or a wreck has its middle far higher than he has (0.8 m): pushed at 0.5 m it is turned TOWARD him and climbs over his hood
                // (he at 100 mph, a car across his way at 20: 28 of 144 on the roof, 1 since). So there any level point below his own line is enough.
                bool body = racers == 1 && pair.bodyEntityId != EntityId.None && pair.otherBodyEntityId != EntityId.None; float under = body ? top : top - 2f * LeverM;
                bool whole = false; for (int i = 0, cc = pair.contactCount; i < cc && !whole; i++) whole = pair.GetPoint(i).y < under && Mathf.Abs(pair.GetNormal(i).y) < LevelN;
                if (whole) continue;
                for (int i = 0, cc = pair.contactCount; i < cc; i++)
                {
                    Vector3 toA = ccd ? -pair.GetNormal(i) : pair.GetNormal(i), at = pair.GetPoint(i);
                    if (at.y <= top || Mathf.Abs(toA.y) >= LevelN) continue;
                    if (-Vector3.Dot(v, toA) + Mathf.Clamp(-pair.GetSeparation(i) / stepS, 0f, PushOutMps) < CrashMps) continue;
                    Vector3 low = new Vector3(at.x, top - i * MovedMm, at.z); pair.SetPoint(i, low);
                    moved[Interlocked.Increment(ref movedNext) & 255] = new Moved { a = ia, b = ib, now = low, was = at }; Interlocked.Increment(ref LowCount);
                }
            }
        }

        /// <summary>MAIN THREAD, in OnCollisionEnter or OnCollisionStay: the place where the two bodies touched, for dents, sparks and scuffs. The
        /// engine's contact point is the place the push acted at, and the rule above may have lowered it.</summary>
        public static Vector3 PointOf(Collision c, int i)
        {
            ContactPoint q = c.GetContact(i); Vector3 at = q.point; if (movedNext < 0 || q.thisCollider == null || q.otherCollider == null) return at;
            EntityId a = q.thisCollider.GetEntityId(), b = q.otherCollider.GetEntityId(); float near = 4e-6f; Vector3 was = at;
            for (int k = 0; k < moved.Length; k++)
            {
                ref Moved m = ref moved[k]; if (!(m.a == a && m.b == b || m.a == b && m.b == a)) continue;
                float d = (m.now - at).sqrMagnitude; if (d < near) { near = d; was = m.was; }
            }
            return was;
        }
    }
}
