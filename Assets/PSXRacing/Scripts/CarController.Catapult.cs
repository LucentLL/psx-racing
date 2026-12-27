using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CRASHES: NO CATAPULT (physics-1226; the owner, 2026-12-25: "sometimes my car launches unrealistically high on a
    /// collision (like 40ft into the air ...)"). Reproduced and followed contact by contact: the engine sweeps two bodies
    /// against each other only when they close more in a step than three quarters of their half heights together: a car and a
    /// wreck from 116 to 122 mph on, a car and a barrier's mesh from 54. Below that the first contact is found when the nose is
    /// already in the other car, up to 0.78 m, and the engine takes the shortest way out. With all four wheels on the road that
    /// is always back: 1.1 m of the two overlap in height. Two feet up only 0.46 m do, so the way out is UP, with 10 m/s of
    /// push-out a step: 377 of 2,304 arrivals thrown, 45 ft. Then his floor stands on the other car's front edge, which turns
    /// forward speed into height like a ramp: nose 4 to 30 degrees in 5 steps, 98 ft.
    ///
    /// 1. HERE, the cause: a car that would reach the front of a car, a barrier or a post in this step, and stand so deep in it
    ///    at the end of it that the short way out is up, is moved to the place of first touch, which it would have passed in
    ///    this very step, and keeps all its speed. So the first contact is a finger's width deep and faces the car: the crash it
    ///    would have been, damage and all. It is what the engine does by itself above the speeds named. Everything else stays
    ///    the engine's own, to the last bit: all crashes on the wheels, landings, every road, curb, crest and jump.
    /// 2. In GhostContactFilter.Catapult.cs, the net: a floor is no ramp.
    /// The other cure at the cause would have been contacts ahead of the touch (ContinuousSpeculative, or a wide contact
    /// offset). They come with everything around the car, the road's seams first: that is what turned the rivals over.
    /// </summary>
    public partial class CarController
    {
        /// <summary>LAB row CRASHES: NO CATAPULT. For every racer, can be flipped in a race. PSX_NO_CATAPULT=1 / 0.</summary>
        public static bool NoCatapultOn = System.Environment.GetEnvironmentVariable("PSX_NO_CATAPULT") != "0";
        /// <summary>LAB row CRASHES: PUSHED AT BUMPER HEIGHT (GhostContactFilter.Lever.cs). For every racer, can be flipped in a race. PSX_LOW_PUSH=1 / 0.</summary>
        public static bool LowPushOn = System.Environment.GetEnvironmentVariable("PSX_LOW_PUSH") != "0";

        /// <summary>MeetMps: slower than this along the face the nose gets 3 in deep at most, and nothing is done. SkimM: a lower
        /// overlap in height than this is a scrape over the top, no crash. LevelY: more upright than this is a face. SweptAlone: two
        /// bodies that close more than this share of their least half sizes in a step are swept by the engine, at the first touch.
        /// RideShare: less of the height than this met, and he rides over another racer.</summary>
        const float MeetMps = 5f, SkimM = 0.10f, LevelY = 0.5f, MeetSkinM = 0.02f, TouchM = 0.01f, OthersMps = 60f, SweptAlone = 0.75f, RideShare = 1f / 3f, UnderEdgeM = 0.05f, FaceReachM = 4f, RunHalfM = 0.5f, SlotM = 2f;
        /// <summary>How many crashes began at the place of first touch since the program began (the checks read it).</summary>
        public static int MeetCount, NoRoomCount;
        static readonly RaycastHit[] meetHits = new RaycastHit[16];
        static readonly Collider[] meetCars = new Collider[24];

        /// <summary>Last thing in the physics step, when every force has been given at the place the car had.</summary>
        void MeetFirst()
        {
            if (!NoCatapultOn || ghostBox == null || Body.isKinematic) return;
            Vector3 v = Body.linearVelocity; float speed = v.magnitude, dt = Time.fixedDeltaTime;
            GhostContactFilter.Things(ghostBox, AllWheelsGrounded);
            if (speed < MeetMps) { GhostContactFilter.InSlot(ghostBox, false, true); return; }
            Quaternion q = Body.rotation; Vector3 half = ghostBox.size * 0.5f, c = Body.position + q * ghostBox.center, way = Vector3.zero, dir = v / speed;
            float first = 1f, cos = 1f; bool act = false; Collider met = null;

            // what stands: barriers, rails, walls, posts, trunks
            var skin = new Vector3(MeetSkinM, MeetSkinM, MeetSkinM);
            int n = Physics.BoxCastNonAlloc(c, half + skin, dir, meetHits, q, speed * dt * 1.5f + 0.05f, 1 << TreeTrunks.SolidLayer, QueryTriggerInteraction.Ignore);
            if (GhostContactFilter.InSlot(ghostBox, n > 0 && Between(c, half, q, v), n > 0)) n = 0;   // (between two barriers what stands is the engine's own, as without this rule)
            Vector3 side = Vector3.zero; float sideY = 0f; bool beside = n > 0 && GhostContactFilter.Beside(ghostBox, out side, out sideY);
            for (int i = 0; i < n; i++)
            {
                Vector3 face = meetHits[i].normal; float closing = -Vector3.Dot(v, face), far = meetHits[i].distance; Collider thing = meetHits[i].collider;
                GhostContactFilter.Thing(ghostBox, thing, closing > WallMps && Mathf.Abs(face.y) < LevelY);
                if (beside) Across(thing, new Vector3(c.x, sideY, c.z), -side, 0f);
                if (far <= 0f || closing <= 0.1f) continue;                // (in touch already: the engine has it)
                if (!Across(thing, meetHits[i].point - Vector3.up * UnderEdgeM, v, 1f)) Across(thing, meetHits[i].point + Vector3.up * UnderEdgeM, v, 1f);
                float at = (far * closing / speed + MeetSkinM) / (closing * dt);
                if (at >= first) continue;
                first = at; act = false;
                if (closing < MeetMps || Mathf.Abs(face.y) >= LevelY) continue;
                float deep = closing * dt * (1f - at);
                if (closing * dt > SweptAlone * (Least(half) + (thing is MeshCollider ? 0f : Least(thing.bounds.extents)))) continue;   // (the engine sweeps this one itself: what counts is the way TOWARDS the face)
                act = !Clears(thing, c, half, q, v, dt, SkimM) && Clears(thing, c, half, q, v, dt, deep + SkimM);
                way = v * dt; cos = closing / speed; met = thing;
            }

            // cars: racers, traffic, wrecks, parked ones
            var reach = Vector3.one * (OthersMps * dt + 0.1f);
            n = Physics.OverlapBoxNonAlloc(c + v * (dt * 0.5f), half + reach + Vector3.forward * (speed * dt * 0.5f), meetCars, q, 1 << 2 | 1 << gameObject.layer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (!(meetCars[i] is BoxCollider box) || box == ghostBox) continue;
                Rigidbody rb = box.attachedRigidbody; if (rb == Body || Physics.GetIgnoreCollision(ghostBox, box)) continue;   // (a car he may pass through, just after a reset)
                Vector3 v2 = Vector3.zero;
                if (rb == null) { GhostContactFilter.Thing(ghostBox, box, false); Vector3 mid = box.transform.TransformPoint(box.center); Across(box, new Vector3(c.x, mid.y, c.z), mid - c, 0f); }
                else
                {
                    v2 = rb.linearVelocity; GhostContactFilter.Shove(box, v); GhostContactFilter.Shove(ghostBox, v2);
                    if (v2.sqrMagnitude > v.sqrMagnitude && GhostContactFilter.Knows(box)) continue;   // the faster of two racers does it
                }
                PoseOf(box, rb, out Vector3 c2, out Quaternion q2, out Vector3 half2);
                Vector3 go = (v - v2) * dt;
                if (!Meet(c2 - c, go, q, half, q2, half2, out float at, out Vector3 face, out float high, out float highThen) || at >= first) continue;
                first = at; float closing = -Vector3.Dot(go, face) / dt; act = false;
                // met by less than a third of the height, a RACER is ridden over, as ever: stopped at that edge he gives it the whole hit
                // 0.7 m over its middle, and on its springs it goes over its nose (90 mph faster, 80 cm up: 28 of 128 on the roof, else 0).
                // Not so a wreck: it lies on the road, and riding over it is the catapult (80 cm up: 27 of 32 thrown, 90 ft)
                if (GhostContactFilter.Knows(box) && high < RideShare * 2f * Mathf.Min(half.y, half2.y)) { GhostContactFilter.Leave(ghostBox, box); continue; }
                if (closing < MeetMps || Mathf.Abs(face.y) >= LevelY) continue;
                if (go.magnitude > SweptAlone * (Least(half) + Least(half2))) continue;
                act = high >= SkimM && highThen >= 0f && highThen < closing * dt * (1f - at) + SkimM;
                way = go; cos = closing * dt / go.magnitude; met = box;
            }
            if (!act) return;
            Vector3 move = way * first + way.normalized * (TouchM / Mathf.Max(0.3f, cos));
            if (!Room(c, move, half, q, met)) { NoRoomCount++; return; }
            Body.position += move; EaseMove(move, Mathf.Max(0f, Vector3.Dot(v, move.normalized))); MeetCount++;
        }

        /// <summary>Which way is across the thing: the face a level ray meets, <paramref name="back"/> m before <paramref name="at"/>. Just under (or over) the
        /// place he touches, for his floor meets the edge itself, and an edge faces nowhere. A ray that meets no face tells nothing (a barrier's end beside him).</summary>
        bool Across(Collider thing, Vector3 at, Vector3 way, float back)
        {
            way.y = 0f; if (way.sqrMagnitude < 0.01f) return false; way.Normalize();
            if (!thing.Raycast(new Ray(at - way * back, way), out RaycastHit hit, FaceReachM) || !Runs(thing, hit)) return false;
            GhostContactFilter.Across(ghostBox, thing, hit.normal, at.y); return true;
        }

        /// <summary>
        /// BETWEEN TWO THINGS THAT STAND: a funnel of two barriers, a slot narrower than he is wide and SlotM (3.8 m between the two,
        /// narrower than any lane between barriers). They squeeze him at two heights,
        /// and with every push level nothing but that turns him (12 degrees, 50 mph: on the roof 4 of 100 without the rule, 16 with it). Looked for from the
        /// end that goes first, at the height where a barrier and a rail have their face.
        /// </summary>
        bool Between(Vector3 c, Vector3 half, Quaternion q, Vector3 v)
        {
            Vector3 f = q * Vector3.forward, r = q * Vector3.right; f.y = r.y = 0f; if (f.sqrMagnitude < 0.25f || r.sqrMagnitude < 0.25f) return false; f.Normalize(); r.Normalize();
            Vector3 from = c + f * (half.z * 0.9f * Mathf.Sign(Vector3.Dot(v, f))); from.y = Body.worldCenterOfMass.y + SkimM; float wide = 2f * half.x + SlotM; const int solid = 1 << TreeTrunks.SolidLayer;
            return Physics.Raycast(from, r, out RaycastHit a, wide, solid, QueryTriggerInteraction.Ignore) && Physics.Raycast(from, -r, out RaycastHit b, wide - a.distance, solid, QueryTriggerInteraction.Ignore)
                && Vector3.Dot(a.normal, b.normal) < -0.5f;
        }

        /// <summary>Does the face go on for half a meter to both sides? A barrier, a rail, a wall, a parked car: not a sign's, a lamp's or a railing's post, and
        /// not the last of a barrier: there the engine decides.</summary>
        static bool Runs(Collider thing, RaycastHit wall)
        {
            Vector3 f = wall.normal; f.y = 0f; if (f.sqrMagnitude < 0.25f) return false; f.Normalize();
            Vector3 along = Vector3.Cross(Vector3.up, f) * RunHalfM, from = wall.point + f * RunHalfM;
            return thing.Raycast(new Ray(from + along, -f), out RaycastHit l, 2f * RunHalfM) && Vector3.Dot(l.normal, f) > 0.7f
                && thing.Raycast(new Ray(from - along, -f), out RaycastHit r, 2f * RunHalfM) && Vector3.Dot(r.normal, f) > 0.7f;
        }

        /// <summary>Is the place free of everything the car did not stand in already: a wall beside it, a third car, the ground.
        /// If not, the engine keeps the step, and GhostContactFilter.Catapult.cs what comes of it.</summary>
        bool Room(Vector3 c, Vector3 move, Vector3 half, Quaternion q, Collider met)
        {
            Vector3 h = half - Vector3.one * (TouchM * 3f); int mask = GroundAndSolids | 1 << 2 | 1 << gameObject.layer;
            int n = Physics.OverlapBoxNonAlloc(c + move, h, meetCars, q, mask, QueryTriggerInteraction.Ignore), n0 = -1;
            for (int i = 0; i < n; i++)
            {
                Collider o = meetCars[i]; if (o == met || o == ghostBox || o.attachedRigidbody == Body || Physics.GetIgnoreLayerCollision(gameObject.layer, o.gameObject.layer) || Physics.GetIgnoreCollision(ghostBox, o)) continue;
                if (n0 < 0) n0 = Physics.OverlapBoxNonAlloc(c, h, meetWas, q, mask, QueryTriggerInteraction.Ignore);
                if (System.Array.IndexOf(meetWas, o, 0, n0) < 0) return false;
            }
            return true;
        }
        static readonly Collider[] meetWas = new Collider[24];

        /// <summary>Would the car pass over <paramref name="thing"/> on this step's way if it were <paramref name="up"/> higher?</summary>
        static bool Clears(Collider thing, Vector3 c, Vector3 half, Quaternion q, Vector3 v, float dt, float up)
        {
            int n = Physics.BoxCastNonAlloc(c + Vector3.up * up, half, v.normalized, meetOver, q, v.magnitude * dt, 1 << TreeTrunks.SolidLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (meetOver[i].collider == thing) return false;
            return true;
        }
        static float Least(Vector3 v) => Mathf.Min(v.x, Mathf.Min(v.y, v.z));
        static readonly RaycastHit[] meetOver = new RaycastHit[16];

        /// <summary>The box as the physics has it (an interpolated body's transform is a drawn pose).</summary>
        static void PoseOf(BoxCollider box, Rigidbody rb, out Vector3 c, out Quaternion q, out Vector3 half)
        {
            Transform t = box.transform; half = Vector3.Scale(box.size, t.lossyScale) * 0.5f;
            if (rb == null) { c = t.TransformPoint(box.center); q = t.rotation; return; }
            Transform b = rb.transform; Quaternion inv = Quaternion.Inverse(b.rotation);
            c = rb.position + rb.rotation * (inv * (t.TransformPoint(box.center) - b.position)); q = rb.rotation * (inv * t.rotation);
        }

        /// <summary>
        /// Two boxes, the first on the way <paramref name="go"/> against the second: do they touch within it, when (0 to 1), on
        /// which face (towards the first), and how much of their height overlaps then and at the end of the way. Fifteen axes,
        /// the last one to close is the face they meet on. False when they overlap already.
        /// </summary>
        static bool Meet(Vector3 to, Vector3 go, Quaternion qa, Vector3 a, Quaternion qb, Vector3 b, out float at, out Vector3 face, out float high, out float highThen)
        {
            at = -1f; face = Vector3.zero; high = highThen = float.PositiveInfinity; float leave = float.PositiveInfinity;
            Vector3 a0 = qa * Vector3.right, a1 = qa * Vector3.up, a2 = qa * Vector3.forward, b0 = qb * Vector3.right, b1 = qb * Vector3.up, b2 = qb * Vector3.forward;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int k = 0; k < 15; k++)
                {
                    Vector3 l;
                    if (k < 6) l = k == 0 ? a0 : k == 1 ? a1 : k == 2 ? a2 : k == 3 ? b0 : k == 4 ? b1 : b2;
                    else
                    {
                        int i = (k - 6) / 3, j = (k - 6) % 3;
                        l = Vector3.Cross(i == 0 ? a0 : i == 1 ? a1 : a2, j == 0 ? b0 : j == 1 ? b1 : b2);
                        float m = l.magnitude; if (m < 0.05f) continue; l /= m;
                    }
                    float r = a.x * Mathf.Abs(Vector3.Dot(a0, l)) + a.y * Mathf.Abs(Vector3.Dot(a1, l)) + a.z * Mathf.Abs(Vector3.Dot(a2, l))
                            + b.x * Mathf.Abs(Vector3.Dot(b0, l)) + b.y * Mathf.Abs(Vector3.Dot(b1, l)) + b.z * Mathf.Abs(Vector3.Dot(b2, l));
                    float s = Vector3.Dot(to, l), w = Vector3.Dot(go, l);
                    if (pass == 1)
                    {
                        if (Mathf.Abs(l.y) < LevelY) continue;
                        high = Mathf.Min(high, r - Mathf.Abs(s - w * at)); highThen = Mathf.Min(highThen, r - Mathf.Abs(s - w));
                        continue;
                    }
                    if (Mathf.Abs(w) < 1e-6f) { if (Mathf.Abs(s) >= r) return false; continue; }
                    float t0 = (s - r) / w, t1 = (s + r) / w; if (t0 > t1) (t0, t1) = (t1, t0);
                    if (t0 > at) { at = t0; face = w > 0f ? -l : l; }
                    if (t1 < leave) leave = t1;
                }
                if (pass == 0 && (at <= 0f || at >= 1f || at > leave)) return false;
            }
            return true;
        }
    }
}
