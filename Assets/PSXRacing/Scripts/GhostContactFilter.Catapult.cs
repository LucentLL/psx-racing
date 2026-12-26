using System.Threading;
using Unity.Collections;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A FLOOR IS NO RAMP (physics-1226, the second half of CarController.Catapult.cs; LAB row CRASHES: NO CATAPULT). A car's
    /// body is a plain box that never folds. Its floor on the front edge of a hood, or on the top of a barrier, turns forward
    /// speed into height, and a body that stands deep in another is lifted out of it with 10 m/s a step. So where a car, or a
    /// thing that stands (never a road, the ground or a curb), would lift a body by more than ThrowMps beyond stopping its
    /// fall, it lifts it by that much. ThrowMps is what the body may HAVE upwards after the touch, not what each step may add,
    /// and the speed that counts is the one it can get in this step (Shove):
    ///   - a slanted face (more than 50 degrees) pushes level, as a barrier's foot does (GhostContactFilter.Curbs.cs);
    ///   - an edge under the floor carries it: the fall is stopped whole, and the body rises ThrowMps at most until it lies on
    ///     top. Its forward speed goes on over the other, scraping;
    ///   - a first contact from below that is deeper than the car can have fallen in a step is a front it has driven into (the
    ///     first half missed it: the car spun into it, or the other one was put there): it pushes level, against the way.
    /// Slower and softer touches stay as the solver made them: a car that rolls over another rolls.
    /// </summary>
    public static partial class GhostContactFilter
    {
        /// <summary>How many contacts the rule changed since the program began: an edge under the floor, a slanted face, a front
        /// met too deep, an edge under the floor that the sweep took for a wall.</summary>
        public static int FloorCount, SlantCount, FrontCount, SweptCount;
        const float DriveMps = 5f, DeepM = 0.10f, PushOutMps = 10f, OutM = 0.05f, FloorM = 0.10f, BehindM = 0.5f; const int ThingSteps = 30, ThingMax = 8;
        static float stepS = 1f / 60f, nowAt;

        /// <summary>MAIN THREAD, once a step before <see cref="Thing"/>: forget what stood beside the car half a second ago.</summary>
        public static void Things(BoxCollider box)
        {
            int k = ReferenceEquals(box, null) ? -1 : IndexOf(box); if (k < 0) return;
            ref Entry e = ref entries[k]; stepS = Time.fixedDeltaTime; nowAt = Time.fixedTime; e.solidNext = false;
            if (e.things == null) e.things = new EntityId[ThingMax];
            if (e.step - e.thingStep > ThingSteps) e.thingCount = 0;
        }

        /// <summary>MAIN THREAD: a thing without a body that the car could crash into in this step.</summary>
        public static void Thing(BoxCollider box, Collider thing, bool ahead)
        {
            int k = ReferenceEquals(box, null) ? -1 : IndexOf(box); if (k < 0) return;
            ref Entry e = ref entries[k]; if (e.things == null) return;
            e.solidNext |= ahead; EntityId id = thing.GetEntityId(); e.thingStep = e.step;
            for (int i = 0; i < e.thingCount; i++) if (e.things[i] == id) return;
            if (e.thingCount < ThingMax) { e.things[e.thingCount++] = id; return; }
            e.things[e.thingNext] = id; e.thingNext = (e.thingNext + 1) % ThingMax;
        }

        /// <summary>
        /// MAIN THREAD: a car with this velocity is close enough to run into <paramref name="box"/> in this step. The rule below
        /// is asked before the engine works the step out, with the speeds from before it. A car that stands with its nose against a
        /// wreck has none, and the car that runs into its tail in the same step gives it 60 mph AT that nose: the engine turned
        /// them into height there (a pile-up of six: 26 ft; nose 6 degrees up are enough).
        /// </summary>
        public static void Shove(BoxCollider box, Vector3 v)
        {
            int k = IndexOf(box); if (k < 0) return;
            ref Entry e = ref entries[k]; nowAt = Time.fixedTime;
            if (e.shoveAt == nowAt && e.shove.sqrMagnitude >= v.sqrMagnitude) return;
            e.shove = v; e.shoveAt = nowAt;
        }

        /// <summary>MAIN THREAD: is this the box of a racer.</summary>
        public static bool Knows(BoxCollider box) => IndexOf(box) >= 0;

        /// <summary>A curb's or a pavement's edge with a wall right behind it is that wall, however flat its face
        /// (the paved strip's end on I-85: 0.70 of the push went up, one hundredth over SteepY's reach, 37 ft).</summary>
        static bool EdgeOfWall(ref Entry e, Vector3 push) => CarController.NoCatapultOn && e.solidNext && push.y < FlatDot && Vector3.Dot(push, e.standUp) < FlatDot;

        /// <summary>Worker thread, after <see cref="SlopedFaces"/>, before the ghosts.</summary>
        static void NoCatapult(NativeArray<ModifiableContactPair> pairs, Entry[] reg, int n, bool ccd)
        {
            for (int p = 0, len = pairs.Length; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p]; EntityId ia = pair.colliderEntityId, ib = pair.otherColliderEntityId; int ka = -1, kb = -1;
                for (int k = 0; k < n; k++) { EntityId id = reg[k].id; if (id == ia) ka = k; else if (id == ib) kb = k; }
                if (ka < 0 && kb < 0) continue;
                bool aMoves = pair.bodyEntityId != EntityId.None, bMoves = pair.otherBodyEntityId != EntityId.None;
                if (!(aMoves && bMoves) && !(ka >= 0 ? Stands(ref reg[ka], ib) : Stands(ref reg[kb], ia))) continue;   // a road, the ground, a curb
                Vector3 va = aMoves ? pair.bodyVelocity : Vector3.zero, vb = bMoves ? pair.otherBodyVelocity : Vector3.zero;
                int cc = pair.contactCount, frontOf = -1;   // whose front it is, asked once for the whole pair: by its deepest contact
                for (int i = 0; i < cc; i++)
                {
                    Vector3 toA = ccd ? -pair.GetNormal(i) : pair.GetNormal(i); int k = toA.y > 0f ? ka : kb; if (k < 0 || Mathf.Abs(toA.y) < SteepY) continue;
                    Vector3 v = va - vb; float deep = -pair.GetSeparation(i); int step = reg[k].step;
                    if (deep <= DeepM + Mathf.Max(0f, -Vector3.Dot(v, toA)) * stepS || step - Volatile.Read(ref reg[k].onStep) <= SlideMemorySteps) continue;
                    if (v.x * v.x + v.z * v.z > DriveMps * DriveMps || step - Volatile.Read(ref reg[k].frontStep) <= SlideMemorySteps) frontOf = k;
                }
                for (int i = 0; i < cc; i++)
                {
                    if (ccd && UnderFloor(ref pair, reg, ka, kb, i, va, vb)) { pair.IgnoreContact(i); Interlocked.Increment(ref SweptCount); continue; }
                    // (the normal points at the first body, away from it in a contact the sweep found: GhostContactFilter.Curbs.cs)
                    Vector3 toA = ccd ? -pair.GetNormal(i) : pair.GetNormal(i);   // (no face is too upright to count: 5 % up at the nose and 7 % at the tail are 4 m/s when he is squeezed at 100 mph)
                    if (Mathf.Abs(toA.y) < SteepY) Rub(ref pair, i, toA, va, vb, aMoves, bMoves, reg, ka, kb);
                    bool aUp = toA.y > 0f; if (!(aUp ? aMoves : bMoves)) continue;
                    Vector3 push = aUp ? toA : -toA, v = aUp ? va - vb : vb - va, flat = new Vector3(v.x, 0f, v.z); int k = aUp ? ka : kb;
                    float fall = Mathf.Max(0f, -v.y), deep = Mathf.Max(0f, -pair.GetSeparation(i)), may = Mathf.Max(0f, ThrowMps - Mathf.Max(0f, (aUp ? va : vb).y));
                    Vector3 shoved = k >= 0 && reg[k].shoveAt == nowAt ? reg[k].shove - (aUp ? vb : va) : v; shoved.y = v.y;
                    float lift = Mathf.Max(0f, -Mathf.Min(Vector3.Dot(v, push), Vector3.Dot(shoved, push)) * push.y - fall) + Mathf.Min(PushOutMps, deep / stepS) * push.y;
                    Vector3 to; float gap = pair.GetSeparation(i);
                    if (push.y < SteepY)
                    {
                        if (lift <= may) continue;
                        Vector3 level = new Vector3(push.x, 0f, push.z).normalized; float up = Mathf.Min(push.y, may / Mathf.Max(ThrowMps, -Mathf.Min(Vector3.Dot(v, level), Vector3.Dot(shoved, level))));
                        to = level * Mathf.Sqrt(1f - up * up) + Vector3.up * up; gap /= Mathf.Max(0.5f, Vector3.Dot(push, to)); Interlocked.Increment(ref SlantCount);
                        if (k >= 0) High(ref pair, i, reg[k].comY);
                    }
                    else if (k >= 0 && k == frontOf)
                    {
                        // (still in it after the crash: out the way it came in, also when it rolls back by now)
                        to = reg[k].step - Volatile.Read(ref reg[k].frontStep) <= SlideMemorySteps ? reg[k].frontWay : -flat.normalized; if (to == Vector3.zero) continue;
                        reg[k].frontWay = to; Volatile.Write(ref reg[k].frontStep, reg[k].step); gap = Mathf.Max(gap, -OutM); High(ref pair, i, reg[k].comY); Interlocked.Increment(ref FrontCount);
                    }
                    else
                    {
                        if (k >= 0) Volatile.Write(ref reg[k].onStep, reg[k].step);
                        if (lift <= may) continue;
                        to = Vector3.up; gap = Mathf.Max(gap, -may * stepS); Interlocked.Increment(ref FloorCount);
                    }
                    pair.SetNormal(i, aUp != ccd ? to : -to); pair.SetSeparation(i, gap);
                }
            }
        }

        /// <summary>
        /// THE EDGE UNDER THE FLOOR IS NO WALL. The sweep looks at a car that slides over the top of a barrier, its nose 4 degrees
        /// up, and finds the barrier's front face a foot and more behind his own front: level, square against him. It stopped 32
        /// of 32 dead, from 110 mph to 2 in one step, with the nose 6 ft past it. So the sweep passes over a level face that
        /// touches the floor away from the end the car goes with; the contact of the next step carries the floor.
        /// </summary>
        static bool UnderFloor(ref ModifiableContactPair pair, Entry[] reg, int ka, int kb, int i, Vector3 va, Vector3 vb)
        {
            for (int two = 0; two < 2; two++)
            {
                int k = two == 0 ? ka : kb; if (k < 0) continue; bool first = two == 0; Vector3 v = first ? va - vb : vb - va; v.y = 0f; if (v.sqrMagnitude < DriveMps * DriveMps || Mathf.Abs(pair.GetNormal(i).y) >= SteepY) continue;
                Frame(ref pair, ref reg[k], first, true, out Vector3 centre, out Vector3 right); Vector3 q = pair.GetPoint(i) - centre, half = reg[k].half, dir = v.normalized;
                Quaternion rot = first ? pair.rotation : pair.otherRotation; if (Volatile.Read(ref poseConvention) == ConvActor) rot = rot * reg[k].relRot;
                Vector3 at = Quaternion.Inverse(rot) * q, go = Quaternion.Inverse(rot) * dir;
                if (at.y < -half.y + FloorM && half.x * Mathf.Abs(go.x) + half.z * Mathf.Abs(go.z) - Vector3.Dot(at, go) > BehindM) return true;
            }
            return false;
        }

        /// <summary>
        /// RUBBING LIFTS TOO. Two faces that are pressed together at 100 mph rub up to 6 % of that upwards (2.8 m/s in one step,
        /// with every push level: the car between a wreck and the next one in a pile-up; without rubbing 0 of 96 thrown, not 3).
        /// So a face rubs by no more than what is left of ThrowMps. A scrape along a wall presses too little to notice.
        /// </summary>
        static void Rub(ref ModifiableContactPair pair, int i, Vector3 toA, Vector3 va, Vector3 vb, bool aMoves, bool bMoves, Entry[] reg, int ka, int kb)
        {
            float may = Mathf.Max(0f, ThrowMps - Mathf.Max(0f, Mathf.Max(aMoves ? va.y : 0f, bMoves ? vb.y : 0f))), press = -Vector3.Dot(va - vb, toA);
            if (ka >= 0 && reg[ka].shoveAt == nowAt) press = Mathf.Max(press, -Vector3.Dot(reg[ka].shove - vb, toA));
            if (kb >= 0 && reg[kb].shoveAt == nowAt) press = Mathf.Max(press, -Vector3.Dot(va - reg[kb].shove, toA));
            float still = pair.GetStaticFriction(i), moving = pair.GetDynamicFriction(i); if (press * Mathf.Max(still, moving) <= may) return;
            float most = may / press; if (still > most) pair.SetStaticFriction(i, most); if (moving > most) pair.SetDynamicFriction(i, most);
        }

        static void High(ref ModifiableContactPair pair, int i, float comY) { Vector3 at = pair.GetPoint(i); at.y = Mathf.Max(at.y, comY); pair.SetPoint(i, at); }

        static bool Stands(ref Entry e, EntityId id)
        {
            for (int i = 0; i < e.thingCount; i++) if (e.things[i] == id) return true;
            return false;
        }
    }
}
