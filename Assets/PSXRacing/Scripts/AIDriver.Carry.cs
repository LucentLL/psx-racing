using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A RIVAL NEVER FALLS THROUGH A CITY TILE THAT IS NOT STANDING (airace2, 2026-12-25; for PC144). A city race stands its whole
    /// course before the countdown (CityWorld.PreloadCourse), but a rival on a road of its own (a checkpoint race) or on a slow
    /// machine can reach a tile the streaming has not stood yet: there is nothing under it, and it falls until it is put back.
    ///
    /// Behind PSX_AI_CARRY, OFF: from 0.6 s before such a tile the rival is carried along its road at the speed it had, in its
    /// place across the road and at the road's height, without its tyres; as soon as the ground stands under it and ahead of it,
    /// it drives on. Only on its own road, only while it races, only in the streamed city.
    /// </summary>
    public partial class AIDriver
    {
        public static bool CarryOn = AIRoadGrip.Switch("PSX_AI_CARRY", false);
        /// <summary>For the harness: how often, and for how long in all (s).</summary>
        public int Carries { get; private set; }
        public float CarriedS { get; private set; }

        const float CarryLookS = 0.6f, CarryLookM = 6f, CarryRoadM = 14f, CarryTurnDegS = 120f, CarryJumpM = 3f;
        bool carried; float carryAt, carryLat, carryUp, carrySpeed;

        static bool CarryStands(City.CityWorld w, Vector3 p) => w.TileLive(new Vector2(p.x, p.z));

        /// <summary>One tick: true while the car is carried (its driver has nothing to do then).</summary>
        bool CarryStep(float dt)
        {
            var w = City.CityWorld.Active; var rb = car != null ? car.Body : null;
            if (w == null || w.Map == null || rb == null) { carried = false; return false; }
            Vector3 p = rb.position, t = path.GetTangent(nearestIdx);
            Vector3 v = carried ? t * carrySpeed : rb.linearVelocity; v.y = 0f;
            bool ground = CarryStands(w, p) && CarryStands(w, p + v * CarryLookS + v.normalized * CarryLookM);
            if (ground)
            {
                if (carried) { rb.linearVelocity = t * carrySpeed; rb.angularVelocity = Vector3.zero; carried = false; }
                return false;
            }
            if (!carried)
            {
                Vector3 off = p - path.GetPoint(nearestIdx), right = Vector3.Cross(Vector3.up, t).normalized;
                if (new Vector2(off.x, off.z).sqrMagnitude > CarryRoadM * CarryRoadM) return false;   // not on its road: the recovery's job
                carried = true; Carries++;
                carryAt = nearestIdx + Vector3.Dot(off, t) / Mathf.Max(path.spacing, 0.5f);
                carryLat = Vector3.Dot(off, right);
                carryUp = Mathf.Clamp(off.y, 0.1f, 1f);                                              // (one that has begun to fall comes back up)
                carrySpeed = Mathf.Max(0f, Vector3.Dot(rb.linearVelocity, t));
            }
            if (path.HasEnds && carryAt >= path.Count - 2) { carried = false; return false; }
            CarriedS += dt;
            carryAt += carrySpeed * dt / Mathf.Max(path.spacing, 0.5f);
            int i = Mathf.FloorToInt(carryAt); float f = carryAt - i;
            Vector3 a = path.GetPoint(i), b = path.GetPoint(i + 1), dir = path.GetTangent(i);
            Vector3 at = Vector3.Lerp(a, b, f) + Vector3.Cross(Vector3.up, dir).normalized * carryLat + Vector3.up * carryUp;
            if ((at - p).sqrMagnitude > CarryJumpM * CarryJumpM) rb.position = at;
            else rb.linearVelocity = (at - p) / Mathf.Max(dt, 1e-4f);                                 // moved by its speed: the picture stays smooth
            rb.angularVelocity = Vector3.zero;
            rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(dir, Vector3.up), CarryTurnDegS * dt));
            car.throttleInput = 0.3f; car.brakeInput = 0f; car.steerInput = 0f; car.handbrakeInput = false;
            return true;
        }
    }
}
