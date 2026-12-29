using UnityEngine;
using UnityEngine.InputSystem;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using UnityEngine.SceneManagement;

namespace PSXRacing.Town
{
    /// <summary>
    /// Somewhere in town worth stopping at: the junction at the end of your
    /// street, the pizza shop's door, the dealership lot, the salvage yard.
    ///
    /// Straight off <see cref="DriveThru"/>, which is this project's smallest
    /// working copy of the claim pattern the fuel pump established. Every one
    /// of its six rules is here for the reason it is there, and each of them
    /// has already cost this project a bug once:
    ///
    ///   1. IDENTITY IS THE FuelTank, found with GetComponentInParent — plus a
    ///      PlayerCarInput, because nothing else in the scene should be able to
    ///      walk into a dealership.
    ///   2. CLAIM ON ENTER **AND** STAY. Volumes overlap; with Enter alone,
    ///      rolling out of one into its neighbour leaves the player parked at a
    ///      venue with no prompt.
    ///   3. ONE static claimant, so two overlapping venues cannot both serve.
    ///   4. A FRAME-COUNT WATCHDOG closes the visit, never OnTriggerExit — a
    ///      hand-off between overlapping volumes happens on a physics tick and
    ///      not on a frame.
    ///   5. EVERY STATIC IS RESET IN Awake, or last scene's prompt survives the
    ///      load and the HUD advertises a shop that is not there.
    ///   6. The prompt is a public static string the HUD coalesces, beside
    ///      GasPump.Prompt and DriveThru.Prompt.
    ///
    /// What is NOT here: the fuel pumps. Those are real <see cref="GasPump"/>
    /// volumes on the station model, so the forecourt in town fills a car the
    /// same way every forecourt in the game does, and
    /// <see cref="ForecourtMode"/> gets the player out to do it. A second
    /// implementation of buying petrol is the last thing this needed.
    /// </summary>
    public class TownVenue : MonoBehaviour
    {
        public enum Kind
        {
            /// <summary>The junction at the end of the home street: the one
            /// place the player is asked where they are going.</summary>
            Depart = 0,
            /// <summary>Your own driveway. Pull in and the day is over.</summary>
            Home,
            /// <summary>The pizza shop's door. Walking in is a shift.</summary>
            Pizzeria,
            /// <summary>The dealership's lot.</summary>
            Dealer,
            /// <summary>The salvage yard's gate.</summary>
            Junkyard,
            /// <summary>DELMAR AUTO: the mechanic's forecourt. The services
            /// page has existed since the LifeSim port; this is the first time
            /// it has had an address you can drive to.</summary>
            Mechanic,
            /// <summary>COLOURWORKS: paint and body. The only door in the game
            /// that changes what colour the car is.</summary>
            PaintShop,
        }

        public Kind kind = Kind.Depart;

        /// <summary>Centre-banner line, drained by RaceHUD beside GasPump's
        /// and DriveThru's. Null when nobody is holding a venue.</summary>
        public static string Prompt { get; private set; }
        /// <summary>True while a stopped car holds one — drives the touch
        /// ACTION button the way GasPump.AtPump drives FUEL.</summary>
        public static bool AtVenue { get; private set; }

        const float StopKmh = 4.5f;

        static TownVenue active;

        CarController car;
        PlayerCarInput carInput;
        DepartScreen panel;
        StoreScreen counter;
        int lastSeenFrame;

        LifeState S => LifeSimManager.State;

        void Awake()
        {
            // Statics do not die with the scene. Without this the town's last
            // prompt is still on screen in the race that follows it.
            active = null;
            Prompt = null;
            AtVenue = false;
        }

        public string Title => TitleOf(kind);

        /// <summary>The name over each of the town's doors.</summary>
        public static string TitleOf(Kind kind)
        {
            switch (kind)
            {
                case Kind.Depart: return "THE JUNCTION";
                case Kind.Home: return "HOME";
                case Kind.Pizzeria: return "TONY'S — SLICE HOUSE";
                case Kind.Dealer: return "CRESTLINE MOTORS";
                case Kind.Mechanic: return "DELMAR AUTO";
                case Kind.PaintShop: return LifeSim.CarWhere.PaintName;
                default: return "THE SALVAGE YARD";
            }
        }

