using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE HOUSE MENU (owner, 2026-12-13): MY CARS, INVENTORY, COMPUTER, PHONE
    /// beside MAIN. The computer is a 1990s desktop with the city map on it;
    /// a place on the map opens its web page; a web page shows stock and a
    /// phone number and sells nothing; the phone does the booking.
    ///
    /// One switch, a LAB row (LabSwitches "homemenu"): ON = the new tabs,
    /// OFF = MAIN | MY CARS | STORED WHEELS | NEWS as before. The pages behind
    /// both are the same pages; only the strip and the way BACK differ.
    /// PSX_HOMEMENU=0 holds it off for a tool.
    /// </summary>
    public static class HomeMenu
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_HOMEMENU") != "0";
    }

    /// <summary>What a place IS decides its web page and its phone options.</summary>
    public enum PlaceKind { Paper, Dealer, Junkyard, Mechanic, Paint, Club, Event, Hidden, Tow, Taxi, EventBoard, Insurer, Magazine, Strip, Dyno, Clothes, Wheels, Boss, Rival, Seller, Buyer }

    /// <summary>
    /// THE TOW TRUCK AND THE TAXI ON THE PHONE (owner, 2026-12-13: "Useful
    /// things to Call with Phone are Tow Truck ... Or player can call for taxi
    /// from home to location ... This allows player to perform actions
    /// without currently owning (or having an available car). ... Towing can
    /// also bring gas").
    ///
    /// THE PRICES, in one place, to be changed here:
    ///   - the cab: <see cref="TaxiReturnFare"/>, the house to a counter (the
    ///     dealership, the mechanic, the paint shop, the yard) and home again
    ///     (NEW with this round: 1999, about $1.60 a mile, six miles each way);
    ///   - the tow truck's hook-up and its fuel call-out are the game's own
    ///     and are NOT set here: CareerDrive.TowHookUp ($55, charged by a
    ///     shop's repair on a car that cannot be driven) and
    ///     LifeRules.FuelCallOutFee ($40, plus the fuel).
    /// The cab's trip takes the block, as a drive across town does. Both are
    /// paid to the driver when he comes (owner, 2026-12-13: nothing is bought
    /// over the computer or the phone; money changes hands in person).
    /// </summary>
    public static class HomeCalls
    {
        public const string TowName = "HOOK & HAUL TOWING";
        public const string TaxiName = "NIGHT OWL CAB CO.";
        public const int TaxiBaseFare = 20;
        /// <summary>The fare as the cab company charges it to THIS player: the
        /// list fare by the standing with it (round RELATIONS; Relations.Price).</summary>
        public static int TaxiReturnFare => Relations.PriceNow("taxi", TaxiBaseFare);

        /// <summary>The block (Duty.Ord) the cab set the player down in, or -1,
        /// and the page of the counter it set them down at. They came with no
        /// car, so the dealer's lot has no car of theirs to appraise or take in
        /// part exchange. Statics: a test drive off the lot is a scene load.</summary>
        public static int TaxiVisitOrd = -1;
        public static string TaxiVenue = "";
        /// <summary>The place (Places id) the cab set the player down at.</summary>
        public static string TaxiPlaceId = "";

        // =================== THE SHOPS (v32): every number of this round ===================
        /// <summary>The cab from a shop to the house, one way, after leaving a
        /// car there (NEW, v32: half the return fare).</summary>
        public const int TaxiOneWayFare = 10;
        /// <summary>The insurer's roadside cover: FULL cover on the car includes
        /// this many free call-outs (a tow or fuel brought) a calendar month,
        /// for the whole household; LIABILITY includes none (NEW, v32).</summary>
        public const int RoadsideFreePerMonth = 2;
        public const string InsurerName = "CROWN STATE MUTUAL";

        /// <summary>
        /// THE ONE COUNTER PRICE: what a job at a service place costs there,
        /// from the game's own base price. Today it is the base price for every
        /// place; a per-place factor (a better deal for a regular) goes HERE.
        /// Every price the counter shows and charges for services, cooling,
        /// inspections and paint goes through it (LifeRules.ServiceCost).
        /// </summary>
        public static int PlacePrice(string placeId, int basePrice) =>
            string.IsNullOrEmpty(placeId) ? basePrice : Relations.PriceNow(placeId, basePrice);   // integrate1: the standing's factor (and a hidden shop's own)

        /// <summary>
        /// integrate1: the place whose price a job of this venue code is quoted
        /// at for this car - the service place it stands at when that place
        /// does this work, or the shop it was driven to, or else the ordinary
        /// shop of that kind (DELMAR AUTO, COLOURWORKS, CRESTLINE MOTORS).
        /// </summary>
        public static string PricePlaceFor(OwnedCar car, int venue)
        {
            if (car == null || venue <= CarWhere.VenueDiy) return "";
            if (HomeMenu.On)
            {
                var st = Places.ById(car.standAt);
                if (CarWhere.IsServicePlace(st) && CarWhere.VenueOfKind(st.kind) == venue) return st.id;
                if (Town.TownReturn.Pending && Town.TownReturn.CarId == car.id)
                {
                    var p = CarWhere.PlaceOfName(Town.TownReturn.VenueName);
                    if (p != null && CarWhere.VenueOfKind(p.kind) == venue) return p.id;
                }
            }
            return CarWhere.DefaultPlaceId(venue);
        }

        /// <summary>The tow company's hook-up as it charges this player
        /// (CareerDrive.TowHookUp by its standing, as the cab and the fuel).</summary>
        public static int TowFee => Relations.PriceNow("tow", CareerDrive.TowHookUp);

        /// <summary>The place a car stands at, or the shop it was driven to; "" at home.</summary>
        public static string PriceCarPlaceId(OwnedCar car)
        {
            if (!HomeMenu.On || car == null) return "";
            if (!string.IsNullOrEmpty(car.standAt)) return car.standAt;
            if (Town.TownReturn.Pending && Town.TownReturn.CarId == car.id)
            {
                var p = CarWhere.PlaceOfName(Town.TownReturn.VenueName);
                if (p != null) return p.id;
            }
            return "";
        }

        /// <summary>The cab to a place and back (fare, block), standing the
        /// player at its counter page. Returns the refusal or null.</summary>
        public static string TaxiToPlace(LifeState s, Place p, string page)
        {
            string no = TaxiTo(s, page, p != null ? p.name : "");
            if (no == null) TaxiPlaceId = p != null ? p.id : "";
            return no;
        }

        // ---- the tow truck, both ways ----

        /// <summary>Where the truck can take this car, or why not. dest = a
        /// service place's id, or "" for home.</summary>
        public static string TowRefusal(LifeState s, OwnedCar car, string dest, bool insured = false)
        {
            if (s == null || car == null) return "no car";
            var job = CarWhere.AwayJob(s, car);
            if (job != null) return "it is in the shop - " + CarWhere.ReadyLabel(s, car).ToLowerInvariant();
            var st = CarWhere.StandPlace(s, car);
            if (string.IsNullOrEmpty(dest) && st == null) return "it is at home";
            if (st != null && st.id == dest) return "it is there already";
            if (!string.IsNullOrEmpty(dest) && (!CarWhere.IsServicePlace(Places.ById(dest)) || !Places.IsKnown(s, dest))) return "nowhere to take it";
            if (insured) return RoadsideRefusal(s, car);
            int fee = TowFee;
            return s.money < fee ? "need " + MenuKit.Money(fee) : null;
        }

        /// <summary>
        /// THE TOW: the car goes on the truck to a service place, or home from
        /// where it stands. The game's hook-up fee (CareerDrive.TowHookUp; the
        /// shops are inside its included miles) is paid to the driver, or the
        /// insurer's cover takes it. No block of the player's day: the driver
        /// takes the car. Returns the refusal or null.
        /// </summary>
        public static string Tow(LifeState s, OwnedCar car, string dest, bool insured = false)
        {
            string no = TowRefusal(s, car, dest, insured);
            if (no != null) return no;
            string payLine;
            if (insured) { UseRoadside(s); payLine = "on the insurer"; }
            else { int fee = TowFee; s.money -= fee; payLine = MenuKit.Money(fee); }
            var p = Places.ById(dest);
            ShopTalk.Leaving(s, car);   // v36: its shop is paid before the truck pulls out
            car.standAt = p != null ? p.id : "";
            ShopTalk.Arrived(s, car);   // v36: the shop it comes to knows it is there
            if (p != null) CarWhere.HandOver(s, car);
            else if (s.ActiveCar == null || CarWhere.Away(s, s.ActiveCar)) s.activeCar = car.id;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": " + car.displayName + " towed " +
                                  (p != null ? "to " + PhoneTalk.Sentence(p.name) : "home") + " - " + payLine);
            return null;
        }

        // ---- the insurer's roadside line ----

        static int MonthKey(LifeState s)
        {
            var d = LifeRules.DateOf(Mathf.Max(1, s.day));
            return d.Year * 12 + d.Month;
        }

        /// <summary>Free call-outs left this month (0 when not covered).</summary>
        public static int RoadsideLeft(LifeState s)
        {
            if (s == null) return 0;
            int used = s.roadsideMonth == MonthKey(s) ? s.roadsideUsed : 0;
            return Mathf.Max(0, RoadsideFreePerMonth - used);
        }

        /// <summary>Why the insurer will not send the truck for this car, or null.</summary>
        public static string RoadsideRefusal(LifeState s, OwnedCar car)
        {
            if (s == null || car == null) return "no car";
            if (!Insurance.On) return "no policy holds roadside cover";
            if (Insurance.CoverOf(s, car) != Insurance.Full) return "liability cover has no roadside help";
            if (RoadsideLeft(s) <= 0) return "this month's " + RoadsideFreePerMonth + " call-outs are used";
            return null;
        }

        static void UseRoadside(LifeState s)
        {
            int k = MonthKey(s);
            if (s.roadsideMonth != k) { s.roadsideMonth = k; s.roadsideUsed = 0; }
            s.roadsideUsed++;
        }

        /// <summary>Fuel brought by the insurer: the call-out and the fuel on
        /// the cover. Returns the refusal or null.</summary>
        public static string BringFuelInsured(LifeState s, OwnedCar car)
        {
            if (s == null || car == null) return "no car";
            if (CarWhere.Away(s, car)) return "the car is at a shop";
            if (car.fuel >= 99.5f) return "the tank is full";
            string no = RoadsideRefusal(s, car);
            if (no != null) return no;
            UseRoadside(s);
            car.fuel = 100f;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": fuel brought - on the insurer");
            return null;
        }

        // =================== ROUND MENU-OPEN (2026-12-13): every number and rule ===================
        //   - THE INSURER ON THE ROAD: the same cover as its phone line (FULL cover,
        //     RoadsideFreePerMonth call-outs a calendar month for the household).
        //   - THE SWAP at a counter: no fee; the car left behind stands there with no job.
        //   - (The yard's hold: Junkyard.HoldDays / HoldLapsePoints.)

        /// <summary>
        /// THE INSURER ON THE ROAD (owner, 2026-12-13): the pause menu's CALL TOW
        /// TRUCK and CALL FUEL TRUCK are on the policy when this car has FULL
        /// cover and a call-out is left this month. House menu on only (LAB
        /// homemenu OFF: the seat pays, as before).
        /// </summary>
        public static bool RoadCovered(LifeState s, OwnedCar car) =>
            HomeMenu.On && s != null && car != null && RoadsideRefusal(s, car) == null;

        /// <summary>"COVERED - 1 OF 2 LEFT": what the row says before it is pressed (the
        /// count is the calendar month's; THIS MONTH does not fit the pause menu's
        /// 420-unit row at the 20-unit floor, and the diary line says it).</summary>
        public static string RoadCoverWords(LifeState s) =>
            "COVERED - " + RoadsideLeft(s) + " OF " + RoadsideFreePerMonth + " LEFT";

        /// <summary>The call-out is taken on the policy: one off the month's
        /// count, nothing from the wallet, a line in the diary.</summary>
        public static void UseRoadCover(LifeState s, string what)
        {
            if (s == null) return;
            UseRoadside(s);
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": " + what + " - on the insurer (" +
                                  RoadsideLeft(s) + " of " + RoadsideFreePerMonth + " call-outs left this month)");
        }

        /// <summary>
        /// COLLECT A CAR BY ARRIVING IN ANOTHER ONE (owner, 2026-12-13): the
        /// player drove <paramref name="driven"/> to the place where
        /// <paramref name="waiting"/> stands ready. Why the swap cannot be made, or null.
        /// </summary>
        public static string SwapRefusal(LifeState s, OwnedCar waiting, OwnedCar driven, Place here)
        {
            if (s == null || waiting == null || driven == null || here == null || waiting == driven) return "no car";
            if (!Town.TownReturn.Pending || Town.TownReturn.CarId != driven.id) return "you did not drive in";
            if (!CarWhere.WaitingAt(s, waiting) || !CarWhere.CarAt(s, waiting, here)) return "nothing to pick up";
            if (CarWhere.StandPlace(s, driven) != null || CarWhere.AwayJob(s, driven) != null) return "the car you came in is booked in";
            if (LifeRules.CannotMove(waiting)) return "it won't drive: call the tow truck";
            return null;
        }

        /// <summary>
        /// THE SWAP: the waiting car is driven home, the car the player came in
        /// stays at this place with no job (fetched later by cab or tow). Nobody
        /// drives two cars. The trip into town ends; it already cost its block.
        /// </summary>
        public static string SwapAndDriveHome(LifeState s, OwnedCar waiting, OwnedCar driven, Place here)
        {
            string no = SwapRefusal(s, waiting, driven, here);
            if (no != null) return no;
            ShopTalk.Leaving(s, waiting);   // v36: the bill
            driven.standAt = here.id;
            waiting.standAt = "";
            ShopTalk.Arrived(s, driven);
            s.activeCar = waiting.id;
            Town.TownReturn.Clear();
            LifeRules.SpendActivitySlot(s, LifeRules.ActDrive);
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": drove " + driven.displayName + " to " +
                                  PhoneTalk.Sentence(here.name) + ", left it there and drove " + waiting.displayName + " home");
            return null;
        }

        // ---- at the counter ----

        /// <summary>Driven to a shop: leave the car there (no job) and take the
        /// cab home. The trip into town ends; it already cost its block.</summary>
        public static string LeaveAndCabHome(LifeState s, OwnedCar car, Place here)
        {
            if (s == null || car == null || here == null) return "no car";
            if (s.money < TaxiOneWayFare) return "the cab home is " + MenuKit.Money(TaxiOneWayFare);
            s.money -= TaxiOneWayFare;
            car.standAt = here.id;
            ShopTalk.Arrived(s, car);   // v36
            CarWhere.HandOver(s, car);
            Town.TownReturn.Clear();
            LifeRules.SpendActivitySlot(s, LifeRules.ActDrive);
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": left " + car.displayName + " at " +
                                  PhoneTalk.Sentence(here.name) + ", cab home - " + MenuKit.Money(TaxiOneWayFare));
            return null;
        }

        /// <summary>Collect a car waiting at the shop the player is at, and
        /// drive it home (the cab's return leg is not used).</summary>
        public static string CollectAndDriveHome(LifeState s, OwnedCar car)
        {
            if (s == null || car == null) return "no car";
            if (!CarWhere.WaitingAt(s, car)) return "nothing to pick up";
            var here = CarWhere.HerePlace(s);
            if (here == null || !CarWhere.CarAt(s, car, here)) return "you are not at " + PhoneTalk.Sentence(CarWhere.WhereName(s, car));
            if (LifeRules.CannotMove(car)) return "it won't drive: call the tow truck";
            ShopTalk.Leaving(s, car);   // v36: the bill is paid when the car is collected
            car.standAt = "";
            s.activeCar = car.id;
            TaxiVisitOrd = -1;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": collected " + car.displayName + " from " +
                                  PhoneTalk.Sentence(here.name) + " and drove it home");
            return null;
        }

        /// <summary>At a counter now, by cab (and not in a car of their own).</summary>
        public static bool ByTaxi(LifeState s) =>
            s != null && TaxiVisitOrd >= 0 && TaxiVisitOrd == Duty.NowOrd(s) && !Town.TownReturn.Pending;

        public static string TaxiRefusal(LifeState s) =>
            s == null ? "nobody to carry" : s.money < TaxiReturnFare ? "the fare is " + MenuKit.Money(TaxiReturnFare) : null;

        /// <summary>The cab to a counter and back: the fare (to the driver), and
        /// the block the trip takes. Returns the refusal, or null when the
        /// player is standing there.</summary>
        public static string TaxiTo(LifeState s, string venuePage, string venueName)
        {
            string no = TaxiRefusal(s);
            if (no != null) return no;
            s.money -= TaxiReturnFare;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": cab to " + PhoneTalk.Sentence((venueName ?? "")) +
                                  " and back - " + MenuKit.Money(TaxiReturnFare));
            LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
            TaxiVisitOrd = Duty.NowOrd(s);
            TaxiVenue = venuePage ?? "";
            TaxiPlaceId = "";
            foreach (var p in Places.All) if (p.name == venueName) { TaxiPlaceId = p.id; break; }
            return null;
        }

        public static string TaxiToDealer(LifeState s) => TaxiTo(s, "dealer", CarWhere.DealerName);

        /// <summary>Why the truck cannot bring this car fuel, or null. The same
        /// gate as MY CARS' CALL FUEL TRUCK, and a car at a shop is not at the
        /// house to be filled.</summary>
        public static string FuelRefusal(LifeState s, OwnedCar car)
        {
            if (s == null || car == null) return "no car";
            if (CarWhere.Away(s, car)) return "the car is at a shop";
            if (car.fuel >= 99.5f) return "the tank is full";
            int cost = LifeRules.CallOutRefuelCost(car);
            return s.money < cost ? "need " + MenuKit.Money(cost) : null;
        }

        /// <summary>The fuel call-out, as MY CARS' button does it: the game's own
        /// price, the tank filled, the diary line. Returns the refusal or null.</summary>
        public static string BringFuel(LifeState s, OwnedCar car)
        {
            string no = FuelRefusal(s, car);
            if (no != null) return no;
            int cost = LifeRules.CallOutRefuelCost(car);
            s.money -= cost;
            car.fuel = 100f;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": fuel truck call-out - " + MenuKit.Money(cost));
            return null;
        }
    }

    /// <summary>
    /// One place on the computer's city map: a marker, a web page and a phone
    /// number. The fixed ones (the paper, the dealer, the yard, the mechanic,
    /// the paint shop) are public; a club and a street event are known the way
    /// the game already passes them on; anything else starts unknown and is
    /// learned (<see cref="Places.Learn"/>).
    /// </summary>
    public sealed class Place
    {
        public string id, name, site, phone, blurb;
        public PlaceKind kind;
        /// <summary>Where on the city square, 0..1 from its south-west corner.
        /// A schematic spot: the shops are town venues, not Charlotte addresses.</summary>
        public Vector2 at;
        /// <summary>Known from day one (dealers, the yard, ordinary shops, sanctioned events).</summary>
        public bool isPublic;
        /// <summary>A sanctioned event: posted on the events board (its own page and
        /// its own number are reached from there), so it has no marker of its own
        /// and no row of its own in the phone list.</summary>
        public bool onBoard;
        /// <summary>An address only: no marker on the city map (a magazine's site).</summary>
        public bool offMap;
        /// <summary>Has a number to call. An event has none: it is signed up for
        /// on its own page, the entry paid on line (owner, 2026-12-13).</summary>
        public bool HasPhone => kind != PlaceKind.Event && kind != PlaceKind.EventBoard && kind != PlaceKind.Magazine && kind != PlaceKind.Strip;
        public ClubDef club;
        public EventDef ev;
    }

    /// <summary>One thing the player was told about: what, when and by whom.</summary>
    [Serializable]
    public class KnownPlace
    {
        public string id = "";
        public int day;
        public string reason = "";
    }

    /// <summary>
    /// The places, and the one saved set of the ones the player has LEARNED
    /// (LifeState.knownPlaces, save v31). Later rounds add high-end or
    /// underground mechanics and paint shops as places that start unknown:
    /// a row in <see cref="All"/> with isPublic false, and a call to
    /// <see cref="Learn"/> from whatever tells the player.
    /// </summary>
    public static class Places
    {
        /// <summary>The one hidden place of this round: nothing is sold there. A
        /// Debug row on the PHONE page reveals it, so the unlock can be watched.</summary>
        public const string TestPlaceId = "backroom";
        /// <summary>The sanctioned events' board: one marker, one number, every posting.</summary>
        public const string BoardId = "events";

        /// <summary>"YOU HEARD ABOUT X", read once by the home screen's toast.</summary>
        public static string lastHeard;

        static Place[] all;

        // Spots for the clubs and the events, hand-set so no two markers touch
        // on the narrowest map (a 4:3 desktop) and none leaves the band of the
        // city a wide phone shows (0.34 to 0.66 north-south).
        static readonly Vector2[] ClubSpots =
        {
            new Vector2(0.80f, 0.62f), new Vector2(0.24f, 0.42f), new Vector2(0.58f, 0.36f),
            new Vector2(0.33f, 0.60f), new Vector2(0.51f, 0.36f), new Vector2(0.74f, 0.52f),
        };
        static readonly Vector2[] EventSpots =
        {
            new Vector2(0.08f, 0.44f), new Vector2(0.09f, 0.60f), new Vector2(0.16f, 0.52f), new Vector2(0.17f, 0.36f),
            new Vector2(0.24f, 0.62f), new Vector2(0.32f, 0.44f), new Vector2(0.39f, 0.36f), new Vector2(0.40f, 0.52f),
            new Vector2(0.50f, 0.64f), new Vector2(0.67f, 0.34f), new Vector2(0.67f, 0.64f), new Vector2(0.76f, 0.38f),
            new Vector2(0.84f, 0.46f), new Vector2(0.89f, 0.60f), new Vector2(0.92f, 0.38f), new Vector2(0.25f, 0.34f),
        };

        public static Place[] All
        {
            get
            {
                if (all != null) return all;
                var list = new List<Place>
                {
                    new Place { id = "herald", kind = PlaceKind.Paper, name = "THE CHARLOTTE HERALD", site = "herald",
                        blurb = "The paper, online: classifieds, cars, sports and the weather.",
                        at = new Vector2(0.50f, 0.52f), isPublic = true },
                    new Place { id = "dealer", kind = PlaceKind.Dealer, name = CarWhere.DealerName, site = "crestline-motors",
                        blurb = "New and used. Test drives with the salesman riding along.",
                        at = new Vector2(0.68f, 0.42f), isPublic = true },
                    new Place { id = "junkyard", kind = PlaceKind.Junkyard, name = Junkyard.YardName, site = "piedmont-salvage",
                        blurb = "U-pull-it. Cash only. No returns.",
                        at = new Vector2(0.41f, 0.63f), isPublic = true },
                    new Place { id = "mechanic", kind = PlaceKind.Mechanic, name = CarWhere.MechanicName, site = "delmar-auto",
                        blurb = "Service, repairs and inspections.",
                        at = new Vector2(0.455f, 0.44f), isPublic = true },
                    new Place { id = "paint", kind = PlaceKind.Paint, name = CarWhere.PaintName, site = "colorworks",
                        blurb = BodyShop.On ? "Body work and paint: dents, glass, rust. Estimates are free." : "Repaints, in the booth.",
                        at = new Vector2(0.59f, 0.58f), isPublic = true },
                    new Place { id = BoardId, kind = PlaceKind.EventBoard, name = "CAROLINA EVENTS BOARD", site = "carolina-events",
                        blurb = "Every sanctioned event, posted: dates, entry, the cars it takes, the prizes.",
                        at = new Vector2(0.84f, 0.35f), isPublic = true },
                    new Place { id = "tow", kind = PlaceKind.Tow, name = HomeCalls.TowName, site = "hook-and-haul",
                        blurb = "Wrecker service, day and night. Fuel brought to your door.",
                        at = new Vector2(0.30f, 0.52f), isPublic = true },
                    new Place { id = "taxi", kind = PlaceKind.Taxi, name = HomeCalls.TaxiName, site = "night-owl-cab",
                        blurb = "A cab to your door, there and back.",
                        at = new Vector2(0.66f, 0.50f), isPublic = true },
                    // v32: the insurer's line (roadside cover: HomeCalls.RoadsideFreePerMonth).
                    new Place { id = "insurer", kind = PlaceKind.Insurer, name = HomeCalls.InsurerName, site = "crown-state-mutual",
                        blurb = "Car insurance. Policyholders with full coverage: a tow or fuel brought, free, " +
                                HomeCalls.RoadsideFreePerMonth + " times a month.",
                        at = new Vector2(0.08f, 0.52f), isPublic = true },
                };
                for (int i = 0; i < Clubs.All.Length; i++)
                {
                    var c = Clubs.All[i];
                    list.Add(new Place { id = "club:" + c.id, kind = PlaceKind.Club, name = c.name, site = c.id + "-club",
                        blurb = c.rule + ". Meets " + c.MeetWhen + ", races " + c.RaceWhen + ".",
                        at = ClubSpots[i % ClubSpots.Length], club = c });
                }
                for (int i = 0; i < Events.All.Length; i++)
                {
                    var e = Events.All[i]; if (e.drag) continue;   // (at the end of the list: the numbers below go by the place in it)
                    list.Add(new Place { id = "event:" + e.id, kind = PlaceKind.Event, name = e.name, site = e.id,
                        blurb = e.blurb, at = EventSpots[i % EventSpots.Length], ev = e, isPublic = !e.street, onBoard = !e.street });
                }
                list.Add(new Place { id = TestPlaceId, kind = PlaceKind.Hidden, name = "THE BACK ROOM", site = "the-back-room",
                    blurb = "A test place: nothing is sold here yet.", at = new Vector2(0.58f, 0.47f) });
                // THE TWO HIDDEN SHOPS (round RELATIONS, 2026-12-13): heard of only through
                // a special delivery (Relations.JudgeDelivery). Mechanic-like and paint-like:
                // the kind says whose work they do; Relations has their prices.
                list.Add(new Place { id = Relations.NightShiftId, kind = PlaceKind.Mechanic, name = Relations.NightShiftName, site = "the-night-shift",
                    blurb = "After hours, cash, no sign on the door. The day shop's work, for less.", at = new Vector2(0.92f, 0.50f) });
                list.Add(new Place { id = Relations.SprayId, kind = PlaceKind.Paint, name = Relations.SprayName, site = "unit-9",
                    blurb = "Body work and paint in an unmarked unit. By word of mouth only.", at = new Vector2(0.16f, 0.44f) });
                // THE MAGAZINES (2026-12-25, RaceFootage): addresses only, no marker on the map and no phone. LAST in the list:
                // the numbers below go by the place in it.
                list.Add(new Place { id = RaceFootage.StreetMagId, kind = PlaceKind.Magazine, name = "LOW BEAM", site = "low-beam", isPublic = true, offMap = true,
                    blurb = "Street racing in the Carolinas, by the people who were there." });
                list.Add(new Place { id = RaceFootage.LegalMagId, kind = PlaceKind.Magazine, name = "LAP CHART", site = "lap-chart", isPublic = true, offMap = true,
                    blurb = "Club and track racing in the Carolinas. Results, reports, pictures." });
                // THE DRAG STRIP (2026-12-26, DragVisit): the one place here that stands in the city itself. After the magazines, for the same numbers.
                list.Add(new Place { id = DragVisit.PlaceId, kind = PlaceKind.Strip, name = DragRun.Place, site = DragRun.Place.ToLowerInvariant().Replace(' ', '-'), isPublic = true, at = DragVisit.OnMap,
                    blurb = "Quarter mile drag strip in Concord. Four lanes, open to anybody with a car that runs." });
                // THE DYNO (2026-12-26, DynoShop): a page and a number, one block to go there. After the others, for the same numbers.
                list.Add(new Place { id = Dyno.PlaceId, kind = PlaceKind.Dyno, name = Dyno.ShopName, site = "queen-city-dyno", isPublic = true, at = new Vector2(0.84f, 0.535f),
                    blurb = "Your car on the rollers: horsepower and torque at the wheels, on paper." });
                // THE DRAG EVENTS (dragevent-1230): pages of the events board; where they are held is the strip's own mark. After the dyno, for the same numbers.
                foreach (var e in Events.All) if (e.drag)
                    list.Add(new Place { id = "event:" + e.id, kind = PlaceKind.Event, name = e.name, site = e.id.Replace('_', '-'), blurb = e.blurb, at = DragVisit.OnMap, ev = e, isPublic = true, onBoard = true, offMap = true });
                // THE TWO SHOPS (owner, 2026-12-31, slide 15: PlaceShops). After the events, for the same numbers.
                list.Add(new Place { id = PlaceShops.ClothesId, kind = PlaceKind.Clothes, name = PlaceShops.ClothesName, site = "second-gear", isPublic = true, at = new Vector2(0.585f, 0.655f),
                    blurb = "Clothes and shoes, new and worn in. Try it on, there is a mirror." });
                list.Add(new Place { id = PlaceShops.WheelsId, kind = PlaceKind.Wheels, name = PlaceShops.WheelsName, site = "rolling-stock", isPublic = true, at = new Vector2(0.165f, 0.65f),
                    blurb = "Wheels, and nothing but wheels. See them on your car before you pay." });
                // 555-01xx: the block of numbers kept for fiction.
                for (int i = 0; i < list.Count; i++) list[i].phone = "555-01" + ((12 + i * 3) % 100).ToString("00");
                all = list.ToArray();
                return all;
            }
        }

        // PEOPLE, not places: a number in the phone book and nothing on the map (the phone, 2026-12-24). Not in All: the map, the
        // counters and the standings go through that.
        static Place[] people;
        static Place[] People => people ?? (people = new[]
        {
            new Place { id = PhoneTalk.BossId, kind = PlaceKind.Boss, name = "TONY'S PIZZA", phone = "555-0188", blurb = "Your boss." },
            new Place { id = PhoneTalk.RivalId, kind = PlaceKind.Rival, name = "THE NEXT NAME UP", phone = "555-0143", blurb = "The name to beat on the list." },
            new Place { id = PhoneTalk.SellerId, kind = PlaceKind.Seller, name = "THE SELLER", phone = "555-0161", blurb = "The number in the ad." },
            new Place { id = PhoneTalk.BuyerId, kind = PlaceKind.Buyer, name = "A BUYER", phone = "555-0179", blurb = "Somebody saw your ad." },
        });

        /// <summary>Everybody with a number the player can call now: the places, then the people there is a reason to call.</summary>
        public static List<Place> OnPhone(LifeState s)
        {
            var list = new List<Place>();
            var boss = People[0];
            if (IsKnown(s, boss)) list.Add(boss);
            foreach (var p in Listed(s)) if (p.HasPhone && p.kind != PlaceKind.Hidden) list.Add(p);
            foreach (var p in People) if (p != boss && p.kind != PlaceKind.Seller && IsKnown(s, p)) list.Add(p);
            return list;
        }

        static bool PersonKnown(LifeState s, Place p)
        {
            if (!ShopTalk.On) return false;
            switch (p.kind)
            {
                case PlaceKind.Boss: return WorkSchedule.Employed(s);
                case PlaceKind.Rival:
                {
                    var r = PhoneTalk.TheRival(s);
                    if (r != null) p.name = r.alias;
                    return r != null;
                }
                case PlaceKind.Buyer: return PhoneTalk.BestOffer(s) != null;
                default: return true;
            }
        }

        public static Place ById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var p in All) if (p.id == id) return p;
            foreach (var p in People) if (p.id == id) return p;
            return null;
        }

        public static Place Of(ClubDef c) => c == null ? null : ById("club:" + c.id);
        public static Place Of(EventDef e) => e == null ? null : ById("event:" + e.id);

        /// <summary>Is it in the saved set (told to the player, whatever it is)?</summary>
        public static bool Learned(LifeState s, string id)
        {
            if (s == null || s.knownPlaces == null || string.IsNullOrEmpty(id)) return false;
            foreach (var k in s.knownPlaces) if (k != null && k.id == id) return true;
            return false;
        }

        /// <summary>
        /// Does the player know this place: is it on the map, has it a number?
        /// Public places always. A CLUB once the player has any standing with
        /// it (a member, asked in, or once out) or was told. An EVENT by the
        /// events' own rule (<see cref="Events.Visible"/>: sanctioned always,
        /// listed street ones from the street rep, the rest by word of mouth)
        /// or told. Anything else only when told.
        /// </summary>
        public static bool IsKnown(LifeState s, Place p)
        {
            if (s == null || p == null) return false;
            if (p.kind >= PlaceKind.Boss) return PersonKnown(s, p);
            // LAB "relations" OFF: the hidden shops stay hidden, learned or not.
            if (!Relations.On && Relations.IsHiddenShop(p.id)) return false;
            if (p.kind == PlaceKind.Magazine) return RaceFootage.Up;   // LAB "footage"
            if (p.kind == PlaceKind.Strip) return DragVisit.InMenu;   // LAB "dragstrip"
            if (p.kind == PlaceKind.Dyno) return Dyno.Up && ShopTalk.On;   // LAB "dyno"
            if (p.kind == PlaceKind.Clothes || p.kind == PlaceKind.Wheels) return PlaceShops.Up(p.id) && ShopTalk.On;   // LAB "clothesshop", "wheelshop"
            if (p.isPublic) return (p.kind != PlaceKind.Event && p.kind != PlaceKind.EventBoard) || Events.On;
            if (Learned(s, p.id)) return true;
            if (p.kind == PlaceKind.Club) return Clubs.StandingOf(s, p.club) != null;
            if (p.kind == PlaceKind.Event) return Events.Visible(s, p.ev);
            return false;
        }

        public static bool IsKnown(LifeState s, string id) => IsKnown(s, ById(id));

        /// <summary>The places with a marker on the map and a row in the phone
        /// list: every known place but the ones posted on the events board.</summary>
        public static List<Place> Listed(LifeState s)
        {
            var list = new List<Place>();
            foreach (var p in All) if (!p.onBoard && IsKnown(s, p)) list.Add(p);
            return list;
        }

        /// <summary>Every place the player knows, in the catalog's order.</summary>
        public static List<Place> Known(LifeState s)
        {
            var list = new List<Place>();
            foreach (var p in All) if (IsKnown(s, p)) list.Add(p);
            return list;
        }

        /// <summary>
        /// The player is told about a place. Saved with the day and who said
        /// it; a line in the diary and "YOU HEARD ABOUT X" on the next toast.
        /// False when it was known already (nothing is written twice).
        /// </summary>
        public static bool Learn(LifeState s, string id, string reason, bool quiet = false)
        {
            var p = ById(id);
            if (s == null || p == null || IsKnown(s, p)) return false;
            if (s.knownPlaces == null) s.knownPlaces = new List<KnownPlace>();
            s.knownPlaces.Add(new KnownPlace { id = p.id, day = Mathf.Max(1, s.day), reason = reason ?? "" });
            if (quiet) return true;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": heard about " + PhoneTalk.Sentence(p.name) +
                                  (string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")"));
            string line = "YOU HEARD ABOUT " + p.name;
            lastHeard = string.IsNullOrEmpty(lastHeard) ? line : lastHeard + "  ·  " + line;
            return true;
        }

        public static bool Learn(LifeState s, ClubDef c, string reason, bool quiet = false) =>
            c != null && Learn(s, "club:" + c.id, reason, quiet);

        /// <summary>At the lot: the clubs meeting there right now are seen, so
        /// they are known. Called where the lot signs the player in.</summary>
        public static void SeenAtLot(LifeState s)
        {
            if (s == null) return;
            foreach (var c in Clubs.MeetingAt(s.day, s.slotIndex))
                if (!c.elite) Learn(s, c, "their meet at the lot");
            // The open car meet: somebody names one more club, once a night.
            if (!CarMeets.OnNow(s)) return;
            if (s.knownPlaces != null)
                foreach (var k in s.knownPlaces)
                    if (k != null && k.day == s.day && k.reason == MeetTalk) return;
            foreach (var c in Clubs.All)
                if (!c.elite && !IsKnown(s, Of(c))) { Learn(s, c, MeetTalk); return; }
        }

        const string MeetTalk = "talk at the car meet";

        /// <summary>
        /// v31: the paper printed every ordinary club before the house menu, so
        /// a career from before it has read about them all. The elite club stays
        /// with its own rule (an invitation). Quiet: nothing is toasted.
        /// </summary>
        public static void MigrateOldCareer(LifeState s)
        {
            if (s == null) return;
            if (s.knownPlaces == null) s.knownPlaces = new List<KnownPlace>();
            foreach (var c in Clubs.All)
                if (!c.elite) Learn(s, c, "the paper", quiet: true);
        }
    }
}
