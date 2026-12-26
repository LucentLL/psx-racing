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
    ///     top. Its forward speed goes on over the other, scraping.
    ///   - a barrier, a rail or a parked car that is more than StopM deep in the floor stops it: the fall was faster than ThrowMps
    ///     can carry, and it would go through. It stops only what goes ACROSS the thing, off the face he came to; what goes along it stays
    ///     his (12-26: the push went against his whole way, and a scrape at 100 mph and 30 degrees along a barrier, whose foot reaches
    ///     under the floor, stopped him dead: 12 of 100). Not a car on its four wheels, and not where the face is unknown or two
    ///     of them disagree (a barrier's end, a joint, a corner): there the engine keeps the contact.
    /// Slower and softer touches stay as the solver made them: a car that rolls over another rolls. No contact is ever thrown
    /// away here: a car drives through nothing that the engine stopped it at.
    /// </summary>
    public static partial class GhostContactFilter
    {
        /// <summary>How many contacts the rule changed since the program began: an edge under the floor, a slanted face.</summary>
        public static int FloorCount, SlantCount, NoFaceCount, OwnSideCount, SlotCount;
        const float PushOutMps = 10f, DriveMps = 5f, OwnSideMps = 1f, StopM = 0.10f; const int ThingSteps = 30, ThingMax = 8, AcrossSteps = 10, SlotSteps = 60;
        static float stepS = 1f / 60f, nowAt;

        /// <summary>MAIN THREAD, once a step before <see cref="Thing"/>: forget what stood beside the car half a second ago.</summary>
        public static void Things(BoxCollider box, bool onWheels)
        {
            int k = ReferenceEquals(box, null) ? -1 : IndexOf(box); if (k < 0) return;
            ref Entry e = ref entries[k]; stepS = Time.fixedDeltaTime; nowAt = Time.fixedTime; e.solidNext = false; e.onWheels = onWheels;
            if (e.things == null) e.things = new EntityId[ThingMax];
            if (e.step - e.thingStep > ThingSteps) e.thingCount = 0;
        }

        /// <summary>MAIN THREAD: he is between two barriers that oppose each other, or was and is <paramref name="still"/> at one of them or hardly moves, or was
        /// SlotSteps ago (he may be lifted out of their sight): nothing here touches what stands.</summary>
        public static bool InSlot(BoxCollider box, bool now, bool still)
        {
            int k = IndexOf(box); if (k < 0) return false;
            ref Entry e = ref entries[k]; if (now || still && e.step < e.slotTo) e.slotTo = e.step + SlotSteps;
            if (e.step >= e.slotTo) return false; SlotCount++; return true;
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

        /// <summary>MAIN THREAD: the face of the thing beside him, met by a ray at height <paramref name="y"/>. Two that disagree in one step are none.</summary>
        public static void Across(BoxCollider box, Collider thing, Vector3 face, float y)
        {
            int k = IndexOf(box); if (k < 0) return;
            ref Entry e = ref entries[k]; face.y = 0f; if (face.sqrMagnitude < 0.25f) return; face.Normalize();
            if (e.acrossStep == e.step && Vector3.Dot(e.across, face) < 0.9f) { e.across = Vector3.zero; return; }
            e.across = face; e.acrossOf = thing.GetEntityId(); e.acrossY = y; e.acrossStep = e.step;
        }

        /// <summary>MAIN THREAD: the face he had beside him a moment ago, and at which height, to look for it again while he scrapes along.</summary>
        public static bool Beside(BoxCollider box, out Vector3 face, out float y)
        {
            face = Vector3.zero; y = 0f; int k = IndexOf(box); if (k < 0) return false;
            ref Entry e = ref entries[k]; if (e.step - e.acrossStep > AcrossSteps || e.across == Vector3.zero) return false;
            face = e.across; y = e.acrossY; return true;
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

        /// <summary>MAIN THREAD: for a second this pair is the engine's own (a car that rides over a racer).</summary>
        public static void Leave(BoxCollider box, BoxCollider other)
        {
            int k = IndexOf(box); if (k < 0) return;
            ref Entry e = ref entries[k]; e.leave = other.GetEntityId(); e.leaveTo = Time.fixedTime + 1f;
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
                if (ka >= 0 && nowAt < reg[ka].leaveTo && reg[ka].leave == ib || kb >= 0 && nowAt < reg[kb].leaveTo && reg[kb].leave == ia) continue;
                bool aMoves = pair.bodyEntityId != EntityId.None, bMoves = pair.otherBodyEntityId != EntityId.None;
                if (!(aMoves && bMoves) && !(ka >= 0 ? Stands(ref reg[ka], ib) : Stands(ref reg[kb], ia))) continue;   // a road, the ground, a curb
                Vector3 va = aMoves ? pair.bodyVelocity : Vector3.zero, vb = bMoves ? pair.otherBodyVelocity : Vector3.zero;
                int cc = pair.contactCount;
                if (!(aMoves && bMoves)) { if (ka >= 0) OwnSide(ref pair, ref reg[ka], ib, va, !ccd, cc); else OwnSide(ref pair, ref reg[kb], ia, vb, ccd, cc); }
                for (int i = 0; i < cc; i++)
                {
                    // (the normal points at the first body, away from it in a contact the sweep found: GhostContactFilter.Curbs.cs)
                    Vector3 toA = ccd ? -pair.GetNormal(i) : pair.GetNormal(i);   // (no face is too upright to count: 5 % up at the nose and 7 % at the tail are 4 m/s when he is squeezed at 100 mph)
                    if (Mathf.Abs(toA.y) < SteepY) Rub(ref pair, i, toA, va, vb, aMoves, bMoves, reg, ka, kb);
                    bool aUp = toA.y > 0f; if (!(aUp ? aMoves : bMoves)) continue;
                    Vector3 push = aUp ? toA : -toA, v = aUp ? va - vb : vb - va; int k = aUp ? ka : kb;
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
                    else if (!(aMoves && bMoves) && deep > StopM && k >= 0 && !reg[k].onWheels && shoved.x * shoved.x + shoved.z * shoved.z > DriveMps * DriveMps)
                    {
                        // he rides on a thing that stands (a barrier, a rail) and his floor is this deep in it: ThrowMps does not carry him over it,
                        // and upright the face would not brake him either. He went through (40 mph, 40 cm up, nose up: 14 of 64). So it stops him
                        Vector3 level = reg[k].step - reg[k].acrossStep <= AcrossSteps ? reg[k].across : Vector3.zero; float over = -Vector3.Dot(shoved, level);
                        if (level == Vector3.zero) { Interlocked.Increment(ref NoFaceCount); continue; }
                        if (over > DriveMps)
                        {
                            float up = Mathf.Min(push.y, may / Mathf.Max(ThrowMps, over)); to = level * Mathf.Sqrt(1f - up * up) + Vector3.up * up; High(ref pair, i, reg[k].comY);
                        }
                        else { if (lift <= may) continue; to = Vector3.up; }
                        gap = Mathf.Max(gap, -may * stepS); Interlocked.Increment(ref FloorCount);
                    }
                    else
                    {
                        if (lift <= may) continue;
                        // (a slant that his level speed makes nothing of stays: upright it would lift a car that tumbles against a wreck)
                        to = -(shoved.x * push.x + shoved.z * push.z) * push.y > may ? Vector3.up : push; gap = Mathf.Max(gap, -may * stepS); Interlocked.Increment(ref FloorCount);
                    }
                    pair.SetNormal(i, aUp != ccd ? to : -to); pair.SetSeparation(i, gap);
                }
            }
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

        /// <summary>
        /// HIS OWN SIDE IS NO WALL. When his front corner is in a rail, the engine's short way out is often square to his own side, and that way he does
        /// not move at all: the contact takes nothing, and he drives on through the beam (100 mph, 30 degrees: 56 of 100). So where he goes for the
        /// thing's face with more than OwnSideMps and none of its contacts takes half of that, they push off that face instead.
        /// </summary>
        static void OwnSide(ref ModifiableContactPair pair, ref Entry e, EntityId thing, Vector3 v, bool toCar, int cc)
        {
            if (e.step - e.acrossStep > AcrossSteps || e.across == Vector3.zero || e.acrossOf != thing) return; float over = -Vector3.Dot(v, e.across); if (over <= OwnSideMps) return;
            for (int i = 0; i < cc; i++) { Vector3 to = toCar ? pair.GetNormal(i) : -pair.GetNormal(i); if (Mathf.Abs(to.y) < SteepY && -Vector3.Dot(v, to) > 0.5f * over) return; }
            for (int i = 0; i < cc; i++)
            {
                Vector3 to = toCar ? pair.GetNormal(i) : -pair.GetNormal(i); if (Mathf.Abs(to.y) >= SteepY || Vector3.Dot(to, e.across) <= 0.1f) continue;
                pair.SetNormal(i, toCar ? e.across : -e.across); Interlocked.Increment(ref OwnSideCount);
            }
        }

        static void High(ref ModifiableContactPair pair, int i, float comY) { Vector3 at = pair.GetPoint(i); at.y = Mathf.Max(at.y, comY); pair.SetPoint(i, at); }

        static bool Stands(ref Entry e, EntityId id)
        {
            if (e.step < e.slotTo) return false;
            for (int i = 0; i < e.thingCount; i++) if (e.things[i] == id) return true;
            return false;
        }
    }
}
