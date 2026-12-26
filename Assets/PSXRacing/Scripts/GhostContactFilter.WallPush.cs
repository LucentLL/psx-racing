using System.Threading;
using Unity.Collections;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NO LAUNCH OUT OF WALLS (wallpush-1225; the owner, 2026-12-25: "sometimes my car launches unrealistically high on a
    /// collision (like 40ft into the air ...)"). A car that has got INTO a solid (the hollow open end of a concrete barrier is
    /// one way) is put out again by the physics engine, by the shortest way, and that way is often up through the solid's top.
    /// It takes the whole depth out in ONE step: 9 in deep is 14 m/s, cut to the engine's 10 m/s, again in every step.
    /// 400 cars head-on into four open barrier ends on US 74, 60 to 130 mph: 69 over 3 ft, the highest 104 ft.
    ///
    /// Here such a contact that pushes UP is told to the solver as DeepM deep at most: the car is still put out, at
    /// DeepM a step. Only up: whatever pushes a car back sideways keeps its full strength. (The engine's own limit,
    /// Rigidbody.maxDepenetrationVelocity, holds for every direction. At 3 m/s 82 of 100 cars went THROUGH a guardrail
    /// at 40 mph and 30 degrees, at 10 m/s none does.) A touch, a landing and a scrape are never that deep.
    /// PSX_WALL_PUSH: 1 = on, 0 = as before (a LAB row).
    /// </summary>
    public static partial class GhostContactFilter
    {
        /// <summary>LAB row MY CAR: NO LAUNCH OUT OF WALLS. For every registered car, the rivals too; can be flipped in a race.</summary>
        public static bool WallPushOn = System.Environment.GetEnvironmentVariable("PSX_WALL_PUSH") == "1";

        const float DeepM = 0.05f, DeepUpY = 0.5f;
        /// <summary>How many contacts the rule changed since the program began (the checks read it).</summary>
        public static int DeepCount;

        /// <summary>Worker thread, after the sloped faces; not for the sweep's contacts (they are never deep).</summary>
        static void DeepFaces(NativeArray<ModifiableContactPair> pairs, Entry[] reg, int n)
        {
            for (int p = 0, len = pairs.Length; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p];
                int k = CarOf(ref pair, reg, n, out bool carFirst);
                if (k < 0 || (carFirst ? pair.otherBodyEntityId : pair.bodyEntityId) != EntityId.None) continue;   // (standing things only)
                for (int i = 0, cc = pair.contactCount; i < cc; i++)
                {
                    float up = carFirst ? pair.GetNormal(i).y : -pair.GetNormal(i).y;
                    if (up < DeepUpY || pair.GetSeparation(i) >= -DeepM) continue;
                    pair.SetSeparation(i, -DeepM); Interlocked.Increment(ref DeepCount);
                }
            }
        }
    }
}
