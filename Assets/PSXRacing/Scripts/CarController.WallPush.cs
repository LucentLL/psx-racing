using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NO LAUNCH OUT OF WALLS (wallpush-1225; the owner, 2026-12-25: "sometimes my car launches unrealistically high on a
    /// collision (like 40ft into the air ...)"). A car that has got INTO a solid (the hollow open end of a concrete barrier is
    /// one way) is put out again by the physics engine, by the shortest way, and that way is often up. The engine may give it
    /// up to 10 m/s for that in ONE step, which nothing in the game ever set: 10 m/s straight up is 17 ft, and a car that is
    /// turned over in the next step is pushed again. Measured on straight drives into the two open ends at the I-77 gore (100
    /// cars, 60 to 130 mph): 15 over 3 ft, the highest 57 ft.
    ///
    /// The engine now puts it out no faster than WallPushMps. A touch is not a push-out: a car that only meets a wall is less
    /// than 5 cm in it (WallPushMps for one step), and up to there the limit is never asked, so scraping, landing and door to
    /// door stay the same. Every car with this controller has it, the rivals too.
    /// PSX_WALL_PUSH: 1 = on, 0 = as before (a LAB row).
    /// </summary>
    public partial class CarController
    {
        /// <summary>LAB row MY CAR: NO LAUNCH OUT OF WALLS. Looked at every step, so it can be flipped in a race.</summary>
        public static bool WallPushOn = System.Environment.GetEnvironmentVariable("PSX_WALL_PUSH") == "1";

        const float WallPushMps = 3f;
        float builtPush = -1f;   // what the engine gave this body

        /// <summary>Top of every physics step.</summary>
        void KeepPush()
        {
            if (builtPush < 0f) builtPush = Body.maxDepenetrationVelocity;
            float want = WallPushOn ? Mathf.Min(WallPushMps, builtPush) : builtPush;
            if (Body.maxDepenetrationVelocity != want) Body.maxDepenetrationVelocity = want;
        }
    }
}
