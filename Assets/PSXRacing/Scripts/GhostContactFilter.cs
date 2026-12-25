using System.Threading;
using Unity.Collections;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Drops the contacts that stop a car dead against a wall that is smooth.
    ///
    /// "I still regularly encounter invisible barriers while car is scraping
    /// against barriers of race tracks. The walls seem smooth (even bridges for
    /// drag race), but the car goes from full speed to instantly stopped."
    ///
    /// The walls WERE smooth to look at and were not smooth to the solver.
    /// Every builder barrier was a chain of separate BoxColliders, one per 4 m
    /// station chord, each overlapping the next. In the pair (car, box k+1)
    /// that box's END FACE is a real face, and it lies in the plane the car is
    /// sliding on — or up to 7 cm proud of it where the chord turns. PhysX has
    /// no way to know the face is buried inside box k: it suppresses internal
    /// edges only within ONE triangle mesh, never between two colliders. So
    /// the car's leading corner meets that end face, the contact normal points
    /// straight back down the road, and the solver deletes the forward speed
    /// in a single step. The player's sweep CCD is worse than the discrete
    /// pass: it rewinds the car to the time of impact with the face and then
    /// kills the velocity along the face's normal. WallScrapeAudit measured
    /// it: 76 dead stops in 2.3 km of the old flat strip, 136 to 20 km/h in one
    /// 1/60 s step, one every 36 m.
    ///
    /// The builder now bakes each run as one closed mesh, which removes those
    /// seams at the source. This class is the net under what the builder
    /// cannot reach: the Charlotte tiles' back-to-back END CAPS where a median
    /// Jersey hands over to a bridge rail, the gore-nose rails, the open ends
    /// of a barrier at a 256 m tile boundary (two MeshColliders, so the same
    /// two-collider problem), and whatever the next builder chains again.
    ///
    /// WHAT A GHOST LOOKS LIKE, from the car's side of the pair:
    ///   * its normal is roughly horizontal and lies ALONG the road — it
    ///     pushes against (or with) the car's travel, not sideways;
    ///   * its point sits in the car's side band: less than
    ///     <see cref="GhostDepthM"/> in from the side face of the box. A seam
    ///     is an edge standing at most a few centimetres into the car's path;
    ///   * the car is SLIDING along a surface on that same side: some contact
    ///     on that side had a lateral normal this step or in the last three.
    /// The third condition is the one that makes it safe. A car driven square
    /// into a wall also has contacts at its two front corners, with sideDepth
    /// zero and a normal against travel; without "already sliding on that
    /// side" the filter would let it through the wall. A head-on or angled
    /// crash with no side contact before it is never touched.
    ///
    /// THE CONTACT CANNOT TELL A SEAM FROM A WALL, and two more guards exist
    /// because of it. At first touch a 3 cm seam and a wall closing across the
    /// road look identical from the pair: the car's leading corner, a normal
    /// against travel, penetration zero. Only the obstacle's EXTENT into the
    /// car's path differs, and the pair does not carry it. So:
    ///   * the car's own side contacts are never ghosts. A car spun sideways
    ///     into a wall meets it with its side face — sideDepth zero, normal
    ///     against travel — and that same contact is the "sliding" evidence.
    ///     A contact counted as lateral evidence is excluded from filtering,
    ///     so no contact can vouch for itself;
    ///   * <see cref="Publish"/> sweeps the car's box, shrunk by the ghost
    ///     band on each side, along its velocity for a step and a half of
    ///     travel. A seam reaches less than the band into the path and the
    ///     shrunk box slides past it; a real wall ahead — square, angled, a
    ///     step deeper than the band — is hit. Nothing is filtered on a step
    ///     whose sweep hit a face turned toward the car by more than 30
    ///     degrees; a face it is merely converging on at a shallow angle (a
    ///     wall flaring out to meet a rock cut) is one it will slide along,
    ///     and does not stand the filter down. The sweep only runs for a car
    ///     that has touched a side in the last half second.
    /// And a contact already more than <see cref="MaxGhostPenetrationM"/>
    /// deep is always kept: a seam never gets that far in, so anything that
    /// has is a wall the filter was wrong about, and the solver gets it back.
    ///
    /// The action is <c>IgnoreContact</c>: the neighbouring surface already
    /// supplies the lateral contact that holds the car on its line, so a
    /// dropped seam costs nothing but the stop.
    ///
    /// THREADING. The two events run on PhysX worker threads (inline on
    /// WebGL), several times per step with different batches of pairs. No
    /// Unity API is touched inside them beyond the pair's own accessors. The
    /// registry is a flat struct array written only on the main thread, in
    /// <see cref="Register"/>/<see cref="Publish"/>, which never overlap the
    /// simulation; the per-side "sliding" stamps are the only thing the
    /// callbacks write, through Volatile, and every thread writes the same
    /// value — the step number.
    /// </summary>
    public static class GhostContactFilter
    {
        /// <summary>Global A/B switch. Harnesses flip it to measure a wall
        /// with and without the filter; off, the callbacks return at once
        /// and Publish skips its sweep.</summary>
        public static bool Enabled = true;

        /// <summary>
        /// An edge reaching less than this into the car's side band is a
        /// ghost. The builder's worst stub stood 7 cm proud of the chord it
        /// followed, and the car's own penetration into the wall it leans on
        /// adds the solver's couple of centimetres; ten covers both with room.
        /// A kerb, a pier or a wall that steps in by more than this is a real
        /// thing the car should hit.
        /// </summary>
        public const float GhostDepthM = 0.10f;

        /// <summary>Contacts dropped since <see cref="ResetStats"/>, counted
        /// from the physics threads with Interlocked.</summary>
        public static int IgnoredCount;

        /// <summary>Below this horizontal speed a dead stop is not a symptom
        /// anybody notices, and a parking nudge should get exact physics.</summary>
        const float MinSpeedMps = 3f;
        /// <summary>A normal further off horizontal than this is ground, a
        /// kerb or a landing — the suspension's business.</summary>
        const float MaxNormalY = 0.5f;
        /// <summary>|cos| of the angle between the contact's horizontal normal
        /// and the car's travel beyond which it pushes ALONG the road.</summary>
        const float AlongTravelDot = 0.5f;
        /// <summary>|cos| between a normal and the car's right axis above which
        /// the contact is the car's SIDE meeting something: sliding evidence,
        /// and never itself a ghost. 0.8 is 37 degrees — a wall hit at a
        /// steeper angle than that is not being slid along.</summary>
        const float LateralDot = 0.8f;
        /// <summary>How far in from the side face a lateral contact may sit and
        /// still count as the car leaning on that side. The Jersey's slope
        /// puts the touch a few cm up the flank; 30 cm keeps out a lateral
        /// normal met under the floor.</summary>
        const float LateralBandM = 0.30f;
        /// <summary>Steps a side contact stays good evidence of sliding. A car
        /// grinding along a wall loses and regains contact every few steps as
        /// the stabilizers and the solver trade it back and forth.</summary>
        const int SlideMemorySteps = 3;
        /// <summary>A contact deeper than this is never dropped — see the
        /// class summary.</summary>
        const float MaxGhostPenetrationM = 0.15f;

        // ---- the path-clear sweep ----
        /// <summary>The sweep's box is the car's, shrunk by this on each side:
        /// the ghost band plus 2 cm so a seam at exactly the limit cannot clip
        /// it.</summary>
        const float ClearInsetM = GhostDepthM + 0.02f;
        /// <summary>Share of the box height taken off the bottom so the sweep
        /// rides over the road's own sag and a kerb, and off the top so an
        /// overhanging rail cap does not count.</summary>
        const float ClearFloorTrim = 0.15f;
        const float ClearRoofTrim = 0.10f;
        /// <summary>The sweep starts this far behind the car's pose, so an
        /// obstacle already inside the car's nose — exactly the one it must
        /// not miss — lies inside the swept volume rather than at its start.
        /// The buffered cast used here reports a start overlap as a hit at
        /// distance zero (the single-hit cast would skip it); either way the
        /// only start overlap that is not an obstacle is the car's own box,
        /// which <see cref="PathClear"/> skips by identity.</summary>
        const float ClearPullBackM = 0.5f;
        /// <summary>Reach past the car's nose, in steps of travel plus a
        /// margin. One step is as far as a dropped contact can let the car go
        /// before the next verdict.</summary>
        const float ClearStepsAhead = 1.5f;
        const float ClearMarginM = 0.3f;
        /// <summary>A sweep hit blocks filtering only when its face is turned
        /// toward the car's travel by more than this (sin 30 degrees): see
        /// PathClear.</summary>
        const float FacingBlockDot = 0.5f;
        /// <summary>Floor under the step used for the reach, in case the
        /// project's fixed step is shorter than the one a harness simulates.</summary>
        const float MinStepS = 1f / 50f;
        /// <summary>The sweep runs only for a car that touched a side this
        /// recently: the signature needs a side contact anyway, and a car in
        /// clear air should not pay a physics query every step.</summary>
        const int CastWarmSteps = 30;

        const int Never = -1000000;
        const int ConvUnknown = 0, ConvShape = 1, ConvActor = 2;

        /// <summary>
        /// One registered car box. Everything but the three stamps is written
        /// on the main thread only; the callbacks read it.
        /// </summary>
        struct Entry
        {
            public BoxCollider box;          // main thread only
            public EntityId id;
            public int layer, matrixMask;    // main thread only (the sweep's mask)
            public Vector3 bodyPos;          // actor pose at Publish
            public Quaternion bodyRot;
            public Vector3 centreInBody;     // box centre in the actor's frame
            public Quaternion relRot;        // box rotation in the actor's frame
            public Vector3 half;             // world half extents
            public Vector3 velocity;
            public int step;
            public int clearStep;            // the step whose sweep found the path clear
            public int lateralL, lateralR;   // written by the callbacks
            // the chin rule (physics-1225): the plane the tyres stand on, and what one step may push
            public bool floorClear;          // nothing stands in the way of the box in this step, its floor aside
            public bool wheelsCarry, landing; public float comY; public Vector3 wheelAt, wheelUp; public float chinImpulse, outStep;
            // the built things (rails, barriers, walls, posts) at the car in this step
            public EntityId built0, built1, built2; public int builtN; public Face wallR, wallL, wallF;
            // the steep ground face ahead of the car in this step (step = e.step when there is one)
            public Face bank;
            /// <summary>The wall face this contact point lies at.</summary>
            public bool WallAt(Vector3 p, out Face w)
            {
                w = default; float best = WallNearM;
                Near(ref wallR, p, ref best, ref w); Near(ref wallL, p, ref best, ref w); Near(ref wallF, p, ref best, ref w);
                return best < WallNearM;
            }
            static void Near(ref Face f, Vector3 p, ref float best, ref Face w)
            {
                if (f.n == Vector3.zero) return;
                float d = Mathf.Abs(Vector3.Dot(p - f.at, f.n)); if (d < best) { best = d; w = f; }
            }
            public bool Built(EntityId id) => builtN > 0 && (id == built0 || (builtN > 1 && id == built1) || (builtN > 2 && id == built2));
        }

        // ---- THE CHIN RULE (physics-1225; the owner, 2026-12-25: "my car launches unrealistically high ... like 40ft
        // into the air when hitting a curb", "AI cars flip randomly only open road for no apparent reason") ----
        // The tyres are rays: they climb a curb by themselves. The body is a plain box whose floor hangs 12-30 cm over
        // the road, its front edge 0.9 m ahead of the front wheels, and frictionless. Its edge on a curb's sloped face,
        // on the ground sheet just under or beside the road, or on the foot of a bank is an incline plane for PhysX: it
        // turns forward speed into upward speed and a nose-up spin (at 60 mph on a 45-degree face about 6.5 m/s up and
        // 400 deg/s, in one step; the tail then slaps the road and adds more). A real bumper and its wheels do not do
        // that: the wheel climbs, the chin scrapes. So while the tyres carry the car, what the body meets lower than
        // ChinM over the plane its tyres stand on may HOLD it (ChinHoldG of its weight in all, enough to rest on and
        // scrape along) but not throw it. A rival's sweep PREDICTS contacts up to a step's travel ahead (speculative
        // CCD); such a contact with ground the wheels are about to drive over is dropped altogether.
        // Coming DOWN on its wheels (faster than ChinLandMps into their plane) a car lands on its floor as before: what
        // lies flat under it stops it in full, or it would sink into the road for some steps.
        // Not touched: a car in the air or on fewer than two wheels, a car past 30 degrees of tilt, faces steeper
        // than about 78 degrees (a wall is a wall however low the touch), anything reaching deeper than the rule's band
        // into the box, other cars.
        public static bool ChinRule = System.Environment.GetEnvironmentVariable("PSX_CHINRULE") != "0";
        /// <summary>Lower than this over the tyres' plane the wheels take it: a curb is 6 in, the tallest 9 in.</summary>
        public const float ChinM = 0.27f;
        // ---- A BANK IS NO RAMP AT SPEED (physics-1225) ----
        // The box on the foot of a 45-degree bank at 90 mph: PhysX turns the whole of the closing speed along the face's
        // normal, 65 ft/s of it upward, and the car flies 61 ft high. A real nose digs in and folds up. So a face between
        // BankMinY and BankMaxY that the car closes on fast enough to be thrown at more than BankUpMps is given a normal
        // that throws it at just that, through the car's middle instead of under it: the rest of the hit stops the car or
        // turns it along the bank, as a wall would. Slower than that a bank is the slope it always was.
        // Only a real face: a level ray ahead of the car finds it, the contact has to lie on it and be nearer to its normal
        // than to straight up. (The contact's own normal alone is not enough: a car on its side on a flat road touches it
        // along an edge, with any normal, and lost 96 mph in one step to this rule; measured at a jump, 130 mph.)
        // And only what is steep: the changed normal takes the LEVEL speed out, which is a wall's hit and is billed as one.
        // So up to BankFromY (22 degrees; the steepest road here is 11) the slope stays the ramp it is, and from there to
        // 42 degrees (BankFullY) the rule fades in: a 35 degree bank at 90 mph wrecks the car (bill 24 to 26 m/s) and need not kill. A landing on a slope is never touched: its fall must stop.
        public static bool BankRule = System.Environment.GetEnvironmentVariable("PSX_BANKRULE") != "0";
        public static float BankFromY = 0.927f, BankFullY = 0.743f;
        const float BankUpMps = 3f, SlopeIsGroundY = 0.82f, BankNearM = 0.5f, BankLookMps = 6f;
        public static int BankCount;
        const float ChinLandMps = 1.2f, ChinFlatDot = 0.97f;
        const float ChinMinNormalY = 0.2f, ChinMaxDeepM = 0.25f, ChinMinUp = 0.866f, ChinPredictedM = 0.03f;
        /// <summary>What the body may rest on its chin with, x the car's weight.</summary>
        public const float ChinHoldG = 1.5f;
        /// <summary>Contacts the rule softened or dropped since <see cref="ResetStats"/>.</summary>
        public static int ChinCount;

        // ---- OUT OF THE GROUND, SLOWLY (physics-1225) ----
        // PhysX pushes a body out of what it stands in at up to 10 m/s (Unity's default). Out of the ground that is a throw
        // 17 ft high, so whatever pushes UP may do it at OutUpMps. Sideways it stays as it was: capped there too, a car
        // that leaned on a guardrail was not pushed off it any more and climbed over it (measured: 100 mph at 10 degrees,
        // onto its roof, where the old rules slid along).
        public static bool OutOfSolidCap = System.Environment.GetEnvironmentVariable("PSX_OUTCAP") != "0";
        const float OutUpMps = 3f, OutUpY = 0.35f;

        /// <summary>MAIN THREAD, after <see cref="Publish"/>: do the tyres carry this car, and on which plane. The caller
        /// says no while something taller than a curb stands at the car: the foot of a wall or a bank is no curb.</summary>
        public static void Stand(BoxCollider box, bool wheelsCarry, Vector3 at, Vector3 up, float mass)
        {
            if (ReferenceEquals(box, null)) return;
            int k = IndexOf(box);
            if (k < 0) return;
            ref Entry e = ref entries[k];
            e.wheelsCarry = wheelsCarry && ChinRule && Vector3.Dot(e.bodyRot * Vector3.up, up) > ChinMinUp;
            e.wheelAt = at; e.wheelUp = up;
            e.landing = Vector3.Dot(e.velocity, up) < -ChinLandMps;
            e.chinImpulse = mass * 9.81f * ChinHoldG * Time.fixedDeltaTime;
            e.outStep = OutUpMps * Time.fixedDeltaTime;
        }

        // ---- A WALL IS A WALL (physics-1225) ----
        // A guardrail's collider is 5.5 cm thick and stands 48 to 79 cm high. At 100 mph and 25 degrees the car's box gets
        // 30 cm into it in one step, and PhysX pushes it out the shortest way: that is UP, through the box's floor, or
        // back, along its nose. The rail did not stop the car sideways at all; it climbed, rolled over it or stopped dead
        // (measured, with the old rules too: 25 ft high, on the roof). So near a built thing (the solid layer) level rays
        // find the face the car runs along or into, and a contact at that face pushes square off it: the depth is the
        // box's own depth in that face, the push acts at the height of the centre of mass. No lift, no tipping, no
        // catching on the next panel; the car slides along, and a square hit stops it as a wall does.
        // A built thing without such a face at the car (a post, the end of a rail beside the nose) may lift it by no more
        // than BuiltUpMps in all. A car that comes down ON a built thing is carried by it, and a hull that is a gentle
        // slope where the car meets it (up to 35 degrees) is ground.
        public static bool BuiltRule = System.Environment.GetEnvironmentVariable("PSX_BUILTRULE") != "0";
        public static float BuiltUpMps = 1f;
        public static int BuiltCount;
        const int BuiltLayer = 9;
        // a face counts as a wall when it is steeper than 53 degrees; it is looked for this high over the box's lowest corner
        const float WallMaxNormalY = 0.6f, WallLowM = 0.05f, WallHighM = 0.42f, WallNearM = 0.35f;
        struct Face { public Vector3 at, n; public int step; }
        static readonly Collider[] builtHits = new Collider[4];
        /// <summary>MAIN THREAD, after <see cref="Publish"/>: which built things the box touches, or will within two steps.</summary>
        public static void LookForBuilt(BoxCollider box)
        {
            int k = ReferenceEquals(box, null) ? -1 : IndexOf(box);
            if (k < 0) return;
            ref Entry e = ref entries[k];
            e.builtN = 0; if (!BuiltRule) return;
            Quaternion rot = e.bodyRot * e.relRot; Vector3 go = e.velocity * Time.fixedDeltaTime, c = e.bodyPos + e.bodyRot * e.centreInBody;
            var half = new Vector3(e.half.x + 0.10f + Mathf.Abs(Vector3.Dot(go, rot * Vector3.right)), e.half.y + 0.05f, e.half.z + 0.10f + Mathf.Abs(Vector3.Dot(go, rot * Vector3.forward)));
            int n = Physics.OverlapBoxNonAlloc(c + go, half, builtHits, rot, 1 << BuiltLayer, QueryTriggerInteraction.Ignore);
            if (n == 0) return;
            Vector3 level = e.velocity; level.y = 0f; float v = level.magnitude; Collider slope = null;
            if (v > 2f && Physics.Raycast(c, level / v, out var hit, e.half.z + 2f * v * Time.fixedDeltaTime, 1 << BuiltLayer, QueryTriggerInteraction.Ignore) && hit.normal.y > SlopeIsGroundY) slope = hit.collider;
            // the faces: to the right, to the left, and where it is going
            Vector3 r = rot * Vector3.right, f = rot * Vector3.forward, u = rot * Vector3.up;
            float low = c.y - Mathf.Abs(r.y) * e.half.x - Mathf.Abs(u.y) * e.half.y - Mathf.Abs(f.y) * e.half.z;
            Vector3 side = r; side.y = 0f; float sl = side.magnitude;
            if (sl > 0.3f) { side /= sl; FaceAt(ref e.wallR, ref e, c, side, e.half.z + 0.20f, low, SideFacesDot); FaceAt(ref e.wallL, ref e, c, -side, e.half.z + 0.20f, low, SideFacesDot); }
            if (v > 2f) FaceAt(ref e.wallF, ref e, c, level / v, e.half.z + e.half.x + 2f * v * Time.fixedDeltaTime, low, 0f);
            // (ahead, through a gap of the wall it runs along, onto the end of the next piece: not in its way)
            if (Behind(ref e.wallF, ref e.wallR) || Behind(ref e.wallF, ref e.wallL)) e.wallF.n = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Collider b = builtHits[i]; builtHits[i] = null;
                if (ReferenceEquals(b, slope) || e.builtN > 2) continue;
                if (e.builtN == 0) e.built0 = b.GetEntityId(); else if (e.builtN == 1) e.built1 = b.GetEntityId(); else e.built2 = b.GetEntityId();
                e.builtN++;
            }
        }

        /// <summary>MAIN THREAD, after <see cref="Publish"/>: is there a steep face of the ground ahead (see the bank rule).</summary>
        public static void LookForBank(BoxCollider box)
        {
            int k = ReferenceEquals(box, null) ? -1 : IndexOf(box);
            if (k < 0) return;
            ref Entry e = ref entries[k];
            Vector3 level = e.velocity; level.y = 0f; float v = level.magnitude;
            if (!BankRule || v < BankLookMps) return;
            Quaternion rot = e.bodyRot * e.relRot; Vector3 r = rot * Vector3.right, u = rot * Vector3.up, f = rot * Vector3.forward, c = e.bodyPos + e.bodyRot * e.centreInBody;
            float low = c.y - Mathf.Abs(r.y) * e.half.x - Mathf.Abs(u.y) * e.half.y - Mathf.Abs(f.y) * e.half.z, reach = e.half.z + 2f * e.half.x + 2f * v * Time.fixedDeltaTime;
            for (int i = 0; i < 2; i++)
                if (Physics.Raycast(new Vector3(c.x, low + (i == 0 ? WallLowM : WallHighM), c.z), level / v, out var hit, reach, Physics.AllLayers ^ ((1 << BuiltLayer) | (1 << box.gameObject.layer)), QueryTriggerInteraction.Ignore) &&
                    hit.normal.y >= 0f && hit.normal.y < BankFromY) { e.bank.n = hit.normal; e.bank.at = hit.point; e.bank.step = e.step; return; }
        }

        const float SideFacesDot = 0.45f;
        static bool Behind(ref Face f, ref Face side) => f.n != Vector3.zero && side.n != Vector3.zero && Vector3.Dot(f.n, side.n) < 0.9f && Vector3.Dot(f.at - side.at, side.n) < 0.02f;
        /// <summary>The nearest steep face of a built thing along <paramref name="dir"/>, at two heights. A face seen from
        /// its other side is the same thin rail with the car's middle already past it: then the side it came from stands.</summary>
        /// <remarks>To the side it has to face the car (<paramref name="facing"/>): a ray through the gap between two
        /// pieces of a wall met the end of the next piece, and the whole car was "2.1 m deep" in it (measured, one car of 16
        /// along pieces 3 cm out of line at 90 mph: 78 mph lost in one step).</remarks>
        static void FaceAt(ref Face w, ref Entry e, Vector3 c, Vector3 dir, float reach, float low, float facing)
        {
            bool found = false; RaycastHit best = default;
            for (int i = 0; i < 2; i++)
                if (Physics.Raycast(new Vector3(c.x, low + (i == 0 ? WallHighM : WallLowM), c.z), dir, out var hit, reach, 1 << BuiltLayer, QueryTriggerInteraction.Ignore) &&
                    Mathf.Abs(hit.normal.y) < WallMaxNormalY && Mathf.Abs(Vector3.Dot(hit.normal, dir)) >= facing * Mathf.Sqrt(1f - hit.normal.y * hit.normal.y) && (!found || hit.distance < best.distance)) { best = hit; found = true; }
            if (!found) { if (e.step - w.step > 2) w.n = Vector3.zero; return; }
            Vector3 n = best.normal; n.y = 0f; n.Normalize();
            if (w.n != Vector3.zero && Vector3.Dot(n, w.n) < -0.5f && Mathf.Abs(Vector3.Dot(best.point - w.at, w.n)) < 0.30f) { w.step = e.step; return; }
            w.n = n; w.at = best.point; w.step = e.step;
        }

        static readonly Collider[] tall = new Collider[1];
        /// <summary>MAIN THREAD: does something reach higher than a curb (<see cref="ChinM"/> over the tyres' plane) where
        /// the box is, or will be within two steps? Asked of a slab as wide and long as the car.</summary>
        public static bool TallerThanACurb(BoxCollider box, Vector3 at, Vector3 up, Vector3 velocity)
        {
            int k = ReferenceEquals(box, null) ? -1 : IndexOf(box);
            if (k < 0) return false;
            ref Entry e = ref entries[k];
            Quaternion rot = e.bodyRot * e.relRot; Vector3 go = Vector3.ProjectOnPlane(velocity, up) * Time.fixedDeltaTime;
            Vector3 c = e.bodyPos + e.bodyRot * e.centreInBody; c -= up * (Vector3.Dot(c - at, up) - ChinM - 0.10f);
            var half = new Vector3(e.half.x + 0.10f + Mathf.Abs(Vector3.Dot(go, rot * Vector3.right)), 0.06f, e.half.z + 0.10f + Mathf.Abs(Vector3.Dot(go, rot * Vector3.forward)));
            return Physics.OverlapBoxNonAlloc(c + go, half, tall, rot, ~(1 << box.gameObject.layer), QueryTriggerInteraction.Ignore) > 0;
        }

        static Entry[] entries = new Entry[16];
        static int count;
        static bool subscribed;
        /// <summary>
        /// What the pair's position/rotation describe: the SHAPE's world pose
        /// (PhysX documents PxContactModifyPair::transform as shape-to-world)
        /// or the actor's. Learned once, from the first discrete pair whose
        /// pose matches one reading to the millimetre and not the other, and
        /// the same for every car after that. It matters for the side-band
        /// test only through the box's centre offset, which is zero across on
        /// every car — but a harness box on a child object has one.
        /// </summary>
        static int poseConvention;
        static readonly RaycastHit[] castHits = new RaycastHit[8];
        static readonly System.Action<PhysicsScene, NativeArray<ModifiableContactPair>> onModify = OnModify;
        static readonly System.Action<PhysicsScene, NativeArray<ModifiableContactPair>> onModifyCCD = OnModifyCCD;

        public static void ResetStats() { Interlocked.Exchange(ref IgnoredCount, 0); Interlocked.Exchange(ref ChinCount, 0); }

        /// <summary>
        /// Enter a car's box. Idempotent. Subscribes both events on first use
        /// rather than from a RuntimeInitializeOnLoadMethod, because the
        /// edit-mode audits register a bare probe box with no play mode and no
        /// CarController anywhere. Works for any BoxCollider; with an
        /// attachedRigidbody the pose is the body's.
        /// </summary>
        public static void Register(BoxCollider box)
        {
            if (box == null) return;
            box.hasModifiableContacts = true;
            if (!subscribed)
            {
                Physics.ContactModifyEvent += onModify;
                Physics.ContactModifyEventCCD += onModifyCCD;
                subscribed = true;
            }

            int k = IndexOf(box);
            if (k < 0)
            {
                if (count == entries.Length) Purge();
                if (count == entries.Length) System.Array.Resize(ref entries, entries.Length * 2);
                k = count;
                entries[k] = new Entry
                {
                    box = box,
                    layer = -1,
                    lateralL = Never,
                    lateralR = Never,
                    clearStep = Never,
                };
                count = k + 1;
            }
            entries[k].id = box.GetEntityId();
            Capture(ref entries[k], box);
        }

        /// <summary>
        /// Take a box out. Matched by reference, not by Unity's null, so it
        /// works from an OnDestroy in which the collider has already gone.
        /// </summary>
        public static void Unregister(BoxCollider box)
        {
            if (ReferenceEquals(box, null)) return;
            int k = IndexOf(box);
            if (k < 0) return;
            if (box != null) box.hasModifiableContacts = false;
            int last = count - 1;
            entries[k] = entries[last];
            entries[last] = default;
            count = last;
        }

        /// <summary>
        /// MAIN THREAD, once per physics step, before the step. Re-reads the
        /// pose, the box's centre and size — CarBody.Apply rewrites both per
        /// model at runtime — and the velocity, advances the car's step
        /// counter, and runs the path-clear sweep. A box that was never
        /// registered, or has been destroyed, is ignored.
        /// </summary>
        public static void Publish(BoxCollider box)
        {
            if (ReferenceEquals(box, null)) return;
            int k = IndexOf(box);
            if (k < 0 || box == null) return;
            ref Entry e = ref entries[k];
            Capture(ref e, box);
            e.step++;
            bool warm = e.step - Mathf.Max(e.lateralL, e.lateralR) <= CastWarmSteps;
            e.clearStep = Enabled && warm && PathClear(ref e, box) ? e.step : Never;
            e.floorClear = FloorRule && FloorIsClear(ref e, box);
        }

        /// <summary>
        /// Enter Play Mode with domain reload off keeps statics: an edit-mode
        /// audit's probe would still be registered and a harness's
        /// Enabled = false would still be set. Start every play session clean.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlay()
        {
            if (subscribed)
            {
                Physics.ContactModifyEvent -= onModify;
                Physics.ContactModifyEventCCD -= onModifyCCD;
                subscribed = false;
            }
            for (int i = 0; i < entries.Length; i++) entries[i] = default;
            count = 0;
            poseConvention = ConvUnknown;
            IgnoredCount = 0;
            Enabled = true;
        }

        static int IndexOf(BoxCollider box)
        {
            for (int i = 0; i < count; i++)
                if (ReferenceEquals(entries[i].box, box)) return i;
            return -1;
        }

        /// <summary>Drop entries whose collider was destroyed without an
        /// Unregister, before growing the table for a new one.</summary>
        static void Purge()
        {
            for (int i = count - 1; i >= 0; i--)
            {
                if (entries[i].box != null) continue;
                entries[i] = entries[count - 1];
                entries[count - 1] = default;
                count--;
            }
        }

        static void Capture(ref Entry e, BoxCollider box)
        {
            Transform bt = box.transform;
            Rigidbody rb = box.attachedRigidbody;
            Transform body = rb != null ? rb.transform : bt;
            // The RIGIDBODY's pose, not the transform's: every car is
            // interpolated, and in FixedUpdate its transform can be a drawn
            // pose between steps rather than the one PhysX is about to use.
            e.bodyPos = rb != null ? rb.position : bt.position;
            e.bodyRot = rb != null ? rb.rotation : bt.rotation;
            e.velocity = rb != null ? rb.linearVelocity : Vector3.zero;
            e.comY = rb != null ? rb.worldCenterOfMass.y : bt.position.y;
            Vector3 scale = bt.lossyScale;
            Vector3 size = Vector3.Scale(box.size, scale);
            e.half = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f;
            if (body == bt)
            {
                e.relRot = Quaternion.identity;
                e.centreInBody = Vector3.Scale(box.center, scale);
            }
            else
            {
                // A box on a child of the body. Child and body are drawn
                // together, so their RELATIVE pose is right even mid-
                // interpolation.
                Quaternion inv = Quaternion.Inverse(body.rotation);
                e.relRot = inv * bt.rotation;
                e.centreInBody = inv * (bt.TransformPoint(box.center) - body.position);
            }
        }

        /// <summary>
        /// Is the car's path clear of anything reaching deeper than the ghost
        /// band, for the next step and a half? The car's box, shrunk by
        /// <see cref="ClearInsetM"/> on both sides and trimmed top and bottom,
        /// swept along the velocity — the 3D velocity, so a climb does not
        /// read as the road rising into the box. Any hit but the car itself
        /// means no filtering this step, including another car ahead.
        /// </summary>
        static bool PathClear(ref Entry e, BoxCollider box)
        {
            Vector3 v = e.velocity;
            float flat = new Vector3(v.x, 0f, v.z).magnitude;
            if (flat <= MinSpeedMps) return false;
            float speed = v.magnitude;
            Vector3 dir = v / speed;

            Quaternion rot = e.bodyRot * e.relRot;
            Vector3 centre = e.bodyPos + e.bodyRot * e.centreInBody;
            Vector3 h = e.half;
            float inset = Mathf.Min(ClearInsetM, h.x * 0.5f);
            float floorTrim = 2f * h.y * ClearFloorTrim;
            float roofTrim = 2f * h.y * ClearRoofTrim;
            var half = new Vector3(h.x - inset, h.y - 0.5f * (floorTrim + roofTrim), h.z);
            float pull = Mathf.Min(ClearPullBackM, h.z);
            Vector3 from = centre + rot * new Vector3(0f, 0.5f * (floorTrim - roofTrim), 0f) - dir * pull;
            float reach = pull + speed * Mathf.Max(Time.fixedDeltaTime, MinStepS) * ClearStepsAhead + ClearMarginM;

            PhysicsScene scene = box.gameObject.scene.GetPhysicsScene();
            int hits = scene.BoxCast(from, half, dir, castHits, rot, reach, CastMask(ref e, box),
                                     QueryTriggerInteraction.Ignore);
            Rigidbody rb = box.attachedRigidbody;
            Vector3 travel = new Vector3(v.x, 0f, v.z) / flat;
            for (int i = 0; i < hits; i++)
            {
                Collider c = castHits[i].collider;
                if (c == null || c == box) continue;
                if (rb != null && c.attachedRigidbody == rb) continue;
                // ONLY A FACE TURNED TOWARD THE CAR is a wall ahead. A face
                // the car is converging on at a shallow angle — where a guard
                // wall flares out to meet a rock face that runs straight on,
                // 3.6 degrees at Mount Mitchell wp 1533 — is a surface it will
                // slide along, and every contact with it is lateral (never a
                // ghost anyway); standing the filter down for it left the
                // hand-over's own seam live, and it stopped the car dead. A
                // pier, a wall end, a step or a wall closing across the road
                // faces the car by more than 30 degrees and still blocks, and
                // whatever the sweep says, nothing reaching deeper than
                // GhostDepthM into the side band is ever filtered. A cast that
                // starts overlapping something reports a normal straight back
                // along the cast: that blocks, as it should.
                Vector3 n = castHits[i].normal; n.y = 0f;
                if (n.sqrMagnitude > 1e-6f && Vector3.Dot(n.normalized, travel) > -FacingBlockDot) continue;
                return false;
            }
            return true;
        }

        // ---- THE FLOOR ON A SEAM (physics-1225) ----
        // A car that slides on its floor (after a jump, over a crest, at the top of a curb) meets the edges between the
        // ground's triangles with its lower front edge, and PhysX may answer with a push straight back out of a smooth
        // slope: 66 mph lost in one step on a 15 degree bank, 88 on a jump's ramp, 84 at a 6 in curb (measured, with the old
        // rules too). It is the wall seams' ghost on the floor. So: a contact with the ground, at the lower edge (up to
        // FloorSeamM over the floor), pushing against the travel, is dropped when a sweep of the box over the next step and
        // a half, its floor lifted by that much, finds nothing that faces the car by more than 20 degrees.
        public static bool FloorRule = System.Environment.GetEnvironmentVariable("PSX_FLOORRULE") != "0";
        const float FloorSeamM = 0.06f, FloorSeamMps = 8f, FloorFaceDot = 0.35f;
        public static int FloorCount;
        static bool FloorIsClear(ref Entry e, BoxCollider box)
        {
            float speed = e.velocity.magnitude; if (speed < FloorSeamMps) return false;
            Vector3 dir = e.velocity / speed; Quaternion rot = e.bodyRot * e.relRot; Vector3 h = e.half;
            var half = new Vector3(h.x - 0.05f, h.y - FloorSeamM * 0.5f - 0.05f, h.z);
            float pull = Mathf.Min(ClearPullBackM, h.z);
            Vector3 from = e.bodyPos + e.bodyRot * e.centreInBody + rot * new Vector3(0f, FloorSeamM * 0.5f - 0.05f, 0f) - dir * pull;
            int n = Physics.BoxCastNonAlloc(from, half, dir, castHits, rot, pull + speed * Time.fixedDeltaTime * ClearStepsAhead + 0.1f, CastMask(ref e, box), QueryTriggerInteraction.Ignore);
            Rigidbody rb = box.attachedRigidbody;
            for (int i = 0; i < n; i++)
            {
                Collider c = castHits[i].collider;
                if (c == null || c == box || (rb != null && c.attachedRigidbody == rb)) continue;
                if (Vector3.Dot(castHits[i].normal, dir) > -FloorFaceDot) continue;
                return false;
            }
            return true;
        }

        /// <summary>The layers this box can actually touch: the collision
        /// matrix for its layer, then the body's and the collider's own
        /// include/exclude overrides — an audit probe excludes everything but
        /// the walls, and its sweep should see exactly what it can hit.</summary>
        static int CastMask(ref Entry e, BoxCollider box)
        {
            int layer = box.gameObject.layer;
            if (layer != e.layer)
            {
                int m = 0;
                for (int l = 0; l < 32; l++)
                    if (!Physics.GetIgnoreLayerCollision(layer, l)) m |= 1 << l;
                e.layer = layer;
                e.matrixMask = m;
            }
            int mask = e.matrixMask;
            Rigidbody rb = box.attachedRigidbody;
            if (rb != null) mask = (mask | rb.includeLayers.value) & ~rb.excludeLayers.value;
            return (mask | box.includeLayers.value) & ~box.excludeLayers.value;
        }

        static void OnModify(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs) => Filter(pairs, false);
        static void OnModifyCCD(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs) => Filter(pairs, true);

        /// <summary>
        /// Worker thread. Two passes over the batch: the first stamps which
        /// side of which car is leaning on something, the second drops the
        /// ghosts, so a side contact and the seam it runs into can arrive in
        /// the same batch — for a city tile they arrive in the same PAIR.
        /// </summary>
        static void Filter(NativeArray<ModifiableContactPair> pairs, bool ccd)
        {
            if (!Enabled) return;
            Entry[] reg = entries;
            int n = Volatile.Read(ref count);
            if (n <= 0) return;
            if (n > reg.Length) n = reg.Length;
            int len = pairs.Length;

            // PASS 1 — sliding evidence. A normal within 37 degrees of the
            // car's right axis, met within 30 cm of that side face, is the
            // side leaning on something. Its SIGN is not asked: whichever way
            // PhysX orients it, a lateral push at a side face comes from
            // outside that face.
            for (int p = 0; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p];
                int k = CarOf(ref pair, reg, n, out bool carFirst);
                if (k < 0) continue;
                ref Entry e = ref reg[k];
                Frame(ref pair, ref e, carFirst, ccd, out Vector3 centre, out Vector3 right);
                int step = e.step;
                int cc = pair.contactCount;
                for (int i = 0; i < cc; i++)
                {
                    float lx = Vector3.Dot(pair.GetPoint(i) - centre, right);
                    if (e.half.x - Mathf.Abs(lx) > LateralBandM) continue;
                    if (Mathf.Abs(Vector3.Dot(pair.GetNormal(i), right)) <= LateralDot) continue;
                    if (lx >= 0f) Volatile.Write(ref e.lateralR, step);
                    else Volatile.Write(ref e.lateralL, step);
                }
            }

            // THE CHIN RULE (see above): before the ghosts, and whatever they say.
            for (int p = 0; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p];
                int k = CarOf(ref pair, reg, n, out bool carFirst);
                if (k < 0 || !reg[k].wheelsCarry) continue;
                ref Entry e = ref reg[k];
                int cc = pair.contactCount;
                for (int i = 0; i < cc; i++)
                {
                    Vector3 nrm = pair.GetNormal(i);
                    if (Mathf.Abs(nrm.y) < ChinMinNormalY) continue;
                    if (e.landing && Mathf.Abs(Vector3.Dot(nrm, e.wheelUp)) > ChinFlatDot) continue;
                    if (Vector3.Dot(pair.GetPoint(i) - e.wheelAt, e.wheelUp) > ChinM) continue;
                    // the ground under a standing car never pushes it DOWN: the box's floor edge caught under the lip of
                    // a curb a finger higher (measured: 3 m/s down, then the springs throw the nose up)
                    if ((carFirst ? nrm.y : -nrm.y) < 0f) { pair.IgnoreContact(i); Interlocked.Increment(ref ChinCount); continue; }
                    float sep = pair.GetSeparation(i);
                    if (sep < -ChinMaxDeepM) continue;
                    if (sep > ChinPredictedM) pair.IgnoreContact(i);
                    else pair.SetMaxImpulse(i, e.chinImpulse / cc);
                    Interlocked.Increment(ref ChinCount);
                }
            }

            // THE FLOOR ON A SEAM (see above).
            for (int p = 0; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p];
                int k = CarOf(ref pair, reg, n, out bool carFirst);
                if (k < 0 || !reg[k].floorClear) continue;
                ref Entry e = ref reg[k];
                if (e.Built(carFirst ? pair.otherColliderEntityId : pair.colliderEntityId)) continue;
                Frame(ref pair, ref e, carFirst, ccd, out Vector3 centre, out _);
                Vector3 up = e.bodyRot * e.relRot * Vector3.up, go = e.velocity.normalized;
                for (int i = 0, cc = pair.contactCount; i < cc; i++)
                {
                    Vector3 push = carFirst ? pair.GetNormal(i) : -pair.GetNormal(i);
                    if (Vector3.Dot(push, go) > -0.5f || Mathf.Abs(push.y) > MaxNormalY || pair.GetSeparation(i) < -MaxGhostPenetrationM) continue;
                    if (Vector3.Dot(pair.GetPoint(i) - centre, up) + e.half.y > FloorSeamM + 0.02f) continue;
                    pair.IgnoreContact(i);
                    Interlocked.Increment(ref FloorCount);
                }
            }

            // A WALL IS A WALL (see above).
            for (int p = 0; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p];
                int k = CarOf(ref pair, reg, n, out bool carFirst);
                if (k < 0) continue;
                ref Entry e = ref reg[k];
                if (!e.Built(carFirst ? pair.otherColliderEntityId : pair.colliderEntityId)) continue;
                float room = Mathf.Max(0f, BuiltUpMps - e.velocity.y), fall = Mathf.Max(0f, -e.velocity.y);
                for (int i = 0, cc = pair.contactCount; i < cc; i++)
                {
                    Vector3 nrm = pair.GetNormal(i), push = carFirst ? nrm : -nrm;
                    float h = Mathf.Sqrt(nrm.x * nrm.x + nrm.z * nrm.z);
                    if (e.WallAt(pair.GetPoint(i), out Face w))
                    {
                        Vector3 p1 = pair.GetPoint(i);
                        if (!ccd)
                        {
                            // the box's own depth in that face, at this point of its side
                            Quaternion rot = e.bodyRot * e.relRot; Vector3 r = rot * Vector3.right, f = rot * Vector3.forward, mid = e.bodyPos + e.bodyRot * e.centreInBody;
                            float rn = Vector3.Dot(r, w.n), fn = Vector3.Dot(f, w.n);
                            Vector3 corner = mid - r * (e.half.x * Mathf.Sign(rn)) - f * (e.half.z * Mathf.Sign(fn));
                            float m = Mathf.Min(Mathf.Abs(rn), Mathf.Abs(fn)), along = Mathf.Abs((p1.x - corner.x) * w.n.z - (p1.z - corner.z) * w.n.x);
                            pair.SetSeparation(i, Vector3.Dot(corner - w.at, w.n) + along * m / Mathf.Sqrt(Mathf.Max(0.01f, 1f - m * m)));
                        }
                        pair.SetNormal(i, carFirst ? w.n : -w.n); p1.y = e.comY; pair.SetPoint(i, p1);
                        Interlocked.Increment(ref BuiltCount);
                        continue;
                    }
                    if (h < 0.03f) continue;
                    float level = -(e.velocity.x * push.x + e.velocity.z * push.z), closing = level + -e.velocity.y * push.y;
                    if (push.y > 0f && room > 0f && level <= 4f * fall * push.y) continue;
                    Vector3 at = pair.GetPoint(i); at.y = e.comY; pair.SetPoint(i, at);
                    if (push.y < 0.03f || (room > 0f && closing * push.y <= room)) continue;
                    float y = closing > 0f ? Mathf.Clamp(room / closing, 0.02f, push.y) : 0.02f, s = Mathf.Sqrt(1f - y * y) / h;
                    var flat = new Vector3(push.x * s, y, push.z * s);
                    pair.SetNormal(i, carFirst ? flat : -flat);
                    Interlocked.Increment(ref BuiltCount);
                }
            }

            // A BANK IS NO RAMP AT SPEED (see above).
            if (BankRule)
                for (int p = 0; p < len; p++)
                {
                    ModifiableContactPair pair = pairs[p];
                    int k = CarOf(ref pair, reg, n, out bool carFirst);
                    if (k < 0) continue;
                    ref Entry e = ref reg[k];
                    if (e.bank.step != e.step || e.bank.n == Vector3.zero || e.Built(carFirst ? pair.otherColliderEntityId : pair.colliderEntityId)) continue;
                    Vector3 outOf = e.bank.n; float ay = outOf.y;
                    float closing = -Vector3.Dot(e.velocity, outOf), level = -(e.velocity.x * outOf.x + e.velocity.z * outOf.z);
                    // (falling onto it is not running into it: a level normal would not stop the fall, and the car would go
                    // into the ground. Not e.landing: that is measured on the car's own up, and a nose two degrees high at
                    // 90 mph "falls" by it)
                    if (closing * ay <= BankUpMps || level <= 4f * Mathf.Max(0f, -e.velocity.y) * ay) continue;
                    int cc = pair.contactCount;
                    for (int i = 0; i < cc; i++)
                    {
                        Vector3 nrm = pair.GetNormal(i), push = carFirst ? nrm : -nrm, at = pair.GetPoint(i);
                        float on = Vector3.Dot(push, outOf);
                        if (on < 0.7f || on < push.y || Mathf.Abs(Vector3.Dot(at - e.bank.at, outOf)) > BankNearM) continue;
                        float up = Mathf.Lerp(closing * ay, BankUpMps, Mathf.InverseLerp(BankFromY, BankFullY, ay));
                        float y = Mathf.Max(up / closing, 0.02f), h = Mathf.Sqrt(outOf.x * outOf.x + outOf.z * outOf.z), s = Mathf.Sqrt(1f - y * y) / h;
                        var flat = new Vector3(outOf.x * s, y, outOf.z * s);
                        pair.SetNormal(i, carFirst ? flat : -flat);
                        at.y = Mathf.Max(at.y, e.comY); pair.SetPoint(i, at);
                        Interlocked.Increment(ref BankCount);
                    }
                }

            // OUT OF THE GROUND, SLOWLY (see above): last, on the normals as they are now.
            if (OutOfSolidCap)
                for (int p = 0; p < len; p++)
                {
                    ModifiableContactPair pair = pairs[p];
                    int k = CarOf(ref pair, reg, n, out bool carFirst);
                    if (k < 0) continue;
                    float deepest = -reg[k].outStep; if (deepest >= 0f) continue;
                    for (int i = 0, cc = pair.contactCount; i < cc; i++)
                        if (pair.GetSeparation(i) < deepest && Mathf.Abs(pair.GetNormal(i).y) > OutUpY) pair.SetSeparation(i, deepest);
                }

            // PASS 2 — the ghosts.
            for (int p = 0; p < len; p++)
            {
                ModifiableContactPair pair = pairs[p];
                int k = CarOf(ref pair, reg, n, out bool carFirst);
                if (k < 0) continue;
                ref Entry e = ref reg[k];
                int step = e.step;
                if (e.clearStep != step) continue;
                bool slideL = step - Volatile.Read(ref e.lateralL) <= SlideMemorySteps;
                bool slideR = step - Volatile.Read(ref e.lateralR) <= SlideMemorySteps;
                if (!slideL && !slideR) continue;

                Vector3 v = carFirst ? pair.bodyVelocity : pair.otherBodyVelocity;
                v.y = 0f;
                float speed = v.magnitude;
                if (speed <= MinSpeedMps) continue;
                Vector3 travel = v / speed;

                Frame(ref pair, ref e, carFirst, ccd, out Vector3 centre, out Vector3 right);
                int cc = pair.contactCount;
                for (int i = 0; i < cc; i++)
                {
                    Vector3 nrm = pair.GetNormal(i);
                    if (Mathf.Abs(nrm.y) > MaxNormalY) continue;
                    // The car's own side meeting something is evidence, never a
                    // ghost: see the class summary on a car spun into a wall.
                    if (Mathf.Abs(Vector3.Dot(nrm, right)) > LateralDot) continue;
                    // ALONG the road, in either sense. Orienting the normal by
                    // the car's centre ("flip it until it points inward") gets
                    // a seam met by the FRONT corner right and one met by the
                    // REAR corner — the tail-out wall-ride this game is built
                    // for — backwards, and that stop would go through. The
                    // car's geometry cannot orient a normal lying along its
                    // own side face; the obstacle's could, and the pair does
                    // not carry it. Taking both senses is safe: the dangerous
                    // one (pushes against travel) is judged by every guard
                    // here, and the other — something behind the car shoving
                    // it on — is either a seam's boost or a car leaving what
                    // it touched.
                    if (Mathf.Abs(nrm.x * travel.x + nrm.z * travel.z) <= AlongTravelDot) continue;
                    float lx = Vector3.Dot(pair.GetPoint(i) - centre, right);
                    if (e.half.x - Mathf.Abs(lx) >= GhostDepthM) continue;
                    if (!(lx >= 0f ? slideR : slideL)) continue;
                    if (pair.GetSeparation(i) < -MaxGhostPenetrationM) continue;
                    pair.IgnoreContact(i);
                    Interlocked.Increment(ref IgnoredCount);
                }
            }
        }

        /// <summary>The registry slot of the pair's car, or -1 when neither
        /// collider is a registered car — or both are: car against car is
        /// never filtered.</summary>
        static int CarOf(ref ModifiableContactPair pair, Entry[] reg, int n, out bool carFirst)
        {
            EntityId a = pair.colliderEntityId;
            EntityId b = pair.otherColliderEntityId;
            int ka = -1, kb = -1;
            for (int k = 0; k < n; k++)
            {
                EntityId id = reg[k].id;
                if (id == a) ka = k;
                else if (id == b) kb = k;
            }
            carFirst = ka >= 0;
            if ((ka >= 0) == (kb >= 0)) return -1;
            return carFirst ? ka : kb;
        }

        /// <summary>
        /// The car box's centre and right axis as the SOLVER saw them for
        /// this pair — for a CCD pair that is the pose at the time of impact,
        /// up to a step's travel from the one Publish recorded, and the side
        /// band is ten centimetres wide.
        /// </summary>
        static void Frame(ref ModifiableContactPair pair, ref Entry e, bool carFirst, bool ccd,
                          out Vector3 centre, out Vector3 right)
        {
            Vector3 q = carFirst ? pair.position : pair.otherPosition;
            Quaternion r = carFirst ? pair.rotation : pair.otherRotation;
            int conv = Volatile.Read(ref poseConvention);
            if (conv == ConvUnknown && !ccd) conv = Calibrate(q, ref e);
            if (conv == ConvActor)
            {
                centre = q + r * e.centreInBody;
                r = r * e.relRot;
            }
            else centre = q;
            right = r * Vector3.right;
        }

        /// <summary>
        /// Learn <see cref="poseConvention"/> from a DISCRETE pair: its pose
        /// is the start-of-step pose Publish just recorded, so it matches one
        /// reading to float precision. Needs a box whose centre is off the
        /// body's origin (every car's is, 72 cm up); until then the shape
        /// reading is assumed, which is also the only one a centred box has.
        /// </summary>
        static int Calibrate(Vector3 q, ref Entry e)
        {
            Vector3 c = e.centreInBody;
            float cm = c.magnitude;
            if (cm < 0.02f) return ConvUnknown;
            Vector3 shapeAt = e.bodyPos + e.bodyRot * c;
            float dShape = (q - shapeAt).magnitude;
            float dActor = (q - e.bodyPos).magnitude;
            int verdict = ConvUnknown;
            if (dShape < 0.005f && dActor > 0.5f * cm) verdict = ConvShape;
            else if (dActor < 0.005f && dShape > 0.5f * cm) verdict = ConvActor;
            if (verdict != ConvUnknown) Interlocked.CompareExchange(ref poseConvention, verdict, ConvUnknown);
            return verdict;
        }
    }
}
