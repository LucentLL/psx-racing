using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NO BUMP FROM A THING A CAR NEVER TOUCHED (physics-1225; the owner, 2026-12-25: "a lot of AI cars flip randomly only
    /// open road for no apparent reason", and two rivals "retired into Roads" at 39.4 and 36.5 m/s on a level street).
    /// The builder bakes the rivals ContinuousSpeculative. That mode does not sweep the body: it makes contacts with
    /// everything the box MIGHT reach in the next step and lets the solver close them, and on a mesh such a contact can stand
    /// on the edge between two flat triangles, square against the car. Measured on that street's own colliders with that
    /// race's cars (steady, 60 to 95 mph, 320 passes): 10 shoved, two stopped, one retired, one thrown up with all four
    /// wheels off the road, every push from an edge 28 to 36 cm away. Swept as the player's car always was: none of 320.
    ///
    /// Set here and not in the builder, because the mode is saved in the built scenes. A kinematic body (the replay) keeps
    /// the mode it was built with. PSX_RIVAL_SWEEP / PSX_TRAFFIC_SWEEP: 1 = on, 0 = as before (LAB rows).
    /// </summary>
    public partial class CarController
    {
        /// <summary>LAB row RIVALS: NO GHOST BUMPS. Looked at every step, so it can be flipped in a race.</summary>
        public static bool RivalSweepOn = System.Environment.GetEnvironmentVariable("PSX_RIVAL_SWEEP") != "0";

        /// <summary>LAB row TRAFFIC: NO GHOST BUMPS. Traffic takes its mode when it is built: from the next race.</summary>
        public static bool TrafficSweepOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_SWEEP") != "0";

        /// <summary>How a traffic car's body is swept (TrafficSystem.cs and City/CityTraffic.cs read it). It stands here because
        /// every file in Scripts/City counts in the city tiles' number. Continuous, not ContinuousDynamic: a swept racer finds
        /// it, and one traffic car does not sweep against the next.</summary>
        public static CollisionDetectionMode TrafficSweep =>
            TrafficSweepOn ? CollisionDetectionMode.Continuous : CollisionDetectionMode.ContinuousSpeculative;

        bool builtLookingAhead;   // the scene has this body on ContinuousSpeculative: a rival

        /// <summary>Awake: remember how the body was built, and set it right before its first step.</summary>
        void SweepFromStart()
        {
            builtLookingAhead = Body.collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative;
            KeepSwept();
        }

        /// <summary>Top of every physics step: cheap, and it holds after a replay, a put-back or a flip of the row.</summary>
        void KeepSwept()
        {
            if (!builtLookingAhead) return;
            var want = RivalSweepOn && !Body.isKinematic ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.ContinuousSpeculative;
            if (Body.collisionDetectionMode != want) Body.collisionDetectionMode = want;
        }
    }
}
