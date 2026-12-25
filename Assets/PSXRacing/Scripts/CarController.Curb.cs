using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NO LAUNCH OFF CURBS (physics-1225; the owner, 2026-12-25: "sometimes my car launches unrealistically high on a
    /// collision (like 40ft into the air when hitting a curb)"). A book of every force in every step (CurbForce, 200 starts a
    /// row) named two, each of which does it in ONE step; springs, dampers and rubber give the same 2 to 3 m/s to a car that
    /// hops three inches:
    ///   1. the suspension's hard stop. A wheel's ray that lands on a curb's sloped edge reads that face as a ramp that goes on
    ///      for ever, and the stop gave the car the whole climb: up to 3.9 m/s in a step. Now it takes the car's own fall out
    ///      whole, as ever, and of a face's climb no more than FaceRiseMps a step, where the ground turns up ABRUPTLY: more
    ///      than FaceKinkDeg from the plane this wheel has been riding on. That plane follows the ground, so a long steep
    ///      ramp is ridden after a tenth of a second.
    ///   2. the body's box on such a face: see GhostContactFilter.Curbs.cs.
    /// On a road, over a crest, off a jump and in a landing neither is asked: the same numbers, to the last bit.
    /// PSX_NO_LAUNCH: 1 = on, 0 = as before (a LAB row).
    /// </summary>
    public partial class CarController
    {
        /// <summary>LAB row MY CAR: NO LAUNCH OFF CURBS. For every car with this controller; can be flipped in a race.</summary>
        public static bool NoLaunchOn = System.Environment.GetEnvironmentVariable("PSX_NO_LAUNCH") != "0";

        const float FaceKinkDeg = 8f, FaceFollowDegPerS = 90f, FaceRiseMps = 1.5f, WallMps = 4f;
        /// <summary>How often the first rule acted since the program began (the checks read it).</summary>
        public static int FaceCount;
        /// <summary>The plane each wheel has been riding on (world).</summary>
        readonly Vector3[] ridePlane = { Vector3.up, Vector3.up, Vector3.up, Vector3.up };

        void FollowGround(int i, float dt)
        {
            if (wheelGrounded[i]) ridePlane[i] = Vector3.RotateTowards(ridePlane[i], wheelContacts[i].normal, FaceFollowDegPerS * Mathf.Deg2Rad * dt, 0f);
        }

        /// <summary>What the hard stop of wheel <paramref name="i"/> may ask for: on a face that came abruptly, the car's fall
        /// and a little of the climb.</summary>
        float FaceBias(int i, float bias, float falling, Vector3 mountVel, Vector3 along)
        {
            if (Vector3.Angle(wheelContacts[i].normal, ridePlane[i]) <= FaceKinkDeg) return bias;
            float fall = Mathf.Max(0f, -mountVel.y) * Mathf.Max(0f, along.y);
            if (falling <= fall || fall + FaceRiseMps - falling >= bias) return bias;
            FaceCount++; return fall + FaceRiseMps - falling;
        }

        /// <summary>Top of every physics step: tells the contact filter on what plane the tyres stand (last step's contacts;
        /// the lowest of them, so a curb under one wheel does not lift it). It is the plane the wheels ride on, not the car's
        /// own: a car that brakes hard has its nose 3 degrees down, 7 in at the bumper.</summary>
        void TellStand()
        {
            int g = 0; float low = float.PositiveInfinity; Vector3 at = Vector3.zero, up = Vector3.zero;
            if (NoLaunchOn)
            {
                for (int i = 0; i < 4; i++) if (wheelContacts[i].grounded) { g++; up += ridePlane[i]; }
                up = g > 0 ? up.normalized : Vector3.up;
                for (int i = 0; i < 4; i++)
                {
                    if (!wheelContacts[i].grounded) continue;
                    float h = Vector3.Dot(wheelContacts[i].point, up);
                    if (h < low) { low = h; at = wheelContacts[i].point; }
                }
            }
            GhostContactFilter.Stand(ghostBox, g >= 2, at, up, Body.mass, g >= 2 && WallNext(at, up));
        }

        const int GroundAndSolids = 1 << TreeTrunks.SolidLayer | 1 << 8 | 1;
        static readonly RaycastHit[] wallHits = new RaycastHit[8];
        /// <summary>Will the body meet something taller than a curb in the step to come: a barrier, a rail, a wall, a trunk, or
        /// a bank steeper than 26 degrees (it is not a curb, and stays what it was)? PhysX sweeps a body once a step: a weak
        /// push at the barrier's foot, or at a curb with a wall right behind it, would use that sweep up and the car could
        /// stand behind the wall (8 of 100 at 150 mph, 30 degrees). One box cast, 0.3 to 0.7 m over the plane the tyres ride
        /// on, along the way of one step and a half; not below WallMps.</summary>
        bool WallNext(Vector3 at, Vector3 up)
        {
            Vector3 v = Body.linearVelocity; float speed = v.magnitude; if (speed < WallMps || ghostBox == null) return false;
            Vector3 ahead = Vector3.ProjectOnPlane(Body.rotation * Vector3.forward, up); if (ahead.sqrMagnitude < 0.01f) return false;
            Vector3 c = Body.position + Body.rotation * ghostBox.center;
            c += up * (0.5f - Vector3.Dot(c - at, up)); Vector3 half = ghostBox.size * 0.5f; half = new Vector3(half.x - 0.05f, 0.2f, half.z - 0.05f);
            int n = Physics.BoxCastNonAlloc(c, half, v / speed, wallHits, Quaternion.LookRotation(ahead, up), speed * Time.fixedDeltaTime * 1.5f + 0.05f, GroundAndSolids, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (-Vector3.Dot(v, wallHits[i].normal) > WallMps && (wallHits[i].collider.gameObject.layer == TreeTrunks.SolidLayer || Vector3.Dot(wallHits[i].normal, up) < 0.9f)) return true;
            return false;
        }

        void ForgetGround(Quaternion rotation) { for (int i = 0; i < 4; i++) ridePlane[i] = rotation * Vector3.up; }
    }
}
