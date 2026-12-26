using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Every circuit in the game, as data.
    ///
    /// One track used to be a `ControlPoints` array inside the scene builder,
    /// which is fine for one track and useless for four: the LifeSim has to be
    /// able to NAME the circuits, quote their length before a race, and draw
    /// them in a picker, and none of that is reachable from editor-only code.
    /// So the shapes live here, in runtime code, and the builder consumes them
    /// through <see cref="Sample"/> — the same resampler the waypoints are
    /// generated from, so the length the menu quotes is the length the car
    /// actually drives rather than a hand-typed number that drifts.
    ///
    /// The scene list in Build Settings is [0] LifeHome then one scene per
    /// entry here. Since the editions (2026-09-28, see <see cref="Edition"/>)
    /// a player build carries only its own edition's scenes, so a scene is
    /// found by PATH (<see cref="SceneIndex"/>, <see cref="BuildIndexOfScene"/>)
    /// rather than by its position. The CATALOG order is still a contract:
    /// saves store venues by index, so entries are appended, and a venue
    /// another edition does not ship stays in the list and is filtered
    /// (<see cref="Offered"/>). A venue leaves the game only with a save
    /// version that re-reads every stored index by id - the fictional
    /// circuits did, at v22 (<see cref="RemapV21Index"/>).
    /// </summary>
    public static class TrackCatalog
    {
        public class TrackDef
        {
            /// <summary>Catalog key AND scene file name. Both, deliberately: a
            /// track whose scene is called something else is a lookup nobody
            /// can follow.</summary>
            public string id;
            public string name;
            public string blurb;
            /// <summary>Circuit control points in metres (x, z), a closed loop
            /// with a Catmull-Rom spline through them.</summary>
            public Vector2[] controlPoints;

            /// <summary>
            /// Height in metres at each control point, splined by exactly the
            /// same Catmull-Rom as the plan shape so a crest lands where the
            /// corner does. Null, or the wrong length, means a flat circuit —
            /// which is what a drag strip has to be.
            ///
            /// Authored rather than generated. A height field the road is
            /// draped over gives you gradients nobody chose, and the numbers
            /// that matter here are the ones you cannot see in a list: peak
            /// GRADE (these run 5% in town, 10% over the pass) and the vertical
            /// RADIUS of the crests, which has to stay large enough that the
            /// ground mesh under the road does not cut through it between its
            /// own vertices. tools/elevation-check prints both.
            /// </summary>
            public float[] controlHeights;

            /// <summary>
            /// Elevated spans, as (first metre, last metre) along the lap from
            /// the start line. Inside one the road keeps its graded height and
            /// the GROUND does not follow it — it drops away by
            /// <see cref="bridgeDepth"/> into a gorge, and the builder throws a
            /// deck and piers under the tarmac to carry it across.
            ///
            /// Spans are authored rather than inferred from "road is higher
            /// than terrain", because with the terrain built to follow the road
            /// that condition is never true by accident. A bridge is a decision.
            /// </summary>
            public Vector2[] bridges;
            /// <summary>Spans, in metres along the lap, where the road runs
            /// UNDER the mountain. The builder leaves the ridge standing over
            /// the road there and puts a tube round it. From the bake.</summary>
            public Vector2[] tunnels;
            /// <summary>Where the route crosses ITSELF at a grade separation:
            /// pairs of (metres of the upper road, metres of the lower road).
            /// Both Parkway loops pass under their own bridge once. From the
            /// bake, which also lifts the upper road and forces a span there;
            /// kept for the record and the self-test.</summary>
            public Vector2[] crossings;
            /// <summary>How far the ground falls away beneath a bridge span.
            /// Deep enough that the piers read as structure rather than as
            /// kerbstones.</summary>
            public float bridgeDepth = 9f;

            public float roadWidth = 12f;
            /// <summary>
            /// THE SPEED LIMIT on this road, km/h — the speed a delivery is
            /// already doing when the race scene opens on it. Zero means a
            /// STANDING start: a strip has no limit because the tree is the
            /// event, and a car placed rolling on one would cross the beams
            /// before the lights. Real-road venues carry their posted limit
            /// (the Parkway's 45 mph is 72); a venue that writes none gets a
            /// town street's 45. Read by RaceManager through
            /// RaceHandoff.RollingStartKmh, and copied by ReverseTwin — the
            /// same road has the same limit in both directions.
            ///
            /// Keep the name and the unit: `speedLimitKmh`, km/h. New venues
            /// (the Charlotte ones being appended) set it by this exact name.
            /// </summary>
            public float speedLimitKmh = DefaultSpeedLimitKmh;
            /// <summary>Laps for a full race. Short circuits run more of them so
            /// every race lands near 3.3 km — the distance the fuel and wear
            /// economy was balanced against when there was only one track.
            /// </summary>
            public int laps = 3;

            /// <summary>A SYNTHETIC straight strip rather than a closed loop:
            /// the waypoints are generated flat and dead straight from
            /// <see cref="dragMeters"/> instead of coming from map data or
            /// control points, and the road ribbon does not close.
            ///
            /// This is a statement about GEOMETRY, not about the event. The
            /// bridge runs are drag races on real, graded, mapped road, so they
            /// set <see cref="dragEvent"/> and leave this false — the builder
            /// keys its bridge decks and piers off this flag, and a strip
            /// cannot have either.</summary>
            public bool drag;

            /// <summary>
            /// Run this as a DRAG RACE regardless of where the geometry came
            /// from: field staged abreast on the line, trap speed on the HUD,
            /// the top-down camera unlocked.
            ///
            /// Split out from <see cref="drag"/> when Bogue Banks arrived. A
            /// drag race down a strip and a drag race over a 1.4 km high-rise
            /// bridge want the same presentation and completely different
            /// geometry, and the runtime already made exactly this distinction
            /// (TrackPath.pointToPoint vs TrackPath.drag) — the catalog was the
            /// only place still conflating them.
            /// </summary>
            public bool dragEvent;

            /// <summary>Show the drag presentation. Ask this, never
            /// <see cref="drag"/>, for anything the PLAYER sees.</summary>
            public bool IsDragEvent => drag || dragEvent;

            /// <summary>A streamed open city (Charlotte) rather than a circuit.
            /// The scene is built nearly empty and CityWorld generates tiles at
            /// runtime; there is no waypoint loop, no laps, no TrackPath —
            /// every loop-shaped consumer branches on this the way it already
            /// branches on <see cref="drag"/>.</summary>
            public bool city;

            /// <summary>
            /// A RACE through the streamed city: the id of a route baked into
            /// charlotte_city.bytes (an edge chain through the same graph
            /// FREE ROAM drives). The scene is a Charlotte scene like the
            /// free-roam one, and CityMode turns the route into the TrackPath
            /// RaceManager races on. Null on the open city and on every
            /// venue outside it. The three Charlotte venues were baked stages
            /// with their own SRTM terrain until 2026-09-11; now the race and
            /// free roam are the same map, which is what the owner asked for.
            /// </summary>
            public string cityRoute;

            /// <summary>The open city with no race in it: FREE ROAM's door,
            /// skipped by every picker. This is what "city" used to mean
            /// everywhere before the city races existed.</summary>
            public bool IsRoam => city && string.IsNullOrEmpty(cityRoute);
            /// <summary>A race venue whose scene is the streamed city.</summary>
            public bool IsCityRace => city && !string.IsNullOrEmpty(cityRoute);
            /// <summary>The drag strip in Concord (<see cref="Strip"/>): a course for the menus, driven in the open city.</summary>
            public bool strip;

            /// <summary>
            /// A DECK RUN (parking decks part 2, 2026-10-05): a drivable
            /// Charlotte parking deck raced from the street, up every level,
            /// round the roof and back down and out - this is the deck's OSM way
            /// id (CityDecks.Deck.way). Its cityRoute is <see cref="DeckRoute"/>,
            /// so every picker, door and edition rule that knows a city race
            /// knows it; CityMode builds the path at load from the deck's own lap
            /// (DeckRun.BuildPath) in the scene of <see cref="DeckScene"/>.
            /// Appended after the sprints, so no saved index moves. Raced two
            /// ways: three rivals, or alone against the clock (RaceHandoff.Solo,
            /// best time kept by DeckRun.Best).
            /// </summary>
            public uint deckWay;
            /// <summary>The run's length (line to flag) as the play check
            /// measured it: the menu's figure, since the real path needs the
            /// city graph.</summary>
            public float deckRunM;
            /// <summary>Which run of the deck (DeckRun.Full / Up / Down): the
            /// whole lap, street to the roof, or roof to the street. Each has
            /// its own best.</summary>
            public int deckLeg;
            public bool IsDeckRun => deckWay != 0;

            /// <summary>
            /// The venue whose SCENE this one races in, for a Charlotte race
            /// with no scene of its own (the races of charlotte_tracks.json,
            /// CityTracks): a loop in UptownLoop's, a course with ends in
            /// TryonSprint's. CityTracksRegistrar points that scene's CityMode
            /// at this venue's route before it builds the path. Null for every
            /// venue with its own scene. Appended after the deck runs, so no
            /// saved index moves.
            /// </summary>
            public string hostScene;

            // Loaded lazily out of charlotte_routes.json by EnsureRoute: the
            // menu's copy of the route (length, line, finish, a 4 m polyline
            // for the map), so the front end never parses the 2.5 MB graph.
            [System.NonSerialized] public bool routeLoaded;
            [System.NonSerialized] public float routeLengthM, routeStartM, routeFinishM;
            [System.NonSerialized] public Vector3[] routePts;

            /// <summary>
            /// A point-to-point STAGE on a real road: the centreline comes out
            /// of a baked Resources JSON (real map data, real elevation) rather
            /// than from control points, and the run has ENDS like a drag strip
            /// — clamped waypoints, a finish at a distance, a standing start.
            /// Everything drag-SPECIFIC (staging four abreast, trap-speed talk,
            /// the top-down camera) stays on <see cref="drag"/>; a stage is a
            /// mountain road, not a strip.
            /// </summary>
            public bool stage;
            /// <summary>Resources name of the stage bake (e.g. "brp_stage").</summary>
            public string stageData;
            /// <summary>
            /// This stage's tightest-corner floor, when the road is tighter than
            /// the 12 m every other stage keeps and that is the ROAD, not a bake
            /// fault: Chimney Rock's park road climbs on 6 m switchbacks. Set
            /// from the car and the road, never below the width's own fold
            /// (half the road plus 1.5 m, where the inner kerb would close).
            /// 0 = the usual 12.
            /// </summary>
            public float minCornerR;

            /// <summary>
            /// A stage whose ENDS MEET: the I-277 belt round uptown Charlotte
            /// is real map data with real elevation and no finish line — it
            /// is a lap. The terrain, the bridges and the scenery come from
            /// the stage builder; the laps, the AI and the reverse rule
            /// behave like a circuit. So: stage geometry, circuit race.
            /// <see cref="RaceMeters"/> is the lap times <see cref="laps"/>,
            /// <see cref="FinishIndex"/> is -1, and the bake's JSON says
            /// <c>loop</c> too so the two cannot disagree silently. The Bogue
            /// memory called this "the missing piece" for a year.
            /// </summary>
            public bool loop;

            /// <summary>
            /// ONE direction of traffic: paint lane dashes only, never the
            /// double yellow. A freeway carriageway with a no-passing line
            /// down the middle of it is the first thing a Charlotte driver
            /// would notice. Only the road texture reads this; the builder
            /// passes <c>drag || oneWay</c> to EnsureTrackRoadTex.
            /// </summary>
            public bool oneWay;

            /// <summary>Where this stage's origin sits in charlotte_city.json's
            /// frame, when the bake says it is in Charlotte at all
            /// (<see cref="stageInCity"/>). The stage builder uses it to find
            /// uptown and put the towers where the towers are; a mountain
            /// bake leaves it false and nothing asks.</summary>
            [System.NonSerialized] public bool stageInCity;
            [System.NonSerialized] public Vector2 stageCityOrigin;
            /// <summary>The road width the bake was made for, or 0 when the
            /// bake does not say. The self-test holds the catalog's
            /// <see cref="roadWidth"/> to it: the lane ladder and the barrier
            /// line are both derived from the catalog number, and a bake made
            /// for four lanes under a catalog row that says two is a road
            /// half the width of the map it was cut from.</summary>
            [System.NonSerialized] public float stageRoadWidthM;

            // Loaded lazily out of stageData by EnsureStage. The waypoints ARE
            // the bake — no spline pass here, the bake already resampled its
            // spline at Spacing.
            [System.NonSerialized] public Vector3[] stagePts;
            [System.NonSerialized] public float stageStartLineM;
            [System.NonSerialized] public string stageAttribution = "";
            /// <summary>World Y of the sea surface. 0 on a stage with no water
            /// — the mountain leaves it there and every water pass skips.
            /// </summary>
            [System.NonSerialized] public float stageWaterY;
            /// <summary>Metres from the line to the traps. 402.336 is a quarter
            /// mile, 201.168 an eighth — spelled out rather than rounded,
            /// because the whole point of a drag strip is the number at the end
            /// of it.</summary>
            public float dragMeters;
            /// <summary>What the HUD calls it. See TrackPath.dragLabel.</summary>
            public string dragLabel = "";
            /// <summary>Shutdown area past the traps. Long enough that a car
            /// doing 250 km/h through the lights has somewhere to stop.</summary>
            public float dragShutdown = 320f;

            float length = -1f;
            /// <summary>Centreline length in metres, measured off the resampled
            /// waypoints rather than declared.</summary>
            public float LengthM
            {
                get
                {
                    if (IsRoam) return 0f;   // an open city has no lap to measure
                    // The other edition's stage or city race: its data is not
                    // in this build. Zero, and NOT cached (see EnsureStage).
                    if ((stage || city) && !Edition.Ships(this)) return 0f;
                    if (IsCityRace) { EnsureRoute(this); return routeLengthM; }
                    if (length < 0f) length = Sample(this, Spacing).Count * Spacing;
                    return length;
                }
            }

            /// <summary>What a full race covers, for the fuel gate and the
            /// pre-race quote. A strip is measured to the TRAPS — the shutdown
            /// area is real distance the car covers, but quoting a quarter mile
            /// as 722 m would be the one number a drag racer would not forgive.
            /// A stage is measured to its finish line the same way.
            /// </summary>
            public float RaceMeters
            {
                get
                {
                    // A stage's finishM is measured from WAYPOINT 0, which is
                    // the far end of the lead-in, so the raced distance is the
                    // finish less the lead-in. It matters more here than it did
                    // on the parkway: 60 m lost in 6.9 km is a rounding error,
                    // 60 m added to a quarter mile is a menu quoting 462 m for
                    // a race the player will time at 402.
                    // A loop stage has no finish line to measure to: it is
                    // a lap, raced <see cref="laps"/> times like a circuit.
                    // The other edition's stage or city race: no data in this
                    // build, and a route cached before an editor simulation
                    // must not answer for it either. Zero.
                    if ((stage || city) && !Edition.Ships(this)) return 0f;
                    if (IsCityRace)
                    {
                        // Same shape as a stage: a loop is a lap times laps, a
                        // route with ends is line to finish.
                        EnsureRoute(this);
                        return loop ? routeLengthM * laps : routeFinishM - routeStartM;
                    }
                    // A sprint on a loop: start line to finish, the way it
                    // is driven, round the ring.
                    if (IsSprintVariant)
                    {
                        EnsureStage(this);
                        float d = sprintReverse ? sprintStartM - sprintFinishM : sprintFinishM - sprintStartM;
                        return loop ? Mathf.Repeat(d, Mathf.Max(1f, LengthM)) : Mathf.Abs(d);
                    }
                    if (stage && loop) { EnsureStage(this); return LengthM * laps; }
                    if (stage) { EnsureStage(this); return dragMeters - stageStartLineM; }
                    return drag ? dragMeters : LengthM * laps;
                }
            }

            /// <summary>Waypoint index the traps (or the stage finish) sit at,
            /// -1 on a circuit.</summary>
            public int FinishIndex
            {
                get
                {
                    if ((stage || city) && !Edition.Ships(this)) return -1;   // not in this build
                    if (IsCityRace)
                    {
                        EnsureRoute(this);
                        return loop ? -1 : RouteIndex(routeFinishM);
                    }
                    // A section of a route with ends finishes where it says, on
                    // the FORWARD bake (the map reads this, never the race).
                    if (IsSprintVariant) return loop ? -1 : Mathf.RoundToInt(sprintFinishM / Spacing);
                    if (stage && loop) return -1;    // a lap has no traps
                    if (stage) { EnsureStage(this); return Mathf.RoundToInt(dragMeters / Spacing); }
                    return drag ? Mathf.RoundToInt(dragMeters / Spacing) : -1;
                }
            }

            /// <summary>
            /// Whether this venue has pumps you can pull into mid-race.
            ///
            /// Every circuit does. A drag strip does not, and cannot: the race
            /// is 400 metres in a straight line and ends at the traps, so there
            /// is no point on the run where a forecourt would be reachable.
            /// The pre-race fuel gate branches on this — a strip still has to
            /// be entered with enough fuel for the whole run.
            /// </summary>
            // City pumps are a follow-up; the fuel truck covers it. The
            // parkway has no services on it in real life either — the fuel
            // gate demands a tank for the whole run, which at 7 km is small.
            public bool hasFuelStop => !drag && !city && !stage;

            /// <summary>
            /// The id of the circuit this one is the REVERSE of, or null.
            ///
            /// A reverse track has NO SCENE OF ITS OWN — it races in its
            /// forward twin's, with the waypoint list turned round at load. The
            /// road, the barriers, the scenery and the elevation are the same
            /// physical objects standing in the same places, so a second scene
            /// would buy nothing but a second copy of all of it in the
            /// download. See TrackPath.ReverseInPlace.
            /// </summary>
            public string reverseOf;
            /// <summary>Set on a FORWARD track to say it must not be offered
            /// backwards. Nothing sets it yet; it exists so a venue that cannot
            /// be reversed for a real reason can say so, rather than the rule
            /// below growing a list of exceptions.</summary>
            public bool noReverse;
            /// <summary>
            /// Never a pizza drop (LifeRules.DeliveryTrackIndex skips it).
            /// Set on Chimney Rock: a park road up to a tourist lot has no
            /// door to deliver to, and its hairpins cannot be driven at the
            /// delivery par pace (LifeRules.DeliveryParSpeed, 22 m/s) - a
            /// grip-limited run takes ~215-220 s against a 201 s par, so every
            /// drop would be late. Whether it should instead get a par of its
            /// own is an economy call for the owner. Copied to the twin.
            /// </summary>
            public bool noDelivery;

            /// <summary>This entry IS a reverse of something else.</summary>
            public bool Reversed => !string.IsNullOrEmpty(reverseOf);

            /// <summary>A reverse twin whose way back is ITS OWN ROAD (the other carriageway of a divided road:
            /// CheckpointFile.RevRoad): <see cref="cityRoute"/> names that road, it is laid from its start to its
            /// finish like a forward route, and nothing is turned round.</summary>
            public bool ownRoad;
            /// <summary>This entry races its forward twin's points from the far end: every reader that flips a list, an
            /// index or a map end asks this, not <see cref="Reversed"/>.</summary>
            public bool TurnedRound => Reversed && !ownRoad;

            /// <summary>
            /// A SPRINT ON ANOTHER VENUE'S ROAD: the id of the loop it is raced
            /// on, or null. Owner, 2026-09-26: "take half of the Blowing Rock
            /// circuit and make it a sprint" - and then, of the first cut, which
            /// copied half the road into a scene of its own: "Just leave the
            /// track alone and make start/finish at arbitrary halfway points."
            /// So a sprint has NO SCENE, like a reverse twin: it races in its
            /// loop's, with the whole track standing, and at load the list is
            /// turned round if it runs backwards, rotated so its start is
            /// waypoint 0, and given a finish part-way round (see
            /// RaceHandoffApplier.ApplySprint and RaceManager.sprintFinishIndex).
            /// </summary>
            public string sprintOf;
            /// <summary>Where it starts and finishes, in metres along the
            /// loop's FORWARD bake, whichever way it is driven.</summary>
            public float sprintStartM, sprintFinishM;
            /// <summary>Driven against the loop's direction.</summary>
            public bool sprintReverse;
            public bool IsSprintVariant => !string.IsNullOrEmpty(sprintOf);

            /// <summary>
            /// Is this venue worth driving the other way?
            ///
            /// Everything that is a real ROAD rather than a straight: a closed
            /// circuit, and a mountain stage, which northbound is a climb
            /// where southbound is a descent and is genuinely a different
            /// drive. Not a drag strip, where the direction IS the event;
            /// not the bridge and beach runs, which are drag events on real
            /// roads; and not the city, which has no centreline at all.
            /// </summary>
            public bool CanReverse => !drag && !dragEvent && !IsRoam && !noReverse && !Reversed && !IsSprintVariant;
        }

        /// <summary>Waypoint spacing, metres. The scene builder reads its own
        /// Spacing from here so the menu and the mesh cannot disagree.</summary>
        public const float Spacing = 4f;

        /// <summary>A city route's waypoint index for an arc in OSM metres
        /// (its start line, its finish): the ONE definition the catalog and
        /// CityMode.BuildPath share - the path of a route with ends stands
        /// waypoint i at OSM metre i * Spacing (its pitch is Spacing times the
        /// lanes' length over the OSM line's), so the index is the same in
        /// both however the lanes' centre runs.</summary>
        public static int RouteIndex(float osmM) => Mathf.RoundToInt(osmM / Spacing);

        /// <summary>
        /// The speed limit a road has when nobody wrote one down: 45 km/h, a
        /// town street. It is ALSO the speed the town and the neighbourhood
        /// put an arriving car down at (TownEdge.ArrivalKmh reads it from
        /// here), so a car that rolls through the edge of town and a car that
        /// rolls into a delivery are doing the same speed for the same reason.
        /// </summary>
        public const float DefaultSpeedLimitKmh = 45f;

        /// <summary>The venues as WRITTEN. <see cref="All"/> is this plus a
        /// reverse twin for every one of them that has two directions worth
        /// driving, and it is this array — not that one — whose length decides
        /// how many scenes get built.
        ///
        /// Every venue here is a REAL place. The six fictional venues that
        /// opened this list for a year (Sunset City GP, Harbor Point, Ridge
        /// Pass, Airfield Sprint and the two flat drag strips) were removed on
        /// 2026-10-25 - the owner: "Current fictional circuits to be removed
        /// from the game. New ones may be made in the future." Their twins
        /// went with them, every index after them moved, and save v22
        /// carries old careers across by id (see <see cref="RemapV21Index"/>).
        /// A new circuit is APPENDED, with a remap like that one.</summary>
        static readonly TrackDef[] Authored =
        {
            // Charlotte opens the list since the fictional circuits went. The
            // city is not in the race picker (Offered skips it) - FREE ROAM on
            // the MAIN tab is its door.
            new TrackDef
            {
                id = "Charlotte",
                name = "CHARLOTTE",
                blurb = "The whole city at 1:1 — uptown to the 485 belt. Free roam.",
                roadWidth = 12f,
                laps = 1,
                speedLimitKmh = 45f,    // documentary: CityMode does not read it
                city = true,
            },
            // Appended after the city so every existing save's track index
            // still points where it always did. The garage index is a formula,
            // so it moves over by itself.
            new TrackDef
            {
                id = "BlueRidge",
                name = "BLUE RIDGE PARKWAY",
                blurb = "Grandfather Mountain at 1:1 — down from Rough Ridge, out over the " +
                        "Linn Cove Viaduct. Map (c) OpenStreetMap contributors.",
                roadWidth = 6.4f,   // Blue Ridge Parkway: two 10.5 ft lanes (was 9.5 m)
                laps = 1,
                speedLimitKmh = 72f,    // the Parkway's posted maximum, 45 mph
                stage = true,
                stageData = "brp_stage",
                dragLabel = "LINN COVE",
                bridgeDepth = 6f,   // reused as the audit's minimum daylight under a deck
            },

            // ----------------------------------------------------------------
            //  Bogue Banks — the Crystal Coast. Three venues off one barrier
            //  island, all real road, all baked by tools/bogue/fetch_bogue.mjs.
            //
            //  Appended after Blue Ridge for the same reason Blue Ridge was
            //  appended after the city: every existing save's track index still
            //  points where it always did, and GarageSceneIndex is a formula so
            //  it moves along by itself.
            // ----------------------------------------------------------------
            new TrackDef
            {
                id = "EmeraldIsle",
                name = "EMERALD ISLE — 1/4 MILE",
                blurb = "A real quarter mile on Emerald Drive, ocean one side, sound the other. " +
                        "Map (c) OpenStreetMap contributors.",
                roadWidth = 11f,
                laps = 1,
                speedLimitKmh = 72f,    // NC 58 through the island, 45 mph
                stage = true,
                dragEvent = true,
                stageData = "bogue_emerald",
                dragLabel = "1/4 MILE",
            },
            // The two bridges. Both cross the Atlantic Intracoastal Waterway,
            // which mandates 65 ft of clearance — so both are high-rises, and
            // the grade is the whole event. Trap speeds here are NOT comparable
            // with the flat strips and are not meant to be: a car that runs
            // 12s on tarmac will not run 12s up a 5% ramp, and finding out by
            // how much is the reason to come here.
            new TrackDef
            {
                id = "LangstonBridge",
                name = "LANGSTON BRIDGE",
                blurb = "1.4 km over Bogue Sound. Climb at 4.5%, crest, and run it out downhill. " +
                        "Map (c) OpenStreetMap contributors.",
                roadWidth = 11f,
                laps = 1,
                speedLimitKmh = 89f,    // a 55 mph high-rise
                stage = true,
                dragEvent = true,
                stageData = "bogue_langston",
                dragLabel = "THE SPAN",
                // Not a gorge: the ground under this deck is the SOUND, and it
                // only has to drop far enough to stay under the water plane the
                // bake fixed at y=6. Nine metres of dry canyon under a bridge
                // over water would be a hole in the sea.
                bridgeDepth = 4f,
            },
            new TrackDef
            {
                id = "AtlanticBeachBridge",
                name = "ATLANTIC BEACH BRIDGE",
                blurb = "1.3 km, four lanes, steeper than Langston. Morehead City to the island. " +
                        "Map (c) OpenStreetMap contributors.",
                roadWidth = 13f,
                laps = 1,
                speedLimitKmh = 72f,    // 45 mph across the causeway
                stage = true,
                dragEvent = true,
                stageData = "bogue_atlantic",
                dragLabel = "THE SPAN",
                bridgeDepth = 4f,
            },

            // ----------------------------------------------------------------
            //  Mount Mitchell — NC 128, straight off the Parkway and straight
            //  up. Appended after the coast for the same reason everything is
            //  appended: a saved career stores its venue by index.
            //
            //  THE ALTITUDE IS REAL AND IT IS THE POINT. The bake reads the
            //  same SRTM the Parkway does, and its endpoints were researched
            //  and independently fact-checked against USGS 3DEP lidar: 1,573 m
            //  at the Parkway junction, 2,004.7 m at the summit car park, a
            //  432 m climb in 7.5 km with nothing but up in between. The route
            //  came out of the bake at 1,574..2,003 m with a peak grade of
            //  9.2%, against a published maximum of 9.4% — so the mountain in
            //  the game is the mountain.
            // ----------------------------------------------------------------
            new TrackDef
            {
                id = "MtMitchell",
                name = "MOUNT MITCHELL — NC 128",
                blurb = "Off the Parkway at Ridge Junction and 432 m up in 7.5 km, " +
                        "finishing at 2,003 m — the highest road in the eastern " +
                        "United States. Map (c) OpenStreetMap contributors.",
                // Nine metres, not the 7.5 the first cut guessed. NC 128 is a
                // two-lane park road — two 3.5 m lanes and a shoulder is about
                // nine — and the number is also load-bearing: the 1v1 restage
                // check asks whether a car can sit 5.2 m off the rival and
                // still be on tarmac, which a 7.5 m road cannot answer yes to.
                roadWidth = 6.1f,   // NC 128: two 10 ft lanes (was 9 m)
                laps = 1,
                speedLimitKmh = 56f,    // a 35 mph park road
                stage = true,
                stageData = "mtm_stage",
                dragLabel = "THE SUMMIT",
            },

            // ----------------------------------------------------------------
            //  Beech Gap — NC 215, under the Parkway and down the other side.
            //
            //  1,623 m where it passes beneath the Parkway bridge and 887 m
            //  eleven kilometres later above Balsam Grove: 736 m of descent,
            //  the biggest drop of the three, on the narrowest road of the
            //  three. Both anchors landed on the matched road and the bake
            //  agreed with the survey to 3 m.
            // ----------------------------------------------------------------
            new TrackDef
            {
                id = "BeechGap",
                name = "BEECH GAP — NC 215",
                blurb = "From under the Parkway bridge at 1,623 m down to Balsam Grove: " +
                        "736 m of descent in 11 km, and no straight long " +
                        "enough to rest on. Map (c) OpenStreetMap contributors.",
                roadWidth = 6.1f,   // NC 215: two 10 ft lanes (was 8.5 m)
                laps = 1,
                speedLimitKmh = 72f,    // NC 215, 45 mph
                stage = true,
                stageData = "beech_stage",
                dragLabel = "THE GAP",
            },

            // ----------------------------------------------------------------
            //  Charlotte. Three real-road venues on the same streets FREE ROAM
            //  drives, baked by tools/clt/fetch_clt.mjs from the way ids the
            //  investigation verified against live OpenStreetMap, with SRTM
            //  under them — the first step toward the city itself being the
            //  race venue. Appended after Beech Gap because a saved career
            //  stores its venue by index.
            //
            //  Every one carries its posted limit in km/h (the bake's JSON
            //  says mph as posted, for the record), and the two that run on
            //  freeway carriageways are ONE-WAY: dashes only, no double
            //  yellow. Those two are not offered backwards either — "UPTOWN
            //  LOOP II" would drive the 277 belt against traffic, taking every
            //  ramp the wrong way; Tryon is a two-way street and its reverse
            //  is a real southbound drive.
            // ----------------------------------------------------------------
            new TrackDef
            {
                id = "UptownLoop",
                name = "UPTOWN LOOP — I-277",
                blurb = "The 277 belt round uptown Charlotte at 1:1 — Brookshire, the Belk, " +
                        "and the I-77 straight. 9.2 km, one lap, no pumps. " +
                        "Map (c) OpenStreetMap contributors.",
                roadWidth = 14.6f,      // three 3.66 m lanes and paved shoulders
                // ONE lap, and it must stay one: the thirstiest stage-4 car in
                // the catalog reaches the self-test's 85% tank at 14.2 km at
                // race load, and two laps of this is 18.4. The self-test's
                // tank check is what pins it.
                laps = 1,
                speedLimitKmh = 80f,    // I-277 is posted 50 mph
                // Raced ON THE CITY: the same streamed streets, buildings and
                // terrain as FREE ROAM, with the route as a chain of the
                // city graph's own edges (tools/city/export_osm.mjs).
                city = true,
                cityRoute = "uptown",
                loop = true,
                oneWay = true,
                noReverse = true,       // a freeway backwards is the wrong way up every ramp
                dragLabel = "THE 277",
            },
            new TrackDef
            {
                id = "TryonSprint",
                name = "TRYON STREET SPRINT",
                blurb = "South End to NoDa straight up Tryon — Camden Road, through the towers, " +
                        "out past 36th. Map (c) OpenStreetMap contributors.",
                roadWidth = 15.5f,      // two lanes a side plus parking, uptown's own width
                laps = 1,
                speedLimitKmh = 56f,    // 35 mph north of the core (25 through it)
                city = true,
                cityRoute = "tryon",
                dragLabel = "NODA",
            },
            new TrackDef
            {
                id = "IndependenceSprint",
                name = "INDEPENDENCE SPRINT — US 74",
                blurb = "Off the Belk and east down the Independence Expressway to Sharon Amity. " +
                        "Map (c) OpenStreetMap contributors.",
                roadWidth = 16f,        // three lanes and a full shoulder each way
                laps = 1,
                speedLimitKmh = 89f,    // 55 mph on the motorway section
                city = true,
                cityRoute = "independence",
                oneWay = true,
                noReverse = true,       // an eastbound expressway has no westbound
                dragLabel = "US 74",
            },

            // ----------------------------------------------------------------
            //  Two Parkway LOOPS — "more mountain races, but circuits": a
            //  section of the Blue Ridge Parkway and the roads that meet it,
            //  closed into a ring, baked by tools/roads/fetch_loop.mjs from
            //  OpenStreetMap + SRTM. Both pass under their own Parkway bridge
            //  once (the bake lifts the Parkway over the road it crosses and
            //  the builder keeps the lower road's corridor), and Little
            //  Switzerland runs through the Parkway's tunnel. Appended after
            //  Charlotte because a saved career stores its venue by index —
            //  and the twins move again, which save v12 remaps.
            // ----------------------------------------------------------------
            new TrackDef
            {
                id = "BlowingRock",
                name = "BLOWING ROCK — MOSES CONE LOOP",
                blurb = "The Parkway west from the US 321 interchange to Moses Cone, down " +
                        "Cone Road to US 221, Main Street through the village, and back " +
                        "under the Parkway's own bridge. 9.9 km. Map (c) OpenStreetMap contributors.",
                roadWidth = 6.4f,   // the Parkway and US 221: two 10.5 ft lanes (was 10 m)
                laps = 1,
                speedLimitKmh = 56f,    // 35 mph through the village; the Parkway is 45
                stage = true,
                loop = true,
                stageData = "brock_stage",
                dragLabel = "MOSES CONE",
                bridgeDepth = 6f,
            },
            new TrackDef
            {
                id = "LittleSwitzerland",
                name = "LITTLE SWITZERLAND — GILLESPIE GAP",
                blurb = "The Parkway west from Gillespie Gap through the Little Switzerland " +
                        "Tunnel, the village links onto NC 226A, and NC 226A back along the " +
                        "ridge under the Parkway bridge. 9.7 km. Map (c) OpenStreetMap contributors.",
                roadWidth = 6.4f,   // the Parkway and NC 226A: two 10.5 ft lanes (was 9.5 m)
                laps = 1,
                speedLimitKmh = 56f,    // NC 226A is posted 35 mph
                stage = true,
                loop = true,
                stageData = "swiss_stage",
                dragLabel = "THE TUNNEL",
                bridgeDepth = 6f,
            },

            // ----------------------------------------------------------------
            //  2026-09-26, the owner: "Blowing Rock and Little Switzerland do
            //  not seem to match the tracks in the game ... additional tracks
            //  can be added that are more accurate", "Chimney Rock ascent/
            //  descent could be a good sprint race", and "not every race needs
            //  to be a full circuit - you could take half of the Blowing Rock
            //  circuit and make it a sprint." SPRINTS, each with its twin (the
            //  other direction), appended as ever. Two more - NC 226 up to
            //  Gillespie Gap (v19) and Chimney Rock (v20) - waited in HeldBack
            //  for the stage builder and were appended after these when ready.
            //
            //  The accurate Little Switzerland loop - the Parkway from
            //  Gillespie Gap to the village, NC 226A down the south face, NC
            //  226 back up - is 27 km, twice what a tank does at race load. So
            //  it is raced as its two mountain roads: NC 226A down (and up, in
            //  its twin) and NC 226 up to the gap (and down).
            // ----------------------------------------------------------------
            new TrackDef
            {
                id = "SwissNC226A",
                name = "LITTLE SWITZERLAND — NC 226A",
                blurb = "The LONG run: the whole of NC 226A, from the village at 1,040 m down " +
                        "the switchbacks on the south face of the mountain to the valley at " +
                        "470 m - 570 m of descent in 11.7 km. Raced in thirds as UPPER, MIDDLE " +
                        "and LOWER. Map (c) OpenStreetMap contributors.",
                roadWidth = 6.1f,   // NC 226A: two 10 ft lanes (was 9.5 m)
                laps = 1,
                speedLimitKmh = 56f,    // NC 226A, 35 mph through the bends
                stage = true,
                stageData = "swa_stage",
                dragLabel = "THE VALLEY",
                minCornerR = 10f,       // one switchback at 11.0 m, 6.9 km down
            },

            // NC 226 up to Gillespie Gap, out of HeldBack (2026-09-26): its
            // graded bank tops climb at the backslope, a fill no slope can
            // meet gets its barrier, and the audit's LAUNCH probe turns with
            // the road. Appended - save v19 (RemapV18Index).
            new TrackDef
            {
                id = "GillespieGap",
                name = "GILLESPIE GAP — NC 226",
                blurb = "Up NC 226 from where NC 226A comes down to meet it, 410 m of climb " +
                        "in 6.5 km to the Parkway at the Museum of North Carolina Minerals. " +
                        "Map (c) OpenStreetMap contributors.",
                roadWidth = 6.7f,   // NC 226, a primary route: two 11 ft lanes (was 9 m)
                laps = 1,
                speedLimitKmh = 72f,    // NC 226, 45 mph
                stage = true,
                stageData = "gap_stage",
                dragLabel = "THE GAP",
                minCornerR = 8f,        // the turn onto the ramp at the gap, past the finish
            },

            // Chimney Rock's park road, out of HeldBack (2026-09-29): held
            // for build SIZE (the release budget took the data to ~81 MiB,
            // room for it), its hairpins built at the park road's real 6.1 m
            // with the stage builder's end pads, square hairpin wall ends,
            // rock tops carried to another leg's seam, the inside of a
            // hairpin's carried slope eased down to the land where the fold
            // stops it (ShoulderTuckCapSlope), a pad under the toe that
            // crosses the apex over its pit (BuildApexPads), guardrails laid
            // on the road's curve and dry-stone retaining walls under the
            // top switchback's upper rail (08d044d). Appended - save v20
            // (RemapV19Index). Appended once (4e02b49), held back again
            // (cd63392) over four small edge-face ledges, and released on the
            // owner's word ("Release now, fix after", 2026-09-29): those four
            // ledges were a NAMED exception in the obstacle audit
            // (TrackObstacleAudit.OwnerAccepted), each by station, side and
            // height. Three were fixed the same day (the builder's rise holds
            // and the end pad carrying the end row's shoulder); the fourth,
            // 983 R, a hillside falling past the catch, by the fill the owner
            // chose over a guardrail (the builder's fill tails, which also
            // fill under 981-982 R's fan). The list is empty.
            new TrackDef
            {
                id = "ChimneyRock",
                name = "CHIMNEY ROCK — PARK ROAD",
                blurb = "Off Main Street over the Rocky Broad River and up the park road's " +
                        "switchbacks to the lot under the Chimney: 265 m of climb in 4.3 km, " +
                        "on hairpins tighter than any other road in the game. " +
                        "Map (c) OpenStreetMap contributors.",
                // A narrow two-lane park road. At 8 m the top hairpin's inside
                // kerbs all but met at the turn's centre, and the island wall
                // between its legs had nowhere to end that was not in the kerb
                // band of the road coming round the apex; the real road is
                // narrower still.
                roadWidth = 6.1f,   // the park road: two 10 ft lanes (was 7 m)
                laps = 1,
                speedLimitKmh = 40f,    // a 25 mph park road
                stage = true,
                stageData = "chimney_stage",
                dragLabel = "THE CHIMNEY",
                noDelivery = true,      // a tourist lot, and hairpins no drop can make at par
                // 6.1 m at the top, 8-9 m on the climb, on OSM's own geometry.
                // A front axle describes ~6.7 m at full lock and a 6.1 m road
                // gives a car swung wide 2.2 m more than its centreline; the
                // road's inner edge folds first, at 3.05 + 1.5 = 4.55 m, under
                // this floor. The bake (fetch_road.mjs) keeps the 5.5 it was
                // cut to.
                minCornerR = 5.5f,
            },

            // US 64/74A FROM LAKE LURE THROUGH CHIMNEY ROCK TO BAT CAVE, AS IT
            // STOOD BEFORE HURRICANE HELENE (owner, 2026-11-16). Out of
            // HeldBack once its gates passed: the lab audits at 0 FAIL with
            // the lake, the river, the village and the side roads built, and
            // the race, sprint, reverse and finish checks. Appended - save
            // v30 (RemapV29Index, by id).
            new TrackDef
            {
                id = "LakeLure",
                name = "LAKE LURE",   // the home screen's "RACE NIGHT - <venue>" cuts at ~13 characters: "LAKE LURE - US 64/74A" and "LAKE LURE - CHIMNEY ROCK" both showed "..."
                blurb = "US 64/74A as it was before the flood: from where NC 9 comes in at the " +
                        "east end of the lake, along the shore and through downtown, over the " +
                        "Rocky Broad, up Main Street through Chimney Rock village and the " +
                        "Hickory Nut Gorge to Bat Cave. 11.6 km, 222 m of climb. " +
                        "Map (c) OpenStreetMap contributors, as of 2024-09-20.",
                // US 64/74A, a primary route: two 11.5 ft lanes. The lidar bench
                // (pavement, shoulders, verges) is 13 m at the median and 8.5 m
                // at its narrowest tenth; OSM has lanes=2 and no width.
                roadWidth = 7.0f,
                laps = 1,
                speedLimitKmh = 56f,    // 35 mph; 25 through downtown, 20 in the village
                stage = true,
                stageData = "lure_stage",
                dragLabel = "BAT CAVE",
                noDelivery = true,      // a par for a drop here is the owner's economy call
            },
        };

        /// <summary>
        /// BAKED AND HELD BACK: a venue whose bake and art exist but whose
        /// stage the builder does not yet handle well enough to ship. Empty
        /// since Chimney Rock went into <see cref="Authored"/> (2026-09-29,
        /// save v20); kept as the place the next one waits, because the stage
        /// lab (tools\stage-lab.ps1), the rail shots, the lane audit and the
        /// self-test's roadside sweep all build and measure what is in here
        /// as well. A venue is NOT appended to Authored and then taken away
        /// again - that would move every twin twice - so a road waits here
        /// until it is ready; then it is appended, with a save remap like
        /// v20's (see <see cref="RemapV19Index"/>). (Chimney Rock did go back
        /// in here once, cd63392, before anything was pushed; the owner
        /// released it on 2026-09-29.)
        /// </summary>
        public static readonly TrackDef[] HeldBack = { };

        /// <summary>
        /// A reverse twin: the same venue driven backwards, named the way Gran
        /// Turismo named them.
        ///
        /// A SHALLOW copy on purpose. Every number that describes the place —
        /// the control points, the heights, the bridge spans, the road width,
        /// the stage bake — describes the same place, and a reverse carrying
        /// its own copies would be a second set of numbers to keep in step with
        /// the first. Only the identity changes.
        /// </summary>
        static TrackDef ReverseTwin(TrackDef f) => new TrackDef
        {
            id = f.id + "Rev",
            name = f.name + " II",
            blurb = "The same road, the other way round. " + f.blurb,
            controlPoints = f.controlPoints,
            controlHeights = f.controlHeights,
            bridges = f.bridges,
            tunnels = f.tunnels,
            crossings = f.crossings,
            bridgeDepth = f.bridgeDepth,
            roadWidth = f.roadWidth,
            // The one field that is NOT about the place's shape and still has
            // to be copied: left out, every twin silently rolls in at the 45
            // default while its forward venue does 72. The self-test asserts
            // the pair agree.
            speedLimitKmh = f.speedLimitKmh,
            // Same reason: a loop stage's twin must race by laps too, and a
            // one-way road is one-way in both directions of the picker.
            loop = f.loop,
            oneWay = f.oneWay,
            laps = f.laps,
            drag = f.drag,
            dragMeters = f.dragMeters,
            dragShutdown = f.dragShutdown,
            dragLabel = f.dragLabel,
            dragEvent = f.dragEvent,
            city = f.city,
            cityRoute = f.cityRoute,
            stage = f.stage,
            stageData = f.stageData,
            minCornerR = f.minCornerR,
            // Not a drop going up, not one coming down either.
            noDelivery = f.noDelivery,
            // A Charlotte track (CityTracks) races in its host's scene, and so does its twin.
            hostScene = f.hostScene,
            reverseOf = f.id,
        }.OnOwnRoad();

        /// <summary>A city twin whose forward route runs on one carriageway of a divided road drives back on the other
        /// one (owner, 12-22 slide 19: "Races often start with cars on the wrong side of the road").</summary>
        static TrackDef OnOwnRoad(this TrackDef t)
        {
            if (!t.city || string.IsNullOrEmpty(t.cityRoute) || CheckpointFile.RevRoad(t.cityRoute) == null) return t;
            t.cityRoute += CheckpointFile.RevSuffix;
            t.ownRoad = true;
            return t;
        }

        /// <summary>
        /// Every venue the game offers, forward twins first.
        ///
        /// THE REVERSES GO ON THE END, and that ordering is load-bearing for
        /// the same reason the garage went after the circuits: a saved career
        /// stores its track by INDEX, so anything inserted before an existing
        /// entry silently sends every recorded race to a different venue.
        /// Appending costs nothing and cannot.
        /// </summary>
        public static readonly TrackDef[] All = BuildAll();

        static TrackDef[] BuildAll()
        {
            var list = new List<TrackDef>(Authored);
            foreach (var f in Authored) if (f.CanReverse) list.Add(ReverseTwin(f));
            // SPRINTS ON LOOPS go after the twins: no scene of their own, and
            // appended so no saved index moves.
            foreach (var sd in SprintVariants)
            {
                TrackDef baseDef = null;
                foreach (var f in Authored) if (f.id == sd.baseId) baseDef = f;
                if (baseDef != null) list.Add(SprintOn(baseDef, sd));
            }
            // DECK RUNS after the sprints, for the same reason.
            foreach (var dv in DeckRuns) list.Add(DeckRunDef(dv));
            // THE CHARLOTTE TRACKS (2026-11-16) after the deck runs: no scene
            // of their own, appended so no saved index moves.
            list.AddRange(CityTrackVenues(list));
            return list.ToArray();
        }

        /// <summary>
        /// THE CHARLOTTE TRACKS (owner, 2026-11-16: circuits, sprints and drags
        /// on Charlotte's streets; at 14:00, "more circuits use highway on/off
        /// ramps like the example I drew in red"). DATA, not code: each is its
        /// own file, Resources/CityTracks/&lt;route id&gt;.json (CityTracks, written
        /// from the candidate sheet Charlotte_Track_Candidates_2026-11-16 by
        /// tools/city/tracks/emit_track.mjs), raced in its host's scene
        /// (hostScene: a loop in UptownLoop's, a course with ends in
        /// TryonSprint's; CityTracksRegistrar points it at the route). A file
        /// that asks for one (venue.reverse = 1) also makes its reverse twin,
        /// "&lt;id&gt;Rev". A sprint cut from a course is its own file with its own
        /// chain. Adding a track adds a file; this method never changes.
        ///
        /// The order is load-bearing (saved careers store the index): the venue
        /// ids of Resources/CityTracks/_order.txt first, in its order (the
        /// integrator appends to it, tools/city/tracks/order.mjs), then every
        /// venue it does not list yet, by file name, forward before twin. The
        /// list never depends on PSX_CITY_TRACKS (Offered does).
        /// </summary>
        static List<TrackDef> CityTrackVenues(List<TrackDef> before)
        {
            var taken = new HashSet<string>();
            foreach (var d in before) taken.Add(d.id);
            var made = new Dictionary<string, TrackDef>();
            var natural = new List<string>();
            foreach (var t in CityTracks.Files)
            {
                var v = t.venue;
                var r = t.route;
                if (taken.Contains(v.id) || made.ContainsKey(v.id))
                {
                    Debug.LogError("[CityTracks] " + t.file + ".json: venue id " + v.id + " is taken: left out");
                    continue;
                }
                var f = new TrackDef
                {
                    id = v.id,
                    name = v.name,
                    blurb = v.blurb,
                    roadWidth = v.roadWidth > 0f ? v.roadWidth : r.roadWidth,
                    laps = Mathf.Max(1, v.laps),
                    speedLimitKmh = v.speedLimitKmh > 0f ? v.speedLimitKmh : (r.speed > 0f ? r.speed : DefaultSpeedLimitKmh),
                    city = true,
                    cityRoute = r.id,
                    loop = r.loop != 0,
                    oneWay = v.oneWay != 0,
                    noReverse = v.reverse == 0,
                    noDelivery = v.noDelivery != 0,
                    hostScene = !string.IsNullOrEmpty(v.host) ? v.host : r.loop != 0 ? "UptownLoop" : DeckScene,
                    dragLabel = string.IsNullOrEmpty(v.label) ? null : v.label,
                };
                made[f.id] = f;
                natural.Add(f.id);
                if (!f.CanReverse) continue;
                var tw = ReverseTwin(f);
                if (!string.IsNullOrEmpty(v.reverseName)) tw.name = v.reverseName;
                if (!string.IsNullOrEmpty(v.reverseBlurb)) tw.blurb = v.reverseBlurb;
                if (!string.IsNullOrEmpty(v.reverseLabel)) tw.dragLabel = v.reverseLabel;
                if (taken.Contains(tw.id) || made.ContainsKey(tw.id))
                {
                    Debug.LogError("[CityTracks] " + t.file + ".json: venue id " + tw.id + " is taken: no reverse");
                    continue;
                }
                made[tw.id] = tw;
                natural.Add(tw.id);
            }
            var list = new List<TrackDef>();
            foreach (var id in CityTracks.Order)
                if (made.TryGetValue(id, out var d)) { list.Add(d); made.Remove(id); }
                else Debug.LogError("[CityTracks] _order.txt lists " + id + " and no track file makes it: every venue after it moved down one index");
            foreach (var id in natural)
                if (made.TryGetValue(id, out var d)) list.Add(d);
            return list;
        }

        /// <summary>The cityRoute every deck run carries, and the venue whose
        /// scene it races in (a Charlotte race scene: the streamed city, three
        /// AI cars, a RaceManager; CityMode swaps the route for the deck).</summary>
        public const string DeckRoute = "deck", DeckScene = "TryonSprint";

        struct DeckRunData { public string id, name, label; public uint way; public int levels, leg; public float runM; }

        /// <summary>
        /// THE DECK RUNS, one per drivable deck with a clean AI lap. Names are
        /// neutral (levels and a district): no deck's real name in game text.
        /// runM = line to flag, as race-play-check measured it (the menu's
        /// figure). A PROPERTY for the reason <see cref="SprintVariants"/> is.
        /// </summary>
        static DeckRunData[] DeckRuns => new[]
        {
            new DeckRunData { id = "DeckRunTryon", name = "7 LEVELS, SOUTH TRYON", label = "7 LEVELS",
                              way = 90480727u, levels = 7, runM = 1778f },
            new DeckRunData { id = "DeckRunSeven", name = "7 LEVELS, UPTOWN", label = "7 LEVELS",
                              way = 255159816u, levels = 7, runM = 2483f },
            new DeckRunData { id = "DeckRunNine", name = "9 LEVELS, UPTOWN", label = "9 LEVELS",
                              way = 500204485u, levels = 9, runM = 2133f },
            // 2026-10-06 owner: "There can be a race from bottom to top, top to
            // bottom, and bottom to top to bottom." Appended: no index moves.
            new DeckRunData { id = "DeckRunTryonUp", name = "7 LEVELS, SOUTH TRYON", label = "7 LEVELS",
                              way = 90480727u, levels = 7, leg = 1, runM = 905f },
            new DeckRunData { id = "DeckRunTryonDown", name = "7 LEVELS, SOUTH TRYON", label = "7 LEVELS",
                              way = 90480727u, levels = 7, leg = 2, runM = 835f },
            new DeckRunData { id = "DeckRunSevenUp", name = "7 LEVELS, UPTOWN", label = "7 LEVELS",
                              way = 255159816u, levels = 7, leg = 1, runM = 1255f },
            new DeckRunData { id = "DeckRunSevenDown", name = "7 LEVELS, UPTOWN", label = "7 LEVELS",
                              way = 255159816u, levels = 7, leg = 2, runM = 1188f },
            new DeckRunData { id = "DeckRunNineUp", name = "9 LEVELS, UPTOWN", label = "9 LEVELS",
                              way = 500204485u, levels = 9, leg = 1, runM = 1100f },
            new DeckRunData { id = "DeckRunNineDown", name = "9 LEVELS, UPTOWN", label = "9 LEVELS",
                              way = 500204485u, levels = 9, leg = 2, runM = 1000f },
            // 2026-10-06: the university's brick deck (OSM 1053094969, six
            // drivable floors with the roof), in off its own drive from
            // Phillips Road. Appended: no index moves.
            new DeckRunData { id = "DeckRunUnivUp", name = "6 LEVELS, UNIVERSITY", label = "6 LEVELS",
                              way = 1053094969u, levels = 6, leg = 1, runM = 818f },
            new DeckRunData { id = "DeckRunUnivDown", name = "6 LEVELS, UNIVERSITY", label = "6 LEVELS",
                              way = 1053094969u, levels = 6, leg = 2, runM = 763f },
            new DeckRunData { id = "DeckRunUniv", name = "6 LEVELS, UNIVERSITY", label = "6 LEVELS",
                              way = 1053094969u, levels = 6, runM = 1623f },
            // the Robert D. Snyder Rd deck (OSM 1053094961, three floors with the roof)
            new DeckRunData { id = "DeckRunUnivThreeUp", name = "3 LEVELS, UNIVERSITY", label = "3 LEVELS",
                              way = 1053094961u, levels = 3, leg = 1, runM = 550f },
            new DeckRunData { id = "DeckRunUnivThreeDown", name = "3 LEVELS, UNIVERSITY", label = "3 LEVELS",
                              way = 1053094961u, levels = 3, leg = 2, runM = 543f },
            new DeckRunData { id = "DeckRunUnivThree", name = "3 LEVELS, UNIVERSITY", label = "3 LEVELS",
                              way = 1053094961u, levels = 3, runM = 1140f },
        };

        // a method, not a static array: All is built before a later field is set
        static string DeckLegName(int leg) => leg == 1 ? "UP" : leg == 2 ? "DOWN" : "UP & DOWN";

        static TrackDef DeckRunDef(DeckRunData v) => new TrackDef
        {
            id = v.id,
            name = v.name + ": " + DeckLegName(v.leg),
            blurb = (v.leg == 1 ? "A parking deck, raced: in off the street and up all " + v.levels + " levels; the flag is on the roof. "
                   : v.leg == 2 ? "A parking deck, raced: a standing start on the roof, then down all " + v.levels + " levels and out to the flag on the street. "
                   : "A parking deck, raced: in off the street, up all " + v.levels + " levels, round the roof and back down and out. ") +
                    "Keep right. Map (c) OpenStreetMap contributors.",
            roadWidth = 3f,          // one aisle lane: the path is already in it
            laps = 1,
            speedLimitKmh = 16f,     // 10 mph in a deck
            city = true,
            cityRoute = DeckRoute,
            deckWay = v.way,
            deckRunM = v.runM,
            deckLeg = v.leg,
            noReverse = true,        // the lap already goes up and comes down
            noDelivery = true,
            dragLabel = v.leg == 0 ? v.label : v.label + " " + DeckLegName(v.leg),
        };

        /// <summary>One sprint on a loop, as data.</summary>
        struct SprintVariant
        {
            public string id, baseId, name, blurb, label;
            public float startM, finishM;
            public bool reverse;
        }

        /// <summary>
        /// THE SPRINTS RACED ON A LOOP'S OWN ROAD. The Blowing Rock Parkway
        /// sprint is the loop's first 6.3 km: the loop's own start line at Flat
        /// Top, the Parkway west past the Cone estate, off at the Cone access
        /// and down US 221 to the Yonahlossee Road turn - and its II is the
        /// climb back up the same road to the same line.
        /// </summary>
        /// A PROPERTY, not a field: <see cref="All"/> is built by a static
        /// initialiser above this one, and field initialisers run in the
        /// order they are written - a field here would still be null then.
        static SprintVariant[] SprintVariants => new[]
        {
            new SprintVariant
            {
                id = "BlowingRockSprint", baseId = "BlowingRock",
                name = "BLOWING ROCK — PARKWAY SPRINT",
                blurb = "Half the Moses Cone loop, as a sprint: from the loop's start line at " +
                        "Flat Top, the Parkway west past the Cone estate, off at the Cone access " +
                        "and down US 221 to Yonahlossee Road. 6.3 km. Map (c) OpenStreetMap contributors.",
                label = "YONAHLOSSEE", startM = 0f, finishM = 6328f, reverse = false,
            },
            new SprintVariant
            {
                id = "BlowingRockSprintRev", baseId = "BlowingRock",
                name = "BLOWING ROCK — PARKWAY SPRINT II",
                blurb = "The same road the other way: up US 221 from Yonahlossee Road, onto the " +
                        "Parkway at the Cone access and east to the loop's line at Flat Top. " +
                        "6.3 km. Map (c) OpenStreetMap contributors.",
                label = "FLAT TOP", startM = 6328f, finishM = 0f, reverse = true,
            },

            // NC 226A IN THREE (owner, 2026-09-26: "This race took over 9
            // minutes. This is a good candidate for splitting into sprints. It
            // could be three separate sprints. The full track can be a long
            // distance race option."). The whole descent stays as it is; these
            // are its thirds, each cut on a gentle stretch (no bend tighter
            // than 90 m within 48 m of a line), each with its climb as II.
            new SprintVariant
            {
                id = "SwissNC226AUpper", baseId = "SwissNC226A",
                name = "NC 226A — UPPER",
                blurb = "The top third of NC 226A: from Little Switzerland at 1,042 m down the " +
                        "first switchbacks to 860 m. 3.7 km. Map (c) OpenStreetMap contributors.",
                label = "860 M", startM = 33f, finishM = 3688f, reverse = false,
            },
            new SprintVariant
            {
                id = "SwissNC226AUpperRev", baseId = "SwissNC226A",
                name = "NC 226A — UPPER II",
                blurb = "The top third climbed: from 860 m up the switchbacks to the village. " +
                        "3.7 km. Map (c) OpenStreetMap contributors.",
                label = "THE VILLAGE", startM = 3688f, finishM = 33f, reverse = true,
            },
            new SprintVariant
            {
                id = "SwissNC226AMiddle", baseId = "SwissNC226A",
                name = "NC 226A — MIDDLE",
                blurb = "The middle of the south face, 860 m down to 635 m. 4.1 km. " +
                        "Map (c) OpenStreetMap contributors.",
                label = "635 M", startM = 3688f, finishM = 7832f, reverse = false,
            },
            new SprintVariant
            {
                id = "SwissNC226AMiddleRev", baseId = "SwissNC226A",
                name = "NC 226A — MIDDLE II",
                blurb = "The middle of the south face climbed, 635 m up to 860 m. 4.1 km. " +
                        "Map (c) OpenStreetMap contributors.",
                label = "860 M", startM = 7832f, finishM = 3688f, reverse = true,
            },
            new SprintVariant
            {
                id = "SwissNC226ALower", baseId = "SwissNC226A",
                name = "NC 226A — LOWER",
                blurb = "The last of the switchbacks to the valley, 635 m down to 479 m. 3.9 km. " +
                        "Map (c) OpenStreetMap contributors.",
                label = "THE VALLEY", startM = 7832f, finishM = 11721f, reverse = false,
            },
            new SprintVariant
            {
                id = "SwissNC226ALowerRev", baseId = "SwissNC226A",
                name = "NC 226A — LOWER II",
                blurb = "Out of the valley up the lower switchbacks, 479 m to 635 m. 3.9 km. " +
                        "Map (c) OpenStreetMap contributors.",
                label = "635 M", startM = 11721f, finishM = 7832f, reverse = true,
            },

            // LAKE LURE IN TWO (2026-11-16): the lake shore and downtown, then
            // over the Rocky Broad and up through Chimney Rock and the gorge.
            // Cut at 6200 m, 80 m short of the river bridge's deck, where no
            // bend is tighter than 800 m within 48 m of the line.
            new SprintVariant
            {
                id = "LakeLureShore", baseId = "LakeLure",
                name = "LAKE LURE — THE SHORE",
                blurb = "Along Lake Lure before the flood: from where NC 9 comes in, the lake road's " +
                        "bends and downtown to the Rocky Broad bridge. 6.1 km. Map (c) OpenStreetMap contributors.",
                label = "THE BRIDGE", startM = 54f, finishM = 6200f, reverse = false,
            },
            new SprintVariant
            {
                id = "LakeLureShoreRev", baseId = "LakeLure",
                name = "LAKE LURE — THE SHORE II",
                blurb = "The lake road the other way: from the Rocky Broad bridge through downtown and " +
                        "along the shore to NC 9. 6.1 km. Map (c) OpenStreetMap contributors.",
                label = "NC 9", startM = 6200f, finishM = 54f, reverse = true,
            },
            new SprintVariant
            {
                id = "LakeLureGorge", baseId = "LakeLure",
                name = "CHIMNEY ROCK — THE GORGE",
                blurb = "Over the Rocky Broad, up Main Street through Chimney Rock village and the " +
                        "Hickory Nut Gorge to Bat Cave, before the flood. 5.5 km. Map (c) OpenStreetMap contributors.",
                label = "BAT CAVE", startM = 6200f, finishM = 11670f, reverse = false,
            },
            new SprintVariant
            {
                id = "LakeLureGorgeRev", baseId = "LakeLure",
                name = "CHIMNEY ROCK — THE GORGE II",
                blurb = "Down the gorge from Bat Cave, through the village and over the Rocky Broad " +
                        "to the lake. 5.5 km. Map (c) OpenStreetMap contributors.",
                label = "THE LAKE", startM = 11670f, finishM = 6200f, reverse = true,
            },
        };

        static TrackDef SprintOn(TrackDef f, SprintVariant v) => new TrackDef
        {
            id = v.id,
            name = v.name,
            blurb = v.blurb,
            controlPoints = f.controlPoints,
            controlHeights = f.controlHeights,
            bridges = f.bridges,
            tunnels = f.tunnels,
            crossings = f.crossings,
            bridgeDepth = f.bridgeDepth,
            roadWidth = f.roadWidth,
            speedLimitKmh = f.speedLimitKmh,
            // The LOOP's shape, because the road is the loop: its bake says
            // loop and EnsureStage holds a row to what its bake says. One run.
            loop = f.loop,
            laps = 1,
            stage = f.stage,
            stageData = f.stageData,
            minCornerR = f.minCornerR,
            dragLabel = v.label,
            sprintOf = f.id,
            sprintStartM = v.startM,
            sprintFinishM = v.finishM,
            sprintReverse = v.reverse,
        };

        /// <summary>How many venues have a SCENE. The reverses do not — they
        /// race in their twin's — so this, not All.Length, is what the scene
        /// list and every index past it are built from.</summary>
        public static int SceneCount => Authored.Length;

        /// <summary>The venues that HAVE a scene of their own — everything the
        /// builder builds and every audit walks. A reverse twin is deliberately
        /// NOT here: it races in its forward venue s scene, so a pass that
        /// iterated All would go looking for BlueRidgeRev.unity and fail on a
        /// file nothing was ever supposed to write.</summary>
        public static TrackDef[] Scened => Authored;

        public static int Count => All.Length;

        public static TrackDef At(int index) => index == StripIndex ? Strip : All[Mathf.Clamp(index, 0, All.Length - 1)];

        // THE DRAG STRIP (dragvisit-1226). A course the track lists show and the open city holds: no race scene, no route of the city's, no
        // field. It stands BESIDE the list, under a number of its own, so every saved index, every loop over All and every check of the
        // catalog is as it was; who wants it asks DragVisit.InMenu and names this number.
        public const int StripIndex = 9999;
        public const string StripId = "DragStrip";
        public static readonly TrackDef Strip = new TrackDef
        {
            id = StripId, name = DragRun.Place, strip = true, city = true, cityRoute = "dragstrip", dragEvent = true, hostScene = "Charlotte",
            dragMeters = 402.336f, dragShutdown = 420f, dragLabel = "1/4 MILE", laps = 1, roadWidth = 18.6f, speedLimitKmh = 0f,
            blurb = "Four lanes in Concord, a tree to each pair, a slip after every run. Nothing at stake but your best time.",
        };

        /// <summary>
        /// The index of a venue by id — or the FIRST OFFERED venue when there
        /// is no such id (it was Sunset City GP, index 0, until the fictional
        /// circuits went and index 0 became Charlotte's free roam, which is
        /// no race at all). Kept for the callers that want exactly that;
        /// anything that has to SKIP a missing or non-shipped venue asks
        /// <see cref="TryIndexOf"/>, because "missing" and "the first venue"
        /// are the same number here (the blacklist and the meets both wrote
        /// "a missing id is skipped" over a loop that could never skip one).
        /// </summary>
        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].id == id) return i;
            return FirstOffered();
        }

        /// <summary>The index of a venue by id, or false when the catalog has
        /// no such id. Says nothing about the edition — see
        /// <see cref="TryIndexOfShipped"/>.</summary>
        public static bool TryIndexOf(string id, out int index)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].id == id) { index = i; return true; }
            index = -1;
            return false;
        }

        /// <summary>The index of a venue by id, when it exists AND this build
        /// carries it.</summary>
        public static bool TryIndexOfShipped(string id, out int index) =>
            TryIndexOf(id, out index) && Edition.Ships(All[index]);

        /// <summary>
        /// A RACE VENUE THIS BUILD OFFERS: shipped in this edition, and not the
        /// open city (FREE ROAM's door, never a race). What every picker, the
        /// diary and the pre-race page step through. In the editor and in a
        /// united build (ALL) this is exactly the old "not IsRoam" rule.
        /// </summary>
        public static bool Offered(TrackDef def) => def != null && !def.IsRoam && Edition.Ships(def)
            && (string.IsNullOrEmpty(def.hostScene) || CityTracks.Enabled);   // the new Charlotte tracks: PSX_CITY_TRACKS=0 hides them (default on)

        public static bool Offered(int index) => index >= 0 && index < All.Length && Offered(All[index]);

        /// <summary>The first venue this build offers — the fallback for a
        /// save that points somewhere this edition does not go. Blue Ridge
        /// Parkway (1, after Charlotte's free roam) in MAIN and ALL.</summary>
        public static int FirstOffered()
        {
            for (int i = 0; i < All.Length; i++) if (Offered(All[i])) return i;
            return 0;
        }

        /// <summary>
        /// The venue the editor's play checks and shot passes open when they
        /// are told nothing else - what index 0 (Sunset City GP) was to them
        /// until the fictional circuits went (2026-10-25) and index 0 became
        /// Charlotte's streamed free roam. Gillespie Gap: a real two-lane
        /// road with a grid, rivals, bends and a light scene, built in every
        /// edition that carries the mountains.
        /// </summary>
        public static int CheckVenue => TryIndexOf("GillespieGap", out int i) ? i : FirstOffered();

        /// <summary>Step from <paramref name="from"/> by <paramref name="step"/>
        /// (+1 / -1) to the next venue this build offers, wrapping. Returns
        /// <paramref name="from"/> itself only when nothing else is offered.</summary>
        public static int StepOffered(int from, int step)
        {
            int n = All.Length;
            int idx = ((from % n) + n) % n;
            int dir = step >= 0 ? 1 : -1;
            for (int k = 0; k < n; k++)
            {
                idx = ((idx + dir) % n + n) % n;
                if (Offered(All[idx])) return idx;
            }
            return from;
        }

        /// <summary>The scened venues <paramref name="edition"/> carries, in
        /// catalog order: what that edition's player build ships and what an
        /// audit run for that edition walks. ALL is <see cref="Scened"/>.</summary>
        public static TrackDef[] ScenedFor(EditionKind edition)
        {
            if (edition == EditionKind.All) return Authored;
            var list = new List<TrackDef>();
            foreach (var d in Authored) if (Edition.ShipsIn(d, edition)) list.Add(d);
            return list.ToArray();
        }

        // ------------------------------------------------------------------
        //  Saved venue indices from older layouts
        // ------------------------------------------------------------------
        //
        // A save stores a venue by INDEX. Each RemapV<n>Index below reads an
        // index written under save v<n> and lands it on the V21 LAYOUT - the
        // list as it stood from v20 to v21, frozen in V21Ids - because that
        // was "today's list" when each of them was written, and keeping them
        // aimed at a FIXED layout is what stops the next change to the
        // catalog from quietly re-aiming them. RemapV21Index then carries a
        // v21 index onto TODAY's list by id. LifeSimManager.Migrate applies
        // exactly one of the older remaps (chosen by the version the save was
        // written at) and then RemapV21Index to every stored venue.

        /// <summary>
        /// How many venues the authored list held when saves were still
        /// version 10 — thirteen, Sunset City GP through Beech Gap — and so
        /// where the reverse twins began in every save written before the
        /// three Charlotte venues were appended (2026-09-07). A constant on
        /// purpose: the migration must describe the OLD layout, and the old
        /// layout does not change when the catalog grows again.
        /// </summary>
        public const int V10AuthoredCount = 13;

        /// <summary>
        /// A venue index from a version-10 save, in the V21 layout.
        ///
        /// The twins sit AFTER the authored list, so an append moved every
        /// twin along by the number of venues added. The twins keep their
        /// order (generated in authored order, and new venues went on the end,
        /// so their twins did too), which makes the map one line: the k-th
        /// twin is still the k-th twin, counted from where the twins start in
        /// the v21 list. Authored indices are untouched; anything past the old
        /// list is clamped like <see cref="At"/> would clamp it.
        /// </summary>
        public static int RemapV10Index(int oldIndex)
        {
            if (oldIndex < V10AuthoredCount) return Mathf.Max(0, oldIndex);
            int twin = oldIndex - V10AuthoredCount;
            return Mathf.Clamp(V21AuthoredCount + twin, 0, V21Ids.Length - 1);
        }

        /// <summary>How many venues the authored list held under save v11:
        /// the thirteen of v10 plus the three Charlotte venues. The two
        /// Parkway loops (2026-09-11) went on after them and moved every twin
        /// two places along. A constant, for the reason V10AuthoredCount is.</summary>
        public const int V11AuthoredCount = 16;

        /// <summary>A venue index from a version-11 save, in the V21 layout.
        /// Same shape as <see cref="RemapV10Index"/>: authored indices stand,
        /// the k-th twin is still the k-th twin.</summary>
        public static int RemapV11Index(int oldIndex)
        {
            if (oldIndex < V11AuthoredCount) return Mathf.Max(0, oldIndex);
            int twin = oldIndex - V11AuthoredCount;
            return Mathf.Clamp(V21AuthoredCount + twin, 0, V21Ids.Length - 1);
        }

        /// <summary>How many venues the authored list held under saves v12 to
        /// v17: the sixteen of v11 plus the two Parkway loops. The sprints of
        /// 2026-09-26 went on after them and moved every twin along by their
        /// number. A constant, for the reason V10AuthoredCount is.</summary>
        public const int V17AuthoredCount = 18;

        /// <summary>
        /// A venue index from a v18 save, in the V21 layout. v19 appended
        /// Gillespie Gap to the authored list, which moved its twins one place
        /// and the sprint sections after them two - so the shift is not one
        /// number. Mapped by IDENTITY: the v18 list is the v21 list without
        /// the venues v19 AND v20 added, and an old index is that list's id,
        /// found again.
        /// </summary>
        public static int RemapV18Index(int oldIndex)
        {
            if (v18Ids == null)
            {
                var ids = new System.Collections.Generic.List<string>();
                foreach (var id in V21Ids)
                    if (System.Array.IndexOf(V19Added, id) < 0 &&
                        System.Array.IndexOf(V20Added, id) < 0) ids.Add(id);
                v18Ids = ids.ToArray();
            }
            if (oldIndex < 0) return oldIndex;
            if (oldIndex >= v18Ids.Length) return Mathf.Clamp(oldIndex, 0, V21Ids.Length - 1);
            int now = V21IndexOf(v18Ids[oldIndex]);
            return now >= 0 ? now : 0;
        }
        /// <summary>The venues v19 added (a twin is its base's id + "Rev").</summary>
        static readonly string[] V19Added = { "GillespieGap", "GillespieGapRev" };
        static string[] v18Ids;

        /// <summary>
        /// A venue index from a v19 save, in the V21 layout. v20 appended
        /// Chimney Rock after Gillespie Gap: its twin went in after the other
        /// twins and every sprint section moved two. Same identity shape as
        /// <see cref="RemapV18Index"/>: the v19 list is the v21 list without
        /// the venues v20 added.
        /// </summary>
        public static int RemapV19Index(int oldIndex)
        {
            if (v19Ids == null)
            {
                var ids = new System.Collections.Generic.List<string>();
                foreach (var id in V21Ids)
                    if (System.Array.IndexOf(V20Added, id) < 0) ids.Add(id);
                v19Ids = ids.ToArray();
            }
            if (oldIndex < 0) return oldIndex;
            if (oldIndex >= v19Ids.Length) return Mathf.Clamp(oldIndex, 0, V21Ids.Length - 1);
            int now = V21IndexOf(v19Ids[oldIndex]);
            return now >= 0 ? now : 0;
        }
        /// <summary>The venues v20 added.</summary>
        static readonly string[] V20Added = { "ChimneyRock", "ChimneyRockRev" };
        static string[] v19Ids;

        /// <summary>A venue index from a v12..v17 save, in the V21 layout.
        /// Same shape as <see cref="RemapV10Index"/>.</summary>
        public static int RemapV17Index(int oldIndex)
        {
            if (oldIndex < V17AuthoredCount) return Mathf.Max(0, oldIndex);
            int twin = oldIndex - V17AuthoredCount;
            return Mathf.Clamp(V21AuthoredCount + twin, 0, V21Ids.Length - 1);
        }

        /// <summary>
        /// THE LIST AT SAVE v20/v21, by id, in index order: 21 authored
        /// venues, 13 twins, 8 sprint sections and 15 deck runs. Frozen on
        /// 2026-10-25, when the six fictional venues and their four twins
        /// came out of the catalog: every save written up to v21 stores
        /// indices into THIS list (the older remaps above land on it), and
        /// after a removal the only way to read one is by what it named. A
        /// constant for the reason V10AuthoredCount is - it describes an OLD
        /// layout. The self-test holds it to today's list: take the retired
        /// ids out and what is left is <see cref="All"/>, in order.
        /// </summary>
        static readonly string[] V21Ids =
        {
            // authored, 0..20
            "CityCircuit", "HarborPoint", "RidgePass", "AirfieldSprint", "DragQuarter", "DragEighth",
            "Charlotte", "BlueRidge", "EmeraldIsle", "LangstonBridge", "AtlanticBeachBridge",
            "MtMitchell", "BeechGap", "UptownLoop", "TryonSprint", "IndependenceSprint",
            "BlowingRock", "LittleSwitzerland", "SwissNC226A", "GillespieGap", "ChimneyRock",
            // twins, 21..33
            "CityCircuitRev", "HarborPointRev", "RidgePassRev", "AirfieldSprintRev", "BlueRidgeRev",
            "MtMitchellRev", "BeechGapRev", "TryonSprintRev", "BlowingRockRev", "LittleSwitzerlandRev",
            "SwissNC226ARev", "GillespieGapRev", "ChimneyRockRev",
            // sprint sections, 34..41
            "BlowingRockSprint", "BlowingRockSprintRev", "SwissNC226AUpper", "SwissNC226AUpperRev",
            "SwissNC226AMiddle", "SwissNC226AMiddleRev", "SwissNC226ALower", "SwissNC226ALowerRev",
            // deck runs, 42..56
            "DeckRunTryon", "DeckRunSeven", "DeckRunNine", "DeckRunTryonUp", "DeckRunTryonDown",
            "DeckRunSevenUp", "DeckRunSevenDown", "DeckRunNineUp", "DeckRunNineDown",
            "DeckRunUnivUp", "DeckRunUnivDown", "DeckRunUniv",
            "DeckRunUnivThreeUp", "DeckRunUnivThreeDown", "DeckRunUnivThree",
        };
        /// <summary>How many of <see cref="V21Ids"/> were authored venues.</summary>
        public const int V21AuthoredCount = 21;
        public static int V21Count => V21Ids.Length;
        /// <summary>The id at a v21 index, or null outside the list.</summary>
        public static string V21IdAt(int v21Index) =>
            v21Index >= 0 && v21Index < V21Ids.Length ? V21Ids[v21Index] : null;
        /// <summary>A venue's index in the v21 layout, or -1 (for the tests
        /// that write old saves).</summary>
        public static int V21IndexOf(string id) => System.Array.IndexOf(V21Ids, id);

        /// <summary>What a save stores for a venue that no longer exists:
        /// the "none" every stored venue already understands.</summary>
        public const int RetiredIndex = -1;

        /// <summary>
        /// A venue index in the V21 layout, on TODAY's list: the same id found
        /// again, or <see cref="RetiredIndex"/> when that venue was removed
        /// (v22: the fictional circuits). A negative index stays "none"; one
        /// past the old list's end reads its last entry, as At() would have.
        /// </summary>
        public static int RemapV21Index(int v21Index)
        {
            if (v21Index < 0) return RetiredIndex;
            string id = V21Ids[Mathf.Min(v21Index, V21Ids.Length - 1)];
            return TryIndexOf(id, out int now) ? now : RetiredIndex;
        }

        /// <summary>
        /// A venue index from a v22..v29 save on TODAY's list, by id. Those
        /// saves hold indices into the list as it stood after the fictional
        /// venues came out (v22) and before Lake Lure was appended (v30): the
        /// V21 list without the retired ids, in order. Appending moved every
        /// twin by one and every sprint section and deck run by two (Lake
        /// Lure II, then its four sections went on the end of the sprints).
        /// </summary>
        public static int RemapV29Index(int v29Index)
        {
            if (v29Index < 0) return RetiredIndex;
            if (v29Ids == null)
            {
                var ids = new List<string>();
                foreach (var id in V21Ids) if (!IsRetired(id)) ids.Add(id);
                v29Ids = ids.ToArray();
            }
            string at = v29Ids[Mathf.Min(v29Index, v29Ids.Length - 1)];
            return TryIndexOf(at, out int now) ? now : RetiredIndex;
        }
        static string[] v29Ids;

        /// <summary>The venues REMOVED at v22 and the names a career knew
        /// them by, for the diary line that says what came off the calendar.
        /// Kept only for that line: nothing can be raced on them.</summary>
        static readonly Dictionary<string, string> RetiredNames = new Dictionary<string, string>
        {
            ["CityCircuit"] = "SUNSET CITY GP", ["CityCircuitRev"] = "SUNSET CITY GP II",
            ["HarborPoint"] = "HARBOR POINT", ["HarborPointRev"] = "HARBOR POINT II",
            ["RidgePass"] = "RIDGE PASS", ["RidgePassRev"] = "RIDGE PASS II",
            ["AirfieldSprint"] = "AIRFIELD SPRINT", ["AirfieldSprintRev"] = "AIRFIELD SPRINT II",
            ["DragQuarter"] = "DRAG STRIP — 1/4 MILE", ["DragEighth"] = "DRAG STRIP — 1/8 MILE",
        };

        /// <summary>Was this id removed from the game (v22)?</summary>
        public static bool IsRetired(string id) => id != null && RetiredNames.ContainsKey(id);

        /// <summary>The name of the venue at a v21 index, for a diary line:
        /// the retired venue's old name, today's name for one that stands,
        /// or "a closed circuit" when the index names nothing.</summary>
        public static string V21NameAt(int v21Index)
        {
            string id = V21IdAt(v21Index);
            if (id == null) return "a closed circuit";
            if (RetiredNames.TryGetValue(id, out var n)) return n;
            return TryIndexOf(id, out int now) ? All[now].name : "a closed circuit";
        }

        // ------------------------------------------------------------------
        //  Scenes, BY PATH
        // ------------------------------------------------------------------
        //
        // Every scene index below used to be a FORMULA on its position in the
        // build list (1 + authored index; SceneCount + 1 for the garage...).
        // That held while every build shipped every scene. The editions do
        // not (see Edition): MAIN leaves Charlotte's four scenes out and CITY
        // leaves out everything but them, so a position is no longer a
        // property of a scene — and LoadScene on a wrong index is a black
        // screen with no error. So each scene is found by its PATH in the
        // build that is running, and a scene this build does not carry
        // answers -1, which every loader treats as "not in this build".
        // Scene 0 is still LifeHome in every edition: it is the boot scene.

        /// <summary>Where every scene lives.</summary>
        public const string SceneDir = "Assets/PSXRacing/Scenes/";

        /// <summary>The asset path of a scene, from its file name.</summary>
        public static string ScenePathOf(string sceneName) => SceneDir + sceneName + ".unity";

        /// <summary>
        /// The build index of a scene in THIS build, or -1 when this build
        /// does not carry it. In a player that is the player's own list
        /// (SceneUtility); in the editor it is the enabled entries of
        /// EditorBuildSettings, which is exactly the list LoadScene(int) reads
        /// in play mode — walked by hand so an editor tool indexing
        /// <c>EditorBuildSettings.scenes</c> and a play test loading by number
        /// agree by construction.
        /// </summary>
        public static int BuildIndexOfScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return -1;
            string path = ScenePathOf(sceneName);
