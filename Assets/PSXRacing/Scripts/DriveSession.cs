using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The one place that knows whether "driving" is being managed by a
    /// RaceManager (circuits, strips) or a CityMode (Charlotte free roam).
    ///
    /// Everything that used to reach for RaceManager.Instance to respawn a
    /// car or ask "is the session live" goes through here instead, so the
    /// city did not have to grow a fake RaceManager and the circuits did not
    /// have to learn about the city.
    /// </summary>
    public static class DriveSession
    {
        /// <summary>Car responds to input and watchdogs may act.</summary>
        public static bool Live
        {
            get
            {
                var rm = RaceManager.Instance;
                if (rm != null) return rm.State == RaceManager.RaceState.Racing;
                var city = City.CityMode.Instance;
                return city != null && city.Live;
            }
        }

        /// <summary>
        /// The results screen is up.
        ///
        /// The player still has the car past the flag — that is the point of
        /// the shutdown — but the results screen has taken two of the controls
        /// they were driving with: R is CONTINUE and pad X is REPLAY. Anything
        /// that also answers to those keys reads this and yields, so one press
        /// does one thing (<see cref="PlayerCarInput"/>'s respawn is the one
        /// that does).
        /// </summary>
        public static bool ResultsUp
        {
            get
            {
                var rm = RaceManager.Instance;
                return rm != null && rm.State == RaceManager.RaceState.Finished;
            }
        }

        // NOTE on Live vs ResultsUp: Live means "this session is being SCORED,
        // and watchdogs may move the car". It used to answer "does the player
        // have the car" as well, because the flag took the controls away and
        // the two questions had one answer. They are separate now, and the
        // separation is deliberate — a results screen is exactly where a player
        // parks on a verge and sits reading the sheet, so the stuck TIMERS stay
        // with Live and only the fell-out-of-the-world recovery reads ResultsUp
        // (see StuckRecovery).

        /// <summary>Who asked for the player's last reset: his key, his menu, the timer. For the log (12-25: it said "reset" for all).</summary>
        public static string Why { get; private set; } = "reset";

        /// <summary>Put a car back on the road, whichever world this is.</summary>
        public static void Respawn(CarController car, string why = "reset")
        {
            if (car == null) return;
            Why = why;
            var rm = RaceManager.Instance;
            if (rm != null && rm.HoldsReset(car)) return;   // somebody comes at speed: a moment later (RaceManager.StepHeldReset)
            RespawnNow(car);
        }

        /// <param name="waited">How long it waited for a gap (s), for the log.</param>
        internal static void RespawnNow(CarController car, float waited = 0f)
        {
            if (car == null) return;
            if (waited > 0.05f) Why += $", waited {waited:0.0} s for a gap";
            var city = City.CityMode.Instance;
            if (city != null) { Debug.Log("[City] " + car.name + " put back on the road (" + Why + ")"); city.Respawn(car); }
            else RaceManager.Instance?.RespawnCar(car, byKey: true);
            ResetPass.After(car);   // whoever comes at him now passes through him for a moment
        }

        // ==================================================================
        //  Where a recovered car actually goes
        // ==================================================================

        /// <summary>
        /// How high above the target the surface probe starts. Tall enough to
        /// clear a bridge parapet and a kerb, short enough that it cannot find
        /// the deck of a road crossing overhead.
        /// </summary>
        const float ProbeUp = 3.0f;

        /// <summary>
        /// Seat a car on the road at <paramref name="centre"/>, facing
        /// <paramref name="rot"/>, IF there is room for it there.
        ///
        /// Returns false when something solid is already standing in that spot,
        /// which is the case the caller has to handle by trying somewhere else.
        /// The old recovery had no such test: it dropped the car on the nearest
        /// waypoint and, if the reason the car was stuck was a barrier or a
        /// pier sitting on that part of the line, dropped it straight back into
        /// the thing it was stuck on. That is what "respawns in the same place
        /// to remain stuck" was.
        ///
        /// The height comes from a downward probe rather than from the
        /// waypoint, because the waypoint is the road DATUM: the tarmac ribbon
        /// rides 12 cm over it, a bridge deck is its own surface again, and a
        /// car placed by the datum on a deck starts life inside the deck.
        /// </summary>
        public static bool TryPlace(CarController car, Vector3 centre, Quaternion rot)
        {
            var box = car.GetComponent<BoxCollider>();
            Vector3 half = box != null ? box.size * 0.5f : new Vector3(0.86f, 0.5f, 2.05f);
            Vector3 offset = box != null ? box.center : new Vector3(0f, 0.72f, 0.05f);

            // Surface first, so the clearance test is run where the car will
            // actually be rather than where the centreline says it is.
            //
            // DefaultRaycastLayers, not everything: the cars are on layer 2
            // (Ignore Raycast), and probing onto the ROOF of the car already
            // parked at this station would seat the recovery a metre and a half
            // in the air. Whether that station is occupied is the next test's
            // job, and it answers correctly either way.
            //
            // Nor the Solid layer. Nothing on it is a floor — the car's own
            // wheel rays skip it (CarController.suspensionMask) — and a probe
            // that came down on the top of a wall, a Charlotte Jersey barrier
            // or a building would seat the car ON it, with the clearance box
            // then floating free above the very thing it was meant to find.
            // Probed past it, the car's box stands in the barrier and says so.
            float y = centre.y;
            if (Physics.Raycast(centre + Vector3.up * ProbeUp, Vector3.down,
                                out var hit, ProbeUp * 2f,
                                Physics.DefaultRaycastLayers & ~(1 << City.CityWorld.SolidLayer),
                                QueryTriggerInteraction.Ignore))
                y = hit.point.y;
            Vector3 origin = new Vector3(centre.x, y + CarController.ResetLift, centre.z);

            // Shrunk slightly: the box is meant to detect a WALL in the way, not
            // to argue with the tarmac it is about to stand on or with a kerb
            // clipping one corner.
            var hits = Physics.OverlapBox(origin + rot * offset, half * 0.82f, rot,
                                          ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h == null) continue;
                // Its own body, and its own wheels, are not obstacles.
                if (h.transform == car.transform || h.transform.IsChildOf(car.transform)) continue;

                // A concave mesh collider is a SURFACE, not an obstacle: the
                // road, the ground, a bridge deck and the forecourt apron are
                // all one, and all four are things you are meant to be
                // standing on. The obstacle audit draws exactly this line for
                // exactly this reason.
                //
                // EXCEPT ON THE SOLID LAYER. Every builder wall is one closed
                // concave mesh per run now (the chained boxes' end faces were
                // what stopped a car scraping them dead), and Charlotte's
                // Jersey barriers, rails and buildings always were one mesh per
                // tile — so "everything that can block a car is a box, a capsule
                // or a convex hull" is no longer true, and skipping them would
                // seat a recovered car straight into a wall. A concave mesh on
                // that layer is an obstacle, and an overlap against it reports
                // only triangles that actually cross the box: the wall really
                // is standing where the car would be.
                var mc = h as MeshCollider;
                if (mc != null && !mc.convex && h.gameObject.layer != City.CityWorld.SolidLayer) continue;

                // And of what remains, anything that does not reach up past the
                // car's floor is something it drives over rather than into.
                //
                // This test is SECOND on purpose. Collider.bounds is a world
                // AABB, so asking it about the ground mesh returns a box that
                // reaches the highest hill on the circuit — the ground would
                // read as an obstacle at every station, every candidate would
                // be rejected, and the search would fall through to the old
                // behaviour without ever saying so.
                //
                // A wall run's or a city tile's AABB is as coarse (it reaches
                // the tallest stone anywhere on it), but that only ever errs
                // toward "obstacle", and the error cannot bite: the box stands
                // ResetLift over the surface, its floor 0.71 m up for the
                // grid's 1.72 x 1.0 x 4.1 body — over this line — so any
                // triangle crossing it is over the line too.
                if (h.bounds.max.y < y + 0.35f) continue;
                return false;
            }

            // SEATED: y is the surface this probe found (or, on a miss, the
            // caller's road datum), and the clearance test above ran at exactly
            // y + ResetLift. Unseated, ResetTo would probe again from six metres
            // up — past a Charlotte deck 5.55 m over this street — and put the
            // car on the overpass, where no clearance test ran.
            car.ResetTo(new Vector3(centre.x, y, centre.z), rot, seated: true);
            return true;
        }
    }
}
