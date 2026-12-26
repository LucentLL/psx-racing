using System.Threading;
using Unity.Collections;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE BODY ON A SLOPED FACE (physics-1225; the second half of CarController.Curb.cs). The body is a plain box without a
    /// crumple zone. Its lower front corner on the bevel of a curb or on the sloped foot of a concrete barrier is a wedge under
    /// it: the solver turns forward speed into height, up to 5.6 m/s in one step at a curb and 14.5 at a barrier (measured:
    /// 37 ft, 144 mph at 33 degrees). A real bumper scrapes over the one and folds up on the other. So where a standing thing
    /// would give the car more than ThrowMps of climb, beyond stopping its fall, in one step:
    ///   - a LOW face (up to LowM over the plane the tyres stand on, a curb's height) may carry the car and scrape along it,
    ///     with HoldG of its weight, not throw it: the wheels climb it by themselves; not where a wall is met in the same step
    ///     (CarController.WallNext), there it counts as part of the wall;
    ///   - a STEEP one (more than 50 degrees: a barrier's foot has 63; a bank of 45 stays what it was) pushes level, as the wall it is, at the height of the car's middle, and up
    ///     with ThrowMps at most.
    /// Everything else stays as the solver made it: all slower touches, everything flat under the car, slopes, landings,
    /// upright faces, other cars and traffic.
    /// </summary>
    public static partial class GhostContactFilter
    {
        /// <summary>How high over the plane the tyres stand on a low face may meet the body: a curb is 6 in, the tallest 9 in. Where the box's
        /// lower edge lies on the upper edge of an upright step the push comes at a slant (StepDot), and the step may be 13 in: the end
        /// of a road's sheet stood 9.5 to 11 in high in the notch on US 74.</summary>
        const float LowM = 0.25f, StepM = 0.33f, StepDot = 0.9f;
        const float ThrowMps = 2f, HoldG = 1.5f, FlatDot = 0.97f, SteepY = 0.64f, UprightY = 0.1f, LowMinY = 0.2f;
        /// <summary>How many contacts the rule changed since the program began (the checks read it).</summary>
        public static int CurbCount, SteepCount;

        /// <summary>MAIN THREAD, after <see cref="Publish"/>: do the tyres carry this car, and on which plane.</summary>
        public static void Stand(BoxCollider box, bool carried, Vector3 at, Vector3 up, float mass, bool wallNext)
        {
            int k = ReferenceEquals(box, null) ? -1 : IndexOf(box); if (k < 0) return;
            ref Entry e = ref entries[k]; e.carried = carried; e.standAt = at; e.standUp = up; e.wallNext = wallNext;
            e.hold = mass * 9.81f * HoldG * Time.fixedDeltaTime;
        }

        /// <summary>Worker thread, before the ghosts.</summary>
        static void SlopedFaces(NativeArray<ModifiableContactPair> pairs, Entry[] reg, int n, bool ccd)
        {
            for (int p = 0, len = pairs.Length; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p];
                int k = CarOf(ref pair, reg, n, out bool carFirst);
                if (k < 0 || (carFirst ? pair.otherBodyEntityId : pair.bodyEntityId) != EntityId.None) continue;
                // the normal points at the first body, but in a contact the sweep found it points away from it (looked at: 61 of 61)
                bool toCar = carFirst != ccd;
                ref Entry e = ref reg[k]; Vector3 v = e.velocity; float fall = Mathf.Max(0f, -v.y);
                for (int i = 0, cc = pair.contactCount; i < cc; i++)
                {
                    Vector3 push = toCar ? pair.GetNormal(i) : -pair.GetNormal(i);
                    if (push.y <= UprightY || -Vector3.Dot(v, push) * push.y - fall <= ThrowMps) continue;
                    Vector3 at = pair.GetPoint(i);
                    if (e.carried && !e.wallNext && push.y >= LowMinY && Vector3.Dot(push, e.standUp) < FlatDot && Vector3.Dot(at - e.standAt, e.standUp) <= (Vector3.Dot(push, e.standUp) < StepDot ? StepM : LowM))
                    {
                        // The sweep moves a body only as far as its first contact, whatever that contact may push. A weak one held the car at
                        // the edge for 3 to 5 steps with 85 mph in it; its front wheels climbed, the plane it stands on tilted, the contact came
                        // out higher than LowM and then threw it at full strength (24 m/s up, 90 ft). So the sweep passes over a low edge,
                        // and the contact of the step after it carries the car.
                        if (ccd) pair.IgnoreContact(i); else pair.SetMaxImpulse(i, e.hold / cc);
                        Interlocked.Increment(ref CurbCount);
                    }
                    else if (push.y < SteepY || EdgeOfWall(ref e, push))
                    {
                        var level = new Vector3(push.x, 0f, push.z); level /= level.magnitude;
                        float up = Mathf.Min(push.y, ThrowMps / Mathf.Max(ThrowMps, -Vector3.Dot(v, level)));
                        Vector3 to = level * Mathf.Sqrt(1f - up * up) + Vector3.up * up;
                        pair.SetSeparation(i, pair.GetSeparation(i) / Mathf.Max(0.5f, Vector3.Dot(push, to)));
                        pair.SetNormal(i, toCar ? to : -to); at.y = Mathf.Max(at.y, e.comY); pair.SetPoint(i, at); Interlocked.Increment(ref SteepCount);
                    }
                }
            }
        }
    }
}
