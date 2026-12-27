using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.OnFoot
{
    /// <summary>
    /// A MAN ON FOOT AMONG CHARLOTTE'S CARS (2026-12-26). The city's traffic brakes for the player's car and knows nothing of the
    /// player on foot: a car whose lane he stood in ran into his capsule, which gives nothing, and was thrown off the road as a
    /// wreck. Now it goes through him and nothing happens to either. Where he is stands here too, for the traffic to brake for
    /// (CityTraffic reads it once it is built with the lines for it; until then nobody does).
    /// </summary>
    public static class WalkerInTraffic
    {
        /// <summary>He is on foot, and here.</summary>
        public static bool There { get; private set; }
        public static Vector3 At { get; private set; }
        public static Vector3 Velocity { get; private set; }

        const float NearM = 70f, EverySeconds = 0.25f;
        static readonly List<Transform> cars = new List<Transform>();
        static readonly List<Collider> solids = new List<Collider>();
        static float next, last;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Gone() { There = false; Velocity = Vector3.zero; next = 0f; }

        /// <summary>Every frame he is on foot.</summary>
        public static void Tick(GameObject walker)
        {
            var traffic = City.CityTraffic.Instance;
            if (walker == null || traffic == null) { if (There) Gone(); return; }
            Vector3 at = walker.transform.position;
            float dt = Time.time - last;
            Velocity = There && dt > 1e-4f && dt < 0.5f ? Vector3.ClampMagnitude((at - At) / dt, 8f) : Vector3.zero;
            At = at; last = Time.time; There = true;
            // Again and again: a car that went out of the traffic and came back has forgotten it.
            if (Time.time < next) return;
            next = Time.time + EverySeconds;
            var body = walker.GetComponent<CharacterController>();
            if (body == null || !body.enabled) return;
            traffic.DrivenCars(cars);
            foreach (var c in cars)
            {
                if (c == null || (c.position - at).sqrMagnitude > NearM * NearM) continue;
                c.GetComponentsInChildren(solids);
                foreach (var s in solids) if (s != null && s.enabled) Physics.IgnoreCollision(body, s, true);
            }
        }
    }
}