#if UNITY_EDITOR
            if (EditorSceneListOverride != null)
                return System.Array.IndexOf(EditorSceneListOverride, path);
            int idx = 0;
            foreach (var s in UnityEditor.EditorBuildSettings.scenes)
            {
                if (s == null || !s.enabled) continue;
                if (s.path == path) return idx;
                idx++;
            }
            return -1;
#else
            return UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath(path);
#endif
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor tooling only: resolve every scene against THIS list (one
        /// edition's player list, PSXRacingBuilder.SceneOrder(edition))
        /// instead of EditorBuildSettings, which is always ALL. The self-test
        /// walks <see cref="DoorAudit"/> through each edition's list this way
        /// - the nearest the editor can get to a player's own list. The
        /// player's branch above (SceneUtility) is proved in the player itself:
        /// DoorAudit runs at boot there, and tools\door-tour.mjs loads the
        /// doors. null = EditorBuildSettings. Never left set: the caller
        /// restores it in a finally.
        /// </summary>
        public static string[] EditorSceneListOverride;
#endif

        /// <summary>How many scenes THIS build carries (the player's list; in
        /// the editor, <see cref="EditorSceneListOverride"/> when set).</summary>
        public static int ScenesInBuild
        {
            get
            {
#if UNITY_EDITOR
                if (EditorSceneListOverride != null) return EditorSceneListOverride.Length;
#endif
                return UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings;
            }
        }

        /// <summary>The asset path of build index <paramref name="buildIndex"/>
        /// in THIS build, or "" past the end. The reverse of
        /// <see cref="BuildIndexOfScene"/>, asked of the same list.</summary>
        public static string ScenePathAt(int buildIndex)
        {
            if (buildIndex < 0 || buildIndex >= ScenesInBuild) return "";
#if UNITY_EDITOR
            if (EditorSceneListOverride != null) return EditorSceneListOverride[buildIndex] ?? "";
#endif
            return UnityEngine.SceneManagement.SceneUtility.GetScenePathByBuildIndex(buildIndex) ?? "";
        }

        /// <summary>Can this build index be loaded here? False for -1 and for
        /// anything past the end — both of which LoadScene turns into a black
        /// screen with no error.</summary>
        public static bool SceneShipped(int buildIndex) =>
            buildIndex > 0 && buildIndex < ScenesInBuild;

        /// <summary>
        /// Load a scene by build index if this build has it, and say so if it
        /// does not. THE ONE GUARDED LOADER for anything that reaches a scene
        /// through this catalog: a false return means nothing happened and the
        /// caller must tell the player (the front end toasts).
        /// </summary>
        public static bool TryLoadScene(int buildIndex, string what = null)
        {
            if (!SceneShipped(buildIndex))
            {
                Debug.LogWarning("[TrackCatalog] " + (what ?? "scene") + " is not in this build (" +
                                 Edition.Name(Edition.Current) + ", index " + buildIndex + ")");
                return false;
            }
            SceneGate.Load(buildIndex);   // (loadheights 12-24) a Charlotte scene behind its loading screen; any other at once, as before
            return true;
        }

        /// <summary>The id of the venue whose SCENE a track races in: its own
        /// for a forward venue, its twin's for a reverse, the loop's for a
        /// sprint cut from one. Resolved by id, so the lists cannot drift.</summary>
        public static string SceneIdOf(int trackIndex)
        {
            var def = At(trackIndex);
            // a Charlotte track and its twin race in their host's scene (CityTracks)
            if (!string.IsNullOrEmpty(def.hostScene)) return def.hostScene;
            if (def.Reversed) return def.reverseOf;
            if (def.IsSprintVariant) return def.sprintOf;
            if (def.IsDeckRun) return DeckScene;
            return def.id;
        }

        /// <summary>Build index of a track's scene in this build, or -1 when
        /// this build does not carry it (the other edition's venue). Scene 0 is
        /// LifeHome, so a shipped track is always 1 or more.</summary>
        public static int SceneIndex(int trackIndex) => BuildIndexOfScene(SceneIdOf(trackIndex));

        /// <summary>
        /// Build index of the walk-in garage, or -1 in a build without it
        /// (CITY has no career and so no garage).
        ///
        /// It was a formula — LAST, after every circuit — for as long as a
        /// scene was addressed by its position; it is found by path now, like
        /// every scene here, and the order of the list no longer matters to
        /// anything but LifeHome being 0.
        /// </summary>
        public static int GarageSceneIndex => BuildIndexOfScene("Garage");

        /// <summary>The pizza shop the delivery shift starts in (MAIN).</summary>
        public static int PizzeriaSceneIndex => BuildIndexOfScene("Pizzeria");

        /// <summary>
        /// The drivable town: your street, the forecourt, the shop, the
        /// dealership lot and the salvage yard, all in one small map with the
        /// home lot at the south end of it.
        ///
        /// NOT a TrackDef, deliberately. Entering it in <see cref="All"/> would
        /// buy the free-roam behaviours (skipped by the race picker, skipped by
        /// delivery routing) at the cost of every circuit assertion having to
        /// be short-circuited for it — and of <see cref="Thumbnail"/>, which
        /// loads "charlotte_thumb" by name and would draw Charlotte's street
        /// map in the town's venue block. A scene on the end of the list needs
        /// none of that, and the town is never a race venue.
        /// </summary>
        public static int TownSceneIndex => BuildIndexOfScene("Town");

        /// <summary>The seller's driveway: a stranger's house with a car for
        /// sale on it. One baked scene, dressed at runtime per listing — see
        /// SellerLotWorld.</summary>
        public static int SellerLotSceneIndex => BuildIndexOfScene("SellerLot");

        /// <summary>
        /// YOUR STREET: the player's house, its garage and its neighbours.
        ///
        /// Its own map since the owner asked for it — "the player's
        /// house/neighborhood should be its own map. Driving to the end of road
        /// gives option to go into town or go race." The house used to be a
        /// corner of the town, which meant the game had one house you walked
        /// around in the front end and a different one you drove past.
        ///
        /// Found by path like every scene now (see <see cref="BuildIndexOfScene"/>);
        /// -1 in a build without it.
        /// </summary>
        public static int NeighborhoodSceneIndex => BuildIndexOfScene("Neighborhood");

        // ------------------------------------------------------------------
        //  Stage bake loading
        // ------------------------------------------------------------------
        [System.Serializable]
        class StageJson
        {
            public string name = "", attribution = "";
            public float spacing = 4f, startLineM, finishM, baseM;
            /// <summary>World Y of the sea surface, on a stage that has one.
            /// Zero means "no water on this stage" — which is what every
            /// inland bake leaves it as, and what the mountain is.</summary>
            public float waterY;
            /// <summary>The bake is a RING (tools/clt/fetch_clt.mjs writes it
            /// for the 277 belt). Confirms the catalog's TrackDef.loop; a
            /// bake that says loop under a row that does not is caught by
            /// EnsureStage rather than by a finish line nobody crosses.</summary>
            public bool loop;
            /// <summary>The road width the bake was cut for, or 0 when the
            /// bake predates the field. The self-test holds the catalog to it.</summary>
            public float roadWidthM;
            /// <summary>Registration into charlotte_city.json's frame: where
            /// this stage's origin sits in city metres. False/zero on every
            /// bake outside Charlotte.</summary>
            public bool inCity;
            public float cityX0, cityZ0;
            public float[] xyz;       // interleaved x,y,z per waypoint
            public float[] bridges;   // interleaved fromM,toM per span
            public float[] tunnels;   // interleaved fromM,toM per bore
            public float[] crossings; // interleaved upperM,lowerM per self-crossing
        }

        static Vector2[] Pairs(float[] flat)
        {
            if (flat == null || flat.Length < 2) return null;
            var out2 = new Vector2[flat.Length / 2];
            for (int i = 0; i < out2.Length; i++) out2[i] = new Vector2(flat[i * 2], flat[i * 2 + 1]);
            return out2;
        }

        /// <summary>Is a point <paramref name="metres"/> along the lap inside
        /// a tunnel? Loop-aware the way BridgeBlend is: a bore may wrap past
        /// the start line in the bake's table.</summary>
        public static bool InTunnel(TrackDef def, float metres)
        {
            if (def == null || def.tunnels == null) return false;
            float lap = Mathf.Max(def.LengthM, 1f);
            foreach (var span in def.tunnels)
            {
                float from, len;
                if (def.stage && !def.loop) { len = span.y - span.x; from = metres - span.x; }
                else { from = Mathf.Repeat(metres - span.x, lap); len = Mathf.Repeat(span.y - span.x, lap); }
                if (from >= 0f && from <= len) return true;
            }
            return false;
        }

        /// <summary>
        /// Pull a stage's baked centreline out of Resources, once. The bake is
        /// already an arc-length resample at <see cref="Spacing"/> of a spline
        /// through the real road's map geometry, with elevation sampled from
        /// the real terrain — so unlike a circuit there is no spline maths
        /// here, just the list.
        /// </summary>
        public static void EnsureStage(TrackDef def)
        {
            if (!def.stage || def.stagePts != null) return;
            // THE OTHER EDITION'S VENUE HAS NO BAKE HERE, by design: CITY does
            // not ship the mountain stages' JSON. That is not a fault to log,
            // and nothing is CACHED either — the editor simulates an edition
            // and then goes back to ALL in the same session, and a token road
            // cached here would outlive the simulation. Every metric of an
            // unshipped stage reads zero (see LengthM, Sample), and no picker
            // offers it.
            if (!Edition.Ships(def)) return;
            var ta = Resources.Load<TextAsset>(def.stageData);
            if (ta == null)
            {
                // Fail LOUD but not fatal: a missing bake becomes a token
                // straight road, which no audit will mistake for the parkway.
                Debug.LogError("Stage bake missing from Resources: " + def.stageData);
                def.stagePts = new[] { Vector3.zero, new Vector3(Spacing, 0f, 0f) };
                def.dragMeters = Spacing;
                return;
            }
            var j = JsonUtility.FromJson<StageJson>(ta.text);
            int n = j.xyz.Length / 3;
            var pts = new Vector3[n];
            for (int i = 0; i < n; i++)
                pts[i] = new Vector3(j.xyz[i * 3], j.xyz[i * 3 + 1], j.xyz[i * 3 + 2]);
            def.stagePts = pts;
            def.stageStartLineM = j.startLineM;
            def.stageAttribution = j.attribution ?? "";
            def.stageWaterY = j.waterY;
            // The bake's word on the shape wins over silence, never over the
            // catalog: a ring that the row calls point-to-point would race to
            // a finish at metre zero, so say so loudly and run it as the lap
            // it is.
            if (j.loop && !def.loop)
            {
                Debug.LogError("Stage bake " + def.stageData + " is a loop but TrackDef." + def.id +
                               " is not — set loop = true in the catalog");
                def.loop = true;
            }
            def.stageRoadWidthM = j.roadWidthM;
            def.stageInCity = j.inCity;
            def.stageCityOrigin = new Vector2(j.cityX0, j.cityZ0);
            // finishM is measured from waypoint 0, and so is dragMeters — the
            // lead-in is inside both, which is what FinishIndex assumes.
            def.dragMeters = j.finishM;
            if (j.bridges != null && j.bridges.Length >= 2)
            {
                var spans = new Vector2[j.bridges.Length / 2];
                for (int i = 0; i < spans.Length; i++)
                    spans[i] = new Vector2(j.bridges[i * 2], j.bridges[i * 2 + 1]);
                def.bridges = spans;
            }
            def.tunnels = Pairs(j.tunnels);
            def.crossings = Pairs(j.crossings);
        }

        [System.Serializable]
        class RoutesJson
        {
            public string attribution = "";
            public RouteJson[] routes;
        }
        [System.Serializable]
        class RouteJson
        {
            public string id = "", name = "";
            public int loop, oneway;
            public float roadWidth, speed, lengthM, startM, finishM;
            public float[] pts;   // interleaved x,z every ~20 m along the route
        }
        static RoutesJson routesJson;

        /// <summary>
        /// Pull a city route's menu-side facts out of Resources, once: length,
        /// start line, finish and a polyline for the map. The small JSON the
        /// exporter writes beside the graph — the front end must never have
        /// to parse the 2.5 MB city blob to quote a race distance.
        /// </summary>
        public static void EnsureRoute(TrackDef def)
        {
            if (!def.IsCityRace || def.routeLoaded) return;
            // MAIN does not ship charlotte_routes.json (see Edition). A city
            // race there is a venue nothing offers: no error, nothing cached
            // (the editor simulates editions and comes back), every metric 0.
            if (!Edition.Ships(def)) return;
            def.routeLoaded = true;
            if (def.IsDeckRun) { DeckRouteFacts(def); return; }
            if (def.strip) { DragVisit.RouteFacts(def); return; }
            if (routesJson == null)
            {
                var ta = Resources.Load<TextAsset>("charlotte_routes");
                if (ta == null)
                {
                    Debug.LogError("charlotte_routes.json missing from Resources - run tools/city/export_osm.mjs");
                    routesJson = new RoutesJson { routes = new RouteJson[0] };
                }
                else routesJson = JsonUtility.FromJson<RoutesJson>(ta.text);
            }
            RouteJson r = null;
            foreach (var cand in routesJson.routes) if (cand.id == def.cityRoute) { r = cand; break; }
            string attribution = routesJson.attribution ?? "";
            // the races added after the export's own (CityTracks): the same facts, from their own file
            if (r == null && CityTracks.TryMenu(def.cityRoute, out var extra, out string extraAttribution))
            {
                r = new RouteJson { id = extra.id, name = extra.name, loop = extra.loop, oneway = extra.oneway,
                                    roadWidth = extra.roadWidth, speed = extra.speed, lengthM = extra.lengthM,
                                    startM = extra.startM, finishM = extra.finishM, pts = extra.pts };
                attribution = extraAttribution;
            }
            // a reverse twin on its own road: the checkpoint file's "rev" chain carries it
            var rev = r == null && def.ownRoad ? CheckpointFile.RevRoad(def.cityRoute) : null;
            if (rev != null)
                r = new RouteJson { id = def.cityRoute, name = def.name, loop = rev.loop, roadWidth = def.roadWidth, speed = def.speedLimitKmh,
                                    lengthM = rev.lengthM, startM = rev.startM, finishM = rev.finishM, pts = rev.pts };
            if (r == null)
            {
                Debug.LogError("City route missing from charlotte_routes.json: " + def.cityRoute);
                def.routeLengthM = Spacing; def.routeStartM = 0f; def.routeFinishM = Spacing;
                def.routePts = new[] { Vector3.zero, new Vector3(Spacing, 0f, 0f) };
                return;
            }
            def.routeLengthM = r.lengthM;
            def.routeStartM = r.startM;
            def.routeFinishM = r.finishM;
            // The reversed-finish remap reads the start line off this field
            // for stages; a city route with ends is the same shape.
            def.stageStartLineM = r.startM;
            def.stageAttribution = attribution;
            if (r.loop != 0 && !def.loop)
            {
                Debug.LogError("City route " + r.id + " is a loop but TrackDef." + def.id + " is not");
                def.loop = true;
            }

            // Resample the coarse polyline at Spacing so every index-based
            // consumer (the map's finish marker, the reversed start) can treat
            // it exactly like a stage's waypoint list. A loop starts at the
            // line, like the race scene's own path.
            int n = r.pts.Length / 2;
            var raw = new List<Vector2>(n + 1);
            for (int i = 0; i < n; i++) raw.Add(new Vector2(r.pts[i * 2], r.pts[i * 2 + 1]));
            if (r.loop != 0 && raw.Count > 1) raw.Add(raw[0]);
            var arcs = new List<float>(raw.Count) { 0f };
            for (int i = 1; i < raw.Count; i++) arcs.Add(arcs[i - 1] + Vector2.Distance(raw[i - 1], raw[i]));
            float total = arcs[arcs.Count - 1];
            int count = r.loop != 0 ? Mathf.Max(2, Mathf.RoundToInt(total / Spacing))
                                    : Mathf.Max(2, Mathf.FloorToInt(total / Spacing) + 1);
            float step = r.loop != 0 ? total / count : Spacing;   // a whole number of stations round a loop
            var pts = new Vector3[count];
            int seg = 0;
            for (int i = 0; i < count; i++)
            {
                float s = r.loop != 0 ? Mathf.Repeat(r.startM + i * step, total) : Mathf.Min(i * Spacing, total);
                if (s < arcs[seg]) seg = 0;
                while (seg < arcs.Count - 2 && arcs[seg + 1] < s) seg++;
                float segL = arcs[seg + 1] - arcs[seg];
                float t = segL > 1e-5f ? Mathf.Clamp01((s - arcs[seg]) / segL) : 0f;
                var p = Vector2.LerpUnclamped(raw[seg], raw[seg + 1], t);
                pts[i] = new Vector3(p.x, 0f, p.y);
            }
            def.routePts = pts;
        }

        /// <summary>A deck run's menu facts: the measured length, and the
        /// deck's footprint as the map's outline (a helix drawn flat is its
        /// own rectangle). The race scene builds the real path.</summary>
        static void DeckRouteFacts(TrackDef def)
        {
            def.routeLengthM = def.deckRunM; def.routeStartM = 0f; def.routeFinishM = def.deckRunM;
            def.stageAttribution = "Map (c) OpenStreetMap contributors.";
            PSXRacing.City.CityDecks.Deck d = null;
            foreach (var c in PSXRacing.City.CityDecks.All) if (c.way == def.deckWay) d = c;
            if (d == null) { def.routePts = new[] { Vector3.zero, new Vector3(Spacing, 0f, 0f) }; return; }
            Vector2 u = d.u, v = new Vector2(-d.u.y, d.u.x);
            var corners = new[] { d.c - u * d.hu - v * d.hv, d.c + u * d.hu - v * d.hv, d.c + u * d.hu + v * d.hv, d.c - u * d.hu + v * d.hv };
            var pts = new List<Vector3>();
            for (int k = 0; k < 4; k++)
            {
                Vector2 a = corners[k], b = corners[(k + 1) % 4];
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / Spacing));
                for (int i = 0; i < n; i++) { var p = Vector2.Lerp(a, b, i / (float)n); pts.Add(new Vector3(p.x, 0f, p.y)); }
            }
            pts.Add(pts[0]);
            def.routePts = pts.ToArray();
        }

        /// <summary>
        /// Dense Catmull-Rom through the control points, then an arc-length
        /// resample at <paramref name="spacing"/> metres. This IS the track: the
        /// road ribbon, the walls, the AI racing line and the length the menu
        /// quotes are all derived from this one list.
        /// </summary>
        public static List<Vector3> Sample(TrackDef def, float spacing)
        {
            // A city has no centreline. Nothing should ask for one; a caller
            // that does gets a token stub rather than a NullReference deep in
            // spline maths it has no business reaching.
            if (def.IsRoam)
                return new List<Vector3> { Vector3.zero, new Vector3(spacing, 0f, 0f) };
            // A city race's line is the route polyline the menu carries,
            // already at Spacing (EnsureRoute resamples it). Heights are zero
            // here: the map only needs the plan, and the race scene builds its
            // real path from the graph (CityMode.BuildPath).
            if (def.IsCityRace)
            {
                EnsureRoute(def);
                // Not in this edition: a token, as for the open city.
                if (def.routePts == null)
                    return new List<Vector3> { Vector3.zero, new Vector3(spacing, 0f, 0f) };
                return new List<Vector3>(def.routePts);
            }

            // A stage is pre-sampled at Spacing by its bake. Callers get a
            // copy — waypoint lists get handed around and this one is shared.
            if (def.stage)
            {
                EnsureStage(def);
                if (def.stagePts == null)   // the other edition's stage: no bake here
                    return new List<Vector3> { Vector3.zero, new Vector3(spacing, 0f, 0f) };
                if (Mathf.Abs(spacing - Spacing) < 0.01f)
                    return new List<Vector3>(def.stagePts);
                // Nothing asks for a different spacing today; if something
                // does, resample linearly rather than lie about the pitch.
                var resampled = new List<Vector3>();
                float run = 0f;
                resampled.Add(def.stagePts[0]);
                for (int i = 1; i < def.stagePts.Length; i++)
                {
                    float d = Vector3.Distance(def.stagePts[i - 1], def.stagePts[i]);
                    run += d;
                    while (run >= spacing)
                    {
                        float over = run - spacing;
                        resampled.Add(Vector3.Lerp(def.stagePts[i], def.stagePts[i - 1],
                            over / Mathf.Max(d, 0.0001f)));
                        run = over;
                    }
                }
                return resampled;
            }

            // A strip is not a spline. Waypoint 0 IS the start line — the cars
            // stage on it rather than rolling up to it — and the list runs
            // forward to the traps and on through the shutdown area.
            if (def.drag)
            {
                var strip = new List<Vector3>();
                float total = def.dragMeters + def.dragShutdown;
                for (float d = 0f; d <= total + 0.001f; d += spacing)
                    strip.Add(new Vector3(d, 0f, 0f));
                return strip;
            }

            var cps = def.controlPoints;
            int cpCount = cps.Length;
            // The height spline is optional and is checked for LENGTH, not just
            // for null: a heights array that has drifted out of step with the
            // control points would otherwise put a crest on the wrong corner,
            // and every symptom of that is "the track feels wrong" rather than
            // an error.
            var hs = def.controlHeights != null && def.controlHeights.Length == cpCount
                ? def.controlHeights : null;
            var dense = new List<Vector3>(cpCount * 40);
            for (int i = 0; i < cpCount; i++)
            {
                Vector2 p0 = cps[(i - 1 + cpCount) % cpCount];
                Vector2 p1 = cps[i];
                Vector2 p2 = cps[(i + 1) % cpCount];
                Vector2 p3 = cps[(i + 2) % cpCount];
                float h0 = 0f, h1 = 0f, h2 = 0f, h3 = 0f;
                if (hs != null)
                {
                    h0 = hs[(i - 1 + cpCount) % cpCount]; h1 = hs[i];
                    h2 = hs[(i + 1) % cpCount]; h3 = hs[(i + 2) % cpCount];
                }
                for (int s = 0; s < 40; s++)
                {
                    float t = s / 40f;
                    Vector2 pt = 0.5f * ((2f * p1) + (-p0 + p2) * t
                        + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
                        + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);
                    float y = hs == null ? 0f
                        : 0.5f * ((2f * h1) + (-h0 + h2) * t
                            + (2f * h0 - 5f * h1 + 4f * h2 - h3) * t * t
                            + (-h0 + 3f * h1 - 3f * h2 + h3) * t * t * t);
                    dense.Add(new Vector3(pt.x, y, pt.y));
                }
            }

            var pts = new List<Vector3>();
            float acc = 0f;
            pts.Add(dense[0]);
            for (int i = 1; i <= dense.Count; i++)
            {
                Vector3 prev = dense[i - 1];
                Vector3 cur = dense[i % dense.Count];
                float d = Vector3.Distance(prev, cur);
                acc += d;
                while (acc >= spacing)
                {
                    float overshoot = acc - spacing;
                    pts.Add(Vector3.Lerp(cur, prev, overshoot / Mathf.Max(d, 0.0001f)));
                    acc = overshoot;
                }
            }
            // Drop the last point if it landed on top of the first
            if (Vector3.Distance(pts[pts.Count - 1], pts[0]) < spacing * 0.5f)
                pts.RemoveAt(pts.Count - 1);
            return pts;
        }

        /// <summary>
        /// How much of a bridge there is at <paramref name="metres"/> along the
        /// lap: 0 on solid ground, 1 out over the middle of a span, and a
        /// cosine ramp in between.
        ///
        /// The ramp is the whole reason this is a fraction rather than a bool.
        /// A hard edge would drop the ground <see cref="TrackDef.bridgeDepth"/>
        /// metres between two adjacent waypoints — a cliff face across the road
        /// at the abutment, which is where the deck is supposed to meet solid
        /// ground. Ramping over <see cref="BridgeRampM"/> gives the gorge sloped
        /// ends and the deck something to land on.
        /// </summary>
        public const float BridgeRampM = 26f;

        public static float BridgeBlend(TrackDef def, float metres)
        {
            if (def == null || def.bridges == null || def.bridges.Length == 0) return 0f;
            float lap = Mathf.Max(def.LengthM, 1f);
            float best = 0f;
            foreach (var span in def.bridges)
            {
                float from, len;
                if (def.stage && !def.loop)
                {
                    // A stage has ENDS — a span near the finish must not bleed
                    // through the modulo onto the start of the run. (A LOOP
                    // stage takes the lap branch below: its bake writes a
                    // span that crosses the start line past the lap length,
                    // exactly as a circuit's table would.)
                    len = span.y - span.x;
                    from = metres - span.x;
                    if (from < 0f || from > len) continue;
                }
                else
                {
                    // Measured on the LAP, so a span may legitimately wrap past
                    // the start line. Both the distance forward from the start
                    // of the span and back from its end are taken modulo the lap.
                    from = Mathf.Repeat(metres - span.x, lap);
                    len = Mathf.Repeat(span.y - span.x, lap);
                    if (from > len) continue;                // outside this span
                }
                float into = Mathf.Min(from, len - from);    // metres from the nearer end
                float t = Mathf.Clamp01(into / BridgeRampM);
                // Cosine rather than linear: a linear ramp leaves a crease in
                // the ground at both ends of it, which on a hillside reads as a
                // modelling seam rather than as a valley.
                best = Mathf.Max(best, 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI));
            }
            return best;
        }

        /// <summary>Centre of a circuit's bounding box, which is where the
        /// ground plane and the sky have to be pinned.</summary>
        public static Bounds BoundsOf(TrackDef def)
        {
            var pts = Sample(def, Spacing);
            var b = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            return b;
        }

        // ------------------------------------------------------------------
        //  Picker map
        // ------------------------------------------------------------------
        static readonly Dictionary<string, Texture2D> thumbs = new Dictionary<string, Texture2D>();

        /// <summary>
        /// How a map of a venue maps the WORLD onto its own pixels: one
        /// scale for both axes and an offset per axis, texture origin at the
        /// bottom-left with +Z north up the page. The picker draws the road
        /// with it and the race HUD puts the cars on the same picture with
        /// it — two drawings of one place have to share one projection or
        /// the dot drives beside the line.
        /// </summary>
        public struct MapFrame
        {
            public float scale, ox, oz;
            public int size;
            public float X(float worldX) => worldX * scale + ox;
            public float Y(float worldZ) => worldZ * scale + oz;
        }

        static readonly Dictionary<string, MapFrame> mapFrames = new Dictionary<string, MapFrame>();

        /// <summary>The projection a <paramref name="size"/>-pixel map of
        /// this venue uses. False for the city, which has no centreline to
        /// frame.</summary>
        public static bool MapFrameFor(TrackDef def, int size, out MapFrame f)
        {
            f = default;
            if (def == null || def.IsRoam) return false;
            // The other edition's venue has no data to frame, and a frame
            // cached from a token road would outlive an editor simulation.
            if (!Edition.Ships(def)) return false;
            string key = def.id + "|" + size;
            if (mapFrames.TryGetValue(key, out f)) return true;

            var pts = Sample(def, Spacing);
            var b = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            // ONE scale for both axes: a 660 m long circuit should read as long,
            // not be stretched to fill the same square as a compact one.
            float span = Mathf.Max(b.size.x, b.size.z);
            f.size = size;
            f.scale = (size - 12) / Mathf.Max(span, 1f);
            f.ox = size * 0.5f - b.center.x * f.scale;
            f.oz = size * 0.5f - b.center.z * f.scale;
            mapFrames[key] = f;
            return true;
        }

        /// <summary>
        /// A map of the circuit, drawn from the same centreline the road mesh is
        /// built from. Generated rather than authored: four hand-drawn PNGs
        /// would be four things to redraw the moment a corner moves, and the
        /// shape is already in the data.
        ///
        /// Cached per track — a menu rebuild happens on every button press, and
        /// rasterising four circuits per press is not free.
        /// </summary>
        /// <param name="hud">The race HUD's colours: a white road with a dark
        /// halo, readable over any world, instead of the picker's amber.</param>
        public static Texture2D Thumbnail(TrackDef def, int size = 128, bool hud = false)
        {
            // Keyed by size and style: the picker asks for 128, the HUD for
            // whatever a third of the framebuffer is, and the self-test for
            // 96 — one cache slot per id handed the second caller the first
            // caller's picture at the wrong size.
            // The other edition's venue: no map, nothing drawn, nothing cached.
            // MAIN ships no charlotte_thumb and CITY no stage bakes, and a
            // picture of a token road cached here would outlive an editor
            // simulation of the edition.
            if (def == null || !Edition.Ships(def)) return null;
            string cacheKey = def.id + "|" + size + (hud ? "|hud" : "");
            if (thumbs.TryGetValue(cacheKey, out var hit) && hit != null) return hit;

            if (def.IsRoam)
            {
                // Baked at scene-build time from the real road graph — parsing
                // 1.5 MB of city JSON to draw a menu chip would be the wrong
                // trade. Missing asset just means no map on the button.
                var baked = Resources.Load<Texture2D>("charlotte_thumb");
                if (baked != null) thumbs[cacheKey] = baked;
                return baked;
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var px = new Color32[size * size];
            var clear = new Color32(0, 0, 0, 0);
            for (int i = 0; i < px.Length; i++) px[i] = clear;

            var pts = Sample(def, Spacing);
            MapFrameFor(def, size, out var frame);
            float scale = frame.scale, ox = frame.ox, oz = frame.oz;

            var line = hud ? new Color32(255, 255, 255, 255) : new Color32(255, 204, 64, 255);
            var halo = hud ? new Color32(0, 0, 0, 170) : new Color32(92, 70, 30, 255);
            // A CITY RACE's HUD map draws the streets round the route first,
            // in dark grey, and the route over them in white with its halo
            // (the owner, 2026-10-04: "show the local streets in darker gray.
            // Race Track Map is in brighter white to stand out. This can help
            // with navigating interchanges and side streets"). Drawn once into
            // this texture, like the route: no per-frame cost.
            bool streets = hud && def.IsCityRace && !HudStreetsOff && DrawCityStreets(px, size, frame);
            // A route with ENDS must not close back onto itself: on a strip the
            // phantom closing segment hides inside the strip, on a 7 km stage
            // it is a chord drawn straight across the map.
            bool ends = def.drag || (def.stage && !def.loop) || (def.IsCityRace && !def.loop);
            int segs = ends ? pts.Count - 1 : pts.Count;
            for (int i = 0; i < segs; i++)
            {
                var a = pts[i];
                var c = pts[(i + 1) % pts.Count];
                // Waypoints are 4 m apart and the map is at most 128 px across,
                // so consecutive points land on the same pixel or its neighbour:
                // a dot per waypoint plus one at each midpoint draws a
                // continuous ribbon without needing a line rasteriser.
                Plot(px, size, a.x * scale + ox, a.z * scale + oz, line, halo, streets);
                Plot(px, size, (a.x + c.x) * 0.5f * scale + ox,
                               (a.z + c.z) * 0.5f * scale + oz, line, halo, streets);
            }
            // WHICH END IS THE START depends on which way round this venue is
            // driven, and the points below are always the FORWARD bake.
            //
            // Sample() hands back the twin's unreversed stage data — a reverse
            // venue has no bake of its own, it borrows its forward twin's —
            // and this method had no def.Reversed branch at all. So on every
            // "II" stage the picker drew the white start marker at the end the
            // race FINISHES and the red finish marker at the end it starts
            // from. This map is the only place in the game that tells a player
            // where a stage begins, and on a twin it was exactly inverted:
            // "when I select any II race, it starts me at the finish line."
            //
            // A LOOP is untouched. Waypoint 0 does not move when the list is
            // turned round — a start line is a band of paint and does not care
            // which way you cross it — so the single dot is right either way.
            var white = new Color32(255, 255, 255, 255);
            var red = new Color32(255, 90, 70, 255);
            bool flip = ends && def.TurnedRound && def.FinishIndex > 0 && def.FinishIndex < pts.Count;
            var startPt = flip ? pts[def.FinishIndex] : pts[0];
            // A sprint on a loop starts and finishes where it says, on the
            // loop's forward bake, and the map marks both.
            if (def.IsSprintVariant && pts.Count > 1)
            {
                startPt = pts[Mathf.Clamp(Mathf.RoundToInt(def.sprintStartM / Spacing), 0, pts.Count - 1)];
                var fin = pts[Mathf.Clamp(Mathf.RoundToInt(def.sprintFinishM / Spacing), 0, pts.Count - 1)];
                Plot(px, size, fin.x * scale + ox, fin.z * scale + oz, red, red);
            }
            Plot(px, size, startPt.x * scale + ox, startPt.z * scale + oz, white, white);
            // On a strip the interesting end is the OTHER one: a horizontal bar
            // with one dot on it says nothing about where the traps are. Same
            // for a stage's finish.
            if (ends && def.FinishIndex > 0 && def.FinishIndex < pts.Count)
            {
                // Reversed, the race ends on the forward START LINE — which is
                // a few hundred metres up the list from index 0, because index
                // 0 is the far end of the forward lead-in. FinishIndex has
                // already forced the bake to load, so stageStartLineM is warm.
                int finishIdx = flip
                    ? Mathf.Clamp(Mathf.RoundToInt(def.stageStartLineM / Spacing), 0, pts.Count - 1)
                    : def.FinishIndex;
                var f = pts[finishIdx];
                Plot(px, size, f.x * scale + ox, f.z * scale + oz, red, red);
            }

            tex.SetPixels32(px);
            tex.Apply();
            thumbs[cacheKey] = tex;
            return tex;
        }

        /// <param name="overStreets">The halo also covers the city streets
        /// under it (never the line itself), so the route keeps its dark edge
        /// where it runs along or across a grey street.</param>
        static void Plot(Color32[] px, int size, float fx, float fy, Color32 c, Color32 halo, bool overStreets = false)
        {
            int x = Mathf.RoundToInt(fx), y = Mathf.RoundToInt(fy);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int sx = x + dx, sy = y + dy;
                    if (sx < 0 || sy < 0 || sx >= size || sy >= size) continue;
                    int idx = sy * size + sx;
                    if (dx == 0 && dy == 0) px[idx] = c;
                    else if (px[idx].a == 0 || (overStreets && px[idx].a == 255 && !SameColour(px[idx], c))) px[idx] = halo;
                }
        }

        /// <summary>Tools only (RaceMapShots' BEFORE frame): the HUD map of
        /// a city race without its streets, as it was drawn before them.</summary>
        public static bool HudStreetsOff;

        /// <summary>Tools only: forget every cached map picture.</summary>
        public static void ForgetThumbnails() => thumbs.Clear();

        static bool SameColour(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        // The street greys of a city race's HUD map, darkest for the local
        // streets and lightest for the freeways and ramps (so an interchange
        // reads), all well under the route's white.
        static readonly Color32 StreetLocal = new Color32(62, 64, 70, 255);
        static readonly Color32 StreetMinor = new Color32(80, 82, 88, 255);
        static readonly Color32 StreetMajor = new Color32(98, 100, 106, 255);
        static readonly Color32 StreetFwy = new Color32(120, 122, 128, 255);

        /// <summary>The Charlotte street network inside a HUD map's square,
        /// in the map's own projection, least important first (a freeway over
        /// the service road beside it). False with no city map.</summary>
        static bool DrawCityStreets(Color32[] px, int size, MapFrame f)
        {
            var world = City.CityWorld.Active;
            var map = world != null && world.Map != null ? world.Map : City.CityMap.Get();
            if (map == null || f.scale <= 0f) return false;
            var lo = new Vector2(-f.ox / f.scale, -f.oz / f.scale);
            var hi = new Vector2((size - f.ox) / f.scale, (size - f.oz) / f.scale);
            var segs = new HashSet<int>();
            map.EdgeSegsInRect(lo, hi, segs);
            for (int pass = 0; pass < 4; pass++)
                foreach (int packed in segs)
                {
                    int ei = packed >> 12, si = packed & 0xFFF;
                    var e = map.edges[ei];
                    int rank = e.link || e.cls >= 5 ? 3 : e.cls >= 3 ? 2 : e.cls >= 1 ? 1 : 0;
                    if (rank != pass || si + 1 >= e.pts.Length) continue;
                    var col = rank == 3 ? StreetFwy : rank == 2 ? StreetMajor : rank == 1 ? StreetMinor : StreetLocal;
                    Vector2 a = e.pts[si], b = e.pts[si + 1];
                    RasterLine(px, size, a.x * f.scale + f.ox, a.y * f.scale + f.oz,
                               b.x * f.scale + f.ox, b.y * f.scale + f.oz, col, rank == 3 && !e.link);
                }
            return true;
        }

        /// <summary>A one-pixel line (two with <paramref name="wide"/>, the
        /// freeways), clipped to the texture.</summary>
        static void RasterLine(Color32[] px, int size, float x0, float y0, float x1, float y1, Color32 c, bool wide)
        {
            float dx = x1 - x0, dy = y1 - y0;
            int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));
            if (n > 4 * size) return;   // a segment far off the square
            bool steep = Mathf.Abs(dy) > Mathf.Abs(dx);
            for (int i = 0; i <= n; i++)
            {
                float t = n > 0 ? (float)i / n : 0f;
                int x = Mathf.RoundToInt(x0 + dx * t), y = Mathf.RoundToInt(y0 + dy * t);
                for (int k = 0; k <= (wide ? 1 : 0); k++)
                {
                    int sx = x + (steep ? k : 0), sy = y + (steep ? 0 : k);
                    if (sx < 0 || sy < 0 || sx >= size || sy >= size) continue;
                    px[sy * size + sx] = c;
                }
            }
        }
    }
}
