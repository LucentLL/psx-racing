using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing.Town
{
    /// <summary>
    /// The edge of a zone, and the only place the game asks where you are
    /// going.
    ///
    /// The doors: IN TOWN from your own street, HEAD HOME from the town's
    /// ends, GO RACING from either, INSPECT A CAR from home, MAKE THE DELIVERY
    /// first and highlighted when there is an order on the seat, and TURN
    /// BACK. Modelled on <see cref="OnFoot.StoreScreen"/> — same overlay
    /// canvas, same Escape handling, same pad wiring, same onClosed contract
    /// that hands the car back to whoever froze it.
    ///
    /// It is opened by DRIVING THROUGH THE ZONE LINE — <see cref="TownEdge"/>
    /// at the end of your street and at both ends of the town's — not by
    /// pressing at a junction volume; that volume is gone. The old worry was
    /// the toll booth: the only road out of your street is also the road into
    /// town, and a menu that opened every time you used it would be one you
    /// dismissed forty times a career. TownEdge's latch answers it — TURN BACK
    /// hands the car back and the line does not ask again until the car has
    /// genuinely driven away and returned — and the line itself is drawn
    /// across the road, so nothing here happens without warning.
    ///
    /// Every row but TURN BACK is a scene load now: the town and your street
    /// are separate maps, and the hop through the front end is where the
    /// drive gets banked.
    /// </summary>
    public class DepartScreen : MonoBehaviour
    {
        public System.Action onClosed;
        public CarController playerCar;

        /// <summary>Opened at one of the TOWN's ends rather than at the
        /// junction on your own street. The rows differ: from town the way
        /// out is HEAD HOME, and IN TOWN would be a row to where you are.</summary>
        public bool fromTown;

        public bool IsOpen { get; private set; }

        Canvas canvas;

        LifeState S => LifeSimManager.State;

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            Arrest();
            // The sound goes with the car. Every scene load brings it back,
            // and TURN BACK brings it back here — see AudioFader.
            AudioFader.FadeOut();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Build();
        }

        /// <summary>
        /// STOP THE CAR DEAD, here, on the line.
        ///
        /// Both of this screen's openers take the controls away — input off,
        /// handbrake on — and that is all they did. It is enough at the
        /// junction VOLUME, which will not claim a car over 4.5 km/h, and it is
        /// nowhere near enough at the junction LINE, which is crossed at
        /// whatever speed the player arrives at. Losing the input hands the car
        /// to PlayerCarInput's no-driver branch (brake 0.3, and the lever only
        /// once it is under 1 m/s), so a car doing 140 needs the better part of
        /// a hundred metres to come to rest and has twenty-two before the
        /// boundary wall. The note that used to sit on the opener called that
        /// "a wall met behind a menu" and shrugged; the player heard it hit,
        /// and watched it through the backdrop, which is 90% opaque and not
        /// 100%.
        ///
        /// Killing the velocity outright rather than braking harder: there is
        /// no braking figure that stops a car in twenty-two metres from every
        /// speed it can arrive at, and the honest reading of the moment is that
        /// the drive is OVER — the menu is up, the player is not driving, and
        /// the car is where they drove it to. The park hold in the solver keeps
        /// it there once it is stopped (atRest + handbrakeInput), which is why
        /// this can be a one-shot and does not need to fight gravity on a 12%
        /// street for as long as the menu is open.
        ///
        /// Safe on the stop-and-press path too, where the car is already inside
        /// the 4.5 km/h gate and this takes away a walking pace.
        /// </summary>
        void Arrest()
        {
            if (playerCar == null || playerCar.Body == null) return;
            playerCar.Body.linearVelocity = Vector3.zero;
            playerCar.Body.angularVelocity = Vector3.zero;
            // And tell the order on the back seat that this was not braking —
            // see PizzaCargo.ForgetMotion. Arriving at the junction WITH a
            // delivery aboard is not a corner case, it is the first row on the
            // panel this method is opening.
            PizzaCargo.Instance?.ForgetMotion();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (canvas != null) Destroy(canvas.gameObject);
            canvas = null;
            // TURN BACK: the drive goes on, and so does the sound.
            AudioFader.FadeIn();
            onClosed?.Invoke();
        }

        void Update()
        {
            if (!IsOpen || SkipPrompt.Blocks) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) ||
                (pad != null && pad.buttonEast.wasPressedThisFrame))
                Close();
        }

        void Build()
        {
            MenuKit.EnsureEventSystem();
            canvas = MenuKit.Canvas(transform, "DepartCanvas", 140);
            // GT2 charcoal + blueprint grid, matching the home screen: the
            // junction question is a menu and should read as one of the family.
            MenuKit.Panel(canvas.transform, "Backdrop", new Color(0.10f, 0.10f, 0.10f, 0.90f));
            MenuKit.GridBackdrop(canvas.transform);
            MenuKit.Scanlines(canvas.transform);

            var panel = MenuKit.Stretch(canvas.transform, "Depart",
                Vector2.zero, Vector2.one, 60f, 60f, 40f, -40f, MenuKit.PanelBg);

            MenuKit.Label(panel, "WHERE TO?", MenuKit.Title, new Vector2(0.5f, 1f),
                new Vector2(0f, -20f), TextAnchor.MiddleCenter, MenuKit.Accent, 700f, bold: true)
                .rectTransform.pivot = new Vector2(0.5f, 1f);

            var car = S.ActiveCar;
            float y = -80f;
            MenuKit.Label(panel,
                (car != null ? car.displayName.ToUpperInvariant() : "NO CAR") +
                "   ·   FUEL " + Mathf.RoundToInt(car != null ? car.fuel : 0f) + "%" +
                "   ·   " + LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0, LifeRules.SlotCount - 1)],
                16, new Vector2(0.5f, 1f), new Vector2(0f, y), TextAnchor.MiddleCenter,
                MenuKit.Dim, 760f);
            y -= 48f;

            // The two that LEAVE need a car with something in it, the same
            // guard PizzaShift.Drive carries — a career that strands itself
            // with an empty tank on the far side of a scene load is a career
            // that cannot recover.
            bool canDrive = car != null && car.fuel > 5f;

            // An order on the seat rewrites the junction: the delivery is the
            // reason you drove out here, so it is the first door — and the
            // doors that would carry a hot pizza off to a race meeting or a
            // stranger's driveway are shut while you are holding it.
            bool carrying = PizzaRun.Carrying;

            // COUNT THE DOORS BEFORE DRAWING ONE. The budget used to be three
            // and the fourth row was simply never offered — GO RACING and
            // INSPECT were hidden while carrying partly for that reason. There
            // are four from your own street now (IN TOWN, CHARLOTTE, GO RACING,
            // INSPECT A CAR) because the house stopped offering them, so the
            // pitch has to answer to the count rather than the other way round.
            // THE PAPER FROM TOWN TOO on the merged map: your own street is
            // the town's west end now, so this line is the only one there is
            // and the row the street's junction used to carry lives here.
            bool paperHere = !fromTown || TownLayout.HomeInTown;
            // DRIVING TO THE HIDDEN SHOPS (round MENU-OPEN, 2026-12-13): once known they
            // are destinations. They are IN TOWN, so they stand beside IN TOWN on its
            // row - no row more (five two-line rows do not fit the handheld column, which
            // is also the owner's own window). From your own street, with no order aboard.
            var hiddenShops = !carrying && !fromTown ? Relations.DrivableShops(S) : new System.Collections.Generic.List<Place>();
            sameRow.Clear();
            SetRowBudget(DoorCount(carrying, fromTown, Edition.HasCharlotte, paperHere), y);

            if (carrying && PizzaRun.LocalDrop)
            {
                // A HOUSE IN TOWN is not out of this line. Said, and shut: the
                // run is back the other way, and every other door is shut while
                // the order is aboard.
                Row(panel, ref y, "MAKE THE DELIVERY",
                    // A business with its own door (round RELATIONS) is in the town, not up your street.
                    PizzaRun.DropHouse >= PizzaRun.OwnDoorBase
                        ? PizzaRun.DropName + " is in town, on the main street. Its door is marked."
                        : PizzaRun.DropName + " is in your neighborhood, the far end of the main street.",
                    false, null);
            }
            else if (carrying)
            {
                string venue = PizzaRun.TrackIndex >= 0 &&
                               PizzaRun.TrackIndex < TrackCatalog.All.Length
                    ? TrackCatalog.All[PizzaRun.TrackIndex].name : "the drop";
                Row(panel, ref y, "MAKE THE DELIVERY",
                    venue + "  ·  $" + PizzaRun.Pay + " on the door, more under " +
                    LifeRules.DeliveryClock(PizzaRun.ParSeconds) + ".",
                    canDrive, () => Leave("deliverrun"));
            }

            // A DRIVE, not a dismissal. This row used to Close, because the
            // town and your street were one map and "in town" meant "carry on
            // down this road". They are two maps now — the owner's ask, and the
            // reason the house you walk around and the house you drive past are
            // finally the same house — so the row that says IN TOWN has to take
            // you there.
            // WHICH WAY IS OUT depends on which line you are standing on. At
            // the junction on your own street the road out leads to town; at
            // either end of the town's street it leads home. The same screen
            // serves both, so the rows say where THIS line goes.
            if (fromTown)
                Row(panel, ref y, "HEAD HOME",
                    canDrive ? "Back up your own street. A few minutes down the road."
                             : "Not enough fuel to get there.",
                    canDrive, () => Leave("drivehome"));
            else
            {
                // On a meet night the row says so: the lot is in town, and this
                // is the last place the player is asked where they are going.
                string townBlurb =
                    !canDrive ? "Not enough fuel to get there."
                    : CarMeets.OnNow(S) ? "Car meet tonight at " + CarMeets.PlaceName.ToLowerInvariant() +
                                          " — east end of the main street."
                    : Clubs.AnyMeetNow(S) ? "A club meet at " + CarMeets.PlaceName.ToLowerInvariant() +
                                            " — east end of the main street."
                    : hiddenShops.Count > 0 ? hiddenShops.Exists(p => PlaceShops.Is(p.id)) ? "The shops and the yard, or straight to one of these doors (it is marked)."
                    : "The shops and the yard, or straight to a door with no sign (it is marked)."
                    : "The shop, the pumps, the lot and the yard. A few minutes down the road.";
                if (hiddenShops.Count > 0) TownRowWithShops(panel, ref y, townBlurb, canDrive, hiddenShops);
                else Row(panel, ref y, "IN TOWN", townBlurb, canDrive, () => { Relations.DriveDest = ""; Leave("town"); });
            }

            // Hidden outright while carrying, not greyed: two shut doors
            // explain themselves less well than their absence beside MAKE THE
            // DELIVERY does, and a hot pizza has one errand.
            if (!carrying)
            {
                // CHARLOTTE. This was a button in the house — FREE ROAM — and
                // it is a destination now, because the house asks which car and
                // the line asks where. It is the one door here that does not
                // lead to a place you could have walked to; that is the point
                // of it. Only where this build HAS Charlotte: the MAIN edition
                // ships none of it (see Edition), and DoorCount budgets one
                // door fewer to match.
                if (Edition.HasCharlotte)
                    Row(panel, ref y, "FREE ROAM — CHARLOTTE",
                        canDrive ? "An hour out on the interstate. Nothing is scored."
                                 : "Not enough fuel to go anywhere.",
                        canDrive, () => Leave("charlotte"));

                // THE RACE STARTS HERE. It used to drop the player on the home
                // screen holding the blurb below as an instruction — "set the
                // venue and the money at home, then drive out" — which is the
                // drive they had just made. The pre-race page opens on the
                // other side of this row instead, with START on it.
                // RACED TODAY IS A CLOSED DOOR, not an open one onto a refusal.
                // The pre-race page has always known about the one-purse-a-day
                // cap and greys its own START for it — but it was a page you
                // opened from the sofa. Reached from here the player has
                // already made the drive, so the answer has to be on this side
                // of it.
                var booked = LifeRules.BookingAt(S, S.day, S.slotIndex);
                // THE CLUB RACE (v23) is required, so the cap does not shut it.
                var dueClub = Clubs.RaceDueNow(S);
                bool clubDue = dueClub != null;
                // AN EVENT RACE (v29) signed up for this block is on the
                // calendar too, so the cap does not shut it either. A club race
                // in the same block keeps the row; its page offers the event.
                var dueEvent = Events.DueNow(S);
                bool eventDue = dueEvent.Valid && !clubDue;
                bool racedToday = LifeRules.RacedToday(S) && !clubDue && !dueEvent.Valid;
                Row(panel, ref y, clubDue ? dueClub.shortName + " CLUB RACE"
                                  : eventDue ? dueEvent.ev.shortName + " - RACE " + (dueEvent.race + 1) : "GO RACING",
                    !canDrive ? "Not enough fuel to go anywhere."
                    : clubDue ? TrackCatalog.At(Clubs.RaceVenue(S, dueClub, S.day)).name +
                                "  ·  required now, in a " + dueClub.rule.ToLowerInvariant() + " car."
                    : eventDue ? Events.DepartLine(dueEvent)
                    : racedToday ? "One purse a day, and today's is won. Back tomorrow."
                    : booked != null
                        ? TrackCatalog.At(booked.trackIndex).name + "  ·  in the diary for " +
                          LifeRules.SlotNames[booked.slot].ToLowerInvariant() + "."
                        : "Pick a venue and go. Nothing is written in for this block.",
                    canDrive && !racedToday, () => Leave("racenow"));

                // The classifieds are a thing you read at home; from the
                // town's end the row would be a hop through the house to a
                // car on somebody else's street.
                // (On the merged map the town's end IS the end of your street.)
                if (paperHere)
                {
                    int forSale = (S.newspaper != null ? S.newspaper.Count : 0);
                    Row(panel, ref y, "INSPECT A CAR",
                        forSale > 0
                            ? forSale + " in the paper this week. Pick one and drive over."
                            : "Nothing in the classifieds worth the drive today.",
                        canDrive && forSale > 0, () => Leave("market"));
                }
            }

            y -= 6f;
            MenuKit.Button(panel, "TURN BACK", new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(320f, 44f), Close, 17);

            // UGUI routes pad navigation to the SELECTED object and nothing
            // here would ever select one — a player on a pad could look at
            // three doors and walk through none of them.
            var rows = MenuNav.Collect(panel);
            MenuNav.Column(rows);
            // The doors that share IN TOWN's row: LEFT and RIGHT between them (round MENU-OPEN).
            // UP and DOWN leave the row whole: down to the door under it, up to what was above IN TOWN.
            if (sameRow.Count > 1)
            {
                int last = rows.IndexOf(sameRow[sameRow.Count - 1]);
                UnityEngine.UI.Selectable under = last >= 0 && last + 1 < rows.Count ? rows[last + 1] : null;
                UnityEngine.UI.Selectable above = sameRow[0].navigation.selectOnUp;
                for (int i = 0; i < sameRow.Count; i++)
                {
                    var nav = sameRow[i].navigation;
                    nav.mode = UnityEngine.UI.Navigation.Mode.Explicit;
                    nav.selectOnLeft = i > 0 ? sameRow[i - 1] : null;
                    nav.selectOnRight = i < sameRow.Count - 1 ? sameRow[i + 1] : null;
                    nav.selectOnUp = above;
                    if (under != null) nav.selectOnDown = under;
                    sameRow[i].navigation = nav;
                }
                if (under != null)
                {
                    var un = under.navigation;
                    un.selectOnUp = sameRow[0];
                    under.navigation = un;
                }
            }
            if (rows.Count > 0)
            {
                MenuNav.Select(rows[0]);
                var watch = MenuNav.Watch(gameObject, rows[0]);
                MenuNav.Defer(watch, null, rows, null);
            }
        }

        /// <summary>The buttons that share IN TOWN's row (round MENU-OPEN), for
        /// the pad's LEFT and RIGHT between them.</summary>
        readonly System.Collections.Generic.List<UnityEngine.UI.Button> sameRow = new System.Collections.Generic.List<UnityEngine.UI.Button>();

        /// <summary>
        /// IN TOWN with the known hidden shops beside it (round MENU-OPEN): they
        /// are in town, so they are doors on the same row, one line under them.
        /// Picking a shop is the same drive into town with its door marked
        /// (Relations.DriveDest; TownWorld puts the pin and the prompt there).
        /// </summary>
        void TownRowWithShops(RectTransform panel, ref float y, string blurb, bool canDrive,
                              System.Collections.Generic.List<Place> shops)
        {
            float btnH = Mathf.Clamp(rowPitch - 32f, 40f, 46f);
            float blurbH = rowPitch - btnH - 2f;
            int n = Mathf.Min(4, shops.Count);
            const float Gap = 8f;
            var widths = new float[n + 1];
            widths[0] = n == 1 ? 200f : 150f;
            float total = widths[0];
            for (int i = 0; i < n; i++) { widths[i + 1] = shops[i].name.Length * 12f + 30f; total += Gap + widths[i + 1]; }
            if (n == 1 && total < 460f) { widths[1] += 460f - total; total = 460f; }   // one shop: the row is as wide as the others
            float room = MenuKit.HalfWidth * 2f - 170f; if (total > room) { for (int i = 0; i <= n; i++) widths[i] = (widths[i] + Gap) * room / (total + Gap) - Gap; total = room; }   // (four doors on a narrow screen: each gives a little)
            float left = -total * 0.5f;
            for (int i = 0; i <= n; i++)
            {
                var p = i > 0 ? shops[i - 1] : null;
                string dest = p != null ? p.id : "";
                var b = MenuKit.Button(panel, p != null ? p.name : "IN TOWN", new Vector2(0.5f, 1f),
                    new Vector2(left + widths[i] * 0.5f, y), new Vector2(widths[i], btnH),
                    canDrive ? (UnityEngine.Events.UnityAction)(() => { Relations.DriveDest = dest; Leave("town"); }) : null, 20,
                    canDrive ? (Color?)null : MenuKit.BtnBgDisabled);
                if (p != null) b.gameObject.name = "Btn_depart_" + p.id;
                MenuKit.FitOneLine(b.GetComponentInChildren<UnityEngine.UI.Text>(), widths[i] - 16f);
                sameRow.Add(b);
                left += widths[i] + Gap;
            }
            y -= btnH + 2f;
            MenuKit.Label(panel, blurb, 14, new Vector2(0.5f, 1f), new Vector2(0f, y),
                TextAnchor.MiddleCenter, MenuKit.Dim, 700f, height: blurbH);
            y -= blurbH;
        }

        /// <summary>How tall one door and its line are. Set by
        /// <see cref="SetRowBudget"/> before any of them are drawn.</summary>
        float rowPitch = RoomyPitch;

        /// <summary>The pitch a three-row panel has always used, and the
        /// ceiling: a door with room around it reads better than four crammed
        /// ones, so extra space is never spent widening the gaps.</summary>
        const float RoomyPitch = 78f;

        /// <summary>
        /// Fit the doors on the screen, whatever there are of them.
        ///
        /// The numbers, because they are easy to get wrong and impossible to
        /// see going wrong on a desktop: the handheld design column is 560
        /// units (MenuKit.DesignHeightHandheld) and this panel insets 40 top
        /// and bottom, so everything below the title and the status line shares
        /// about 350 — less TURN BACK's 50, which is not negotiable, because a
        /// page whose way out is off the bottom of a phone is a trap rather
        /// than a menu.
        ///
        /// Three rows still get exactly the 78 they had. Four get 70 and the
        /// difference comes off the blurb, not the button: the button is the
        /// thumb target.
        /// </summary>
        void SetRowBudget(int rows, float firstY) =>
            rowPitch = PitchFor(rows, firstY, MenuKit.DesignHeight);

        /// <summary>
        /// COUNT THE DOORS BEFORE DRAWING ONE — as a pure function, so the
        /// self-test can hold the count to the rows Build draws. The budget
        /// used to be three and the fourth row was simply never offered; there
        /// are four from your own street (IN TOWN, CHARLOTTE, GO RACING,
        /// INSPECT A CAR) where the build has Charlotte, and three where it
        /// does not (MAIN: no FREE ROAM — CHARLOTTE row at all).
        /// </summary>
        public static int DoorCount(bool carrying, bool fromTown, bool hasCharlotte)
            => DoorCount(carrying, fromTown, hasCharlotte, !fromTown);

        /// <param name="paperHere">INSPECT A CAR is offered at this line: at
        /// the end of your own street, and at the town's end on the merged map
        /// (TownLayout.HomeInTown), where that is the end of your street.</param>
        public static int DoorCount(bool carrying, bool fromTown, bool hasCharlotte, bool paperHere)
        {
            int doors = 1;                                   // the way on
            if (carrying) return doors + 1;                  // MAKE THE DELIVERY
            if (hasCharlotte) doors += 1;                    // FREE ROAM — CHARLOTTE
            doors += 1;                                      // GO RACING
            if (paperHere) doors += 1;                       // the paper
            return doors;
        }

        /// <summary>40 top + 40 bottom — see the Stretch call in Build.</summary>
        public const float PanelInset = 80f;

        /// <summary>TURN BACK and the gap above it. Not negotiable.</summary>
        public const float WayOut = 50f;

        /// <summary>And a little air under it. Without this the tightest case
        /// lands the way out flush with the panel's own border, which passes
        /// every check and looks like the page was cut off.</summary>
        public const float BottomMargin = 12f;

        /// <summary>The pure half of <see cref="SetRowBudget"/>, so the
        /// self-test can put a phone's 560-unit column in and check that four
        /// doors and the way out land above the bottom of it. Nothing else in
        /// this file can be checked without building a canvas, and the failure
        /// it guards against is invisible on a desktop.</summary>
        public static float PitchFor(int rows, float firstY, float designHeight)
        {
            float avail = (designHeight - PanelInset) - Mathf.Abs(firstY)
                          - WayOut - BottomMargin;
            return rows <= 0 ? RoomyPitch : Mathf.Clamp(avail / rows, 58f, RoomyPitch);
        }

        /// <summary>One door and one line about it, at whatever pitch
        /// <see cref="SetRowBudget"/> settled on.</summary>
        void Row(RectTransform panel, ref float y, string label, string blurb,
                 bool enabled, UnityEngine.Events.UnityAction go)
        {
            float btnH = Mathf.Clamp(rowPitch - 32f, 40f, 46f);
            float blurbH = rowPitch - btnH - 2f;
            MenuKit.Button(panel, label, new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(460f, btnH), enabled ? go : null, 20,
                enabled ? (Color?)null : MenuKit.BtnBgDisabled);
            y -= btnH + 2f;
            MenuKit.Label(panel, blurb, 14, new Vector2(0.5f, 1f), new Vector2(0f, y),
                TextAnchor.MiddleCenter, MenuKit.Dim, 700f, height: blurbH);
            y -= blurbH;
        }

        /// <summary>
        /// Out of town and back to the front end.
        ///
        /// Banks the drive first, exactly like the pause menu's EXIT: free roam
        /// has no finish line, so leaving IS the finish and this is the only
        /// moment the LifeSim hears about the metres, the fuel and the paint.
        /// </summary>
        void Leave(string tab)
        {
            // (life148) Charlotte and somebody else's street are the rest of this block: what is booked in it is asked about
            // here, where he can still turn back. The town is where a shift or a meet IS, and a race asks at its own line.
            if ((tab == "charlotte" || tab == "market") &&
                SkipPrompt.Ask(S, 1, SkipPrompt.Driving("THE DRIVE", "GO ANYWAY", "NOT NOW"), () => Leave(tab))) return;
            IsOpen = false;
            // Leaving for another zone THAT HAS A LINE OF ITS OWN arms the
            // arrival: the far side puts the car through it, rolling, rather
            // than on a driveway. Charlotte has no zone line and a race has no
            // zone at all, so neither gets one.
            bool crossing = tab == "town" || tab == "drivehome";
            TownEdge.ArrivePending = crossing;
            // WHETHER THE TRIP IS OVER is a different question from whether a
            // line is being crossed, and conflating them would charge a race
            // two blocks.
            //
            // A block is spent where a journey ENDS. Your street and the town
            // are two maps of one trip, so a crossing does not end it; neither
            // does driving out to Charlotte or out to a race, because the thing
            // at the far end — the free roam, the race — is what the block was
            // for and is what pays for it. What DOES end a trip is arriving
            // somewhere that is a menu: the classifieds put the player back in
            // the house with the evening gone, and that is the honest price of
            // having driven out to read them.
            //
            // (LifeHomeScreen.driveUnpaid is the other half: back out of the
            // pre-race page without starting and the drive is charged there,
            // so an unpaid leg cannot be ridden for free.)
            bool continues = crossing || tab == "charlotte" || tab == "racenow";
            // A CROSSING IS NOT THE END OF A DRIVE, so it does not cost what
            // the end of one costs. Your street and the town are two maps of
            // one trip: the hop between them banks the metres, the fuel and
            // the wear, and the BLOCK of the day is charged once, when the
            // trip actually ends — parked at home, or quit from the pause
            // menu. It used to be charged at every line, which made a run to
            // the shops and back cost the whole day, a shift cost two blocks
            // (the drive in, then the counter) — and, the case that found it,
            // rolled the clock over at the junction on the way to a car meet:
            // leave at night, arrive next morning, to an empty lot.
            TownExit.GoHome(playerCar, tab, commute: continues);
        }
    }
}