        string Verb
        {
            get
            {
                switch (kind)
                {
                    case Kind.Depart: return PizzaRun.Carrying ? "MAKE THE DELIVERY"
                                                               : "WHERE TO?";
                    case Kind.Home: return "PARK UP AND GO IN";
                    // NOT "clock on" any more, however open the shop is. The
                    // window of the car is where you buy a pizza; taking a
                    // shift is something you do inside, on foot, at the
                    // counter — see GetOutWhy. On touch there is no second
                    // button to say that with, so the one button IS the door.
                    case Kind.Pizzeria: return PizzaRun.Carrying ? "HAND THE ORDER BACK"
                                             : WalkInOnly ? "GO IN TO " + Title
                                                          : "ORDER AT " + Title;
                    case Kind.Dealer: return "WALK THE LOT";
                    case Kind.Mechanic: return "BOOK IT IN";
                    case Kind.PaintShop: return "PAINT + BODY";
                    default: return "GO IN THE YARD";
                }
            }
        }

        void OnTriggerEnter(Collider other) => TryClaim(other);
        void OnTriggerStay(Collider other) => TryClaim(other);

        void TryClaim(Collider other)
        {
            var tank = other.GetComponentInParent<FuelTank>();
            if (tank == null) return;
            var c = tank.GetComponent<CarController>();
            if (c == null) return;
            var input = c.GetComponent<PlayerCarInput>();
            if (input == null) return;

            if (active != null && active != this) return;
            active = this;
            car = c;
            carInput = input;
            lastSeenFrame = Time.frameCount;
        }

        void Release()
        {
            if (active == this) { active = null; Prompt = null; AtVenue = false; }
            car = null;
            carInput = null;
        }

        /// <summary>
        /// LET GO ON THE WAY OUT. `active` is a single static slot and the only
        /// path to Release() is the holder's own Update, which every non-holder
        /// returns from on its first line. So a venue switched off or destroyed
        /// while holding the claim would keep it forever, and no other venue in
        /// the scene could ever prompt again — a deadlock with no symptom
        /// except that the game quietly stops offering to do anything.
        /// </summary>
        void OnDisable() => Release();

        void Update()
        {
            if (active != this) return;

            bool panelUp = (panel != null && panel.IsOpen) ||
                           (counter != null && counter.IsOpen);
            if (car == null || Time.frameCount - lastSeenFrame > 6)
            {
                if (!panelUp) { Release(); return; }
            }

            if (panelUp) { Prompt = null; AtVenue = false; return; }

            bool stopped = car != null && Mathf.Abs(car.speedKmh) <= StopKmh;
            bool driving = carInput != null && carInput.inputEnabled;
            if (!stopped || !driving || PauseMenu.IsOpen)
            {
                // Driving PAST the junction is how you say "I'm staying in
                // town". A menu that opened every time you left your street
                // would be a toll booth on the only road out of it.
                Prompt = stopped ? null : UseControlName() + " — STOP AT " + Title;
                AtVenue = false;
                return;
            }

            // HOME is the one venue the player STARTS inside — the car is
            // parked on its own drive when the scene opens. Without this the
            // first prompt of a session is an offer to end it, one press after
            // the engine catches.
            if (kind == Kind.Home && !HasBeenOut)
            {
                Prompt = null; AtVenue = false;
                return;
            }

            AtVenue = true;
            Prompt = UseControlName() + " — " + Verb + GetOutHint(GetOutWhy);
            if (UsePressed()) Act();
        }

        /// <summary>What is worth getting out of the car FOR, here and now.
        /// Only the pizzeria has an answer other than "have a look round",
        /// and it only has one while there is a shift on the board.</summary>
        string GetOutWhy =>
            kind == Kind.Pizzeria && CanClockOn && !PizzaRun.Carrying
                ? "GO IN AND CLOCK ON" : "GET OUT";

