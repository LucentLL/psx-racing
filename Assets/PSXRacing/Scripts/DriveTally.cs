using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// HOW THE PLAYER DROVE THIS RACE (owner, 2026-12-31, slides 7-9: "What is the driver's reputation (clean, dirty, reckless)"): the hits he caused, the
    /// ones he took, the walls, and the highest speed. Counted between GO and the flag; the career reads it when the race is banked (LifeSim.DriverFile).
    /// It hangs on the contact the damage model already works out, so it costs nothing of its own.
    /// </summary>
    public static class DriveTally
    {
        public static int Caused { get; private set; }
        public static int Taken { get; private set; }
        public static int Walls { get; private set; }
        public static float TopKmh { get; private set; }

        /// <summary>Slower than this (m/s, square on) two cars only touch.</summary>
        const float TouchMps = 1.5f, WallMps = 2.5f;
        /// <summary>One contact bounces: it is one hit.</summary>
        const float SameHitS = 1.2f;
        static float carAt, wallAt;

        public static void Begin() { Caused = Taken = Walls = 0; TopKmh = 0f; carAt = wallAt = -99f; }

        /// <summary>TOOLS: a race as it might have been driven.</summary>
        public static void Set(int caused, int taken, int walls, float topKmh) { Caused = caused; Taken = taken; Walls = walls; TopKmh = topKmh; }

        public static void Speed(CarController car) { if (car != null && car.speedKmh > TopKmh && car.speedKmh < 500f) TopKmh = car.speedKmh; }

        /// <summary>A contact of any car, from CollisionResponder; only the player's own counts.</summary>
        public static void Hit(CollisionResponder on, Collision c, float speed, bool hard)
        {
            var rm = RaceManager.Instance;
            if (rm == null || rm.State != RaceManager.RaceState.Racing || rm.playerCar == null || on.gameObject != rm.playerCar.gameObject) return;
            var body = c.rigidbody;
            if (body == null || body.isKinematic && body.GetComponentInParent<CarController>() == null && body.mass < 400f)
            {
                if (!hard || speed < WallMps || Time.time - wallAt < SameHitS) return;
                wallAt = Time.time;
                Walls++;
                return;
            }
            if (body.mass < 400f) return;   // (a sign, a cone, a bin)
            if (speed < TouchMps || Time.time - carAt < SameHitS || c.contactCount == 0) return;
            carAt = Time.time;
            if (Mine(rm.playerCar, body, c.GetContact(0).point)) Caused++; else Taken++;
        }

        /// <summary>Whose fault: the one who ran his nose into the other; door against door the one who steered that way.</summary>
        static bool Mine(CarController car, Rigidbody other, Vector3 at)
        {
            const float Nose = 1.2f;   // m in front of the middle
            Vector3 l = car.transform.InverseTransformPoint(at), o = other.transform.InverseTransformPoint(at);
            bool myNose = l.z > Nose, hisNose = o.z > Nose;
            if (myNose != hisNose) return myNose;
            if (myNose) return car.speedKmh > other.linearVelocity.magnitude * 3.6f;   // nose to nose
            return car.steerInput * Mathf.Sign(l.x) > 0.08f;
        }
    }
}
