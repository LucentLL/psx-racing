using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.Town
{
    /// <summary>
    /// Puts the cars in the town: the dealership's stock on its bays, and the
    /// dead ones in the yard — and, since the delivery loop became a real
    /// journey, everything the town has to DO at runtime: spawn the player at
    /// the shop kerb mid-errand, put the order on the passenger seat, offer
    /// the walk-up doors, and keep the HUD's errand signpost fresh.
    ///
    /// Same split as every other place in this game that has cars standing in
    /// it — the LOT is baked, because it is the same lot for everybody, and
    /// what is parked on it comes out of the save. It matters more here than it
    /// looks: the cars on the dealership's bays ARE
    /// <see cref="LifeState.dealerLot"/>, so walking the lot and reading the
    /// page are two views of one list, and a car you bought this morning is
    /// gone from the forecourt this afternoon.
    ///
    /// The yard's wrecks are NOT save state and deliberately so. Nothing in
    /// the salvage model is a whole car — the yard sells PARTS
    /// (<see cref="Junkyard"/>, three shelves on three clocks) — so what is
    /// standing in the dirt is scenery, seeded off the day so it turns over
    /// with the shelves and never off Random, which would reshuffle every time
    /// the player drove past. What the scenery now agrees with is the STOCK:
    /// wheels on the shelves are wheels off these cars, so cars stand stripped
    /// on cinder blocks in proportion to what the yard is selling.
    /// </summary>
    public class TownWorld : MonoBehaviour
    {
        [Header("Wired by the scene builder")]
        public Transform[] dealerSpots = new Transform[0];
        public Transform[] yardSpots = new Transform[0];
        /// <summary>The player's car, for the mid-errand teleport and the cue
        /// arrow. CityMode holds it too, but Awake/Start order between the two
        /// is nobody's promise.</summary>
        public CarController player;
        /// <summary>Where the car stands when the player walks OUT of the shop
        /// carrying an order — the kerb by the pizzeria, facing the street.</summary>
        public Transform pizzaKerb;
        /// <summary>
        /// Everywhere a walker can be offered a shift at Tony's: the frontage
        /// the car parks at, the pack's actual doorway, and a step inside it.
        ///
        /// A LIST rather than one anchor, because one was demonstrably not
        /// enough. The old hook hung off the centre of the model's bounding
        /// box — 21 m of frontage, so eight metres from anything — and the
        /// shop's only door is round the east end while the apron is to the
        /// north. You could stop at the shop, get out, walk round it, walk in,
        /// and never be offered a thing: "I drove to work but was unable to
        /// find a pizza inside to deliver."
        /// </summary>
        public Transform[] pizzaHooks = new Transform[0];
        public Transform dealerDoor;
        public Transform yardGate;
        public Transform homeDoor;
        public Transform mechanicDoor;
        public Transform paintDoor;
        /// <summary>
        /// THE EASTSIDE LOT's meet stalls, one per seat of
        /// <see cref="CarMeets.Roster"/> — seat 0, the blacklist rival's, first.
        /// Fewer than the lot has painted: the rest stay empty so there is
        /// somewhere for the player to park. Empty on the neighbourhood's
        /// TownWorld, which has no lot.
        /// </summary>
        public Transform[] meetSpots = new Transform[0];
        /// <summary>The lot's entrance: where the signpost points, and a
        /// walk-up sign that says when the meets are.</summary>
        public Transform meetSign;
        /// <summary>PSX-lit grey for the cinder blocks under stripped wrecks —
        /// materials are bake-time things and this class runs at runtime.</summary>
        public Material blockMaterial;

        [Header("The home end (merged map): where a delivery can go")]
        /// <summary>
        /// THE NEIGHBOURS' FRONT DOORS, one per house at the town's home end
        /// (PSXRacingBuilder.TownHomeEnd), each facing the street. Empty on a
        /// town without the home end — and then a run goes to a race track
        /// from the edge of town, as it always did.
        /// </summary>
        public Transform[] dropDoors = new Transform[0];
        /// <summary>The marker over each of those houses, built switched off;
        /// the one the order is for is switched on.</summary>
        public GameObject[] dropMarkers = new GameObject[0];
        /// <summary>Each door's address.</summary>
        public string[] dropNames = new string[0];
        /// <summary>The map's roads as plan polylines (flattened: the points,
        /// and how many of them each run takes), for the HUD's map — the town
        /// has no street graph of its own (HudMinimap.SetLocalRoads).</summary>
        public Vector2[] roadPoints = new Vector2[0];
        public int[] roadRuns = new int[0];

        /// <summary>
        /// The errand signpost: one line the HUD draws in the slot Charlotte
        /// uses for its food cue. Null when there is no errand — which is most
        /// sessions — so the slot stays empty rather than chatty.
        /// </summary>
        public static string Cue { get; private set; }

        /// <summary>Where the HUD's map should mark a destination in town: the
        /// house the order on the seat is for. RaceHUD reads it where
        /// Charlotte's food cue would set one.</summary>
        public static bool MapTarget(out Vector2 at) { at = mapTarget; return mapTargetOn; }
        static Vector2 mapTarget;
        static bool mapTargetOn;

        /// <summary>A run from Tony's goes to one of these doors.</summary>
        bool LocalDropsHere => TownLayout.LocalDrops && dropDoors != null && dropDoors.Length > 0;

        LifeState S => LifeSimManager.State;

        bool built;
        float cueNext;
        /// <summary>A line that outranks the signpost for a few seconds: how
        /// the race went, said in the lot the player has just been put back
        /// down in. See <see cref="CarMeets.ResultLine"/>.</summary>
        string flash;
        float flashUntil;

        void Awake()
        {
            Cue = null;
            mapTargetOn = false;
            // The town's roads on the HUD's map; none on a town without them
            // (the map then stays off, as it always was here).
            HudMinimap.SetLocalRoads(roadPoints, roadRuns);
        }

        /// <summary>
        /// THE ARRIVAL COMES FIRST, and that ordering is the fix for "leave
        /// Pizzeria with pizza, warp back home in driveway."
        ///
        /// PreviewBuild fills the dealership and the yard out of the save —
        /// sixteen car shells, a runtime model load each. It used to run at the
        /// top of this method, ahead of the two things that decide WHERE THE
        /// PLAYER IS. Anything that threw in there (a model the library cannot
        /// resolve, an empty catalog on a cold boot) aborted Start before the
        /// car was moved and before the pizza was put on the seat — leaving the
        /// player on the scene's baked spawn, which is their own driveway,
        /// holding nothing. A crash in the scenery is not allowed to relocate
        /// the player.
        /// </summary>
        void Start()
        {
            // ---- where the car is ----
            // Two ways to arrive somewhere other than the baked spawn, and they
            // are mutually exclusive: walking out of the shop with an order,
            // and coming back out of a shop PAGE onto the forecourt you drove
            // onto. Both are one-shot flags cleared here whether or not they
            // fire, because a stale one would teleport the next session.
            if (PizzaRun.SpawnAtShop && player != null && pizzaKerb != null)
                player.ResetTo(pizzaKerb.position + Vector3.up * 0.3f, pizzaKerb.rotation);
            PizzaRun.SpawnAtShop = false;
            if (PizzaRun.GoingToWork && player != null) StartCoroutine(AtTheCounter());
            gameObject.AddComponent<ShopLamps>();   // (LAB "tonyslights": the shop's ceiling lights at dusk and at night)
            if (LocalDropsHere) gameObject.AddComponent<PageInCar>().car = player;   // (LAB "shoppc": the sheet printed at Tony's is with him)
            PizzaRun.GoingToWork = false;

            if (TownReturn.SpawnAtVenue && player != null)
            {
                TownReturn.Spot(out Vector3 back, out Quaternion facing);
                player.ResetTo(back + Vector3.up * 0.3f, facing);
            }
            TownReturn.SpawnAtVenue = false;

            // BACK FROM THE START LINE. A race called out at the car meet comes
            // back to the lot (the block above has just put the car on the
            // stall it was parked in), and what happened out there is the
            // first thing the player wants to read. One-shot, like every flag
            // in this method.
            if (!string.IsNullOrEmpty(CarMeets.ResultLine))
            {
                flash = CarMeets.ResultLine;
                flashUntil = Time.unscaledTime + 10f;
                Cue = flash;
            }
            CarMeets.ResultLine = null;

            // THROUGH THE LINE, ROLLING. A car that left the last zone by
            // driving through its edge arrives in this one the same way: put
            // two metres inside this zone's line, facing in, already doing the
            // limit — "warp going through the next area's border at speed
            // limit". The line itself stands down until the car has driven
            // clear of it, or it would ask where you were going on the first
            // frame. One-shot, like the two flags above, and for the same
            // reason.
            if (TownEdge.ArrivePending && player != null)
            {
                TownEdge gate = null;
                foreach (var e in FindObjectsByType<TownEdge>(FindObjectsSortMode.None))
                {
                    // The junction is the neighbourhood's only line; in town
                    // it is the end the road home leaves from.
                    if (e.mode == TownEdge.Mode.AskWhereTo || e.homeSide) { gate = e; break; }
                }
                if (gate != null)
                {
                    gate.ArrivalSpot(out Vector3 at, out Quaternion facing);
                    player.ResetTo(at + Vector3.up * 0.3f, facing);
                    if (player.Body != null)
                        player.Body.linearVelocity = facing * Vector3.forward *
                                                     (TownEdge.ArrivalKmh / 3.6f);
                    gate.BeginArrival();
                }
            }
            TownEdge.ArrivePending = false;

            // The order rides the seat for real. Same rig the race scenes
            // spawn, so the drive across town is played by the same rules that
            // grade the run — a box thrown into the footwell on Main Street
            // arrives thrown.
            if (PizzaRun.Carrying && player != null && PizzaRun.Toppings != null)
            {
                var cargo = PizzaCargo.Spawn(player, PizzaRun.Toppings, PizzaRun.Bottles);
                if (cargo != null) PizzaCam.Spawn(cargo);
            }

            // AN ORDER ROLLED FOR A RACE TRACK, ARRIVING IN A TOWN WITH HOUSES
            // TO TAKE IT TO — the walking shift's Pizzeria.unity, or a run
            // already aboard when this build went in. It goes to a door here
            // like any other: "delivering pizza is no longer a race track".
            if (PizzaRun.Carrying && !PizzaRun.LocalDrop && LocalDropsHere)
                MakeLocalDrop(PizzaRun.ParSeconds);

            BuildFootDoors();

            // ---- and only then the scenery ----
            PreviewBuild();
        }

        /// <summary>
        /// GO TO WORK (owner, 2026-12-25: "select their car from home, but start work at computer or answering phone"): the car
        /// stands at the curb, he is inside. The way of HomeArrival: after the scene's own start-up has placed the car.
        /// </summary>
        System.Collections.IEnumerator AtTheCounter()
        {
            yield return null;
            yield return new WaitForFixedUpdate();
            var mode = ForecourtMode.Instance;
            var spot = pizzaHooks != null && pizzaHooks.Length > 0 ? pizzaHooks[pizzaHooks.Length - 1] : null;
            if (mode == null || spot == null || ForecourtMode.OnFoot) yield break;
            Vector3 at = spot.position;
            if (Physics.Raycast(at, Vector3.down, out var floor, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at.y = floor.point.y + 0.05f;
            else at.y -= 1.15f;
            mode.BeginAfoot(at, Quaternion.LookRotation(-spot.forward, Vector3.up));
            PizzaRun.AtWork = true;
        }

        void OnDestroy()
        {
            PizzaRun.AtWork = false;
            PizzaRun.ShopComputer = false;
            Cue = null;
            mapTargetOn = false;
            HudMinimap.SetLocalRoads(null, null);
            PizzaRun.LeftTown();
        }

        void Update()
        {
            // Every frame, before the cue's timer: the drop's clock counts in
            // frames, and the car stopping at the house is a moment.
            if (PizzaRun.AtWork) { PizzaRun.AtWork = false; if (ShopScreen.On && LocalDropsHere) OpenOrderDesk(); }   // GO TO WORK: he starts at the computer
            TickHiddenDoors();   // round MENU-OPEN: before the drop, which lights the pins
            TickLocalDrop();

            if (Time.unscaledTime < cueNext) return;
            cueNext = Time.unscaledTime + 0.4f;
            Cue = BuildCue();

            // The shop door's offer depends on whether an order is in the car,
            // and that can change mid-session (handing one back at the
            // counter). A label written once at load would tell the player the
            // order is in the car while they stand there holding nothing.
            if (lastDoorCarrying != PizzaRun.Carrying || PizzaRun.ShopComputer != (ShopScreen.On && LocalDropsHere)) RefreshPizzaDoor();

            // THE BOXES LAND WHEN THE DRIVER DOES. The order is now taken
            // INSIDE the shop, on foot, so there is no scene load to spawn the
            // cargo on any more — and putting it on the passenger seat while
            // the player is still standing at the counter would be three boxes
            // arriving in an empty car. Gated on being back in the car rather
            // than on the collect, so the walk out is a walk out.
            if (PizzaRun.Carrying && !ForecourtMode.OnFoot && player != null &&
                PizzaRun.Toppings != null && PizzaCargo.Instance == null)
            {
                var cargo = PizzaCargo.Spawn(player, PizzaRun.Toppings, PizzaRun.Bottles);
                if (cargo != null) PizzaCam.Spawn(cargo);
            }

            // AND THE OTHER HALF: the boxes IN YOUR HANDS between the counter
            // and the car. "When I pick up a pizza for delivery, it doesn't show
            // me carrying the boxes" — it did not, because the seat rig only
            // exists once you are back in the car, and the walk out of the shop
            // had nothing in it at all. Same condition, opposite side.
            bool afoot = PizzaRun.Carrying && ForecourtMode.OnFoot && PizzaRun.Toppings != null;
            if (afoot && PizzaCarry.Instance == null)
                PizzaCarry.Spawn(PizzaRun.Toppings, PizzaRun.Bottles);
            else if (!afoot && PizzaCarry.Instance != null)
                PizzaCarry.Clear();
        }

        /// <summary>
        /// Where the errand wants you, as an eight-point arrow relative to the
        /// car's own heading — the same instrument as Charlotte's food cue,
        /// and for the same reason: a driver can act on "over your left
        /// shoulder" and cannot act on a compass.
        /// </summary>
        string BuildCue()
        {
            if (flash != null)
            {
                if (Time.unscaledTime < flashUntil) return flash;
                flash = null;
            }

            Transform anchor = null;
            string label = null;
            // What the cue says once the arrow stops being useful. Null means
            // keep the same words.
            string near = null;

            if (PizzaRun.Carrying)
            {
                // OUT OF TOWN, not back to the junction. The run starts where
                // the road runs out — see TownEdge — and the arrow points at
                // whichever end is nearer, because the shop is in the middle of
                // the street and both ends are out.
                // WHICH EDGE, because there are two kinds now. The town's ends
                // ARE the way out and launch the run on the spot; your own
                // street's end is a junction that asks, and the delivery is the
                // first row it offers. Telling a player on their own drive to
                // "drive out of town" is a direction to a town they are not in.
                var edge = NearestEdge();
                anchor = edge != null ? edge.transform : null;
                // THE LINE, by name: it is the thing now on screen — a curtain
                // across the road — and "the junction" named a volume that is
                // gone.
                string where = edge != null && edge.mode == TownEdge.Mode.AskWhereTo
                    ? " — DRIVE THROUGH THE LINE"
                    : " — DRIVE OUT OF TOWN";
                // A HOUSE IN TOWN: the arrow points at its door and the line
                // says its address. Within a few metres it says the rest.
                var door = DropDoor();
                if (door != null)
                {
                    anchor = door;
                    where = " — " + PizzaRun.DropName;
                    near = PizzaRun.LocalArrived || ForecourtMode.OnFoot
                        ? (PizzaRun.Special ? "SPECIAL DELIVERY" : "THE DROP") + " — WALK IT TO THE DOOR, " + PizzaRun.DropName
                        : (PizzaRun.Special ? "SPECIAL DELIVERY" : "THE DROP") + " — STOP HERE, " + PizzaRun.DropName;
                }
                // A CAR-MEET ORDER says whose garage night it is going to.
                var meetFor = Clubs.ById(PizzaRun.MeetClub);
                string what = meetFor != null ? meetFor.shortName + " CLUB DELIVERY"
                            : PizzaRun.Special ? "SPECIAL DELIVERY" : "DELIVERY";
                label = what + where;
                if (PizzaCargo.Instance != null && PizzaCargo.Instance.BoxCount > 0)
                {
                    // The edible share and the edible boxes' condition
                    // (2026-10-02): a box whose pizza is out is a lost pizza,
                    // not a low grade dragging the rest down.
                    PizzaRun.CarryConsumable = Mathf.Min(PizzaRun.CarryConsumable,
                                                         PizzaCargo.Instance.Consumable);
                    if (PizzaCargo.Instance.Consumable > 0f)
                        PizzaRun.CarryCondition = Mathf.Min(PizzaRun.CarryCondition,
                                                            PizzaCargo.Instance.EdibleCondition);
                    // Latched, never cleared here: the rig is rebuilt every
                    // time the driver gets back in, and its count starts again.
                    if (PizzaCargo.Instance.Impacts > 0) PizzaRun.CarryHit = true;
                    if (PizzaRun.CarryCondition < LifeRules.PizzaPerfectCondition || PizzaRun.CarryConsumable < 1f)
                        label = what + " (" +
                                LifeRules.PizzaConditionLabel(PizzaRun.CarryCondition, PizzaRun.CarryConsumable) +
                                ")" + where;
                }
            }
            // ON SHIFT IN TOWN, between runs: the next order is at Tony's.
            else if (PizzaRun.ShiftOn && LocalDropsHere && FindVenue(TownVenue.Kind.Pizzeria) != null)
            {
                anchor = FindVenue(TownVenue.Kind.Pizzeria);
                label = "NEXT ORDER — TONY'S";
                near = "TONY'S — PARK UP, WALK IN, PICK UP";
            }
            // A HIDDEN SHOP picked on the way out (round MENU-OPEN): the arrow points at its door.
            else if (hiddenMark >= 0 && dropDoors != null && hiddenMark < dropDoors.Length && dropDoors[hiddenMark] != null &&
                     Places.ById(Relations.DriveDest) != null)
            {
                anchor = dropDoors[hiddenMark];
                label = Places.ById(Relations.DriveDest).name + " — THE MARKED DOOR";
                near = Places.ById(Relations.DriveDest).name + " — PARK UP, WALK TO THE DOOR";
            }
            // THE CAR MEET, on the nights there is one — and it is ahead of the
            // shift now, where it used to be last. The old order was right when
            // both were INTENTS: the player had pressed one button or the
            // other, so the one they pressed was the one that mattered and
            // "an order on the seat and a shift to get to both outrank a night
            // out" settled the rest. Nothing is declared any more, so the
            // question is which is rarer: Tony's will hand over a run in
            // fourteen blocks a week and the lot is full for two.
            else if (CarMeets.LotLiveNow(S) && !CarMeets.ArrivedTonight(S))
            {
                if (meetSign != null)
                {
                    // ARRIVING ENDS THE SIGNPOST.
                    if (player != null &&
                        (meetSign.position - player.transform.position).sqrMagnitude < 20f * 20f)
                    {
                        CarMeets.MarkArrived(S);
                        // Said for a few seconds rather than for one tick of
                        // this 0.4 s timer: it is the only instruction the
                        // meet gives, and the player is busy parking. The
                        // player's own CLUB meet says whether this counted.
                        flash = CarMeets.ClubLine ?? "THE MEET — PARK UP, GET OUT, WALK ROUND";
                        CarMeets.ClubLine = null;
                        flashUntil = Time.unscaledTime + 7f;
                        return flash;
                    }
                    anchor = meetSign;
                    label = CarMeets.OnNow(S) ? "CAR MEET — " + CarMeets.PlaceName
                                              : "CLUB MEET — " + CarMeets.PlaceName;
                }
                else
                {
                    var way = NearestEdge();
                    anchor = way != null ? way.transform : null;
                    label = "CAR MEET — DRIVE INTO TOWN";
                    near = "THE LINE — DRIVE THROUGH IT TO CHOOSE";
                }
            }

            // A SHIFT, when there is one to be taken. Derived rather than
            // declared, for the same reason the meet is: CLOCK ON came off the
            // home screen with the other launchers, so the arrow points at
            // Tony's exactly when Tony's would hand over a run.
            //
            // That also retires a whole class of bug rather than fixing one
            // more of them. The flag this replaced was set at home and had to
            // be cleared by hand everywhere the block it belonged to could end
            // — LifeRules.Sleep carried a paragraph about the player napping
            // through the afternoon they had promised to work, and the town
            // then pointing at "park up and walk in" over a counter that could
            // only sell a slice. A question asked of the clock cannot go stale.
            else if (CanTakeARun())
            {
                anchor = FindVenue(TownVenue.Kind.Pizzeria);
                if (anchor != null)
                {
                    // The shift is taken at the counter, on foot, so the arrow
                    // has to say that the last twenty metres are walked. Told at
                    // the door rather than from across town, where "walk in" is
                    // not yet an instruction anybody can follow.
                    //
                    // No "shut till noon" wording any more: CanTakeARun has
                    // already asked, so reaching here means the counter WILL
                    // take the shift. The pair of strings that said otherwise
                    // existed because the old flag could outlive the block.
                    label = "GO TO WORK — TONY'S";
                    near = "TONY'S — PARK UP AND WALK IN";
                }
                else
                {
                    // THE SHIFT NOW STARTS ON YOUR OWN STREET, AND THE SHOP IS
                    // IN ANOTHER SCENE. Clocking in loads the neighbourhood, not
                    // the town, so this branch asked for a Pizzeria venue that
                    // is not in the loaded scene, got null, and returned no cue
                    // at all — a player who chose GO TO WORK was given neither
                    // an arrow nor, with the junction trigger dead, a prompt.
                    // Two silences on one screen, which is why the report said
                    // "with or without choosing to clock in to work".
                    //
                    // Point at the way out instead. Both strings have to move
                    // with the anchor: pointing at the junction while still
                    // saying TONY'S would be a worse lie than saying nothing.
                    // THE LINE, not the junction VOLUME: that volume is gone
                    // (2026-09-07), so the anchor is the edge itself. The
                    // near-string names what is on screen — a curtain across
                    // the road — and says what to do with it. NOT "stop and
                    // choose": there is nothing to stop at; crossing opens
                    // the menu.
                    var way = NearestEdge();
                    anchor = way != null ? way.transform : null;
                    label = "GO TO WORK — DRIVE INTO TOWN";
                    near = "THE LINE — DRIVE THROUGH IT TO CHOOSE";
                }
            }


            if (anchor == null || label == null || player == null) return null;
            // Stopped at the house, or out of the car: the arrow has done its
            // job, and the door is the only instruction left.
            if (PizzaRun.LocalDrop && near != null && (PizzaRun.LocalArrived || ForecourtMode.OnFoot))
                return near;

            Vector3 to = anchor.position - player.transform.position;
            to.y = 0f;
            // Eighteen metres, and NOT widened. The obvious change here was to
            // show the plain-language line ("STOP AND CHOOSE") earlier, on the
            // theory that it only had a moment on screen. It did not: this
            // distance is unsigned, so the line already held from 18 m before
            // the anchor to 18 m past it — the whole approach and the whole
            // crossing. Widening it would only have cost the distance readout,
            // which is the half of the cue that is actually working.
            if (to.magnitude < 18f) return near ?? label;
            // WHAT WAS MISSING IS THE OTHER DIRECTION. Overshooting left the
            // arrow pointing backwards with the same words on it, which reads
            // as "keep going" when it means the opposite — and reversing is
            // exactly what a player who has driven past a venue has to do,
            // because the venue only claims a car that is stopped INSIDE it.
            if (Vector3.Dot(to.normalized, player.transform.forward) < -0.4f &&
                to.magnitude < 90f)
                return "BEHIND YOU  " + label + "  " + SpeedUnits.Range(to.magnitude);
            float rel = Vector3.SignedAngle(
                new Vector3(player.transform.forward.x, 0f, player.transform.forward.z),
                to, Vector3.up);
            int oct = Mathf.RoundToInt(Mathf.Repeat(rel, 360f) / 45f) % 8;
            string range = SpeedUnits.Range(to.magnitude);
            return CueArrows[oct] + "  " + label + "  " + range;
        }

        static readonly string[] CueArrows =
            { "^", "/^", ">", "\v", "v", "v/", "<", "^\\" };


        /// <summary>
        /// Would Tony's counter hand over a run if the player walked in now?
        ///
        /// The same three facts the counter itself checks (RefreshPizzaDoor
        /// asks the first two), plus "not already out today" — which is the
        /// difference between a signpost and a nag. Taking a second run is
        /// allowed and the door still offers it; the ARROW stops pointing once
        /// the day's work is done.
        /// </summary>
        bool CanTakeARun() => WorkSchedule.CanClockOn(S);

        /// <summary>Whichever end of the street is nearer. The town has two and
        /// both launch a delivery, so pointing at the far one would send a
        /// driver the length of the town for no reason; the neighbourhood has
        /// one, and it asks rather than launches — which is why this hands back
        /// the COMPONENT and not just a transform.</summary>
        TownEdge NearestEdge()
        {
            TownEdge best = null;
            float bestSq = float.MaxValue;
            Vector3 from = player != null ? player.transform.position : Vector3.zero;
            foreach (var e in FindObjectsByType<TownEdge>(FindObjectsSortMode.None))
            {
                float d = (e.transform.position - from).sqrMagnitude;
                if (d < bestSq) { bestSq = d; best = e; }
            }
            return best;
        }
        Transform FindVenue(TownVenue.Kind kind)
        {
            foreach (var v in FindObjectsByType<TownVenue>(FindObjectsSortMode.None))
                if (v.kind == kind) return v.transform;
            return null;
        }

        // ------------------------------------------------------------------
        //  walk-up doors
        // ------------------------------------------------------------------
        /// <summary>
        /// The doors a player ON FOOT can use. The venues answer to a stopped
        /// CAR; these answer to somebody who pressed E and walked over — which
        /// is the fix for "I can't get out of the car at the Pizzeria": now
        /// you can, and the door does what the drive-up prompt did.
        /// </summary>
        void BuildFootDoors()
        {
            // The ranges are wide on purpose. The pizzeria is 21 m of frontage
            // with its door round the side and a hollow room behind it; a
            // 3.6 m hook on the middle of the bounding box was reachable from
            // almost nowhere a player actually stands.
            if (pizzaHooks != null)
                foreach (var at in pizzaHooks)
                    if (at != null) pizzaDoorTargets.Add(MakeDoor(at, at.name + "Target", 6.5f));
            RefreshPizzaDoor();

            // EVERY DOOR'S BUTTON SAYS ENTER. The verb is the word on the thumb
            // button (FootTarget.verb; USE when unset) and it is written beside
            // the sentence it belongs to, here and in every Refresh below —
            // the self-test sweep fails a target with an action and no verb.
            // A door is a door whatever the shop behind it does, so all four
            // say ENTER and the sentence says what you are going in for.
            if (mechanicDoor != null)
            {
                var t = MakeDoor(mechanicDoor, "MechanicDoorTarget", 5f);
                t.title = "DELMAR AUTO";
                t.detail = "Servicing, repairs, and somebody who will tell you what is wrong.";
                t.action = "BOOK IT IN";
                t.verb = "ENTER";
                t.onUse = () => TownExit.GoToShop(player, "service", t.title);
            }

            if (paintDoor != null)
            {
                var t = MakeDoor(paintDoor, "PaintDoorTarget", 5f);
                t.title = LifeSim.CarWhere.PaintName + " — PAINT + BODY";
                t.detail = "Repaints, panel work, and a book of colors.";
                t.action = "PAINT + BODY";
                t.verb = "ENTER";
                t.onUse = () => TownExit.GoToShop(player, "paint", t.title);
            }

            if (dealerDoor != null)
            {
                var t = MakeDoor(dealerDoor, "DealerDoorTarget", 4.2f);
                t.title = "CRESTLINE MOTORS";
                t.detail = "New and used. The stock is standing right here.";
                t.action = "TALK TO SALES";
                t.verb = "ENTER";
                t.onUse = () => TownExit.GoToShop(player, "dealer", t.title);
            }

            if (yardGate != null)
            {
                // THE GATE IS A SIGN, NOT A SHOP. It used to be "WALK THE
                // SHELVES", which threw the player back to the front end and
                // opened the classifieds' yard advert — reported as: "I don't
                // like that when I drive to the Junkyard it gives me an option
                // to Walk the Shelves which shows me the News tab and shows me
                // all items available. The point of a Junkyard is for the
                // customers to inspect cars and pull parts they want."
                //
                // Exactly so. The parts are ON THE CARS now (WreckScreen), and
                // the racked shelves stay where a racked shelf belongs: in the
                // advert, read from home. Standing at the gate should tell you
                // where you are and get out of the way.
                var t = MakeDoor(yardGate, "YardGateTarget", 4.2f);
                t.title = Junkyard.YardName;
                t.detail = "Pull your own. Tools for hire at the hut, " +
                           MenuKit.Money(Junkyard.ToolRentalFee) + " unless you brought your own.";
                t.action = "";
                t.verb = "";
                t.onUse = null;
            }

            if (meetSign != null)
            {
                // A SIGN, NOT A DOOR — the yard gate's rule. It says what the
                // lot is and when it is alive, because the calendar is the only
                // other place a player learns that meets exist, and somebody
                // who wandered in here on a Tuesday afternoon should not be
                // left wondering what the empty car park is for.
                var t = MakeDoor(meetSign, "MeetSignTarget", 5f);
                t.title = CarMeets.PlaceName;
                t.detail = CarMeets.OnNow(S)
                    ? "Meet night. Walk up to a car and call its driver out — " +
                      CarMeets.MaxRunsPerMeet + " runs a night."
                    : Clubs.AnyMeetNow(S)
                    ? "A club meet. Walk up to a club car to join - in a car the club takes."
                    : "Car meets, Friday and Saturday nights. Clubs meet here too. It is on your calendar.";
                t.action = "";
                t.verb = "";
                t.onUse = null;
            }

            if (homeDoor != null)
            {
                var t = MakeDoor(homeDoor, "HomeDoorTarget", 3.4f);
                t.title = "HOME";
                t.detail = "Park it up, put the kettle on.";
                // Was "GO IN — CALL IT A DRIVE". The button says ENTER now, and
                // a sentence that opened with its own verb would print two of
                // them on a keyboard: "ENTER · GO IN — CALL IT A DRIVE".
                t.action = "CALL IT A DRIVE";
                t.verb = "ENTER";
                // STRAIGHT INTO THE GARAGE, not into a menu about it. This used
                // to hand the player scene 0 on the garage tab, where they then
                // had to press WALK INTO YOUR HOUSE to reach the room they were
                // already standing at the door of — two loading screens and a
                // menu to walk through a door in front of them. The "garagewalk"
                // tab still routes through scene 0 for one frame, because that
                // frame is where the drive gets banked, but nothing is drawn and
                // nothing is pressed.
                t.onUse = () => TownExit.GoHome(player, "garagewalk");
            }
        }

        readonly System.Collections.Generic.List<FootTarget> pizzaDoorTargets =
            new System.Collections.Generic.List<FootTarget>();
        bool lastDoorCarrying;

        /// <summary>What the shop offers a walk-up, from the state as it
        /// stands: hand nothing to a player mid-run, a shift when the clock is
        /// punching, the counter otherwise. Written onto EVERY hook the shop
        /// has — the frontage, the doorway and the counter behind it — because
        /// all three are one shop, and a player who walked past one should not
        /// find the next one saying something different.</summary>
        void RefreshPizzaDoor()
        {
            if (pizzaDoorTargets.Count == 0) return;
            lastDoorCarrying = PizzaRun.Carrying;
            PizzaRun.ShopComputer = ShopScreen.On && LocalDropsHere;
            // THE SCHEDULE (v23): the counter hands over a run only inside a
            // scheduled shift, once, while on the roster.
            bool canClockOn = WorkSchedule.CanClockOn(S);
            // ON SHIFT IN TOWN the counter hands over the next run without a
            // second clock-on (CanClockOn says no once the day is worked).
            bool nextRun = PizzaRun.ShiftOn && LocalDropsHere;
            canClockOn |= nextRun;
            foreach (var t in pizzaDoorTargets)
            {
                if (t == null) continue;
                t.title = "TONY'S — SLICE HOUSE";
                // The WORDS come from one pure rule the self-test can call
                // without a save that has a job and an open shop; what each
                // word is wired to, and the line under it, stay here.
                PizzaOffer(PizzaRun.Carrying, canClockOn,
                           out t.action, out t.verb, out t.action2, out t.verb2);
                t.onUse2 = null;
                if (PizzaRun.Carrying)
                {
                    t.detail = PizzaRun.LocalDrop
                        ? "Boxes are yours. Out to the car — " + PizzaRun.DropName + (DropIsOwnDoor ? ", their door is marked." : ", the house is marked.")
                        : "Boxes are yours. Out to the car and out of town.";
                    t.onUse = null;
                }
                else if (canClockOn)
                {
                    t.detail = nextRun ? "You are on shift. The next order is up."
                                       : "The counter is up. Take the run and drive it.";
                    if (nextRun) t.action = "NEXT RUN — TAKE THE ORDER";
                    t.onUse = CollectOrder;
                    if (ShopScreen.On && LocalDropsHere)
                    {
                        t.detail = nextRun ? "You are on shift. The next order is on the computer." : "The orders are on the computer.";
                        t.action = "TODAY'S ORDERS";
                        t.verb = "LOOK";
                        t.onUse = OpenOrderDesk;
                    }
                    t.onUse2 = OpenPizzaCounter;
                }
                else
                {
                    // SAY WHY, not just the hours. "AFTERNOONS + NIGHTS, SEVEN
                    // DAYS" on its own reads as decoration, and a player who
                    // came here to work and found only a counter that sells
                    // reported that they "can't pick up delivery". There are
                    // two reasons that can be true and they want different
                    // things done about them.
                    // There is one job and it is always the player's (nobody
                    // is fired any more; Migrate re-hires), so the only reason
                    // to be here with no run on offer is the hour.
                    string why = WorkSchedule.ClockOnRefusal(S) ?? "no runs right now";
                    t.detail = "No run for you: " + why + ".";
                    t.onUse = OpenPizzaCounter;
                }
            }
        }

        /// <summary>
        /// THE SHOP'S OFFER, AS WORDS, from two bools and nothing else — so the
        /// self-test can ask it in edit mode without a save that has a job and
        /// an open shop, and so the three hooks cannot drift from each other.
        ///
        /// Carrying beats everything: a player mid-run is handed nothing, and
        /// nothing means an empty action AND an empty verb (the action is the
        /// gate; the verb is only the word on a button that is not there).
        /// Clocking on is the first button — PICK UP, the owner's ask:
        /// "picking up pizza for delivery should say Pick Up, not Use" — with
        /// the counter on the second, whose own verb is BUY because the first
        /// two words of "BUY AT THE COUNTER" are not a verb. A shut shop has
        /// only the counter, on the first button, saying the same BUY.
        /// </summary>
        public static void PizzaOffer(bool carrying, bool canClockOn,
                                      out string action, out string verb,
                                      out string action2, out string verb2)
        {
            action = verb = action2 = verb2 = "";
            if (carrying) return;
            if (canClockOn)
            {
                action = "CLOCK ON — TAKE A RUN";
                verb = "PICK UP";
                action2 = "BUY AT THE COUNTER";
                verb2 = "BUY";
            }
            else
            {
                action = "BUY AT THE COUNTER";
                verb = "BUY";
            }
        }

        /// <summary>
        /// TAKE THE RUN, STANDING WHERE YOU ARE.
        ///
        /// This used to be <c>TownExit.ClockOn</c>: a scene load to the front
        /// end, a second scene load into Pizzeria.unity, a walk to a counter in
        /// a shop whose street was a different city, and a third scene load
        /// back out. Reported twice, the second time plainly: "you replaced the
        /// fake car with the player's car, but it still warps the player
        /// instead of just walking in and out. And when I leave the Pizzeria it
        /// warps me back home."
        ///
        /// Right on both counts, and the second one was never a bug in the
        /// return trip — it was the round trip existing at all. The town's
        /// pizzeria is a modelled shop with a counter, booths and a door that
        /// opens; there was never a reason for the shift to happen somewhere
        /// else. So the whole of PizzaShift.Collect + PizzaShift.Drive's
        /// bookkeeping happens here, in the room the player is standing in, and
        /// the next loading screen they see is the race.
        ///
        /// The ticket is rolled ONCE and banked in PizzaRun immediately: the
        /// player is told the address and the money before they set off, which
        /// is the only reason to take the job seriously rather than treat it as
        /// a lap.
        /// </summary>
        void CollectOrder()
        {
            string no = TakeRefusal();
            if (no == null && AskShift(CollectOrder)) return;
            if (no == null) no = Take(NextOrder());
            if (no != null && no.Length > 0) FindFirstObjectByType<FootScreen>()?.Toast(no);
        }

        // ------------------------------------------------------------------
        //  the shop's computer (LAB "shoppc", 2026-12-25; ShopScreen)
        // ------------------------------------------------------------------
        /// <summary>Where the shop is, for a map: its car's place at the kerb.</summary>
        public Vector2 ShopAt => pizzaKerb != null ? new Vector2(pizzaKerb.position.x, pizzaKerb.position.z)
                               : player != null ? new Vector2(player.transform.position.x, player.transform.position.z) : Vector2.zero;

        RoadPlan roads;
        /// <summary>This map's roads and houses, for the delivery's sheet.</summary>
        public RoadPlan Roads()
        {
            if (roads != null) return roads;
            roads = new RoadPlan { points = roadPoints, runs = roadRuns, names = new string[roadRuns.Length] };
            for (int i = 0; i < roadRuns.Length; i++) roads.names[i] = i == 0 ? "MAIN STREET" : TownLayout.StreetName;   // (PSXRacingBuilder.HomeEndRoads: the main street first, then his street)
            var doors = new System.Collections.Generic.List<Vector2>();
            foreach (var d in dropDoors) if (d != null) doors.Add(new Vector2(d.position.x, d.position.z));
            roads.houses = doors.ToArray();
            return roads;
        }

        ShopScreen desk;

        /// <summary>Sit down at it: he stands still, the street goes on.</summary>
        public void OpenOrderDesk()
        {
            if (ShopScreen.Up != null) return;
            if (desk == null) desk = new GameObject("ShopComputer").AddComponent<ShopScreen>();
            desk.world = this;
            var walk = OnFoot.FirstPersonWalk.Current;
            var foot = FindFirstObjectByType<FootScreen>();
            bool shown = foot != null && foot.show;
            if (walk != null) walk.enabled = false;
            if (foot != null) foot.show = false;
            desk.onClosed = () =>
            {
                if (walk != null) walk.enabled = true;
                if (foot != null) { foot.show = shown; foot.Invalidate(); }
                RefreshPizzaDoor();
            };
            desk.Open();
        }

        /// <summary>Why no order can go out now, or null.</summary>
        public string TakeRefusal()
        {
            var car = S?.ActiveCar;
            return S == null ? "" : car == null ? "NO CAR TO DELIVER IN" : car.fuel <= 5f ? "TANK IS DRY — FILL UP FIRST"
                 : car.engineBlown ? LifeRules.BlownLine : car.noWheels ? LifeRules.NoWheelsLine : PizzaRun.Carrying ? "" : null;
        }

        /// <summary>An order can be on the counter now: a shift to clock on to, or one that runs.</summary>
        public bool OrdersUp => WorkSchedule.CanClockOn(S) || PizzaRun.ShiftOn && LocalDropsHere;

        /// <summary>
        /// THE ORDER THAT WAITS at the counter: the same one for whoever asks (the counter, the shop's computer, the phone),
        /// rolled when there is none. Null while no shift is on or to be had. Nothing is spent and nobody is clocked on by
        /// it: that is <see cref="Take"/>.
        /// </summary>
        public PizzaRun.Order NextOrder()
        {
            var s = S;
            var up = PizzaRun.Waiting;
            if (up != null || s == null || !OrdersUp) return up;
            var toppings = LifeRules.RollOrderToppings(LifeRules.MaxOrderBoxes);
            int bottles = LifeRules.RollOrderBottles(toppings.Length);
            int pay = LifeRules.RollDeliveryPay(s) * toppings.Length;
            int trackIndex = LifeRules.DeliveryTrackIndex(s);
            // WHERE on the lap the door is, rolled with the venue: the par
            // quoted below is sized to it, and the race ends where the quote
            // said it would. Rolled here and nowhere else — a fraction re-rolled
            // at the junction would be a quote the run does not honour.
            float drop = LifeRules.RollDropFraction();
            float par = LifeRules.DeliveryParSeconds(trackIndex, drop);
            // A CAR-MEET ORDER (Clubs.MeetOrderFor), decided at the counter
            // and announced before the player sets off.
            // A SPECIAL DELIVERY, or an order the debug row armed (round RELATIONS,
            // 2026-12-13), comes ahead of the clubs' rota: on a rota shift every
            // order is a garage night's, and a special delivery is rolled once.
            bool special = false;
            string business = LocalDropsHere ? Relations.RollFirst(s, !PizzaRun.ShiftOn, out special) : null;
            var meetClub = business == null ? Clubs.MeetOrderFor(s) : null;
            // AN ORDER FOR A BUSINESS (round RELATIONS): by chance, for an order
            // that goes to a door on this map and is not a club's garage night.
            if (LocalDropsHere && business == null && meetClub == null) business = Relations.RollBusiness(s);
            var o = new PizzaRun.Order
            {
                number = PizzaRun.Orders.Count + 1, toppings = toppings, bottles = bottles, pay = pay, track = trackIndex, fraction = drop, par = par,
                club = meetClub != null ? meetClub.id : "", place = business ?? "", special = special,
            };
            // "DELIVERING PIZZA IS NO LONGER A RACE TRACK, BUT TO A RANDOM HOUSE
            // IN THE NEIGHBORHOOD" (owner, 2026-11-14) — where this town has one.
            if (!(LocalDropsHere && FindDoor(o)))
            {
                o.place = ""; o.special = false;
                o.name = trackIndex >= 0 && trackIndex < TrackCatalog.All.Length ? TrackCatalog.All[trackIndex].name : "the drop";
            }
            PizzaRun.Orders.Add(o);
            return o;
        }

        /// <summary>(life148) Clocking on takes the blocks to the shift's end: asked first when something else is booked in them.
        /// Once on the clock there is nothing left to ask.</summary>
        public bool AskShift(System.Action go) =>
            !PizzaRun.ShiftOn && SkipPrompt.Ask(S, WorkSchedule.BlocksToSpend(S), SkipPrompt.Takes("THE SHIFT", "WORK ANYWAY", "shift", blocks: WorkSchedule.BlocksToSpend(S)), go, SkipAsk.Shift);

        /// <summary>TAKE IT OUT: clocked on (at the shift's first), the ticket banked, the boxes for the seat. Null when it is
        /// done, else why not.</summary>
        public string Take(PizzaRun.Order o, bool byPhone = false)
        {
            string no = o == null ? "" : TakeRefusal();
            if (no != null) return no;
            var s = S;
            var screen = FindFirstObjectByType<FootScreen>();
            // The hour the run leaves the counter, read BEFORE the slot spend
            // rolls the clock: a night pickup must not arrive in tomorrow's
            // morning light.
            int tod = TimeOfDay.ForSlot(s.slotIndex, s.day);

            // The shift costs the evening whether or not the box arrives, and
            // clocking on must precede the spend — spending the last slot of
            // the day rolls it, and the rollover decides whether the player
            // skived by reading the very latch this sets.
            // IN THE MERGED TOWN (owner, PC37) the shift is several runs and
            // ends with END SHIFT: clock on at the first run only, and spend
            // the shift's blocks when it ends (EndShift), not here — or an END
            // DRIVE after one drop cost the whole shift AND a block on top,
            // which is how a night run ended on the next calendar day.
            bool townShift = LocalDropsHere;
            if (!townShift)
            {
                LifeRules.ClockOnShift(s);
                // The whole shift, two blocks or to closing (six-block day, v21).
                LifeRules.SpendShift(s);
            }
            else if (!PizzaRun.ShiftOn)
            {
                LifeRules.ClockOnShift(s);
                PizzaRun.BeginShift();
            }
            PizzaRun.StartRun(o.toppings, o.bottles, o.pay, o.track, o.par, tod, o.fraction);
            PizzaRun.MeetClub = o.club;
            PizzaRun.DropPlace = o.place;
            PizzaRun.Special = o.special;
            o.state = PizzaRun.OrderState.Out;
            o.byPhone |= byPhone;   // (the talk has marked it when he said yes on the phone)
            // Already standing at the shop. SpawnAtShop is for a scene load
            // that is no longer happening, and leaving it set would teleport
            // the car onto the kerb the next time the town loaded.
            PizzaRun.SpawnAtShop = false;
            bool local = o.house >= 0;
            if (local) SendTo(o, -1f);
            LifeSimManager.Save();

            // (a business served at an address: both)
            string venue = local && o.place.Length > 0 && !o.special && o.address.Length > 0 ? o.name + " AT " + o.address : o.name;
            string drinks = o.bottles == 0 ? "" : o.bottles == 1 ? " AND A 2 LITER" : " AND TWO 2 LITERS";
            var meetClub = Clubs.ById(o.club);
            screen?.Toast("ORDER UP — " + Relations.OrderLead(PizzaRun.DropPlace, PizzaRun.Special) +
                          (o.Boxes == 1 ? "ONE BOX" : o.Boxes + " BOXES") + drinks +
                          " TO " + venue.ToUpperInvariant() + ", $" + o.pay +
                          ". BEAT " + LifeRules.DeliveryClock(o.par) +
                          " FOR MORE." + (meetClub != null ? " " + Clubs.MeetOrderLine(meetClub) + "." : "") +
                          Relations.OrderTail(PizzaRun.DropPlace, PizzaRun.Special) +
                          (!local ? " OUT TO THE CAR, THEN OUT OF TOWN."
                           : DropIsOwnDoor ? " OUT TO THE CAR - THEIR DOOR IS MARKED." : " OUT TO THE CAR - THE HOUSE IS MARKED."));
            RefreshPizzaDoor();
            screen?.Invalidate();
            return null;
        }

        // ------------------------------------------------------------------
        //  a drop at a house in town (owner, 2026-11-14)
        // ------------------------------------------------------------------
        /// <summary>The door the order on the seat is for, or null.</summary>
        Transform DropDoor()
        {
            if (!PizzaRun.LocalDrop || dropDoors == null) return null;
            int h = PizzaRun.DropHouse;
            if (h >= PizzaRun.OwnDoorBase) return OwnDoor(PizzaRun.DropPlace);
            return h >= 0 && h < dropDoors.Length ? dropDoors[h] : null;
        }

        // ------------------------------------------------------------------
        //  the hidden shops' doors (round MENU-OPEN, 2026-12-13)
        // ------------------------------------------------------------------
        // Once known, THE NIGHT SHIFT and UNIT 9 SPRAY can be driven to. Their
        // address is the one their deliveries already use (one of the
        // neighbours' doors, Relations.AddressShare); the door there gets a
        // prompt that opens their counter with the car standing outside, the
        // way a forecourt's does. Made at run time on the existing door: no
        // scene change, no art. A place not known has no prompt and no pin; a
        // delivery to that same door goes first (its prompt is the door's).
        static readonly string[] HiddenIds = { Relations.NightShiftId, Relations.SprayId, PlaceShops.ClothesId, PlaceShops.WheelsId };
        readonly FootTarget[] hiddenDoors = new FootTarget[4];
        /// <summary>The neighbour's door that carries the pin for the hidden
        /// shop picked on the departure screen, or -1.</summary>
        int hiddenMark = -1;
        float hiddenNext;

        /// <summary>The check's hook: the hidden shop's door target, or null.</summary>
        public FootTarget HiddenDoorOf(string placeId)
        {
            for (int i = 0; i < HiddenIds.Length; i++) if (HiddenIds[i] == placeId) return hiddenDoors[i];
            return null;
        }

        /// <summary>The check's hook: do it now, not on the half-second.</summary>
        public void RefreshHiddenDoors() { hiddenNext = 0f; TickHiddenDoors(); }

        void TickHiddenDoors()
        {
            if (Time.unscaledTime < hiddenNext) return;
            hiddenNext = Time.unscaledTime + 0.5f;
            var s = S;
            int mark = -1;
            bool changed = false;
            for (int h = 0; h < HiddenIds.Length; h++)
            {
                var place = Places.ById(HiddenIds[h]);
                int idx = dropDoors != null ? Relations.DoorIndex(HiddenIds[h], dropDoors.Length) : -1;
                bool want = s != null && place != null && Relations.Drivable(s, place) && idx >= 0 && dropDoors[idx] != null
                            && !(PizzaRun.LocalDrop && PizzaRun.DropHouse == idx);
                if (want && hiddenDoors[h] == null)
                {
                    var t = MakeDoor(dropDoors[idx], "HiddenDoor_" + place.id, 4.5f);
                    t.requireLineOfSight = false;   // the anchor stands a step in front of the facade, as the drop's does
                    t.title = place.name;
                    bool open = PlaceShops.Is(place.id);
                    t.detail = open ? place.blurb : "No sign on it. They know you here.";
                    t.action = open ? (place.kind == PlaceKind.Clothes ? "CLOTHES" : "WHEELS") : place.kind == PlaceKind.Paint ? "PAINT + BODY" : "BOOK IT IN";
                    t.verb = "ENTER";
                    var pc = place;
                    t.onUse = () => { Relations.DriveDest = ""; TownExit.GoToShop(player, CarWhere.PageOf(pc), pc.name); };
                    hiddenDoors[h] = t;
                    changed = true;
                }
                else if (!want && hiddenDoors[h] != null)
                {
                    Destroy(hiddenDoors[h].gameObject);
                    hiddenDoors[h] = null;
                    changed = true;
                }
                if (want && Relations.DriveDest == place.id) mark = idx;
            }
            hiddenMark = mark;
            if (changed) ForecourtMode.Instance?.Relabel();
        }

        // ------------------------------------------------------------------
        //  an order for a business (round RELATIONS, 2026-12-13)
        // ------------------------------------------------------------------
        /// <summary>A business's OWN spot on this map: the door the player
        /// already walks up to. The dealer, the yard, the mechanic and the
        /// paint shop have one; the tow and cab companies and the hidden shops
        /// have none and are served at one of the neighbours' addresses
        /// (Relations.AddressShare).</summary>
        Transform OwnDoor(string placeId)
        {
            switch (placeId)
            {
                case "dealer": return dealerDoor;
                case "junkyard": return yardGate;
                case "mechanic": return mechanicDoor;
                case "paint": return paintDoor;
                default: return null;
            }
        }

        /// <summary>The order on the seat goes to a business's own door.</summary>
        bool DropIsOwnDoor => PizzaRun.LocalDrop && PizzaRun.DropHouse >= PizzaRun.OwnDoorBase;

        /// <summary>The pin over a business's own door: the neighbours' pin,
        /// copied (its three diamonds; the dots on the tarmac stay with the house).</summary>
        GameObject ownDoorPin;
        string ownDoorPinFor = "";

        void TickOwnDoorPin(Transform door)
        {
            string want = door != null && DropIsOwnDoor ? PizzaRun.DropPlace : "";
            if (want == ownDoorPinFor) return;
            if (ownDoorPin != null) Destroy(ownDoorPin);
            ownDoorPin = null;
            ownDoorPinFor = want;
            if (want.Length == 0 || dropMarkers == null || dropDoors == null) return;
            for (int i = 0; i < dropMarkers.Length && i < dropDoors.Length; i++)
            {
                if (dropMarkers[i] == null || dropDoors[i] == null) continue;
                ownDoorPin = Instantiate(dropMarkers[i], dropMarkers[i].transform.parent);
                ownDoorPin.name = "OwnDoorPin_" + want;
                ownDoorPin.transform.position += door.position - dropDoors[i].position;
                for (int c = 3; c < ownDoorPin.transform.childCount; c++)
                    ownDoorPin.transform.GetChild(c).gameObject.SetActive(false);
                ownDoorPin.SetActive(true);
                return;
            }
        }

        /// <summary>The business's door says DELIVER while the order is for it:
        /// its own way in moves to the second button and comes back after.</summary>
        FootTarget ownDoorTarget;
        string ownWasAction, ownWasVerb, ownWasDetail, ownWasAction2, ownWasVerb2;
        System.Action ownWasUse, ownWasUse2;

        void TakeOwnDoor(Transform door)
        {
            FootTarget t = null;
            foreach (var c in door.GetComponentsInChildren<FootTarget>(true))
                if (c != dropTarget) { t = c; break; }
            if (t == null) return;
            ownDoorTarget = t;
            ownWasAction = t.action; ownWasVerb = t.verb; ownWasDetail = t.detail;
            ownWasAction2 = t.action2; ownWasVerb2 = t.verb2; ownWasUse = t.onUse; ownWasUse2 = t.onUse2;
            t.action2 = ownWasAction; t.verb2 = ownWasVerb; t.onUse2 = ownWasUse;
            t.detail = "The order is for them.";
            t.action = "HAND OVER THE ORDER";
            t.verb = "DELIVER";
            t.onUse = Deliver;
        }

        void GiveBackOwnDoor()
        {
            var t = ownDoorTarget;
            ownDoorTarget = null;
            if (t == null) return;
            t.action = ownWasAction; t.verb = ownWasVerb; t.detail = ownWasDetail;
            t.action2 = ownWasAction2; t.verb2 = ownWasVerb2; t.onUse = ownWasUse; t.onUse2 = ownWasUse2;
        }

        /// <summary>
        /// Send the order on the seat to a random neighbour's door, and quote a
        /// par for the drive there: the road metres from the shop's kerb, out
        /// along the main street and up the road to the house
        /// (LifeRules.LocalDropParSeconds). Every road on this map lies on one
        /// line, so the road metres are the run along it plus the setback.
        /// </summary>
        /// <param name="keepPar">A par already quoted to the player for this
        /// order (an order that arrived from elsewhere keeps its quote if it is
        /// longer), or -1.</param>
        bool MakeLocalDrop(float keepPar)
        {
            var o = new PizzaRun.Order { place = PizzaRun.DropPlace, special = PizzaRun.Special };
            if (!FindDoor(o)) return false;
            SendTo(o, keepPar);
            return true;
        }

        /// <summary>The first half: which door, what the ticket calls it, and the quote for the drive there. Nothing is under way yet.</summary>
        bool FindDoor(PizzaRun.Order o)
        {
            if (dropDoors == null || dropDoors.Length == 0) return false;
            int pick = -1;
            // AN ORDER FOR A BUSINESS (round RELATIONS): to its own door where
            // this map has one, else to the address it is served at - a fixed
            // one of the neighbours' doors (Relations.AddressShare).
            var place = Places.ById(o.place);
            Transform own = place != null ? OwnDoor(place.id) : null;
            if (place != null && own == null)
            {
                int want = Mathf.Clamp(Mathf.RoundToInt(Relations.AddressShare(place.id) * (dropDoors.Length - 1)), 0, dropDoors.Length - 1);
                for (int k = 0; k < dropDoors.Length && pick < 0; k++)
                {
                    int i = (want + k) % dropDoors.Length;
                    if (dropDoors[i] != null) pick = i;
                }
            }
            for (int tries = 0; own == null && tries < 8 && pick < 0; tries++)
            {
                int i = Random.Range(0, dropDoors.Length);
                if (dropDoors[i] != null) pick = i;
            }
            if (own == null && pick < 0) return false;
            var door = own != null ? own : dropDoors[pick];
            Vector3 from = pizzaKerb != null ? pizzaKerb.position
                         : player != null ? player.transform.position : Vector3.zero;
            float road = Mathf.Abs(door.position.x - from.x) + Mathf.Abs(door.position.z) + Mathf.Abs(from.z);
            o.house = own != null ? PizzaRun.OwnDoorBase : pick;
            string address = own == null && dropNames != null && pick < dropNames.Length && !string.IsNullOrEmpty(dropNames[pick])
                ? dropNames[pick] : "THE MARKED HOUSE";
            // A business is named on the order; a special delivery names nobody.
            o.name = place != null && !o.special ? place.name : address;
            o.address = own == null ? address : "";
            o.at = new Vector2(door.position.x, door.position.z);
            o.track = -1;
            o.fraction = 1f;
            o.par = LifeRules.LocalDropParSeconds(road);
            return true;
        }

        /// <summary>The second half: the order on the seat goes to that door.</summary>
        static void SendTo(PizzaRun.Order o, float keepPar)
        {
            PizzaRun.DropHouse = o.house;
            PizzaRun.DropName = o.name;
            PizzaRun.TrackIndex = -1;
            PizzaRun.DropFraction = 1f;
            PizzaRun.ParSeconds = Mathf.Max(o.par, keepPar);
            PizzaRun.LocalSeconds = 0f;
            PizzaRun.LocalArrived = false;
        }

        FootTarget dropTarget;
        int dropTargetHouse = -1;
        /// <summary>Under this a car is stopped; inside this of the door it has
        /// arrived — the kerb in front of the house, not the neighbour's (27 m
        /// along) and not the house across the street (36 m and more).</summary>
        const float ArriveMps = 0.8f, ArriveRadiusM = 22f, LeaveRadiusM = 34f;

        /// <summary>
        /// The drop, every frame: the marker over the house the order is for,
        /// the map's destination, a door to hand it over at, and the clock —
        /// which runs from the counter until the car STOPS at the house
        /// ("arrival is stopping at that house"), and runs again if it drives
        /// off without handing over.
        /// </summary>
        void TickLocalDrop()
        {
            var door = DropDoor();
            if (dropMarkers != null)
                for (int i = 0; i < dropMarkers.Length; i++)
                {
                    var m = dropMarkers[i];
                    if (m == null) continue;
                    bool on = (door != null && i == PizzaRun.DropHouse) || (door == null && i == hiddenMark);   // or the hidden shop picked as the destination
                    if (m.activeSelf != on) m.SetActive(on);
                }
            TickOwnDoorPin(door);
            if (door == null)
            {
                // round MENU-OPEN: no order aboard - the map points at the hidden shop picked on the way out.
                mapTargetOn = hiddenMark >= 0 && dropDoors != null && hiddenMark < dropDoors.Length && dropDoors[hiddenMark] != null;
                if (mapTargetOn) mapTarget = new Vector2(dropDoors[hiddenMark].position.x, dropDoors[hiddenMark].position.z);
                GiveBackOwnDoor();
                if (dropTarget != null) { Destroy(dropTarget.gameObject); dropTarget = null; dropTargetHouse = -1; }
                return;
            }
            mapTarget = new Vector2(door.position.x, door.position.z);
            mapTargetOn = true;
            if (DropIsOwnDoor)
            {
                // A business's own door takes the order itself (TakeOwnDoor).
                if (dropTarget != null) { Destroy(dropTarget.gameObject); dropTarget = null; }
                if (ownDoorTarget == null || dropTargetHouse != PizzaRun.DropHouse)
                {
                    GiveBackOwnDoor();
                    TakeOwnDoor(door);
                    dropTargetHouse = PizzaRun.DropHouse;
                    ForecourtMode.Instance?.Relabel();
                }
            }
            else if (dropTarget == null || dropTargetHouse != PizzaRun.DropHouse)
            {
                GiveBackOwnDoor();
                if (dropTarget != null) Destroy(dropTarget.gameObject);
                dropTarget = MakeDoor(door, "DropTarget", 4.5f);
                // The anchor stands a step in front of a facade the walker
                // cannot see through; the door is the prompt, not a window.
                dropTarget.requireLineOfSight = false;
                dropTarget.title = PizzaRun.DropName;
                dropTarget.detail = "The order for this door.";
                dropTarget.action = "HAND OVER THE ORDER";
                dropTarget.verb = "DELIVER";
                dropTarget.onUse = Deliver;
                dropTargetHouse = PizzaRun.DropHouse;
                ForecourtMode.Instance?.Relabel();
            }

            if (player != null && !ForecourtMode.OnFoot)
            {
                Vector3 d = player.transform.position - door.position;
                d.y = 0f;
                float dist = d.magnitude;
                bool stopped = player.Body == null || player.Body.linearVelocity.magnitude < ArriveMps;
                if (!PizzaRun.LocalArrived && stopped && dist < ArriveRadiusM)
                {
                    PizzaRun.LocalArrived = true;
                    // As short as the cue slot's other lines: the address is
                    // on the house and on the line before this one.
                    flash = "AT THE DROP  " + LifeRules.DeliveryClock(PizzaRun.LocalSeconds) + " (PAR " +
                            LifeRules.DeliveryClock(PizzaRun.ParSeconds) + ") — WALK IT TO THE DOOR";
                    flashUntil = Time.unscaledTime + 5f;
                    Cue = flash;
                }
                else if (PizzaRun.LocalArrived && dist > LeaveRadiusM)
                    PizzaRun.LocalArrived = false;
            }
            if (!PizzaRun.LocalArrived) PizzaRun.LocalSeconds += Time.deltaTime;
        }

        /// <summary>What the order on the seat has been through, latched
        /// worst-ever: the same three lines BuildCue keeps for a run out of
        /// town, read once more at the door.</summary>
        static void LatchCargo()
        {
            var c = PizzaCargo.Instance;
            if (c == null || c.BoxCount <= 0) return;
            PizzaRun.CarryConsumable = Mathf.Min(PizzaRun.CarryConsumable, c.Consumable);
            if (c.Consumable > 0f)
                PizzaRun.CarryCondition = Mathf.Min(PizzaRun.CarryCondition, c.EdibleCondition);
            if (c.Impacts > 0) PizzaRun.CarryHit = true;
        }

        /// <summary>
        /// HANDED OVER. Graded by the same ScoreDelivery a race-track drop is
        /// (the quote, the clock against the par, the state of the boxes) and
        /// paid by the same SettleDelivery — the tip into the wallet, the club,
        /// the shop's opinion, the meal; the wages ride the weekly cheque as
        /// they always have. Then the boxes are gone from the car and the
        /// panel says what it was worth.
        /// </summary>
        void Deliver()
        {
            var s = S;
            if (s == null || !PizzaRun.LocalDrop) return;
            LatchCargo();
            int boxes = PizzaRun.Toppings != null ? PizzaRun.Toppings.Length : 1;
            int bottles = PizzaRun.Bottles;
            var o = LifeRules.ScoreDelivery(PizzaRun.Pay, -1, PizzaRun.LocalSeconds, 0f, 0,
                cargoCondition: Mathf.Clamp01(PizzaRun.CarryCondition),
                carryCondition: 1f,
                dropFraction: 1f,
                hitSomething: PizzaRun.CarryHit,
                consumable: Mathf.Clamp01(PizzaRun.CarryConsumable),
                carryConsumable: 1f,
                parOverride: PizzaRun.ParSeconds);
            string line = LifeRules.SettleDelivery(s, o, PizzaRun.MeetClub, Mathf.Clamp01(PizzaRun.CarryConsumable), boxes);
            string where = PizzaRun.DropName;
            string meet = line.Contains("  ·  ") ? line.Substring(0, line.IndexOf("  ·  ")) : "";
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + where.ToLowerInvariant() + " " + line);
            // A BUSINESS'S STANDING, AND A SPECIAL DELIVERY (round RELATIONS):
            // judged by the same outcome, said on the panel's note line (an
            // order is a club's or a business's, never both).
            string standing = Relations.JudgeDelivery(s, PizzaRun.DropPlace, PizzaRun.Special, o,
                                                      Mathf.Clamp01(PizzaRun.CarryConsumable));
            if (!string.IsNullOrEmpty(standing) && string.IsNullOrEmpty(meet)) meet = standing;
            PizzaRun.Delivered(PizzaRun.LocalSeconds, o.tip);
            PizzaRun.ClearRun();
            LifeSimManager.Save();

            if (PizzaCargo.Instance != null) Destroy(PizzaCargo.Instance.gameObject);
            if (PizzaCam.Instance != null) Destroy(PizzaCam.Instance.gameObject);
            PizzaCarry.Clear();
            GiveBackOwnDoor();
            TickOwnDoorPin(null);
            dropTargetHouse = -1;
            if (dropTarget != null) { Destroy(dropTarget.gameObject); dropTarget = null; dropTargetHouse = -1; }
            mapTargetOn = false;
            RefreshPizzaDoor();
            ForecourtMode.Instance?.Relabel();

            string order = (boxes == 1 ? "ONE BOX" : boxes + " BOXES") +
                           (bottles == 1 ? " AND A 2 LITER" : bottles > 1 ? " AND TWO 2 LITERS" : "");
            bool onShift = PizzaRun.ShiftOn;
            DeliveryDoneScreen.Show(where, order, o, boxes, s.pendingSalary, meet,
                                    onShift ? (System.Action)BackForNext : null,
                                    onShift ? (System.Action)EndShift : null);
        }

        /// <summary>NEXT ORDER: the shift goes on, and the next run is at the
        /// counter — the counter and the cue both say so (RefreshPizzaDoor,
        /// BuildCue).</summary>
        void BackForNext()
        {
            flash = "NEXT ORDER — BACK TO TONY'S";
            flashUntil = Time.unscaledTime + 6f;
            Cue = flash;
            RefreshPizzaDoor();
        }

        /// <summary>
        /// END SHIFT: clock off. The shift's blocks are spent now, by the rule
        /// they were always spent by (LifeRules.SpendShift: to the end of the
        /// scheduled shift), and the wages follow the attendance banked at the
        /// first run, on the weekly cheque. Then home, the way a delivery's
        /// end always went — through the front end, as a leg of the shift, so
        /// the trip is not charged a block on top.
        /// </summary>
        void EndShift()
        {
            var s = S;
            if (s != null && PizzaRun.ShiftOn) LifeRules.SpendShift(s);
            PizzaRun.EndShift();
            LifeSimManager.Save();
            TownExit.GoHome(player, "main", commute: true);
        }

        void OpenPizzaCounter()
        {
            var forecourt = FindFirstObjectByType<ForecourtMode>();
            if (forecourt == null) return;
            forecourt.OpenStoreWith("TONY'S — SLICE HOUSE", "COUNTER SERVICE",
                "the pizza shop", TownVenue.PizzaCounter);
        }

        static FootTarget MakeDoor(Transform at, string name, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(at, false);
            var t = go.AddComponent<FootTarget>();
            t.range = range;
            return t;
        }

        // ------------------------------------------------------------------
        //  the lot and the yard
        // ------------------------------------------------------------------

        /// <summary>Fill the lot and the yard. Public and idempotent for the
        /// same reason GarageWorld's is: AddComponent runs no Start outside
        /// play mode, so a reference shot of this scene would otherwise be a
        /// photograph of an empty forecourt.</summary>
        public void PreviewBuild()
        {
            if (built) return;
            built = true;
            if (!CarCatalog.Ready) return;

            FillDealer();
            FillYard();
            FillMeet();
        }

        // ------------------------------------------------------------------
        //  the car meet
        // ------------------------------------------------------------------
        readonly System.Collections.Generic.List<(OnFoot.FootTarget hook, MeetRacer racer)> meetHooks =
            new System.Collections.Generic.List<(OnFoot.FootTarget, MeetRacer)>();

        /// <summary>
        /// A PARKING LOT FULL OF RACE CARS, on the nights the calendar says
        /// there is one (<see cref="CarMeets"/>).
        ///
        /// The dealership's rule again — the LOT is baked, what stands on it
        /// comes out of the save — except that here nothing is in the save but
        /// the date: the roster is seeded off the day, so the lot the player
        /// comes back to after a race is the lot they left, car for car. Any
        /// other block of any other day this does nothing and the lot is an
        /// empty car park, which is what it is.
        ///
        /// Each car is its driver. There is no figure standing beside it, for
        /// the reason the seller's driveway has none: the car is the thing you
        /// walk up to and the car is what you talk to.
        /// </summary>
        void FillMeet()
        {
            if (meetSpots == null || meetSpots.Length == 0 || S == null) return;
            // THE CLUBS' CARS (v23) take the far end of the lot, a few per club
            // meeting in this block; the regular crowd gives up those stalls.
            int clubSeats = FillClubCars();
            if (!CarMeets.OnNow(S)) return;

            foreach (var racer in CarMeets.Roster(S, S.day))
            {
                if (racer.seat < 0 || racer.seat >= meetSpots.Length - clubSeats) continue;
                var spot = meetSpots[racer.seat];
                if (spot == null || racer.spec == null) continue;
                var def = CarShell.DefFor(racer.spec);
                if (def == null) continue;
                // Seeded off the DRIVER, so their car is the same colour every
                // time the lot is rebuilt tonight.
                int skin = CarShell.SkinFor(def, racer.spec, racer.Key.GetHashCode());
                CarShell.Spawn(spot, def, skin, out Vector3 roof, widthMm: racer.spec.widthMm, spec: racer.spec);

                var go = new GameObject("MeetCarTarget");
                go.transform.SetParent(spot, false);
                // The roof line, never the axle midpoint: a hook aimed at road
                // height is one the tarmac stands in front of.
                var focus = new GameObject("Focus");
                focus.transform.SetParent(spot, false);
                focus.transform.localPosition = roof;

                var t = go.AddComponent<OnFoot.FootTarget>();
                t.range = 4.6f;
                t.focus = focus.transform;
                t.ignoreRoot = spot;
                meetHooks.Add((t, racer));
                RefreshMeetCar(t, racer);
            }
        }

        /// <summary>Club cars a club brings to its own meet.</summary>
        public const int ClubLotCars = 5;

        /// <summary>
        /// A club meeting in this block parks its members at the far end of
        /// the lot. Walking up to one is how the player JOINS (OnFoot.ClubScreen)
        /// - in a car the club takes - and, for a member, says where they
        /// stand. Returns how many stalls the clubs took.
        /// </summary>
        int FillClubCars()
        {
            var clubs = Clubs.MeetingAt(S.day, S.slotIndex);
            int seat = meetSpots.Length - 1, used = 0;
            foreach (var club in clubs)
            {
                var roster = Clubs.Roster(club);
                for (int k = 0; k < ClubLotCars && k < roster.Length && seat >= 0; k++, seat--, used++)
                {
                    var spot = meetSpots[seat];
                    var spec = Clubs.MemberCar(club, roster[k]);
                    if (spot == null || spec == null) continue;
                    var def = CarShell.DefFor(spec);
                    if (def == null) continue;
                    int skin = CarShell.SkinFor(def, spec, (club.id + roster[k]).GetHashCode());
                    CarShell.Spawn(spot, def, skin, out Vector3 roof, widthMm: spec.widthMm, spec: spec);
                    var go = new GameObject("ClubCarTarget");
                    go.transform.SetParent(spot, false);
                    var focus = new GameObject("Focus");
                    focus.transform.SetParent(spot, false);
                    focus.transform.localPosition = roof;
                    var t = go.AddComponent<OnFoot.FootTarget>();
                    t.range = 4.6f;
                    t.focus = focus.transform;
                    t.ignoreRoot = spot;
                    RefreshClubCar(t, club, roster[k], spec);
                }
            }
            return used;
        }

        void RefreshClubCar(OnFoot.FootTarget t, ClubDef club, string alias, CarSpec spec)
        {
            if (t == null || club == null) return;
            // The title is the DRIVER and the club - short, never cut (a walk-up
            // title has room for about fifty capitals, and a catalogue name
            // alone can be more); the car is on the line under it.
            t.title = alias + "  —  " + club.shortName + " CLUB";
            bool member = Clubs.IsMember(S, club);
            string no = Clubs.JoinRefusal(S, club);
            string car = spec != null ? spec.name : "a car";
            t.detail = car + ".  " + (member ? "Your club. You are #" + Clubs.PlayerRank(S, club) + " on the board."
                     : no == null ? club.rule.ToLowerInvariant() + (club.rule.EndsWith("MODELS") ? " only." : " cars only.")
                     : "Not today: " + no + ".");
            bool open = !member;
            t.action = open ? "TALK ABOUT JOINING" : "";
            t.verb = open ? "TALK" : "";
            t.onUse = open ? (System.Action)(() => OpenClub(t, club, alias, spec)) : null;
        }

        void OpenClub(OnFoot.FootTarget t, ClubDef club, string alias, CarSpec spec)
        {
            var screen = gameObject.AddComponent<OnFoot.ClubScreen>();
            screen.club = club;
            screen.alias = alias;
            screen.spec = spec;
            var walk = OnFoot.FirstPersonWalk.Current;
            if (walk != null) walk.enabled = false;
            screen.onClosed = () =>
            {
                if (walk != null) walk.enabled = true;
                RefreshClubCar(t, club, alias, spec);
                var foot = FindFirstObjectByType<OnFoot.FootScreen>();
                if (foot != null) foot.Invalidate();
                Destroy(screen);
            };
            screen.Open();
        }

        /// <summary>One driver's prompt, from the night as it stands. Rewritten
        /// when the page closes, because walking away from a driver you cannot
        /// afford the fuel to race is not the last word on it.</summary>
        void RefreshMeetCar(OnFoot.FootTarget t, MeetRacer racer)
        {
            if (t == null || racer == null) return;
            // CLIPPED. The walk-up title is 30pt bold in a 980-unit box with no
            // ellipsis mode, which is about fifty capitals — and the catalog
            // has names like "Subaru IMPREZA Sport Wagon WRX STi Version VI
            // (GF) `99", which with a driver's name in front ran off both
            // sides of a phone. The full name is on the page the prompt opens.
            string car = racer.spec != null ? racer.spec.name.ToUpperInvariant() : "A CAR";
            if (car.Length > 32) car = car.Substring(0, 31).TrimEnd() + "…";
            t.title = racer.IsRival ? "#" + racer.rivalRank + " " + racer.alias + "  —  " + car
                                    : racer.alias + "'S " + car;
            bool raced = CarMeets.AlreadyRaced(S, racer);
            bool done = CarMeets.RunsTonight(S) >= CarMeets.MaxRunsPerMeet;
            var track = racer.trackIndex >= 0 && racer.trackIndex < TrackCatalog.Count
                ? TrackCatalog.At(racer.trackIndex) : null;
            t.detail = raced ? "You have run them tonight. They are done with you."
                : done ? "Three runs is a night. Nobody else is lining up."
                : CarSpec.ToHp(racer.spec.hp) + " hp " + racer.spec.drv + "   ·   " + racer.Reputation +
                  "   ·   " + (track != null ? track.name : racer.style) +
                  "   ·   " + MenuKit.Money(CarMeets.PurseFor(S, racer));
            // Empty action = a label, not a control: FootInteractor will not
            // fire it and the thumb panel draws no button. A driver who has
            // been raced is scenery for the rest of the night.
            bool open = !raced && !done;
            t.action = open ? "CALL THEM OUT" : "";
            t.verb = open ? "CHALLENGE" : "";
            t.onUse = open ? (System.Action)(() => OpenMeet(t, racer)) : null;
        }

        /// <summary>Walk up and talk. Freezes the walker while the page is up
        /// and rewrites the hook on the way out — the wreck screen's contract.
        /// </summary>
        void OpenMeet(OnFoot.FootTarget t, MeetRacer racer)
        {
            var screen = gameObject.AddComponent<OnFoot.MeetScreen>();
            screen.racer = racer;
            screen.playerCar = player;
            var walk = OnFoot.FirstPersonWalk.Current;
            if (walk != null) walk.enabled = false;
            screen.onClosed = () =>
            {
                if (walk != null) walk.enabled = true;
                RefreshMeetCar(t, racer);
                var foot = FindFirstObjectByType<OnFoot.FootScreen>();
                if (foot != null) foot.Invalidate();
                Destroy(screen);
            };
            screen.Open();
        }

        void FillDealer()
        {
            var stock = S != null ? S.dealerLot : null;
            if (stock == null) return;
            // An empty lot on the first visit would be a shop that looks shut.
            if (stock.Count == 0) { CarMarket.RefreshLot(S); stock = S.dealerLot; }

            for (int i = 0; i < dealerSpots.Length && i < stock.Count; i++)
            {
                var spot = dealerSpots[i];
                if (spot == null) continue;
                var listing = stock[i];
                var spec = CarCatalog.Get(listing.specId);
                var def = CarShell.DefFor(spec);
                if (def == null) continue;
                // Seeded off the LISTING, not the slot, so the blue one stays
                // the blue one when the lot reshuffles around it.
                int skin = CarShell.SkinFor(def, spec, Viewings.KeyOf(listing).GetHashCode());
                CarShell.Spawn(spot, def, skin, out Vector3 roof, widthMm: spec != null ? spec.widthMm : 0, spec: spec);
                MakeDealerCarTarget(spot, listing, roof);
            }
        }

        /// <summary>
        /// The sticker in the windscreen, for a walk-up. Each car on the lot
        /// names itself, quotes its price and condition, and hands the player
        /// to sales — which is the answer to "I can't inspect or talk to
        /// dealer about their cars": the car IS the way in now, not just the
        /// showroom door forty metres away.
        /// </summary>
        void MakeDealerCarTarget(Transform spot, CarListing listing, Vector3 roof)
        {
            var go = new GameObject("DealerCarTarget");
            go.transform.SetParent(spot, false);
            // Aim at the roof line, not the axle midpoint — the same rule every
            // car hook in the game follows, because a hook aimed at road height
            // is one the tarmac stands in front of.
            var focus = new GameObject("Focus");
            focus.transform.SetParent(spot, false);
            focus.transform.localPosition = roof;

            var t = go.AddComponent<OnFoot.FootTarget>();
            t.range = 4.6f;
            t.focus = focus.transform;
            t.ignoreRoot = spot;
            t.title = (string.IsNullOrEmpty(listing.displayName)
                          ? "A CAR FOR SALE" : listing.displayName).ToUpperInvariant();
            t.detail = MenuKit.Money(listing.price) + "   ·   " +
                       LifeRules.ConditionLabel(listing.cond) + "   ·   " +
                       listing.odoMiles.ToString("N0") + " mi" +
                       (string.IsNullOrEmpty(listing.problem)
                           ? "" : "   ·   " + listing.problem);
            t.action = "TALK TO SALES ABOUT IT";
            t.verb = "TALK";
            t.onUse = () => TownExit.GoHome(player, "dealer");
        }

        void FillYard()
        {
            if (yardSpots.Length == 0) return;
            // Off the WEEK, not off Random: the yard's own shelves turn over on
            // day-, week- and month-length clocks, and scenery that reshuffled
            // every time the player drove past would be the one thing in town
            // that never held still.
            var rng = new System.Random((S != null ? S.day / 7 : 0) * 7919 + 13);
            var all = CarCatalog.All;

            // THE SHELVES DECIDE THE STRIPPING. Wheels and tyres in the stock
            // are wheels and tyres off these cars: two stripped corners per
            // tyre-lane part the yard is selling, floored at three so the
            // compound never reads as a car park even on a lean week.
            int tyreParts = 0;
            if (S != null && S.junkyard != null)
                foreach (var p in S.junkyard)
                {
                    if (p == null) continue;
                    if (p.stat == "tires" || p.upgradeKind == "tires") tyreParts++;
                }
            int stripBudget = Mathf.Max(3, tyreParts * 2);

            for (int i = 0; i < yardSpots.Length; i++)
            {
                var spot = yardSpots[i];
                if (spot == null) continue;
                var spec = all[rng.Next(all.Count)];
                var def = CarShell.DefFor(spec);
                if (def == null) continue;

                // Which corners this one has lost. SPREAD across the yard
                // rather than gutting the first car: each shell rolls whether
                // it has been picked at all (about two in three have), then
                // loses one or two corners while the budget lasts — up to
                // three on a bad week, so even a picked-over wreck keeps one
                // wheel to sit crooked on.
                int mask = 0;
                if (stripBudget > 0 && rng.Next(3) != 0)
                {
                    int want = Mathf.Min(stripBudget, 1 + (rng.Next(4) == 0 ? 2 : rng.Next(2)));
                    for (int k = 0; k < 6 && want > 0; k++)
                    {
                        int wheel = rng.Next(4);
                        if ((mask & (1 << wheel)) != 0) continue;
                        mask |= 1 << wheel;
                        stripBudget--;
                        want--;
                    }
                }

                // SOLID now. "A box collider round it would be something a
                // player on foot catches on" held right up until the player
                // could walk the yard — at which point ghosting through a
                // dead Charger reads as the yard not being there at all
                // ("I am also walk through the cars"). A wreck you can lean
                // on is a wreck; a hologram is a bug.
                CarShell.Spawn(spot, def, rng.Next(8), out Vector3 roof, solid: true,
                               missingWheels: mask, blockMat: blockMaterial, widthMm: spec != null ? spec.widthMm : 0);
                MakeWreckTarget(spot, i, spec, roof);
            }
        }

        /// <summary>
        /// The walk-up offer on one wreck: get under it, and see what is left.
        ///
        /// The prompt is deliberately a DOOR rather than a shop. It used to be
        /// the whole transaction — one part, named, priced and pulled off the
        /// two lines of a walk-up hook — which is what "looking at the car only
        /// gave me one part to pull, it didn't require an inspection" was. A car
        /// has more than one part on it and a yard is somewhere you SEARCH, so
        /// the hook opens <see cref="OnFoot.WreckScreen"/> and the searching
        /// happens there.
        /// </summary>
        void MakeWreckTarget(Transform spot, int wreckIndex, CarSpec donor, Vector3 roof)
        {
            var go = new GameObject("WreckTarget");
            go.transform.SetParent(spot, false);
            var focus = new GameObject("Focus");
            focus.transform.SetParent(spot, false);
            focus.transform.localPosition = roof;

            var t = go.AddComponent<OnFoot.FootTarget>();
            t.range = 4.4f;
            t.focus = focus.transform;
            t.ignoreRoot = spot;
            RefreshWreck(t, wreckIndex, donor);
        }

        /// <summary>Rewrite one wreck's prompt from the save as it stands.
        /// Called at spawn and again every time the screen closes, because
        /// pulling something changes what the car has left on it.</summary>
        void RefreshWreck(OnFoot.FootTarget t, int wreckIndex, CarSpec donor)
        {
            if (t == null) return;
            string donorName = donor != null && !string.IsNullOrEmpty(donor.name)
                ? donor.name.ToUpperInvariant() : "SOMETHING";
            t.title = "WRECKED " + donorName;

            var s = S;
            if (s == null)
            {
                t.detail = "Dead, and going nowhere.";
                t.action = "";
                t.verb = "";
                t.onUse = null;
                return;
            }

            if (!Junkyard.WreckLookedOver(s, wreckIndex))
            {
                // Nothing is named before the walk-round. The yard does not
                // hand you an inventory through the windscreen.
                t.detail = "Nobody has been over this one. Hood down, wheels on.";
                t.action = "GET UNDER IT";
                // LOOK, not GET UNDER: the button is about what the press
                // opens (the wreck screen, a search) and the sentence says how.
                t.verb = "LOOK";
            }
            else
            {
                int left = Junkyard.WreckPartsLeft(s, wreckIndex);
                t.detail = left > 0
                    ? left + (left == 1 ? " part" : " parts") +
                      " still on it, yours for the pulling."
                    : "Picked clean. The crusher gets it next week.";
                t.action = left > 0 ? "PULL SOMETHING OFF IT" : "LOOK AGAIN";
                t.verb = left > 0 ? "PULL" : "LOOK";
            }

            t.onUse = () => OpenWreck(t, wreckIndex, donor);
        }

        /// <summary>
        /// Crouch down at one shell.
        ///
        /// Freezes the walker while the page is up — the same contract the
        /// forecourt's shop keeps — and rewrites the hook on the way out,
        /// because what is left on the car is exactly what the prompt is about.
        /// The component is added and destroyed per visit rather than kept:
        /// eight shells each holding a dead screen is eight canvases waiting to
        /// be rebuilt out of a save that has moved on.
        /// </summary>
        void OpenWreck(OnFoot.FootTarget t, int wreckIndex, CarSpec donor)
        {
            var screen = gameObject.AddComponent<OnFoot.WreckScreen>();
            screen.wreck = wreckIndex;
            screen.donorName = t.title;
            screen.donorSpecId = donor != null ? donor.id : "";
            var walk = OnFoot.FirstPersonWalk.Current;
            if (walk != null) walk.enabled = false;
            screen.onClosed = () =>
            {
                if (walk != null) walk.enabled = true;
                RefreshWreck(t, wreckIndex, donor);
                var foot = FindFirstObjectByType<OnFoot.FootScreen>();
                if (foot != null) foot.Invalidate();
                Destroy(screen);
            };
            screen.Open();
        }
    }
}