        /// <summary>Is this a venue whose one button has to be the door,
        /// because there is no second button to put it on? True only on touch,
        /// only at the shop, and only while there is a shift to walk in for.
        /// </summary>
        /// <remarks>
        /// NOT gated on a shift being available any more. It was, and the
        /// gate is what "I can't get out of my car by the Pizzeria, it just
        /// makes me buy pizza without getting out" is: when the shop was shut
        /// for shifts the one touch button became ORDER, and there was no
        /// button left to open the door with — a player who wanted to walk in
        /// for a slice, or to look around, or to test the seat, had to reverse
        /// out to the road where the button turns back into GET OUT. Getting
        /// out of a car is not a thing a shop's opening hours should decide.
        /// The counter is three steps inside the door either way, and it
        /// sells or offers the run according to the same hours it always did.
        /// </remarks>
        bool WalkInOnly =>
            kind == Kind.Pizzeria &&
            TouchControls.Instance != null && TouchControls.Instance.Visible;

        /// <summary>The other thing a stopped car can do here. Appended to the
        /// venue's own line rather than fighting it for the banner — and only
        /// where a second physical button exists, because on touch the one
        /// ACTION button is already spoken for by the venue.</summary>
        /// <param name="why">What getting out is FOR, at this venue. A shift is
        /// taken inside the shop now, and "E — GET OUT" does not say that the
        /// job is through that door.</param>
        static string GetOutHint(string why = "GET OUT")
        {
            if (!OnFoot.ForecourtMode.OfferGetOut) return "";
            if (TouchControls.Instance != null && TouchControls.Instance.Visible) return "";
            return (Gamepad.current != null ? "   ·   SQUARE / X — " : "   ·   E — ") + why;
        }

        void Act()
        {
            switch (kind)
            {
                case Kind.Depart: OpenPanel(); return;
                case Kind.Home: TownExit.GoHome(car, "garage"); return;
                // EVERY SHOP IS A HOP, NOT AN EXIT. All four of these are menu
                // pages reached through scene 0, and until this pass every one
                // of them left the player at home afterwards with the car
                // parked across town. GoToShop remembers the forecourt so the
                // page's way out is a way BACK.
                case Kind.Dealer: TownExit.GoToShop(car, "dealer", Title); return;
                case Kind.Junkyard: TownExit.GoToShop(car, "junkyard", Title); return;
                // The two trades also open the page for the car the player
                // ARRIVED in, not for whichever one the garage list happened to
                // be showing — you drove this one here, so this is the one on
                // the ramp.
                case Kind.Mechanic: TownExit.GoToShop(car, "service", Title); return;
                case Kind.PaintShop: TownExit.GoToShop(car, "paint", Title); return;
                // THE PIZZERIA IS THE ONE VENUE THAT IS NOT A HOP. It is a
                // real shop in this scene with a real counter and a door that
                // opens, so the window of the car buys a pizza and NOTHING
                // here loads a scene. Taking a shift is TownWorld.CollectOrder,
                // reached by walking through that door: "it still warps the
                // player instead of just walking in and out."
                default:
                    if (PizzaRun.Carrying) { HandBack(); return; }
                    // ON A PHONE THIS IS THE ONLY BUTTON. ForecourtMode gives
                    // the touch ACTION button up while a venue is claiming the
                    // stopped car, so opening the counter unconditionally here
                    // would leave a touch player unable to get out at Tony's —
                    // and the delivery job unreachable on mobile, which is the
                    // device this game is played on. The shift is what they
                    // came for; the counter is still there, on the door, three
                    // steps away.
                    if (WalkInOnly && OnFoot.ForecourtMode.RequestGetOut()) return;
                    OpenCounter();
                    return;
            }
        }

        /// <summary>
        /// Drive back to the shop with the order still on the seat and give it
        /// up. The shift stays worked — the slot and the attendance were spent
        /// when the box left the counter, and an evening that delivered
        /// nothing is exactly what it cost. The cargo and its little window
        /// come off the car on the spot, which is also the confirmation.
        /// </summary>
        void HandBack()
        {
            PizzaRun.AbandonRun(S, "brought the order back to the shop — no tip, no harm");
            if (PizzaCargo.Instance != null) Destroy(PizzaCargo.Instance.gameObject);
            if (PizzaCam.Instance != null) Destroy(PizzaCam.Instance.gameObject);
            LifeSimManager.Save();
        }

