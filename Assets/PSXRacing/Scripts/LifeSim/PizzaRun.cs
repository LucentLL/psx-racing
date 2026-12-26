using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// The delivery errand as a JOURNEY, stitched across three scenes: drive
    /// from home to the shop, walk in and take the order, carry it back out to
    /// the car, drive it to the edge of town, and only then start the run.
    ///
    /// The owner's ask, verbatim: "player should drive from home to pizzeria,
    /// then pick up pizza, drive to part of map, a new menu to Random Race to
    /// deliver." Before this, GO TO WORK teleported straight to the counter and
    /// the shop door launched the race directly — the commute and the loaded
    /// drive across town, the two halves that make it a delivery JOB rather
    /// than a menu, never happened.
    ///
    /// A static mailbox like <see cref="RaceHandoff"/> and for the same reason:
    /// every hop here is a scene load, and these fields are the only thread
    /// through them. Dying on an app kill is fine — an errand abandoned mid-way
    /// just never happened, which is also RaceHandoff's contract.
    /// </summary>
    public static class PizzaRun
    {
        // ---- the commute out ----
        // DriveToShop was "GO TO WORK was pressed at home", and the town's cue
        // read it to point at the shop. It is gone with the button that set it:
        // the house has one door out (DRIVE) and declares nothing, so the town
        // asks the clock instead — TownWorld.CanTakeARun. An intent set in one
        // block and read in another has to be cleared everywhere that block can
        // end, and it was not; LifeRules.Sleep carried the patch for the case
        // that was reported.
        //
        // ArrivedAtShop was the second half of a two-hop commute — drive to
        // town, bounce off the front end, land in a walk-in shop scene. The
        // shift is taken in the town's own pizzeria now, so there is no second
        // hop and nothing to remember between them.

        // ---- the order on the seat ----
        /// <summary>An order is in the car, in town, on its way to the drop.
        /// While true the road ends launch the run (TownEdge) and the shop door
        /// takes the order back.</summary>
        public static bool Carrying;
        /// <summary>The town should spawn the car at the shop's kerb — the
        /// player just walked out of the shop, and respawning them at home
        /// would teleport the commute they drove ten minutes ago.</summary>
        public static bool SpawnAtShop;

        /// <summary>GO TO WORK was pressed at home: the town opens with his car at the curb and him inside, at the counter. TownWorld
        /// reads it; <see cref="AtWork"/> is what is left for the room.</summary>
        public static bool GoingToWork;
        /// <summary>He has just been stood at the counter to work: the shop's computer opens by itself and clears it.</summary>
        public static bool AtWork;
        /// <summary>There is a computer in the shop that shows the orders, the way there and the print button.</summary>
        public static bool ShopComputer;

        /// <summary>The ticket, rolled at the counter. Same fields PizzaShift
        /// used to pour straight into RaceHandoff; they wait here now because
        /// the race no longer starts at the shop door.</summary>
        public static int[] Toppings;
        /// <summary>Two litre bottles riding with the order. Cosmetic and
        /// physical, never scored — see PizzaCargo.BuildBottle.</summary>
        public static int Bottles;
        public static int Pay;
        public static int TrackIndex = -1;
        public static float ParSeconds;
        /// <summary>How far round the lap the door is, 0-1 of a circuit —
        /// rolled at the counter with the venue, because the par the player
        /// is quoted there is sized to it. A full lap when nothing set it.
        /// See RaceHandoff.DeliveryDropFraction.</summary>
        public static float DropFraction = 1f;
        /// <summary>The hour the shift left the counter, captured BEFORE the
        /// slot was spent — spending the last slot rolls the day, and a run
        /// collected at night must not arrive in tomorrow's morning light.</summary>
        public static int TodIndex;

        /// <summary>What is left of the pizza after the drive across town,
        /// 0-1. Read off the live cargo on the way out; the race grades the
        /// drop against the WORSE of this and its own leg, so a box thrown on
        /// the floor on Main Street stays thrown.</summary>
        public static float CarryCondition = 1f;
        /// <summary>The share of the order still edible across town (2026-10-02).</summary>
        public static float CarryConsumable = 1f;
        /// <summary>Whether the car hit anything on that drive. Latched by
        /// TownWorld beside <see cref="CarryCondition"/> and handed to the
        /// race with it, because an order can only be REFUSED if something was
        /// hit while it was aboard — see LifeRules.ScoreDelivery — and "aboard"
        /// starts at the shop's kerb, not on the grid.</summary>
        public static bool CarryHit;
        /// <summary>A CAR-MEET ORDER (Clubs.MeetOrderFor): the club whose
        /// garage night this order is for, or empty. Driven well, the club
        /// asks the player in.</summary>
        public static string MeetClub = "";

        // ---- a drop in the town's own neighbourhood (owner 2026-11-14) ----
        // "Delivering pizza is no longer a race track, but to a random house in
        // the neighborhood." On the merged town map the order goes to one of
        // the neighbours' doors (TownWorld.dropDoors) instead of a venue:
        // TrackIndex stays -1 and the par is the drive's own (ParSeconds).
        /// <summary>Which of the town's drop doors, or -1 for a race-track run.</summary>
        public static int DropHouse = -1;
        /// <summary>Its address, for the cue, the toast and the done panel.</summary>
        public static string DropName = "";
        /// <summary>The run's clock, counted by TownWorld while the order is
        /// aboard and the car has not yet stopped at the house. A static so a
        /// hop through a shop page mid-run does not reset it.</summary>
        public static float LocalSeconds;
        /// <summary>The car has stopped at the house: the clock is held until
        /// it drives away again or the order is handed over.</summary>
        public static bool LocalArrived;
        /// <summary>An order is aboard and it is going to a house in town.</summary>
        public static bool LocalDrop => Carrying && DropHouse >= 0;

        // ---- an order for a business, and a special delivery (round RELATIONS, 2026-12-13) ----
        /// <summary>The place the order on the seat is for (Places id), or empty
        /// for a neighbour's house. Rolled at the counter (Relations.RollOrder).</summary>
        public static string DropPlace = "";
        /// <summary>A SPECIAL DELIVERY: to an address that is not on the
        /// player's map; DropPlace is the hidden shop behind it.</summary>
        public static bool Special;
        /// <summary>A drop door index at or above this is a business's own door
        /// on the town's map (TownWorld), not one of the neighbours' doors.</summary>
        public const int OwnDoorBase = 1000;

        // ---- the shift in town (owner, PC37: "it doesn't give me an option to
        // complete shift") ----
        /// <summary>
        /// Clocked on at Tony's in the town and not yet clocked off: the
        /// counter hands over the NEXT run without clocking on again, and the
        /// shift's blocks are spent when it ENDS (END SHIFT, TownWorld) rather
        /// than up front at the counter — so an END DRIVE part-way through a
        /// shift costs the one block any drive costs, never the whole shift on
        /// top of it. Survives scene hops inside the trip; ended by any arrival
        /// home (LifeHomeScreen) and by END SHIFT.
        /// </summary>
        public static bool ShiftOn;
        public static void BeginShift() { ShiftOn = true; }
        public static void EndShift() { ShiftOn = false; ClearOrders(); }
        /// <summary>The town is left: a shift nobody clocked on to has no orders.</summary>
        public static void LeftTown() { if (!ShiftOn && !Carrying) ClearOrders(); }

        // ---- the shift's orders (owner, 2026-12-25: "a computer at the restaurant, so the player can view the directions,
        // location of business, and print out"; TownWorld rolls and hands them out, the shop's computer and the phone show them) ----
        public enum OrderState { Up, Out, Done, Lost }

        /// <summary>One order of the shift. Rolled once (TownWorld.NextOrder), before anybody asks for it: the counter, the
        /// shop's computer and the phone all speak of the same one.</summary>
        public sealed class Order
        {
            /// <summary>1 for the shift's first.</summary>
            public int number = 1;
            public OrderState state = OrderState.Up;
            /// <summary>It was taken on the phone.</summary>
            public bool byPhone;
            public int[] toppings = new int[0];
            public int bottles, pay;
            /// <summary>The quote, in seconds.</summary>
            public float par;
            /// <summary>A door in town (TownWorld.dropDoors, or OwnDoorBase); -1 = a run to a race track, as it was before the town had houses.</summary>
            public int house = -1;
            public int track = -1;
            public float fraction = 1f;
            /// <summary>What the ticket calls it, the street address (empty for a business at its own door), and where the door stands on the map.</summary>
            public string name = "", address = "";
            public Vector2 at;
            /// <summary>The business (Places id) or empty; a special delivery; the club whose garage night it is, or empty.</summary>
            public string place = "", club = "";
            public bool special;
            /// <summary>The hour it was rolled at, and once it is delivered: the run's seconds and the tip.</summary>
            public float seconds;
            public int tip;
            public int Boxes => toppings != null ? toppings.Length : 0;
        }

        /// <summary>The shift's orders, the oldest first: delivered, on the seat, waiting.</summary>
        public static readonly List<Order> Orders = new List<Order>();
        /// <summary>The order that waits at the counter, or null.</summary>
        public static Order Waiting { get { foreach (var o in Orders) if (o.state == OrderState.Up) return o; return null; } }
        /// <summary>The order on the seat, or null.</summary>
        public static Order Aboard { get { foreach (var o in Orders) if (o.state == OrderState.Out) return o; return null; } }

        /// <summary>The order on the seat has reached its door.</summary>
        public static void Delivered(float seconds, int tip)
        {
            var o = Aboard;
            if (o == null) return;
            o.state = OrderState.Done; o.seconds = seconds; o.tip = tip;
        }

        /// <summary>The shift is over. What a special delivery or a club's order used up when it was rolled is given back when
        /// nobody took it: it comes with the next shift instead of never.</summary>
        static void ClearOrders()
        {
            var w = Waiting;
            var s = LifeSimManager.Loaded;
            if (w != null && s != null)
            {
                if (w.special && s.relations != null) s.relations.forceSpecial = true;
                else if (!string.IsNullOrEmpty(w.club) && string.IsNullOrEmpty(s.nextMeetOrderClub)) s.nextMeetOrderClub = w.club;
            }
            Orders.Clear();
        }

        public static void ClearRun()
        {
            foreach (var o in Orders) if (o.state == OrderState.Out) o.state = OrderState.Lost;   // (Delivered() came first when it was)
            MeetClub = "";
            DropPlace = "";
            Special = false;
            DropHouse = -1;
            DropName = "";
            LocalSeconds = 0f;
            LocalArrived = false;
            Carrying = false;
            SpawnAtShop = false;
            Toppings = null;
            Bottles = 0;
            Pay = 0;
            TrackIndex = -1;
            ParSeconds = 0f;
            DropFraction = 1f;
            TodIndex = 0;
            CarryCondition = 1f;
            CarryConsumable = 1f;
            CarryHit = false;
        }

        public static void ClearAll() => ClearRun();

        /// <summary>Take the order at the shop counter's door: everything the
        /// run needs to know later, banked before the town leg begins.</summary>
        public static void StartRun(int[] toppings, int bottles, int pay, int trackIndex,
                                    float parSeconds, int todIndex, float dropFraction)
        {
            Toppings = toppings;
            Bottles = bottles;
            Pay = pay;
            TrackIndex = trackIndex;
            ParSeconds = parSeconds;
            DropFraction = dropFraction;
            TodIndex = todIndex;
            CarryCondition = 1f;
            CarryConsumable = 1f;
            CarryHit = false;
            Carrying = true;
            SpawnAtShop = true;
            DropPlace = "";
            Special = false;
            // A track run until somebody names a house (TownWorld.MakeLocalDrop).
            DropHouse = -1;
            DropName = "";
            LocalSeconds = 0f;
            LocalArrived = false;
        }

        /// <summary>
        /// The key actually turning: the race scene, loaded from the edge of town.
        ///
        /// This is PizzaShift.Drive's old tail, moved wholesale. It must run
        /// AFTER the town leg has been banked (the deliverrun hop through the
        /// front end does that), because ClearAll here wipes the handoff — the
        /// same reason the pizzeria door has always routed via scene 0.
        ///
        /// The slot and the attendance are NOT spent here. Both were banked at
        /// the shop door when the order left the counter: the shift costs the
        /// evening whether or not the box arrives, and charging again at the
        /// junction would make one drop eat two thirds of a day.
        /// </summary>
        /// <returns>False when nothing was loaded — nothing to launch, or a
        /// drop at a venue this build does not carry. The caller draws a page;
        /// a LoadScene on a scene the build lacks is a black screen.</returns>
        public static bool LaunchDelivery(LifeState S)
        {
            if (!FillDeliveryHandoff(S)) return false;

            int track = TrackIndex;
            int scene = TrackCatalog.SceneIndex(track);
            if (!TrackCatalog.SceneShipped(scene)) return false;
            ClearRun();
            LifeSimManager.Save();
            return TrackCatalog.TryLoadScene(scene, TrackCatalog.At(track).id);
        }

        /// <summary>
        /// The request half of <see cref="LaunchDelivery"/>: everything the
        /// race scene needs to know, written into RaceHandoff, and nothing
        /// loaded. Split out so the self-test can drive a ticket through the
        /// real fill and read the handoff back — the two fields the sprint and
        /// the rolling start ride on cross a scene load as statics, and a
        /// static nobody wrote is a static nobody notices until the next race
        /// starts part-way round its first lap.
        /// </summary>
        /// <returns>False when there is nothing to launch: no save, no car, or
        /// no order in the car. The run is cleared on the way out.</returns>
        public static bool FillDeliveryHandoff(LifeState S)
        {
            if (S == null) return false;
            var car = S.ActiveCar;
            if (car == null || !Carrying) { ClearRun(); return false; }
            // Re-rolled, too, when the drop is not a venue this build carries.
            if (!TrackCatalog.Offered(TrackIndex))
                TrackIndex = LifeRules.DeliveryTrackIndex(S);

            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.Delivery = true;
            RaceHandoff.Solo = true;
            RaceHandoff.IsPractice = true;   // no purse, no rep, no rival ladder
            RaceHandoff.DeliveryPay = Pay;
            RaceHandoff.OrderToppings = Toppings;
            RaceHandoff.OrderBoxes = Toppings != null ? Toppings.Length : 1;
            RaceHandoff.OrderBottles = Bottles;
            RaceHandoff.CarId = S.activeCar;
            RaceHandoff.CarSpecId = car.specId;
            RaceHandoff.TrackIndex = TrackIndex;
            RaceHandoff.TimeOfDayIndex = TodIndex;
            RaceHandoff.StartFuelPct = car.fuel;
            RaceHandoff.CarryCondition = Mathf.Clamp01(CarryCondition);
            RaceHandoff.CarryConsumable = Mathf.Clamp01(CarryConsumable);
            RaceHandoff.CarryHit = CarryHit;
            RaceHandoff.DeliveryMeetClub = MeetClub ?? "";
            // The shape of the run. The fraction was rolled with the venue at
            // the counter and the par quoted there was sized to it, so the
            // race has to end where the quote said it would; and the car
            // arrives at the venue's own limit rather than at a standing
            // start — a delivery driver does not turn the key at the junction.
            RaceHandoff.DeliveryDropFraction = DropFraction;
            RaceHandoff.RollingStartKmh = TrackCatalog.All[TrackIndex].speedLimitKmh;

            LifeHomeScreen.FillCarRequestFor(S);
            return true;
        }

        /// <summary>
        /// The order never made it: handed back at the counter, or left to go
        /// cold when the player parked up for the night. The shift was still
        /// worked — the slot and the attendance stay spent, which is what an
        /// evening spent driving a pizza nowhere costs.
        /// </summary>
        public static void AbandonRun(LifeState S, string why)
        {
            if (!Carrying) { ClearRun(); return; }
            ClearRun();
            if (S != null)
                S.calendarLog.Add(LifeRules.LogDate(S.day) + ": " +
                                  (string.IsNullOrEmpty(why) ? "the delivery never went out" : why));
        }
    }
}