        /// <summary>Is there a shift to take right now? The shop is open
        /// afternoons and nights, seven days a week — see LifeRules.ShopOpen —
        /// and outside that, or with no job, the door is a counter rather than
        /// a time clock.</summary>
        /// <summary>Has the player actually gone anywhere this session? A
        /// short walk down the drive does not count; a trip to the shop does.
        /// </summary>
        static bool HasBeenOut =>
            City.CityMode.Instance != null && City.CityMode.Instance.MetersDriven > 40f;

        bool CanClockOn => WorkSchedule.CanClockOn(S);

        /// <summary>
        /// Buying a pizza rather than delivering one.
        ///
        /// The same StoreScreen the forecourt and the drive-thrus use, with the
        /// same stock the Charlotte pizzeria sells — so the take-home packs are
        /// the EAT tab's grocery rows at the EAT tab's prices, and driving to
        /// the shop for dinner does not fork the food economy.
        /// </summary>
        void OpenCounter()
        {
            if (counter == null)
            {
                counter = gameObject.AddComponent<StoreScreen>();
                counter.title = Title;
                counter.subtitle = "COUNTER SERVICE";
                counter.logPlace = "the pizza shop";
                counter.stock = PizzaCounter;
                counter.onClosed = () =>
                {
                    if (carInput != null) carInput.inputEnabled = true;
                    if (car != null) car.handbrakeInput = false;
                };
            }
            if (carInput != null) carInput.inputEnabled = false;
            if (car != null) car.handbrakeInput = true;
            Prompt = null;
            AtVenue = false;
            counter.Open();
        }

        /// <summary>The shop's own menu. Deliberately the Charlotte pizzeria's
        /// numbers rather than new ones — one shop, one price list, whichever
        /// door you came in by. PUBLIC because the door serves walk-ups now
        /// too: the on-foot counter (TownWorld) sells off this same list.</summary>
        public static readonly StoreScreen.Item[] PizzaCounter =
        {
            new StoreScreen.Item { name = "SLICE", blurb = "Folded, as the law requires.", tier = "junk", price = 5, heal = 6f },
            new StoreScreen.Item { name = "HOT PIE", blurb = "Twelve minutes in a real oven.", tier = "regular", price = 14, heal = 16f },
            new StoreScreen.Item { name = "PIES TO GO — 5 MEALS", blurb = "Dinner sorted for the week.", tier = "regular", price = 25, heal = 0f, packMeals = 5 },
        };

        void OpenPanel()
        {
            if (panel == null)
            {
                panel = gameObject.AddComponent<DepartScreen>();
                panel.onClosed = () =>
                {
                    if (carInput != null) carInput.inputEnabled = true;
                    if (car != null) car.handbrakeInput = false;
                };
            }
            panel.playerCar = car;
            if (carInput != null) carInput.inputEnabled = false;
            if (car != null) car.handbrakeInput = true;
            Prompt = null;
            AtVenue = false;
            panel.Open();
        }

        static bool UsePressed()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame) return true;
            var pad = Gamepad.current;
            if (pad != null && pad.buttonSouth.wasPressedThisFrame) return true;
            var touch = TouchControls.Instance;
            return touch != null && touch.Visible && touch.ActionPressed;
        }

        static string UseControlName()
        {
            if (TouchControls.Instance != null && TouchControls.Instance.Visible)
                return "TAP ACTION";
            return Gamepad.current != null ? "PRESS X / A" : "PRESS F";
        }
    }

    /// <summary>
    /// Leaving town, in the two shapes it takes.
    ///
    /// Both of them BANK THE DRIVE FIRST. A town session is a
    /// <see cref="City.CityMode"/> like Charlotte's, and free roam has no
    /// finish line — so the moment you leave IS the finish, and it is the only
    /// moment the LifeSim hears what the drive cost in metres, fuel and paint.
    /// Skipping the stamp is not an error anywhere; it is simply a drive that
    /// never happened.
    /// </summary>
    public static class TownExit
    {
        /// <summary>Back to the front end, on a named page.</summary>
        /// <param name="commute">This leg is part of a trip already paid for —
        /// the shift's drive to the shop, the loaded drive to the drop, or a
        /// hop into one of the town's shops and back out. It banks metres,
        /// fuel and wear but never an activity slot. Without it a player who
        /// drove into town and popped into the body shop paid for the day
        /// twice.</param>
        public static void GoHome(CarController car, string tab, bool commute = false)
        {
            // The exits that CONTINUE a trip ride slot-free — a shift's slot is
            // paid at the shop door, once, and a town errand's is paid on the
            // way in. Every other exit is a drive that ends here and costs what
            // a drive costs.
            bool goesOn = commute || tab == "work" || tab == "deliverrun";
            // (life148) Any other exit is this block of the day (LifeRules.ApplyRaceResult): what is booked in it is asked about first.
            if (!goesOn && !RaceHandoff.Delivery && !RaceHandoff.MeetRace && RaceHandoff.FromLifeSim && Edition.HasCareer &&
                SkipPrompt.Ask(LifeSimManager.State, 1, SkipPrompt.Driving("THIS DRIVE", "CALL IT A DRIVE", "STAY OUT"), () => GoHome(car, tab, commute))) return;
            RaceHandoff.CommuteLeg = goesOn;

            // An order still on the seat on any exit that is not the delivery
            // itself went nowhere: parked up for the night, wandered off to
            // the dealership, whatever — the shop is not coming to find you.
            // A SHOP HOP IS NOT AN EXIT: the player is coming straight back to
            // the same forecourt, so the pizza is still on the seat when they
            // do. TownReturn.Pending is exactly "this is not goodbye".
            if (PizzaRun.Carrying && tab != "deliverrun" && !TownReturn.Pending)
                PizzaRun.AbandonRun(LifeSimManager.State,
                    "the order went cold on the passenger seat — no tip");

            // Leaving town for real closes any open errand. Arm() sets this a
            // line before it calls in, so a shop hop keeps its way back and
            // everything else drops it.
            if (!TownReturn.Pending) TownReturn.Clear();

            City.CityMode.Instance?.StampExitResult();
            // R0a: the located hardest hit and what was rolled at it.
            CrashStopGap.StampCityExit();
            LifeHomeScreen.PendingTab = tab;
            LifeSimManager.Save();
            // A browser keeps pointer lock across a scene load, so without this
            // the player arrives at a menu they cannot click and no cursor to
            // see where they are clicking.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(0);
        }

        /// <summary>
        /// Into one of the town's shops, with the car you drove there — and
        /// with a way back OUT to it.
        ///
        /// Two things this carries that a plain GoHome does not. The service
        /// and respray pages are both about a SPECIFIC car and they read it
        /// from the garage list's cursor, which on a fresh load falls back to
        /// whichever car is active; that is right in the menu and wrong at a
        /// kerb, so PendingGarageCar carries the one on the forecourt. And
        /// TownReturn remembers where the car is standing, so finishing at the
        /// shop puts the player back on its forecourt rather than at home in
        /// their own driveway — which is what "everything I do warps me back
        /// home to the garage" was.
        /// </summary>
        public static void GoToShop(CarController car, string tab, string venueName)
        {
            LifeHomeScreen.PendingGarageCar =
                LifeSimManager.State != null ? LifeSimManager.State.activeCar : null;
            TownReturn.Arm(car, venueName);
            // A shop visit is part of ONE trip into town, so the drive to its
            // door is not a second drive: the slot was spent getting here.
            GoHome(car, tab, commute: true);
        }

        // ClockOn used to live here: park outside the shop, load the front end
        // to bank the drive, load Pizzeria.unity to take the order, load the
        // front end again on the way out. Four scene loads to walk through one
        // door, and the shop on the far side of them stood on a street that was
        // not this one. It is gone — TownWorld.CollectOrder takes the shift in
        // the room the player is standing in, and the drive across town never
        // needs banking because it was never interrupted.
    }
}
