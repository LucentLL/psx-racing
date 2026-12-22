using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// The apartment. RG2's home surface is eight tabs (main / bills / garage /
    /// newspaper / eat / calendar / mail / sleep — src/ui/screens/home/overlay.ts).
    /// Here it is four — MAIN / GARAGE / RIVALS / NEWS — and MAIN is the
    /// calendar: the day in its three blocks, the week, the month, and the
    /// hub of everything you can do with the block the clock is in. EAT,
    /// BILLS, the JOB and OPTIONS are pages off MAIN. Sleep lives on MAIN
    /// because ending the block is the core verb.
    ///
    /// The whole UI is runtime-generated through MenuKit; the scene holds only
    /// a camera and this component. First run (no player name) shows the
    /// new-game wizard instead.
    /// </summary>
    public partial class LifeHomeScreen : MonoBehaviour
    {
        Canvas canvas;
        RectTransform body;
        Text moneyText, dateText, healthText, headerTitle;
        string tab = "main";
        CarListing buyTarget;

        /// <summary>
        /// The pre-race page was opened FROM THE ZONE LINE rather than from the
        /// house, so it is a launcher and not a planner: START is drawn, and
        /// the car list collapses to the one the player is sitting in.
        ///
        /// An instance field rather than a static, because unlike
        /// <see cref="PendingTab"/> it never has to survive a scene load — the
        /// hop that sets it lands in this same Start(). Cleared by BuildMain,
        /// which is where BACK and Escape both come out.
        /// </summary>
        bool raceFromLine;

        /// <summary>
        /// The drive out to the line has been banked but NOT charged a block,
        /// because the race it was on the way to is expected to charge one.
        ///
        /// A race is one block of the day, and under the old menu it cost
        /// exactly that: press GO RACING in the house and the next thing that
        /// happened was a grid. Every race is driven out to now, so without
        /// this the same race costs two of the day's three — one for the drive
        /// down your own street, one for the race at the end of it — and a day
        /// would hold one race and one nap.
        ///
        /// So the leg rides CommuteLeg (see DepartScreen.Leave) and the race's
        /// own apply-back pays. If the player backs out of the pre-race page
        /// instead, nobody pays, and BuildMain settles it: a drive that went
        /// nowhere is still a drive.
        /// </summary>
        bool driveUnpaid;

        /// <summary>
        /// Which tab to open on, set by another SCENE before it loads this one.
        ///
        /// The walk-in garage is a real place with a workbench, a parts rack and
        /// a tool board in it, and every one of those is a screen that already
        /// exists here. Rebuilding those screens in 3D would be two versions of
        /// the same tuning ladder to keep in agreement; walking up to the rack
        /// and coming back to this menu ON the parts tab is the same journey
        /// with one implementation.
        ///
        /// A static because it has to survive a scene load, and cleared the
        /// moment it is read so a later visit to Home opens where the player
        /// left it rather than where the garage last sent them.
        /// </summary>
        public static string PendingTab;

        /// <summary>
        /// Which car a <see cref="PendingTab"/> page should be about.
        ///
        /// The garage list's cursor is menu state, so it survives being driven
        /// across town and is meaningless when you get there: pulling onto the
        /// body shop's forecourt in the Charger and being shown a respray page
        /// for the Skyline you were reading about this morning is not a shop.
        /// The town's trades write the car they were driven to in, and the
        /// same hand-off contract as PendingTab applies — read once, cleared.
        /// </summary>
        public static string PendingGarageCar;

        /// <summary>
        /// A classified to open on arrival: the listing page for the paper's
        /// car of this catalog id (the paper never lists one spec twice). Same
        /// read-once contract as <see cref="PendingTab"/>. The door tour
        /// (DoorTour) opens the seller's listing this way and then presses the
        /// page's own GO AND SEE IT; a listing gone by then is simply the
        /// market page.
        /// </summary>
        public static string PendingListing;

        /// <summary>The tab strip, in screen order, kept so the navigation graph
        /// can be rebuilt against it and so the shoulder buttons can page
        /// through it.</summary>
        readonly System.Collections.Generic.List<Button> tabButtons =
            new System.Collections.Generic.List<Button>();
        string[] tabIds = new string[0];
        /// <summary>Second-press arming for the erase-save button.</summary>
        bool confirmNewGame;

        // ---- calendar state ----
        /// <summary>DAY is the launch screen's two columns; WEEK and MONTH are
        /// the grids across the whole page that the WEEK button opens.</summary>
        enum CalView { Day, Week, Month }
        CalView calView = CalView.Day;
        /// <summary>The cursor: the day and the block the DAY view is about and
        /// the planner writes into. ABSOLUTE day numbers, so paging is
        /// arithmetic and nothing carries a year around. Zero / -1 mean "not
        /// placed yet"; SeedCalendar puts them on the clock, and puts them BACK
        /// on the clock whenever it moves — see calClockDay.</summary>
        int calSelDay, calSelSlot = -1;
        /// <summary>The clock the cursor was last placed under. When the live
        /// clock no longer matches, the cursor is stale and returns to now.</summary>
        int calClockDay = -1, calClockSlot = -1;
        /// <summary>Which week and which month the two grids are turned to.</summary>
        int calWeekDay, calMonthDay;
        /// <summary>The venue a new booking would name. Separate from
        /// S.trackIndex on purpose: the diary's whole point is that three
        /// bookings can be three different places, so choosing one here must not
        /// silently repoint the venue the pre-race page opens on.</summary>
        int calVenue = -1;
        /// <summary>The hour the planner's BOOK A RACE will write with the
        /// venue, as a <see cref="TimeOfDay"/> index, or -1 for the block's
        /// own. Beside calVenue for calVenue's reason: it belongs to the race
        /// being written, not to the save. An hour that is not in the block
        /// the cursor is on reads as -1 (see <see cref="PlanHour"/>), so
        /// walking the cursor from a night block to a morning one never
        /// carries DUSK across with it.</summary>
        int calHour = -1;
        /// <summary>The same, for the pre-race page when NOTHING is booked in
        /// this block: the hour GO RACING starts at, or WRITE IT IN books.
        /// </summary>
        int raceHourPick = -1;
        /// <summary>The TRAFFIC the planner's BOOK A RACE will write, as a
        /// <see cref="TrafficLevels"/> level, or -1 for the level its hour
        /// puts on the road (<see cref="PlanTraffic"/>). Beside calHour for
        /// calHour's reason: it belongs to the race being written.</summary>
        int calTraffic = -1;
        /// <summary>...and the pre-race page's, when nothing is booked in this
        /// block (a booked race carries its own, and the button writes that).
        /// </summary>
        int raceTrafficPick = -1;
        CarViewer viewer;
        /// <summary>The turntable, built on first use. Two of the five tabs want
        /// one and the wizard wants none, so a render texture allocated in Start
        /// would be one nobody looks at on the screen that matters most — the
        /// first one a new player sees.</summary>
        CarViewer Viewer => viewer != null ? viewer : viewer = gameObject.AddComponent<CarViewer>();

        // wizard state
        bool wizard;
        int wizAge = 25;
        /// <summary>Pre-selected job in the new-game wizard. Pizza delivery,
        /// because it is the only job with a game attached to it — see
        /// LifeRules.DefaultJobIndex. The player can still pick any of the
        /// others; this is the one they start on.</summary>
        int wizJob = LifeRules.DefaultJobIndex;
        InputField wizNameField;

        LifeState S => LifeSimManager.State;

        void Start()
        {
            // ARCADE (ArcadeMode, 2026-11-03): the title's third door - any
            // car, any course, nothing banked - is its own small front end in
            // this scene, as the CITY edition's is. FIRST, because a session
            // reads as no career (Edition.HasCareer) and would otherwise land
            // on the CITY front end below.
            if (ArcadeMode.Active)
            {
                enabled = false;
                var ar = GetComponent<ArcadeFrontEnd>();
                if (ar == null) ar = gameObject.AddComponent<ArcadeFrontEnd>();
                ar.Open();
                return;
            }

            // THE CITY EDITION HAS NO HOUSE. The Charlotte test page is the
            // city, its races, a car and the options — no career, no calendar,
            // no save to spend a block from — so this scene is its own small
            // front end there (CityFrontEnd), built before anything below can
            // touch LifeSimManager.State and grow a career nobody asked for.
            // Everything in this class is MAIN's (and ALL's) front end.
            if (!Edition.HasCareer)
            {
                enabled = false;
                var fe = GetComponent<CityFrontEnd>();
                if (fe == null) fe = gameObject.AddComponent<CityFrontEnd>();
                fe.Open();
                return;
            }

            // A COLD BOOT opens on the title screen first: the Linn Cove
            // Viaduct, live, behind CONTINUE GAME / NEW GAME (TitleScreen).
            // Either button reloads this scene, which then carries on below.
            if (TitleScreen.TryBoot()) { enabled = false; return; }

            MenuKit.EnsureEventSystem();
            canvas = MenuKit.Canvas(transform, "HomeCanvas", 10);
            screenWatch = new MenuKit.ScreenWatch();
            wizard = !LifeSimManager.HasSave || string.IsNullOrEmpty(S.playerName);
            // NEW GAME IN THE TUNNEL (owner, 2026-11-16; NewGameIntro, PSX_INTRO=0 = as before): the wizard and the
            // car pick over black, with the tunnel's sound; any other page stops that sound.
            bool tunnel = tunnelBlack = NewGameIntro.On && (wizard || S.cars.Count == 0);
            MenuKit.Panel(canvas.transform, "Backdrop", tunnel ? Color.black : MenuKit.Bg);
            // The GT2 blueprint grid over the charcoal, then the scanlines.
            // Both go down first so every panel built after sits on top of
            // them — the effects belong to the screen, not to the content.
            if (!tunnel) MenuKit.GridBackdrop(canvas.transform);
            MenuKit.Scanlines(canvas.transform);
            if (tunnel) NewGameIntro.TunnelAmbience(); else NewGameIntro.StopAmbience();

            if (wizard) { BuildWizard(); return; }

            // The wizard commits the character before the car is chosen, so a
            // player who quits between the two steps has a save with no car.
            // Resume them at the step they left rather than at a broken home.
            if (S.cars.Count == 0) { BuildCarPick(); return; }
            // The active car's engine family (an on-demand bundle) downloads
            // while the player is in the menu.
            if (S.ActiveCar != null) EngineVoiceLibrary.PrefetchSpec(S.ActiveCar.specId);

            // Back from a TEST DRIVE, which is not a race and must not be
            // banked as one.
            //
            // BEFORE the race branch below, deliberately: ApplyRaceResult would
            // otherwise put the seller's kilometres, fuel and paintwork onto
            // whichever car the player owns, spend a slot for it, and quite
            // possibly pay a purse for a practice lap in somebody else's Civic.
            // What a test drive banks is INFORMATION, and it lives on the visit.
            string driveSummary = null;
            if (RaceHandoff.TestDrive)
            {
                var v = Viewings.ByKey(S, RaceHandoff.TestDriveKey);
                int found = Viewings.AfterDrive(S, v);
                // R0b: the drive names nothing. Back on the driveway, the
                // player can say what they felt (the viewing page's chips).
                driveSummary = v == null ? "the drive told you nothing"
                    : FaultLeaks.FeltOn
                        ? "DROVE IT — back on the driveway"
                    : found == 0
                        ? "DROVE IT — nothing showed up that was not already showing"
                        : "DROVE IT — " + found + (found == 1 ? " problem" : " problems") +
                          " you could not have seen standing still";
                if (v != null) S.activeViewing = v.key;
                RaceHandoff.ClearAll();
                LifeSimManager.Save();
                // Straight back to the conversation. The driveway is a nice
                // picture and the player is mid-negotiation.
                tab = "viewing";
            }

            // Returning from a race? Bank the result, then the race burns a slot.
            string raceSummary = null;
            if (RaceHandoff.ResultReady)
            {
                // Read BEFORE the apply-back clears the handoff: a race that
                // was called out at a car meet goes BACK to the meet.
                bool fromMeet = RaceHandoff.MeetRace;
                raceSummary = LifeRules.ApplyRaceResult(S);   // burns the slot itself
                RaceHandoff.ClearAll();
                LifeSimManager.Save();

                // BACK TO THE LOT. The player left their evening standing in a
                // car park: the car was parked there (TownReturn remembers the
                // spot), the night is still the night — a meet race spends no
                // block — and there may be two more drivers to line up against.
                // So the result is carried to the town and said there, and
                // this screen is one frame of a loading screen, the way every
                // other hop through it is.
                //
                // When the way back is NOT there — no fuel to drive it, the
                // meet over, the mailbox lost to an app restart — the night
                // ends here instead, and is paid for here: nothing else will
                // ever charge the block the meet was spent in.
                if (fromMeet)
                {
                    var meetCar = S.ActiveCar;
                    if (Town.TownReturn.Pending && CarMeets.OnNow(S) &&
                        CarWhere.Available(S, meetCar) && meetCar.fuel > 5f)
                    {
                        // What the race did to the car rides along. These notes
                        // are drained by the toast at the foot of this method,
                        // which this path never reaches — left behind,
                        // tonight's broken alignment would be announced under
                        // next week's race result.
                        string meetNote = LifeRules.DrainResultNote();
                        if (meetNote != null) raceSummary += "  ·  " + meetNote;
                        CarMeets.ResultLine = raceSummary;
                        Town.TownReturn.Go();
                        return;
                    }
                    Town.TownReturn.Clear();
                    LifeRules.SpendActivitySlot(S, LifeRules.ActMeet);
                    LifeSimManager.Save();
                }
            }

            // Coming back in from somewhere that asked for a particular screen.
            // Read once and cleared, so it is a hand-off and not a preference.
            if (!string.IsNullOrEmpty(PendingTab)) { tab = PendingTab; PendingTab = null; }

            // A TOWN ERRAND'S WAY BACK ONLY SURVIVES THE HOP THAT ARMED IT.
            // TownReturn is a static, so without this a shop visit three
            // sessions ago would still be offering to put the car back on a
            // forecourt the player left in a different car on a different day.
            // Arriving on one of the four shop pages is the only way to be
            // holding one; every other arrival at the house is somebody who
            // came home.
            // ... and "meetrace", which is not a page at all: it is the hop to a
            // start line from the car meet's lot, and the race it launches
            // comes BACK to that lot.
            if (tab != "service" && tab != "paint" && tab != "dealer" && tab != "junkyard" &&
                tab != "meetrace")
                Town.TownReturn.Clear();
            if (!string.IsNullOrEmpty(PendingGarageCar))
            {
                garageCarId = PendingGarageCar;
                paintPick = -1;
                PendingGarageCar = null;
            }
            if (!string.IsNullOrEmpty(PendingInspectCar))
            {
                inspectCarId = PendingInspectCar;
                PendingInspectCar = null;
            }
            if (!string.IsNullOrEmpty(PendingListing))
            {
                var listing = S.newspaper.Find(l => l.specId == PendingListing);
                PendingListing = null;
                if (listing != null) { buyTarget = listing; buyFrom = "market"; tab = "buy"; }
                else tab = "market";
            }

            // "work" is not a page — it is a HOP. The town's pizzeria door
            // routes through here so the drive across town is banked by the
            // block above (PizzaShift.Drive opens with ClearAll and would
            // otherwise erase it), and then carries straight on to the shift.
            // Refused rather than forced when the shop is shut or there is no
            // job, because DoWork would spend a slot working one that does not
            // exist.
            if (tab == "work")
            {
                tab = "main";
                // THE SCHEDULE (v23): only inside a scheduled shift.
                string noShift = WorkSchedule.ClockOnRefusal(S);
                if (noShift == null)
                {
                    BuildChrome();
                    DoWork();
                    return;
                }
                BuildChrome();
                Rebuild();
                Toast(noShift);
                return;
            }

            // "town" is the same shape: the junction at the end of your street
            // routes through here so the drive DOWN that street is banked —
            // metres, fuel and wear — before the next scene load wipes the
            // handoff. One loading screen, and the player arrives on the main
            // road. It is the only way the two maps can be two maps and still
            // cost what one drive would.
            // Walking in through your own garage door. Same one-hop shape as
            // "town" and "drivehome": this frame banks the drive — metres, fuel
            // and wear — and then loads the room. The player sees one loading
            // screen and arrives inside the garage, which is what walking
            // through a door should cost.
            // INTO YOUR OWN STREET, on foot (2026-09-26): the house you walk
            // round is the one on the street you drive, not a second copy in a
            // scene of its own - see OnFoot.HomeWalk.
            if (tab == "garagewalk")
            {
                tab = "garage";
                if (Town.TownLayout.HomeSceneIndex > 0 &&
                    Town.TownLayout.HomeSceneIndex < SceneManager.sceneCountInBuildSettings)
                {
                    BuildChrome();
                    PSXRacing.OnFoot.HomeWalk.Enter();
                    return;
                }
                // No street in this build: fall through to the tab, which is
                // the page that has a button to it.
            }

            // Driving back out of the town. The same one-hop shape: the leg
            // is banked here and the next scene is your own street.
            if (tab == "drivehome")
            {
                tab = "main";
                if (S.ActiveCar != null && S.ActiveCar.fuel > 1f)
                {
                    BuildChrome();
                    StartTown();
                    return;
                }
                BuildChrome();
                Rebuild();
                Toast("tank is dry — call the fuel truck before you set off");
                return;
            }

            if (tab == "town")
            {
                tab = "main";
                if (S.ActiveCar != null && S.ActiveCar.fuel > 1f)
                {
                    BuildChrome();
                    StartShops();
                    return;
                }
                BuildChrome();
                Rebuild();
                Toast("tank is dry — you are not driving anywhere");
                return;
            }

            // "charlotte" is the same hop again, for the row that used to be a
            // button in the house. Free roam is a DESTINATION now, chosen at the
            // line with the others rather than declared before setting off — so
            // it banks the drive down your own street on the way past, exactly
            // as the town does.
            if (tab == "charlotte")
            {
                tab = "main";
                if (S.ActiveCar != null && S.ActiveCar.fuel > 1f)
                {
                    BuildChrome();
                    // A refusal (MAIN ships no Charlotte) has toasted; the page
                    // under the toast must still be drawn.
                    if (!StartFreeRoam()) Rebuild();
                    return;
                }
                BuildChrome();
                Rebuild();
                Toast("tank is dry — you are not driving anywhere");
                return;
            }

            // "racenow" is the hop the RACE door at the line makes, and it is
            // the only one that STOPS on a page instead of loading a scene: the
            // pre-race page is where the venue, the purse and the tank are
            // confirmed, and it is drawn here in launcher mode (raceFromLine)
            // with START live. The leg down the street has already been banked
            // by the block above, which is the whole reason this goes through
            // the front end rather than straight to the grid.
            if (tab == "racenow")
            {
                tab = "prerace";
                raceFromLine = true;
                driveUnpaid = true;
                // AT THE LINE FOR THE CLUB RACE IN THE WRONG CAR. The owner's
                // rule: "considered missing event even if showing up with
                // wrong car" - so it is recorded the moment the player turns
                // up in it, and the page below is the ordinary pre-race page.
                // With several clubs racing at once, a car one of them takes
                // runs that one (the pre-race page); only a car NONE of them
                // takes is a wrong car for all of them, here.
                var due = Clubs.RacesDueNow(S);
                if (due.Count > 0 && !due.Exists(c => Clubs.RaceCarRefusal(S, c) == null))
                {
                    clubWrongCar = Clubs.RaceCarRefusal(S, due[0]) + " - COUNTS AS A MISSED CLUB RACE";
                    foreach (var c in due) Clubs.BeginRace(S, c);
                    LifeSimManager.Save();
                }
            }

            // "deliverrun" is the second hop of the same journey: the junction
            // menu routes through here so the loaded drive across town is
            // banked by the block above — LaunchDelivery opens with ClearAll
            // and would otherwise erase it — then carries straight on to the
            // run. The player sees one loading screen and arrives on the grid.
            if (tab == "deliverrun")
            {
                tab = "main";
                if (PizzaRun.Carrying && S.ActiveCar != null && S.ActiveCar.fuel > 1f)
                {
                    BuildChrome();
                    if (PizzaRun.LaunchDelivery(S)) return;
                    // The drop's venue is not in this build: nothing loaded,
                    // so the run is over and the page must be drawn.
                    PizzaRun.AbandonRun(S, "the delivery never left the junction");
                    LifeSimManager.Save();
                    Rebuild();
                    Toast("the run fell through: no drop to drive to");
                    return;
                }
                PizzaRun.AbandonRun(S, "the delivery fell through at the junction");
                LifeSimManager.Save();
                BuildChrome();
                Rebuild();
                Toast("the run fell through — no order to deliver");
                return;
            }

            // "meetrace" is the third hop of that shape, from the CAR MEET. The
            // player walked up to somebody's car in the lot and called them
            // out (OnFoot.MeetScreen); the town cannot start a race itself,
            // because leaving it has to bank the drive first and this scene is
            // the only place that happens. So the block above has just banked
            // the leg — as a commute: the night is paid for by the drive home
            // — and the race goes from here. One loading screen, and the
            // player is on the grid beside the car they were just looking at.
            if (tab == "meetrace")
            {
                tab = "main";
                var racer = CarMeets.TakePending(S);
                string no = racer == null ? "the race fell through" : CarMeets.Refusal(S, racer);
                if (no == null)
                {
                    BuildChrome();
                    // A refusal has toasted and loaded nothing; draw the page.
                    if (!StartMeetRace(racer)) Rebuild();
                    return;
                }
                // It fell through between the lot and here. Back to the lot,
                // with the reason, rather than home with an evening gone: the
                // car is still parked there.
                if (Town.TownReturn.Pending && CarWhere.Available(S, S.ActiveCar))
                {
                    CarMeets.ResultLine = no.ToUpperInvariant();
                    Town.TownReturn.Go();
                    return;
                }
                Town.TownReturn.Clear();
                BuildChrome();
                Rebuild();
                Toast(no);
                return;
            }

            // Arriving HOME by any other door with an order still on the seat
            // means it never went anywhere. Every route out of the town funnels
            // through this scene, so this one catch covers the pause menu's
            // EXIT and anything else that skips the polite paths.
            if (PizzaRun.Carrying)
            {
                PizzaRun.AbandonRun(S, "the order went cold on the passenger seat — no tip");
                LifeSimManager.Save();
            }
            // And a shift in town is over once you are home, however you got
            // here: END SHIFT has spent its blocks already, END DRIVE the one
            // block a drive costs (ApplyRaceResult, above).
            PizzaRun.EndShift();
            // (Two intent flags used to be cleared here — PizzaRun.DriveToShop
            // and CarMeets.Heading, the player's stated plans to work and to go
            // to the meet. Neither exists: the house declares nothing now, and
            // the town asks the calendar and the clock instead. A flag that has
            // to be cleared on every path home is a flag that will one day be
            // missed on one of them.)
            //
            // An arrival armed at a zone line and never used —
            // the player went to the garage instead — must not put the next
            // drive's car through a line it never crossed.
            Town.TownEdge.ArrivePending = false;

            // A CHALLENGE LEG THAT NEVER CAME BACK.
            //
            // This is the moment — and the only moment — that anything knows a
            // race is over without knowing how it went: the player is standing
            // in the house and there is no result in hand. The leg went to the
            // start line (StartRace stamped it), so by the owner's rule it is a
            // race that was missed, and a missed race is a loss. Run AFTER the
            // apply-back above, which clears the flag on every leg that did
            // report.
            string walkout = Blacklist.SweepInFlight(S);
            if (walkout != null) LifeSimManager.Save();
            // ...and an EVENT race that went to the line and never came back (v29).
            string evWalkout = Events.SweepInFlight(S);
            if (evWalkout != null) { LifeSimManager.Save(); walkout = walkout ?? evWalkout; }

            // THE INVITATION. Read before the chrome, because it decides
            // whether the strip has a RIVALS tab at all.
            string invite = Blacklist.CheckInvite(S);
            if (S.blInvited) LifeSimManager.Save();
            if (!S.blInvited && (tab == "rivals" || tab == "rivalroad")) tab = "main";

            BuildChrome();
            Rebuild();
            // What the load did to a save from before the editions: a race
            // booked at a venue this edition does not carry was cancelled,
            // with a line in the log saying why (LifeSimManager.EditionSanitize).
            // Said once, on the first screen, unless a result has the floor.
            string editionNote = LifeSimManager.TakeEditionNote();
            if (editionNote != null && raceSummary == null && driveSummary == null && walkout == null)
                Toast(editionNote);
            if (walkout != null && raceSummary == null) Toast(walkout);
            if (clubWrongCar != null) { Toast(clubWrongCar); clubWrongCar = null; }
            if (invite != null && raceSummary == null && walkout == null) Toast(invite + " - SEE RIVALS");
            if (raceSummary != null)
            {
                // What the race did to the car is the headline, not a footnote —
                // it is the thing the player has to act on before racing again.
                // A thrown engine, a diagnosis, a symptom, or a gauge that went
                // somewhere it should not have, in that order of urgency: see
                // LifeRules.DrainResultNote.
                string note = LifeRules.DrainResultNote();
                if (note != null) raceSummary += "  ·  " + note;
                Toast("RACE RESULT: " + raceSummary);
            }
            else if (driveSummary != null) Toast(driveSummary);
        }

        // =================== new-game wizard ===================
        void BuildWizard()
        {
            // The panel fills the canvas with a margin instead of taking a fixed
            // 760x640. A fixed panel cannot know how many jobs the list holds,
            // and the job rows grew past the confirm button — the same overlap
            // class as the body-over-tabs bug, in a different screen.
            // Everything below is anchored, never measured. Reading rect.width or
            // rect.height on a rect created this frame returns a value the layout
            // system has not resolved yet — that stale read is what produced both
            // the tab bar bunched to the left and a job list that overlapped its
            // own rows. Fractional anchors need no measurement to be correct.
            var root = MenuKit.Stretch(canvas.transform, "Wizard",
                Vector2.zero, Vector2.one, 40f, 40f, 24f, -24f, WizardBg);

            MenuKit.Label(root, "NEW GAME", MenuKit.Title, new Vector2(0.5f, 1f),
                new Vector2(0f, -18f), TextAnchor.MiddleCenter, MenuKit.Accent, 700f, bold: true)
                .rectTransform.pivot = new Vector2(0.5f, 1f);

            // --- identity row: name on the left half, age stepper beside it ---
            var idRow = MenuKit.Stretch(root, "IdRow",
                new Vector2(0f, 1f), new Vector2(1f, 1f), 40f, 40f, -168f, -84f);

            // The debug name is advertised here rather than hidden: it is a
            // testing shortcut, and one nobody can find is one nobody uses.
            // Width 380 is the budget on the NARROWEST canvas — a 4:3 desktop
            // puts the age stepper at about x=416 — so it must not grow.
            MenuKit.Label(idRow, "NAME   (TEST = DEBUG CAREER)", MenuKit.Small,
                new Vector2(0f, 1f), new Vector2(0f, 0f), TextAnchor.MiddleLeft,
                MenuKit.Dim, 380f);
            var fieldRect = MenuKit.Stretch(idRow, "NameField",
                new Vector2(0f, 0f), new Vector2(0.45f, 0f), 0f, 20f, 0f, 60f,
                new Color(0f, 0f, 0f, 0.55f));
            wizNameField = fieldRect.gameObject.AddComponent<InputField>();
            var nameText = MenuKit.Label(fieldRect, "", MenuKit.Body, new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), TextAnchor.MiddleLeft, Color.white, 380f);
            nameText.raycastTarget = false;
            var placeholder = MenuKit.Label(fieldRect, "DRIVER", MenuKit.Body, new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), TextAnchor.MiddleLeft, MenuKit.Dim, 380f);
            placeholder.raycastTarget = false;
            wizNameField.textComponent = nameText;
            wizNameField.placeholder = placeholder;
            wizNameField.characterLimit = 10;   // nameEntry.ts limit
            wizNameField.targetGraphic = fieldRect.GetComponent<Image>();

            // Age 21-60 (nameEntry.ts), default 25. The stepper sits a clear row
            // below its own label; overlapping the two clipped the word "AGE".
            var ageRow = MenuKit.Stretch(idRow, "AgeRow",
                new Vector2(0.45f, 0f), new Vector2(0.45f, 0f), 20f, -300f, 0f, 60f);
            // Clear of the stepper: the label box hangs below its pivot, so a
            // smaller offset put its descenders through the button's top rule.
            MenuKit.Label(ageRow, "AGE", MenuKit.Small, new Vector2(0f, 1f),
                new Vector2(0f, 44f), TextAnchor.MiddleLeft, MenuKit.Dim, 200f);
            var ageLabel = MenuKit.Label(ageRow, wizAge.ToString(), MenuKit.Head,
                new Vector2(0f, 0.5f), new Vector2(78f, 0f), TextAnchor.MiddleCenter,
                Color.white, 90f, height: 58f, bold: true);
            ageLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            MenuKit.Button(ageRow, "-", new Vector2(0f, 0.5f), new Vector2(0f, 0f),
                new Vector2(60f, 58f), () =>
                { wizAge = Mathf.Max(21, wizAge - 1); ageLabel.text = wizAge.ToString(); }, MenuKit.Head);
            MenuKit.Button(ageRow, "+", new Vector2(0f, 0.5f), new Vector2(156f, 0f),
                new Vector2(60f, 58f), () =>
                { wizAge = Mathf.Min(60, wizAge + 1); ageLabel.text = wizAge.ToString(); }, MenuKit.Head);

            // --- the job: one card, or a picker if the book is ever reopened
            MenuKit.Label(root, LifeRules.Jobs.Length > 1
                    ? "PICK A DAY JOB  (pays weekly, on Fridays)"
                    : "YOUR JOB",
                MenuKit.Small,
                new Vector2(0f, 1f), new Vector2(40f, -180f), TextAnchor.MiddleLeft,
                MenuKit.Dim, 700f);

            // Fills the name field for you. A UGUI InputField cannot be typed
            // into with a controller at all, so without this the debug career is
            // the one thing in the game a pad player simply cannot reach. Sits
            // right-anchored on this row: the label beside it is left-aligned
            // and its text runs out around x=480 on the narrowest canvas, well
            // clear of where this starts.
            // Pivots on its top-right corner (MenuKit.Button pivots on the
            // anchor), so it hangs into the 44-unit gap between the identity row
            // at -168 and the job list at -212: -171 to -209 clears both.
            MenuKit.Button(root, "USE TEST NAME", new Vector2(1f, 1f),
                new Vector2(-40f, -171f), new Vector2(200f, 38f),
                () => { if (wizNameField != null) wizNameField.text = LifeRules.DebugName; },
                MenuKit.Tiny);

            // ROUND COMPUTER 3 (the owner's rule: no option below the fold): on a short, wide canvas the
            // card and its four plan buttons did not fit the band over NEXT and the buttons had to be
            // scrolled to. There the band now runs to the panel's foot, the plan row is narrower, and
            // NEXT stands bottom-right beside it: the buttons are on screen; only the plan's terms scroll.
            bool wizTight = WizardScrollOn && LifeRules.Jobs.Length == 1 && MenuKit.DesignHeight - 360f < 292f;
            const float WizNextW = 300f;
            var list = MenuKit.Stretch(root, "JobList",
                Vector2.zero, Vector2.one, 40f, 40f, wizTight ? 24f : 100f, -212f);

            int n = LifeRules.Jobs.Length;

            // ONE JOB means there is nothing to pick, and a picker with a single
            // full-height row in it reads as a list that failed to load. Say what
            // the job IS instead — it is the whole premise of the career the
            // player is about to start, and this is the only screen with room to
            // state it. The picker below is kept intact for the day the job book
            // reopens (LifeRules.Jobs), which is one uncommented line away.
            if (n == 1)
            {
                wizJob = 0;
                var only = LifeRules.Jobs[0];
                // THE CARD SCROLLS IN ITS OWN BAND (owner, 2026-11-14, a
                // 2000x1077 window): the card and its health plan run 290 units
                // and the band between the name row and NEXT is 200 on any
                // canvas past 1.85:1, so the plan buttons and their terms ran
                // under NEXT. They scroll inside the band now, NEXT keeps the
                // band under it to itself, and the pad's cursor keeps its row
                // in view. PSX_WIZARD_SCROLL=0: drawn straight on, as before.
                var cardList = list;
                if (WizardScrollOn) list = MenuKit.ScrollBody(cardList);
                float cy = -14f;
                MenuKit.Label(list, only.name, MenuKit.Head, new Vector2(0f, 1f),
                    new Vector2(20f, cy), TextAnchor.MiddleLeft, MenuKit.Accent, 700f, bold: true);
                cy -= 44f;
                foreach (string line in new[]
                {
                    LifeRules.ShiftHours,
                    "No salary. Tips at the door, paid per drop.",
                    "You eat on shift, and the car is yours to keep running.",
                })
                {
                    MenuKit.Label(list, line, MenuKit.Small, new Vector2(0f, 1f),
                        new Vector2(20f, cy), TextAnchor.MiddleLeft, MenuKit.Dim, 760f);
                    cy -= 30f;
                }
                // R1c-B: the health plan is picked here, at hire.
                cy -= 8f;
                cy = WizardPlanRows(list, cy, wizTight ? MenuKit.HalfWidth * 2f - 160f - WizNextW - 40f : -1f);
                // The band: the root less its 24-unit margins, the 212 above
                // the list and the 100 kept under it for NEXT.
                if (WizardScrollOn) MenuKit.FitScrollContent(list, MenuKit.DesignHeight - 360f + (wizTight ? 76f : 0f), 8f);
                list = cardList;
            }
            else
            {
                var jobLabels = new Text[n];
                for (int i = 0; i < n; i++)
                {
                    int idx = i;
                    var job = LifeRules.Jobs[i];
                    // Row i claims the i-th horizontal band of the list container.
                    // Rows therefore always fit, whatever the container ends up being.
                    var btn = MenuKit.Button(list, "", new Vector2(0f, 1f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            wizJob = idx;
                            for (int j = 0; j < jobLabels.Length; j++)
                                jobLabels[j].color = j == idx ? MenuKit.Accent : Color.white;
                        }, MenuKit.Small);
                    var brt = btn.GetComponent<RectTransform>();
                    brt.anchorMin = new Vector2(0f, 1f - (i + 1) / (float)n);
                    brt.anchorMax = new Vector2(1f, 1f - i / (float)n);
                    brt.pivot = new Vector2(0.5f, 0.5f);
                    brt.offsetMin = new Vector2(0f, 3f);
                    brt.offsetMax = new Vector2(0f, -3f);

                    // Highlight the PRE-SELECTED row, not row zero. They were the
                    // same thing until the default moved, and a wizard that starts
                    // you on one job while pointing at another is how a player ends
                    // up in a career they did not choose.
                    jobLabels[i] = MenuKit.Label(btn.transform, job.name + "   —   $" + job.dailyPay + "/day",
                        MenuKit.Small, new Vector2(0f, 0.5f), new Vector2(20f, 0f),
                        TextAnchor.MiddleLeft, i == wizJob ? MenuKit.Accent : Color.white, 700f);
                    jobLabels[i].raycastTarget = false;
                }
            }

            // Bottom-RIGHT, not centred: the job card and its health plan row run
            // down the left, and on a wide (short) canvas they reach the bottom band.
            // Owner 11-14: the centred button sat over the plan row and its terms,
            // and a pad skipped straight past the plans to it.
            // With the card scrolling in its band (WizardScrollOn), NEXT sits in
            // the band under it, left-aligned under the plan buttons and as
            // wide as their row: nothing else is ever drawn there, and DOWN
            // from any of the four plans lands on it.
            bool under = WizardScrollOn && n == 1;
            bool nextLeft = under && !wizTight;   // (the tight canvas: bottom-right, beside the plan row)
            float nextW = wizTight ? WizNextW : under ? Mathf.Min(4f * 150f + 3f * 8f, MenuKit.HalfWidth * 2f - 200f) : 380f;
            MenuKit.Button(root, "NEXT: PICK A CAR", nextLeft ? new Vector2(0f, 0f) : new Vector2(1f, 0f),
                nextLeft ? new Vector2(60f, 20f) : new Vector2(-40f, 20f),
                new Vector2(nextW, 62f), () =>
                {
                    // An empty name is not a valid save: Start() routes a state
                    // with no playerName straight back into this wizard, so
                    // committing one traps the player in a loop they cannot see
                    // the cause of. It is also unavoidable on a pad, which
                    // cannot type into the field at all.
                    string chosen = wizNameField.text.Trim().ToUpper();
                    if (chosen.Length == 0) chosen = "DRIVER";
                    AskLicense(root, chosen);
                }, MenuKit.Body, new Color(0.62f, 0.48f, 0.12f, 1f));

            WirePanelNavigation(root);
            if (under)
            {
                // The pad: the four plans, then NEXT - DOWN from any plan lands
                // on NEXT and UP from NEXT on the plan picked, whatever the
                // geometry makes of a scrolled card (now, and again on top of
                // the graph the watch builds a frame later).
                WizardPlanLinks(root);
                var watch = GetComponent<MenuNavWatch>();
                if (watch != null) watch.applied = () => { if (root != null) WizardPlanLinks(root); };
            }
        }

        /// <summary>The NEW GAME card's pad links: each plan's DOWN is NEXT,
        /// NEXT's UP is the plan picked.</summary>
        void WizardPlanLinks(RectTransform root)
        {
            var keys = new[] { "NONE", "BASIC", "STANDARD", "PREMIUM" };
            Selectable next = null;
            var plans = new Selectable[keys.Length];
            foreach (var s in root.GetComponentsInChildren<Selectable>(false))
            {
                if (s.name == "Btn_NEXT: PICK A CAR") next = s;
                int i = System.Array.IndexOf(keys, s.name.StartsWith("Btn_") ? s.name.Substring(4) : "");
                if (i >= 0) plans[i] = s;
            }
            if (next == null) return;
            Selectable picked = null;
            for (int i = 0; i < plans.Length; i++)
            {
                if (plans[i] == null) continue;
                var nav = plans[i].navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnDown = next;
                plans[i].navigation = nav;
                var p = Insurance.PlanByKey(i == 0 ? "" : keys[i].ToLowerInvariant());
                if ((p != null ? p.key : "") == (wizPlan ?? "")) picked = plans[i];
                if (picked == null && i == plans.Length - 1) picked = plans[i];
            }
            if (picked == null) return;
            var nn = next.navigation;
            nn.mode = Navigation.Mode.Explicit;
            nn.selectOnUp = picked;
            next.navigation = nn;
            // The row above the card (the name, AGE - and +, USE TEST NAME):
            // DOWN is the plan picked, on every canvas. On 16:9 and 4:3 the
            // geometry found nothing under the age stepper and DOWN there did
            // nothing; on a wide phone it skipped the plans for NEXT
            // (NavScrollPreview, 2026-11-15). Only a graph that is explicit
            // already is touched: an automatic control's other moves stay its own.
            foreach (var s in root.GetComponentsInChildren<Selectable>(false))
            {
                bool top = s.name == "Btn_-" || s.name == "Btn_+" || s.name == "Btn_USE TEST NAME" ||
                           (wizNameField != null && s.gameObject == wizNameField.gameObject);
                if (!top || s.navigation.mode != Navigation.Mode.Explicit) continue;
                var tn = s.navigation;
                tn.selectOnDown = picked;
                s.navigation = tn;
            }
        }

        /// <summary>PSX_WIZARD_SCROLL=0: the NEW GAME card drawn straight onto
        /// the panel with NEXT bottom-right, as before (it overlapped the plans
        /// on a canvas between about 1.8:1 and 2:1).</summary>
        public static bool WizardScrollOn = System.Environment.GetEnvironmentVariable("PSX_WIZARD_SCROLL") != "0";

        /// <summary>NEW GAME in the tunnel (NewGameIntro): the wizard's own panels near-black too, so the screen
        /// reads as the dark of the bore and not as a grey menu over it (the charcoal panel otherwise).</summary>
        bool tunnelBlack;
        Color WizardBg => tunnelBlack ? new Color(0.045f, 0.045f, 0.045f, 0.92f) : MenuKit.PanelBg;

        /// <summary>A new career answering NO drives the guided first drive once
        /// its car is chosen (City.FirstDrive).</summary>
        static bool wizFirstDrive;
        /// <summary>Carried across the scene reload into StartFreeRoam.</summary>
        static bool pendingFirstDrive;

        /// <summary>The owner's question, asked over the name screen before the
        /// career is made, so backing out of it changes nothing.</summary>
        void AskLicense(RectTransform root, string chosen)
        {
            var ask = MenuKit.Stretch(root, "License", new Vector2(0f, 0f), new Vector2(1f, 1f), 0f, 0f, 0f, 0f,
                tunnelBlack ? WizardBg : new Color(0.08f, 0.08f, 0.08f, 1f));
            void Begin(bool firstDrive)
            {
                wizFirstDrive = firstDrive;
                LifeSimManager.StartNewGame(chosen, wizAge, wizJob, LifeRules.NewGameDay);   // (12-13) 1 June
                // R1c-B: the plan picked on the job card, at hire.
                if (Insurance.HealthOn) Insurance.ChoosePlan(LifeSimManager.State, wizPlan);
                Destroy(root.gameObject);
                BuildCarPick();
            }
            void Page(string line, string yes, UnityEngine.Events.UnityAction onYes,
                      string no, UnityEngine.Events.UnityAction onNo,
                      UnityEngine.Events.UnityAction onBack = null)
            {
                // Out of the hierarchy now: the nav graph below is built this frame.
                for (int i = ask.childCount - 1; i >= 0; i--)
                {
                    var old = ask.GetChild(i);
                    old.SetParent(null);
                    Destroy(old.gameObject);
                }
                MenuKit.Label(ask, line, MenuKit.Head, new Vector2(0.5f, 0.5f), new Vector2(0f, 90f),
                    TextAnchor.MiddleCenter, MenuKit.Accent, 900f, height: 110f, bold: true);
                MenuKit.Button(ask, yes, new Vector2(0.5f, 0.5f), new Vector2(-170f, -30f), new Vector2(320f, 62f), onYes, MenuKit.Body);
                MenuKit.Button(ask, no, new Vector2(0.5f, 0.5f), new Vector2(170f, -30f), new Vector2(320f, 62f), onNo, MenuKit.Body);
                if (onBack != null)
                    MenuKit.Button(ask, "<  BACK", new Vector2(0.5f, 0.5f), new Vector2(0f, -112f), new Vector2(240f, 52f), onBack, MenuKit.Small);
                WirePanelNavigation(ask);
            }
            UnityEngine.Events.UnityAction first = null;
            first = () => Page("DO YOU ALREADY HAVE A LICENSE?",
                "YES", () => Page("THIS WILL SKIP THE TUTORIAL.\nDO YOU WISH TO CONTINUE?",
                                  "YES, SKIP IT", () => Begin(false), "GO BACK", first),
                "NO", () => Begin(true),
                () =>
                {
                    ask.SetParent(null);
                    Destroy(ask.gameObject);
                    WirePanelNavigation(root);
                });
            first();
        }

        /// <summary>
        /// Navigation for a one-off panel (the wizard, the car picker) that is
        /// not part of the tabbed home surface.
        ///
        /// The cursor starts on the first BUTTON rather than the first
        /// selectable: the wizard's first control is the name field, and
        /// selecting a UGUI InputField activates it — which on a handheld throws
        /// the soft keyboard over the screen before the player has asked for it.
        /// </summary>
        void WirePanelNavigation(RectTransform root)
        {
            var items = MenuNav.Collect(root);
            MenuNav.Column(items);
            Selectable first = null;
            foreach (var s in items) if (s is Button) { first = s; break; }
            if (first == null && items.Count > 0) first = items[0];
            MenuNav.Select(first);
            var watch = MenuNav.Watch(gameObject, first);
            // The wizard's age stepper is a row (- 25 +) and its job list is a
            // column; only the resolved rects know which is which.
            MenuNav.Defer(watch, null, items, null);
        }

        /// <summary>
        /// Step two of the wizard: which car you show up in. Three backstory
        /// lanes, and the rule that makes them backstory rather than a purchase —
        /// the down payment happened before day one, so picking the new car does
        /// not touch your savings. Only the monthly payment follows you.
        /// </summary>
        void BuildCarPick()
        {
            // THE SHOWROOM: the lanes one at a time on the stage (LifeHomeScreen.Showroom.cs).
            if (Showroom.On && BuildCarPickShowroom()) return;
            // As tall as its three lanes, not a fixed 640: a wide phone's
            // canvas is ~590 units high and the title went off the top.
            var root = MenuKit.Rect(canvas.transform, "CarPick",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(900f, 110f + 3 * 132f + 14f), WizardBg);

            MenuKit.Label(root, "WHAT ARE YOU DRIVING?", 30, new Vector2(0.5f, 1f),
                new Vector2(0f, -28f), TextAnchor.MiddleCenter, MenuKit.Accent, 840f, bold: true)
                .rectTransform.pivot = new Vector2(0.5f, 1f);
            MenuKit.Label(root, "Your savings are yours either way — the payments are what follow you.",
                15, new Vector2(0.5f, 1f), new Vector2(0f, -66f), TextAnchor.MiddleCenter,
                MenuKit.Dim, 840f).rectTransform.pivot = new Vector2(0.5f, 1f);

            // Rolled once per new game, so backing out of the close-up comes
            // back to the same three cars rather than a fresh roll.
            if (pickLanes == null) pickLanes = CarMarket.RollStartingLanes(S.basePay, S.creditScore);
            var lanes = pickLanes;
            if (lanes.Count == 0)
            {
                // No catalog: fall back to the built-in car rather than stranding
                // the player in a wizard with nothing to choose.
                LifeRules.SeedFallbackCar(S);
                LifeSimManager.Save();
                SceneManager.LoadScene(0);
                return;
            }

            // A still of each car beside its lane (owner, 2026-10-31: see the
            // car before you pick it). Stills rather than three turntables:
            // the viewer is one rig, and the close-up is where it spins.
            ReleasePickShots();
            const float ShotW = 176f, ShotH = 110f, TextX = 40f + ShotW + 16f, TextW = 820f - ShotW - 32f;
            float y = -110f;
            foreach (var lane in lanes)
            {
                var captured = lane;
                int age = CarMarket.GameStartYear - lane.spec.modelYear;
                string money = lane.financed
                    ? MenuKit.Money(lane.monthly) + "/mo for " + lane.months + " months"
                    : "paid off — no payments";

                // Opens the close-up; nothing is committed until DRIVE THIS ONE.
                MenuKit.Button(root, "", new Vector2(0f, 1f), new Vector2(40f, y),
                    new Vector2(820f, 118f), () =>
                    {
                        ReleasePickShots();
                        Destroy(root.gameObject);
                        BuildCarConfirm(captured);
                    }, 16);

                var shot = Viewer.Snapshot(lane.spec);
                pickShots.Add(shot);
                var frame = MenuKit.Rect(root, "Shot", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(44f, y - 4f), new Vector2(ShotW, ShotH), new Color(0f, 0f, 0f, 0.55f));
                var frameImg = frame.GetComponent<Image>();
                if (frameImg != null) frameImg.raycastTarget = false;
                var raw = new GameObject("CarShot").AddComponent<RawImage>();
                raw.transform.SetParent(frame, false);
                raw.texture = shot;
                raw.raycastTarget = false;
                raw.rectTransform.anchorMin = Vector2.zero; raw.rectTransform.anchorMax = Vector2.one;
                raw.rectTransform.offsetMin = Vector2.zero; raw.rectTransform.offsetMax = Vector2.zero;

                MenuKit.Label(root, lane.label, 20, new Vector2(0f, 1f),
                    new Vector2(TextX, y - 10f), TextAnchor.MiddleLeft, MenuKit.Accent, TextW, bold: true)
                    .raycastTarget = false;
                MenuKit.Label(root, lane.spec.name, 17, new Vector2(0f, 1f),
                    new Vector2(TextX, y - 38f), TextAnchor.MiddleLeft, Color.white, TextW)
                    .raycastTarget = false;
                MenuKit.Label(root, CarSpec.ToHp(lane.spec.hp) + " hp · " + lane.spec.drv + " · " +
                        DriveSide.Label(lane.spec.id) + " · " +
                        age + " yr · " + lane.odoMiles.ToString("N0") + " mi · cond " + lane.cond,
                    14, new Vector2(0f, 1f), new Vector2(TextX, y - 62f),
                    TextAnchor.MiddleLeft, MenuKit.Dim, TextW).raycastTarget = false;
                MenuKit.Label(root, money + "   ·   " + lane.blurb, 14, new Vector2(0f, 1f),
                    new Vector2(TextX, y - 86f), TextAnchor.MiddleLeft,
                    lane.financed ? MenuKit.Bad : MenuKit.Good, TextW).raycastTarget = false;
                y -= 132f;
            }

            WirePanelNavigation(root);

            // The menu preview photographs the close-up as well (it clears this).
            if (PreviewConfirmLane >= 0 && PreviewConfirmLane < lanes.Count)
            {
                var lane = lanes[PreviewConfirmLane];
                ReleasePickShots();
                DestroyImmediate(root.gameObject);
                BuildCarConfirm(lane);
            }
        }

        /// <summary>Editor preview hook: open this lane's close-up straight
        /// after the pick is built. -1 in play.</summary>
        public static int PreviewConfirmLane = -1;

        /// <summary>The three lanes rolled for this new game.</summary>
        System.Collections.Generic.List<CarMarket.StartingLane> pickLanes;
        /// <summary>The lanes' stills; owned here and released with the panel.</summary>
        readonly System.Collections.Generic.List<RenderTexture> pickShots =
            new System.Collections.Generic.List<RenderTexture>();

        void ReleasePickShots()
        {
            foreach (var t in pickShots) if (t != null) { t.Release(); Destroy(t); }
            pickShots.Clear();
        }

        /// <summary>
        /// The close-up before committing: the car big on the turntable (drag
        /// to spin it), the full sheet beside it, and the money in plain words.
        /// BACK returns to the same three lanes.
        /// </summary>
        void BuildCarConfirm(CarMarket.StartingLane lane)
        {
            var spec = lane.spec;
            // As wide as the canvas allows: 1100 on a 16:9 monitor, less on a
            // 4:3 canvas (960 units), where a fixed 1100 ran off both edges.
            const float H = 590f;
            float W = Mathf.Min(1100f, MenuKit.HalfWidth * 2f - 32f);
            float ViewW = Mathf.Round(W * 0.545f), ViewH = Mathf.Round(ViewW * 0.625f);
            var root = MenuKit.Rect(canvas.transform, "CarConfirm",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(W, H), WizardBg);

            MenuKit.Label(root, lane.label, 18, new Vector2(0f, 1f), new Vector2(30f, -14f),
                TextAnchor.MiddleLeft, MenuKit.Accent, W - 60f, height: 26f, bold: true);
            MenuKit.Label(root, spec.name, 26, new Vector2(0f, 1f), new Vector2(30f, -42f),
                TextAnchor.MiddleLeft, Color.white, W - 60f, height: 34f, bold: true);

            var view = MenuKit.Rect(root, "View", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -86f), new Vector2(ViewW, ViewH), new Color(0f, 0f, 0f, 0.55f));
            Viewer.Show(spec);
            Viewer.AttachTo(view);
            MenuKit.Label(root, "drag to turn it", 13, new Vector2(0f, 1f),
                new Vector2(30f, -86f - ViewH - 4f), TextAnchor.MiddleLeft, MenuKit.Dim, ViewW, height: 20f)
                .raycastTarget = false;

            // The sheet: what the car is, then what it is like now, then what
            // it costs. US units, the way the rest of the menus read.
            int age = CarMarket.GameStartYear - spec.modelYear;
            int lbft = Mathf.RoundToInt(spec.peakTorqueNm * 0.7376f);
            int lb = Mathf.RoundToInt(spec.kg * 2.2046f);
            int mph = Mathf.RoundToInt(spec.topSpeedMps * 2.2369f);
            string engine = ((spec.dispCc > 0 ? (spec.dispCc / 1000f).ToString("0.0") + " L " : "") +
                             (string.IsNullOrEmpty(spec.eType) ? "" : spec.eType + " ") +
                             (string.IsNullOrEmpty(spec.asp) ? "" : spec.asp)).Trim();
            // The cam type is what gives way: TURBO matters more, and the value column is narrow on 4:3.
            if (engine.Length > 22) engine = engine.Replace(" (DOHC)", "").Replace(" (SOHC)", "");
            var rows = new System.Collections.Generic.List<(string k, string v)>
            {
                ("YEAR", spec.modelYear + "  (" + age + " yr old)"),
                ("ENGINE", engine.Length > 0 ? engine : "-"),
                ("POWER", CarSpec.ToHp(spec.hp) + " hp"),
                ("TORQUE", lbft > 0 ? lbft + " lb-ft" : "-"),
                ("WEIGHT", lb > 0 ? lb.ToString("N0") + " lb" : "-"),
                ("DRIVE", spec.drv + "  ·  " + DriveSide.Label(spec.id)),
                ("GEARBOX", spec.gears + "-speed " + (spec.defaultManual ? "manual" : "automatic")),
                ("TOP SPEED", mph > 0 ? mph + " mph" : "-"),
                ("MILEAGE", lane.odoMiles.ToString("N0") + " mi"),
                ("CONDITION", lane.cond + " / 100"),
            };
            if (lane.financed)
            {
                rows.Add(("PAYMENT", MenuKit.Money(lane.monthly) + "/mo x " + lane.months));
                rows.Add(("ALL IN", MenuKit.Money(lane.monthly * lane.months)));
            }
            else rows.Add(("PAYMENT", "paid off"));

            float sx = 30f + ViewW + 24f, sw = W - sx - 30f, y = -90f;
            foreach (var (k, v) in rows)
            {
                bool money = k == "PAYMENT" || k == "ALL IN";
                MenuKit.Label(root, k, 14, new Vector2(0f, 1f), new Vector2(sx, y),
                    TextAnchor.MiddleLeft, MenuKit.Dim, sw * 0.38f, height: 24f).raycastTarget = false;
                MenuKit.Label(root, v, 15, new Vector2(0f, 1f), new Vector2(sx + sw * 0.38f, y),
                    TextAnchor.MiddleLeft, money ? (lane.financed ? MenuKit.Bad : MenuKit.Good) : Color.white,
                    sw * 0.62f, height: 24f).raycastTarget = false;
                y -= 28f;
            }
            MenuKit.Label(root, lane.blurb, 14, new Vector2(0f, 1f), new Vector2(sx, y - 4f),
                TextAnchor.MiddleLeft, lane.financed ? MenuKit.Bad : MenuKit.Good, sw, height: 24f)
                .raycastTarget = false;

            MenuKit.Button(root, "DRIVE THIS ONE", new Vector2(0f, 0f), new Vector2(30f, 22f),
                new Vector2(ViewW, 58f), () =>
                {
                    if (viewer != null) viewer.SetVisible(false);
                    pickLanes = null;
                    CarMarket.ApplyStartingLane(S, lane);
                    LifeSimManager.Save();
                    if (wizFirstDrive)
                    {
                        wizFirstDrive = false;
                        pendingFirstDrive = true;
                        PendingTab = "charlotte";
                    }
                    // out of the tunnel first (NewGameIntro; false = off, or it cannot run here)
                    if (!NewGameIntro.Launch(S)) SceneManager.LoadScene(0);   // reload home, now in play mode
                }, MenuKit.Body, new Color(0.62f, 0.48f, 0.12f, 1f));
            MenuKit.Button(root, "BACK", new Vector2(1f, 0f), new Vector2(-30f, 22f),
                new Vector2(sw, 58f), () =>
                {
                    if (viewer != null) viewer.SetVisible(false);
                    Destroy(root.gameObject);
                    BuildCarPick();
                }, MenuKit.Body);

            WirePanelNavigation(root);
        }

        // =================== chrome ===================
        void BuildChrome()
        {
            // Chrome stretches to the canvas width instead of assuming 1280, so a
            // wide phone gets a full-width header rather than a 1280 island.
            var header = MenuKit.Stretch(canvas.transform, "Header",
                new Vector2(0f, 1f), new Vector2(1f, 1f), 0f, 0f, -HeaderH, 0f,
                new Color(0.03f, 0.03f, 0.07f, 1f));
            // WHERE THE PLAYER IS: AT HOME, or AT <PLACE> while they stand at a counter,
            // the yard or a lot (HeaderWhere; set on every refresh).
            headerTitle = MenuKit.Label(header, "AT HOME", MenuKit.Head, new Vector2(0f, 0.5f),
                new Vector2(30f, 20f), TextAnchor.MiddleLeft, MenuKit.Accent, 320f, bold: true);
            dateText = MenuKit.Label(header, "", MenuKit.Small, new Vector2(0f, 0.5f),
                new Vector2(30f, -22f), TextAnchor.MiddleLeft, MenuKit.Dim, 620f);
            // Right-aligned to the right edge, under the money. Anchored at the
            // CENTRE and left-aligned, it started roughly where the date line
            // ended on a 16:9 monitor and printed straight through it on a 4:3
            // canvas — the two lines are only 960 units apart there, and both
            // were reserving 620+ of them. Aligning each to its own edge means
            // neither has to know how long the other's string turned out.
            healthText = MenuKit.Label(header, "", MenuKit.Small, new Vector2(1f, 0.5f),
                new Vector2(-30f, -22f), TextAnchor.MiddleRight, MenuKit.Dim, 640f);
            moneyText = MenuKit.Label(header, "", MenuKit.Head, new Vector2(1f, 0.5f),
                new Vector2(-30f, 8f), TextAnchor.MiddleRight, MenuKit.Good, 340f, bold: true);

            var bar = MenuKit.Stretch(canvas.transform, "Tabs",
                new Vector2(0f, 1f), new Vector2(1f, 1f), 0f, 0f,
                -(HeaderH + TabH), -HeaderH, new Color(0.07f, 0.06f, 0.12f, 1f));
            // FOUR tabs. It was eight, and the owner's 2026-09-17 brief folded
            // EAT, BILLS, JOBS and OPTIONS into MAIN ("Job, Bills, Eat and all
            // options can all be added to Main menu tab with Calendar, Free
            // Roam"). They are pages still — reached from a tile row on the
            // launch screen — and BACK/B puts you down on MAIN, which is what
            // ParentTabOf says about anything it has no other answer for.
            //
            // The CALENDAR is not a tab either: it IS MAIN now.
            // RIVALS only once the player has been asked onto the blacklist
            // (owner, 2026-10-31) — before that there is no list to show them.
            tabIds = S.blInvited ? new[] { "main", "garage", "wheels", "rivals", "news" }
                                 : new[] { "main", "garage", "wheels", "news" };
            // THE HOUSE MENU (owner, 2026-12-13; LAB "homemenu", OFF = the line
            // above): MY CARS, INVENTORY, COMPUTER, PHONE beside MAIN. The paper
            // is on the computer and the wheel rack is in the inventory
            // (LifeHomeScreen.HomePC.cs).
            if (HomeMenu.On)
                tabIds = S.blInvited && !PcSites.On ? new[] { "main", "garage", "inventory", "computer", "phone", "rivals" }
                                     : new[] { "main", "garage", "inventory", "computer", "phone" };
            homeMenuBuilt = HomeMenu.On;

            string[] tabs = tabIds;
            tabButtons.Clear();
            // Each tab claims its share of the bar by ANCHOR, not by a width
            // computed from the canvas. Reading canvas.rect.width here returns a
            // stale value — the scaler has not resolved for this frame yet — and
            // the tabs came out sized for a canvas that never existed, bunched
            // against the left edge. Fractional anchors need no measurement and
            // stay correct on every screen.
            for (int i = 0; i < tabs.Length; i++)
            {
                string captured = tabs[i];
                var btn = MenuKit.Button(bar, TabCaption(tabs[i]), new Vector2(0f, 0.5f),
                    Vector2.zero, Vector2.zero,
                    () => { tab = captured; buyTarget = null; confirmNewGame = false; Rebuild(); },
                    // MinLabelSize, not Small. The strip is the one place in
                    // this menu where the type has to go to the floor: eight
                    // captions share 960 units on a 4:3 desktop and "OPTIONS"
                    // at Small (22) is wider than the cell it has to sit in.
                    MenuKit.MinLabelSize);

                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(i / (float)tabs.Length, 0f);
                rt.anchorMax = new Vector2((i + 1) / (float)tabs.Length, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = new Vector2(6f, 7f);
                rt.offsetMax = new Vector2(-6f, -7f);
                tabButtons.Add(btn);
            }
            // Left/right walks the strip. The bar is built left to right, so
            // creation order is the order on screen — no rect has to be measured
            // to know which tab is next, which is the only way to get this right
            // in a menu that is assembled and navigated in the same frame.
            MenuNav.Row(tabButtons.ConvertAll(b => (Selectable)b));
            // The one way out below the base level, where the strip stands: it
            // never scrolls away, which a button at the foot of a page does.
            tabBack = MenuKit.Button(bar, "<  BACK", new Vector2(0f, 0.5f), new Vector2(32f, 0f),
                new Vector2(180f, TabH - 14f), GoBack, MenuKit.MinLabelSize);
            MenuNav.Row(new System.Collections.Generic.List<Selectable> { tabBack });
        }

        /// <summary>
        /// What a tab says on the strip, which is no longer always its id.
        ///
        /// The second tab is MY CARS (the owner's word for it, 2026-09-18): the
        /// page is a list of what you own and where each of them is standing,
        /// and most of them are NOT in the garage — one is, one is on the
        /// drive, the rest are in the yard or at a shop. The page id stays
        /// "garage", because it is what four other scenes send in PendingTab
        /// and what every BACK chain resolves to; a caption is a thing the
        /// player reads, an id is a thing the code does.
        /// </summary>
        static string TabCaption(string id) =>
            id == "garage" ? "MY CARS" : id == "wheels" ? "STORED WHEELS" : id.ToUpper();

        /// <summary>
        /// Header and tab-bar heights. The body is positioned FROM these rather
        /// than given a fixed height, which is what stops it riding up over the
        /// chrome on a short canvas.
        ///
        /// Proportional to the design column, not fixed: on a handheld that
        /// column is 460 units, and a fixed 96+62 of chrome would eat a third of
        /// the screen before any content was drawn. As fractions the chrome
        /// stays the same share of the screen — and the tab bar stays
        /// finger-sized, because the whole canvas is magnified on exactly the
        /// devices where that matters.
        /// </summary>
        // (round PCMODEL-1215: a page laid out for a device's screen has neither - LifeHomeScreen.Device.cs)
        static float HeaderH => deviceLayout ? 0f : MenuKit.DesignHeight * 0.133f;   // 96 at 720
        static float TabH => deviceLayout ? 0f : MenuKit.DesignHeight * 0.086f;      // 62 at 720
        /// <summary>Height of the scrolling viewport, computed rather than
        /// measured — reading the rect of a panel created this frame is the
        /// stale-rect trap that has broken this menu twice.</summary>
        static float BodyH => MenuKit.DesignHeight - HeaderH - TabH;

        RectTransform bodyViewport;

        /// <summary>
        /// Left and right edges of the content column, in canvas units from the
        /// centre. Derived from the real canvas, because the design column is
        /// 720 units tall on a desktop and 560 on a handheld and the WIDTH
        /// follows the height — so a margin hard-coded for one screen runs off
        /// another. The narrowest case is a 4:3 desktop at +/-480; a 2.24:1
        /// phone gives +/-627.
        /// </summary>
        static float ColL => -(MenuKit.HalfWidth - sideInset * 0.5f) * 0.95f;
        static float ColR => (MenuKit.HalfWidth - sideInset * 0.5f) * 0.95f;
        /// <summary>How much of the page's right side the car panel holds.</summary>
        static float sideInset;
        static float ColW => ColR - ColL;

        /// <summary>
        /// MAIN's two columns.
        ///
        /// The launch screen is a PAGE, not a list. It used to be one 460-wide
        /// stack the better part of 900 units tall, on a phone column that is
        /// 437 - so over half of it lived below a fold, and the race button and
        /// SLEEP could not be looked at in the same glance. Width is the
        /// resource this menu HAS: the narrowest canvas is 912 units across and
        /// only 437 tall. So MAIN spends width instead of height - the venue
        /// and the way out of the door on the left, what today is on the right,
        /// and nothing off the bottom.
        ///
        /// Both derive from ColW rather than from a constant, and the PAIR is
        /// centred rather than pinned left, so a 16:9 monitor gets two columns
        /// in the middle of the screen and not two columns hugging one edge.
        /// </summary>
        const float MainGutter = 22f;
        static float MainColW => Mathf.Min(470f, (ColW - MainGutter) * 0.5f);
        static float MainLeftX => -(MainColW * 2f + MainGutter) * 0.5f;
        static float MainRightX => MainLeftX + MainColW + MainGutter;

        /// <summary>
        /// The lowest y a MAIN column may put the BOTTOM of a row at and still
        /// leave the page un-scrolled.
        ///
        /// Both columns carry one block with no fixed size - the fault list on
        /// the left, the activity log on the right - and both of those are why
        /// the old page was a tower. Giving them a hard row count means picking
        /// a number that fits a 562-unit desktop and overflows a 437-unit
        /// phone, or one that fits the phone and wastes the desktop. Measuring
        /// against the floor instead means each screen prints as many as it has
        /// room for and counts the rest, and neither block can push MAIN below
        /// the fold however long a career runs.
        /// </summary>
        static float MainFloor => -(BodyH - MenuKit.ScrollPad);

        // =================== the screen changing size ===================
        MenuKit.ScreenWatch screenWatch;

        /// <summary>Re-lay the menu out once the screen has settled on a new
        /// size (MenuKit.ScreenWatch: the WebGL canvas sizes itself after the
        /// first frame, and a fullscreen toggle or a turned phone does it
        /// again). True when it did. Every frame from Update; the preview
        /// calls it to prove a resize between build and capture.</summary>
        internal bool TickScreenWatch()
        {
            if (screenWatch == null || !screenWatch.Settled()) return false;
            Relayout();
            return true;
        }

        /// <summary>The chrome and the page again, for the screen as it is
        /// now: the scaler's design column, the header and tab strip (their
        /// heights are fractions of that column) and the page (its columns
        /// are fractions of the width). The wizard and the car pick are
        /// stretched panels, so the scaler is all they need.</summary>
        void Relayout()
        {
            if (canvas == null) return;
            MenuKit.Rescale(canvas);
            if (wizard || tabButtons.Count == 0) return;
            KillNow(canvas.transform.Find("Header"));
            KillNow(canvas.transform.Find("Tabs"));
            KillNow(bodyViewport);
            bodyViewport = null;
            BuildChrome();
            Rebuild();
            canvas.transform.Find("Toast")?.SetAsLastSibling();
        }

        /// <summary>Gone this frame: hidden at once and destroyed at its end
        /// in play mode; destroyed outright in the editor preview, where no
        /// frame ever ends.</summary>
        static void KillNow(Component c)
        {
            if (c == null) return;
            if (Application.isPlaying) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
            else DestroyImmediate(c.gameObject);
        }

        /// <summary>The old page, on a rebuild: destroyed at the frame's end in the game (as before);
        /// outright in the editor preview, where no frame ever ends - so a preview can turn a page
        /// (round MENUS-1214's check walks every NEXT) without the old one staying under the new.</summary>
        static void KillBody(GameObject g)
        {
            if (Application.isPlaying) Destroy(g); else DestroyImmediate(g);
        }

        void Rebuild()
        {
            if (FateDue()) tab = "fate";   // R1c-A: the hospital, a write-off, the obituary come first
            PopupGate();   // v31: a waiting notice takes the page (LifeHomeScreen.HomePC.cs)
            // Round PCMODEL-1215: the computer's pages are shown on the modelled PC's screen and laid out
            // for it; every other page gets the window back (LifeHomeScreen.Device.cs).
            bool onDevice = DeviceBegin();
            try { RebuildPage(); }
            finally { DeviceEnd(onDevice); }
        }

        void RebuildPage()
        {
            // The world's date, for whichever scene loads next. Here rather
            // than at each launch site because there are five of those and
            // the season is not a property of a race.
            RaceHandoff.CalendarDay = S.day;
            // And the weather is the calendar's again: a sky the debug bench
            // forced belongs to the drive it was forced in.
            RaceHandoff.WeatherOverride = -1;
            RaceHandoff.SkyOverride = RaceHandoff.RoadOverride = -1;
            RaceHandoff.RainRateOverride = -1f;
            // Before the page it points at stops existing. Every button on
            // these screens ends in a Rebuild, so without this the cursor was
            // thrown back to the top of the page on every single press — which
            // is what "I select the button, and it places me back to the top"
            // was, and what made erasing a save ten presses down and then ten
            // presses down again.
            CaptureNavCursor();
            HomePcReset();   // the computer's taskbar and its share of the body (LifeHomeScreen.HomePC.cs)
            if (bodyViewport != null) KillBody(bodyViewport.gameObject);
            // Fill everything below the tab bar. The old fixed 560-tall panel
            // anchored to the bottom overlapped the tabs on any canvas shorter
            // than 718 units — which a 2.24:1 phone is.
            bodyViewport = MenuKit.Stretch(canvas.transform, "Body",
                new Vector2(0f, 0f), new Vector2(1f, 1f), 0f, 0f, 0f, -(HeaderH + TabH));
            if (carSide != null) KillBody(carSide.gameObject);
            carSide = null;
            sideInset = CarSidePage(tab) ? SideW : 0f;
            sideSkin = -1;
            bodyViewport.offsetMax = new Vector2(-sideInset, bodyViewport.offsetMax.y);
            // Tabs build into the scroll CONTENT, not the viewport, so a screen
            // taller than the phone column scrolls instead of being cut off.
            body = MenuKit.ScrollBody(bodyViewport);

            moneyText.text = MenuKit.Money(S.money);
            RefreshHeaderTitle();
            // The day's headline at home and the air right now (the climate,
            // 2026-10-25): "RAIN 54F", or just the temperature on a clear day.
            string weather = Seasons.WeatherLabel(Seasons.WeatherFor(S.day));
            var home = Seasons.At(S.day, TimeOfDay.ForSlot(S.slotIndex, S.day), "Charlotte");
            string air = S.day > 0 ? Seasons.Temp(home.airC) : null;
            weather = weather != null ? weather + (air != null ? " " + air : "") : air;
            dateText.text = LifeRules.DateLabel(S.day) + "  ·  " +
                            LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0, LifeRules.SlotCount - 1)] +
                            (weather != null ? "  ·  " + weather : "") +
                            (S.debugMode ? "  ·  DEBUG" : "");
            healthText.text = "HEALTH " + Mathf.RoundToInt(S.health) + " (" + LifeRules.HealthLabel(S.health) + ")" +
                              "   REP " + Mathf.RoundToInt(S.streetRep) + " (" + LifeRules.StreetTier(S.streetRep).name + ")";

            // The turntable is off unless the page about to be built asks for
            // it. Rebuild destroys the RawImage that was showing it, so a viewer
            // left running would be a camera rendering into nothing.
            if (viewer != null)
            {
                viewer.SetVisible(false);
                viewer.LeaveStudio();   // a page with a showroom puts it back
                viewer.SetPose(CarViewer.ViewPose.Showroom);
            }
            if (tab != "inspectfocus" && tab != "wheels") inspectWheelsOff = false;
            if (tab != "wheels") wheelsFromInspect = false;

            PagerReset();   // round MENUS-1214: the page about to be built says what its frame and its pager are
            DealerPicsStop();   // (part B) pictures a page was still waiting for stop with it
            switch (tab)
            {
                case "main": BuildMain(); break;
                case "garage": BuildGarage(); break;
                case "wheels": BuildStoredWheels(); break;
                case "parts": BuildStoredParts(); break;
                case "partfit": BuildPartFit(); break;
                case "carmenu": BuildCarMenu(); break;
                case "specs": BuildSpecs(); break;
                // The old calendar page's id, kept for anything that still
                // sends it: it is the month view of MAIN now.
                case "calendar": tab = "main"; calView = CalView.Month; BuildMain(); break;
                case "prerace": BuildPreRace(); break;
                case "drive": BuildDrive(); break;
                case "rivals": BuildRivals(); break;
                case "rivalroad": BuildRivalRoad(); break;
                case "news": BuildNews(); break;
                case "options": BuildOptions(); break;
                case "service": BuildService(); break;
                case "paint": BuildPaint(); break;
                case "tune": BuildTune(); break;
                case "setup": BuildSetup(); break;
                case "market": BuildMarket(); break;
                case "dealer": BuildDealer(); break;
                case "viewing": BuildViewing(); break;
                case "junkyard": BuildJunkyard(); break;
                case "buy": BuildBuyDetail(); break;
                case "debugcars": BuildDebugCars(); break;
                case "inspect": if (Workbench.On) BuildBench(); else BuildInspect(); break;   // INSPECT-1220: one screen
                case "inspectfocus": if (Workbench.On) BuildBench(); else BuildInspectFocus(); break;
                case "toolbox": BuildToolbox(); break;
                case "plate": BuildPlate(); break;   // PLATES-1220: LifeHomeScreen.Plate.cs
                case "eat": BuildEat(); break;
                case "bills": BuildBills(); break;
                case "jobs": BuildJobs(); break;
                case "club": BuildClub(); break;
                case "events": BuildEvents(); break;   // v29: LifeHomeScreen.Events.cs
                case "fate": BuildFate(); break;   // R1c-A
                case "claim": BuildClaim(); break;   // R1c-B: LifeHomeScreen.Insurance.cs
                case "tapes": BuildTapes(); break;   // camcorder tapes: LifeHomeScreen.Tapes.cs
                case "videostore": BuildVideoStore(); break;
                case "montage": BuildMontage(); break;
                // The house menu (2026-12-13): LifeHomeScreen.HomePC.cs
                case "inventory": BuildInventory(); break;
                case "prints": BuildPrints(); break;   // round MENUS-1217: LifeHomeScreen.Sites.cs
                case "print": BuildPrintSheet(); break;
                case "computer": BuildComputer(); break;
                case "phone": BuildPhone(); break;
                case "popup": BuildPopup(); break;
            }

            BuildCarSide();
            // The computer fills its room to the taskbar: no slack under it, so its pages never scroll by a sliver.
            // Round COMPUTER 3: a page with more than one screen of controls is cut into screens (LifeHomeScreen.Pager.cs).
            bool paged = PageByScreen();
            MenuKit.FitScrollContent(body, BodyH - bodyBottomInset, bodyBottomInset > 0f || paged ? 0f : MenuKit.ScrollPad);
            // Round MENUS-1214: a house page's view does not scroll at all - what did not fit one screen was cut
            // into screens above, so there is nothing under the fold to scroll to (LifeHomeScreen.Pager.cs).
            if (HomeMenu.On) LockScroll();
            DealerPicsStart();   // (part B) the page's car pictures still to come, one a frame
            MarkActiveTab();
            WireNavigation();
        }

        /// <summary>
        /// Light the strip cell the current page belongs under.
        ///
        /// Here rather than in <see cref="BuildChrome"/> because the strip is
        /// built ONCE and the page changes underneath it — and it uses
        /// <see cref="RootTab"/> rather than <c>tab</c> so a detail page two
        /// levels down (specs, advanced tuning) still lights GARAGE instead of
        /// lighting nothing, which is what the strip did before: eight
        /// identical cells and no way to tell where you were.
        /// </summary>
        void MarkActiveTab()
        {
            string root = RootTab();
            // ONE LEVEL DOWN THE TABS ARE GONE (owner, 2026-11-06): a stray press
            // on one, or on a shoulder, threw away the layers the player had
            // gone down. The strip holds BACK until that reaches the base page.
            bool deep = System.Array.IndexOf(tabIds, tab) < 0;
            for (int i = 0; i < tabButtons.Count && i < tabIds.Length; i++)
            {
                tabButtons[i].gameObject.SetActive(!deep);
                MenuKit.MarkTab(tabButtons[i], tabIds[i] == root);
            }
            if (tabBack != null) tabBack.gameObject.SetActive(deep);
        }

        /// <summary>
        /// Give the freshly built page a navigation graph and put the cursor on
        /// it. Called at the end of every Rebuild because Rebuild destroys and
        /// recreates the whole body — every Selectable the previous graph
        /// pointed at is gone, and a graph pointing at destroyed objects is the
        /// same dead pad as no graph at all.
        /// </summary>
        void WireNavigation()
        {
            var rows = MenuNav.Collect(body);
            // The computer's START, which stands on the taskbar outside the body (slide 12, 2026-12-19): a pad
            // reaches it like an icon, at the bottom left where it is.
            if (pcStartBtn != null && pcStartBtn.isActiveAndEnabled) rows.Add(pcStartBtn);
            // Creation order first, so the page is navigable on the frame it
            // appears; the watchdog swaps in a graph built from the resolved
            // rects one frame later, which is the only way a row of three
            // repair buttons gets left/right instead of up/down.
            MenuNav.Column(rows);

            int idx = System.Array.IndexOf(tabIds, tab);
            // Below the base level the strip is BACK alone, and the pad reaches it
            // like any row: it is the only control on BILLS and THE JOB.
            var tabSel = idx >= 0 ? tabButtons.ConvertAll(b => (Selectable)b)
                                  : new System.Collections.Generic.List<Selectable> { tabBack };
            // Detail pages ("buy", "service", "tune") are reached FROM a tab and
            // are not tabs themselves, so fall back to the tab that owns them.
            Selectable active = idx >= 0 && idx < tabSel.Count ? tabSel[idx] : tabBack;
            MenuNav.Join(tabSel, rows, active);

            // Where the player left off, or the first row of content — not the
            // tab bar: the player is already on the tab they asked for, and
            // starting on it would mean pressing down before anything they came
            // here to do is reachable.
            Selectable first = RestoreNavCursor(rows) ?? (rows.Count > 0 ? rows[0] : active);
            MenuNav.Select(first);
            var watch = MenuNav.Watch(gameObject, first);
            MenuNav.Defer(watch, tabSel, rows, active);
            // A showroom's arrows: DOWN to its band's buttons (beside the stage too).
            Showroom.AfterGrid(watch, body);
        }

        // ---------------- cursor continuity across a rebuild ----------------
        //
        // Every action on these screens rebuilds the page, so a cursor that is
        // not carried across is a cursor that resets on every press. Three
        // signals, in order of confidence:
        //
        //   focusAfterRebuild — a call site naming the control it is handing
        //     the player to. The only way to get a two-step confirm right: the
        //     YES button does not exist until the rebuild that arms it, so no
        //     amount of remembering where the cursor WAS can find it.
        //   the control's name — MenuKit names a button after its caption, so
        //     this survives a rebuild that reorders the page.
        //   its index — the backstop for a caption that changed with the state
        //     it reports (a price, a day count, ON becoming OFF).

        /// <summary>Control to put the cursor on after the next rebuild, by
        /// button caption. Cleared once used.</summary>
        string focusAfterRebuild;
        string navName;
        int navIndex = -1;
        /// <summary>The page the remembered cursor belongs to. Position only
        /// means anything on the page it was measured on: carrying index 7 from
        /// the garage into MECHANIC SERVICES would drop the player in the middle
        /// of a page they have just opened.</summary>
        string navTab;

        void CaptureNavCursor()
        {
            navName = null;
            navIndex = -1;
            navTab = null;
            if (body == null) return;
            var cur = MenuNav.Selected(body);
            if (cur == null) return;      // on a tab, or on nothing
            navName = cur.gameObject.name;
            navIndex = MenuNav.Collect(body).IndexOf(cur);
            navTab = tab;
        }

        Selectable RestoreNavCursor(System.Collections.Generic.List<Selectable> rows)
        {
            string want = focusAfterRebuild;
            focusAfterRebuild = null;
            if (!string.IsNullOrEmpty(want))
            {
                string target = "Btn_" + want;
                foreach (var s in rows) if (s.gameObject.name == target) return s;
            }
            if (rows.Count == 0 || navTab != tab) return null;
            if (!string.IsNullOrEmpty(navName))
                foreach (var s in rows) if (s.gameObject.name == navName) return s;
            if (navIndex >= 0) return rows[Mathf.Min(navIndex, rows.Count - 1)];
            return null;
        }

        /// <summary>
        /// The TAB a page ultimately lives under, walking the BACK chain until
        /// it reaches one that is actually on the strip.
        ///
        /// Detail pages are two deep now — the garage list opens a car, and the
        /// car opens its specs or its mechanic — so a single step up no longer
        /// necessarily lands on a tab. Asking IndexOf about "carmenu" returns
        /// -1, and callers reading that as "not found" quietly fell back to
        /// MAIN: the tab strip would light the wrong cell and a shoulder press
        /// from the specs page would jump to GARAGE's neighbour rather than to
        /// GARAGE's. The step count is bounded by the chain's own length so a
        /// mis-typed parent cannot spin here.
        /// </summary>
        string RootTab()
        {
            string t = tab;
            for (int guard = 0; guard < 8; guard++)
            {
                if (System.Array.IndexOf(tabIds, t) >= 0) return t;
                string next = ParentTabOf(t);
                if (next == t) break;
                t = next;
            }
            return "main";
        }

        /// <summary>Where BACK goes from the current page.</summary>
        string ParentTab()
        {
            // The static table cannot see WHOSE car a page is about. Backing
            // out of an inspection that is running on a PHANTOM must land on
            // the seller conversation it came from — the table's answer,
            // "carmenu", is the garage page of a car the player owns, which is
            // the reported "back sends me to my home menu and I lose the car".
            if (tab == "inspect" && InspectingAVisit) return "viewing";
            if (tab == "wheels" && wheelsFromInspect) return "inspectfocus";
            // The house menu: a page the phone or the inventory opened backs
            // out to it, and the paper's pages to the phone (no NEWS tab).
            string homeParent = HomeParentOf(tab);
            if (homeParent != null) return homeParent;
            if (tab == "viewing")
            {
                var v = Viewings.ByKey(S, S.activeViewing);
                if (v != null && v.source == "lot") return "dealer";
            }
            return ParentTabOf(tab);
        }

        static string ParentTabOf(string tab)
        {
            switch (tab)
            {
                case "buy": return "market";
                // The calendar is opened from MAIN rather than from the strip,
                // so that is where BACK puts you down.
                case "calendar": return "main";
                case "prints": return "inventory";
                case "print": return "prints";
                // Picking a car to go out in. Backing out of it is deciding not
                // to go, which puts you back in the house.
                case "drive": return "main";

                // The classifieds are a page OF the paper, so backing out of
                // them puts the paper back in your hands rather than dropping
                // you on the home screen holding nothing. Same for the yard,
                // which you got to through its advert in the same paper.
                case "market":
                case "junkyard": return "news";
                // The lot and the yard are PLACES you drive to, so backing out
                // of one lands on the home screen rather than in a newspaper
                // you were not reading. The seller conversation backs out to
                // whichever list the car was in, and picks the paper because
                // that is where four of every five viewings come from.
                case "dealer": return "main";
                case "viewing": return "market";
                // The focus view backs out to the car map, not to the garage —
                // an inspection is a place you are IN, and BACK should walk you
                // out of it a room at a time.
                case "inspectfocus": return "inspect";
                // The adjustable parts are bought on the parts page, so backing
                // out of the setup screen lands where the fix for a padlocked
                // row is — the two screens are one errand.
                case "setup": return "tune";
                // Everything you can do to ONE car backs out to that car's page,
                // not to the list: the player picked a car and then picked an
                // action, so BACK should undo one of those, not both.
                case "service":
                case "paint":
                case "tune":
                case "specs":
                case "inspect":
                case "toolbox": return "garage";
                case "plate": return "carmenu";
                case "carmenu":
                case "debugcars": return "garage";
                // The parts shelf is a door at the MY CARS base (v24).
                case "parts": return "garage";
                case "partfit": return "parts";
                case "rivalroad": return "rivals";
                // The tape shelf is a door at the MY CARS base; the store is
                // reached from the shelf (LifeHomeScreen.Tapes.cs).
                case "tapes": return "garage";
                case "videostore":
                case "montage": return "tapes";
                default: return "main";
            }
        }

        /// <summary>
        /// Pad and keyboard chrome that has no on-screen control of its own:
        /// the shoulder buttons page through tabs the way a console menu does,
        /// and B / Escape backs out of a detail page.
        /// </summary>
        void Update()
        {
            TickToast();
            TickScreenWatch();
            TickDevice();   // round PCMODEL-1215: LAB "pcmodel" flipped under the computer's page
            // The setup screen's steppers do not rebuild the page, so they have
            // no natural place to save from. Flush after a short quiet spell
            // instead — a save per keypress writes PlayerPrefs thirty times
            // while somebody walks a slider from one end to the other.
            if (setupDirty && Time.unscaledTime >= setupSaveAt) FlushSetup();
            if (wizard || tabButtons.Count == 0) return;
            // The debug bench is a page of its own over this one, and B, Escape
            // and the shoulders all mean something to both. Its keys are its
            // own while it is up — and for the frame it closed on, because two
            // Updates have no defined order and the press that closed the
            // bench would otherwise also back this page out to MY CARS.
            if (bench != null && (bench.IsOpen || bench.ClosedFrame == Time.frameCount)) return;
            // The settings menu likewise: its own page over this one, with
            // its own use for the shoulders, B and Escape.
            if (settings != null && (settings.IsOpen || settings.ClosedFrame == Time.frameCount)) return;
            // The house menu: the LAB flip, the dial-up, the phone's number keys.
            if (TickHomePC()) return;

            var pad = UnityEngine.InputSystem.Gamepad.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;

            // THE TURNTABLE, WITHOUT A FINGER. Dragging the car round is a
            // touch-and-mouse gesture, and the brief says the car at the top of
            // MY CARS "can be rotated" — so a pad turns it on the RIGHT stick
            // (the left one and the d-pad are the menu's cursor) and a keyboard
            // on the comma and full-stop keys, the two that already have
            // arrows printed on them. Wherever a turntable is showing: the car
            // page and the paint shop get it for nothing.
            if (viewer != null && viewer.Visible)
            {
                float turn = CarViewer.TurnInput();
                if (turn != 0f)
                    viewer.Nudge(-turn * 200f * Time.unscaledDeltaTime);
            }

            int step = 0;
            if (pad != null)
            {
                if (pad.rightShoulder.wasPressedThisFrame) step = 1;
                else if (pad.leftShoulder.wasPressedThisFrame) step = -1;
            }
            if (step == 0 && kb != null)
            {
                if (kb.pageDownKey.wasPressedThisFrame) step = 1;
                else if (kb.pageUpKey.wasPressedThisFrame) step = -1;
            }
            // Round MENUS-1214: on a page with more than one screen the wheel turns the screen; so do these,
            // on a page under the strip (on the strip's own pages they still walk the strip, as before).
            if (PagerInput(System.Array.IndexOf(tabIds, tab) >= 0 ? 0 : step)) return;
            if (step != 0 && System.Array.IndexOf(tabIds, tab) >= 0)
            {
                FlushSetup();
                int i = System.Array.IndexOf(tabIds, RootTab());
                if (i < 0) i = 0;
                tab = tabIds[(i + step + tabIds.Length) % tabIds.Length];
                buyTarget = null;
                confirmNewGame = false;
                Rebuild();
                return;
            }

            bool cancel = (pad != null && pad.buttonEast.wasPressedThisFrame) ||
                          (kb != null && kb.escapeKey.wasPressedThisFrame);
            if (!cancel) return;
            if (confirmNewGame) { confirmNewGame = false; Rebuild(); }
            else if (tab == "main" && (calView != CalView.Day || !LookingAtNow))
            {
                // B on the launch screen walks the calendar back towards now:
                // the month to the week, the week to the day, the day to the
                // block the clock is in. The same key in the same direction
                // every time, which is what makes it a back key.
                if (calView == CalView.Month) calView = CalView.Week;
                else if (calView == CalView.Week) calView = CalView.Day;
                else LookAtNow();
                Rebuild();
            }
            else if (tab != "main") GoBack();
        }

        /// <summary>
        /// One page back: the strip's BACK and B/Esc. The body shop and the
        /// mechanic are places the player drove to, so from a forecourt the way
        /// back is out to the car (the same guard as the meet's way back: a car
        /// left with the mechanic has no forecourt to return to). Everywhere
        /// else it is the page's parent.
        /// </summary>
        void GoBack()
        {
            if (EventsBack()) return;   // v29: one event's page backs out to the lists
            if (HomePcBack()) return;   // a web page backs out to the map, a call to the list
            FlushSetup();
            bool toCar = (tab == "service" || tab == "paint") &&
                         Town.TownReturn.Pending && CarWhere.Available(S, S.ActiveCar);
            buyTarget = null;
            confirmNewGame = false;
            // A half-armed WALK AWAY must not still be armed when the
            // player wanders back tomorrow.
            walkAwayArmed = null;
            if (toCar)
            {
                Town.TownReturn.Go();
                // Go gives up without a town scene: stay in the menu then.
                if (Town.TownReturn.SpawnAtVenue) return;
            }
            tab = ParentTab();
            Rebuild();
        }

        // =================== tabs ===================

        // ---- calendar colours ----
        // GT2's amber on charcoal, plus the few panel tones a calendar needs
        // that the rest of the menu does not: the block the cursor is on, a
        // block already behind the clock, and the days before the career.
        static readonly Color SelectedBg = new Color(0.20f, 0.24f, 0.34f, 1f);
        static readonly Color PastBg = new Color(0.10f, 0.10f, 0.12f, 1f);
        static readonly Color BlankBg = new Color(0.08f, 0.08f, 0.09f, 1f);
        /// <summary>The race button's gold — the one loud thing on the page.</summary>
        static readonly Color RaceBg = new Color(0.62f, 0.48f, 0.12f, 1f);
        static readonly Color HungryBg = new Color(0.40f, 0.16f, 0.14f, 1f);
        static readonly Color DueSoonBg = new Color(0.36f, 0.27f, 0.10f, 1f);
        static readonly Color GoBg = new Color(0.20f, 0.30f, 0.24f, 1f);
        /// <summary>The car meet's colours: a cold blue, because every other
        /// loud thing on the calendar is already warm — gold is a race, amber a
        /// shift, orange is NOW — and a fourth warm tone would be a third
        /// amber. It is the lot's sodium-and-neon at night as much as anything.
        /// </summary>
        static readonly Color MeetBg = new Color(0.16f, 0.30f, 0.46f, 1f);
        static readonly Color MeetInk = new Color(0.58f, 0.84f, 1f, 1f);
        /// <summary>The way out. The old FREE ROAM and DRIVE INTO TOWN rows
        /// shared this translucent blue and there is one row now, so it keeps
        /// the colour the road out of the house has always had.</summary>
        static readonly Color DriveBg = new Color(0.45f, 0.75f, 1f, 0.22f);

        /// <summary>Fuel a car needs before the house will let it out. ONE
        /// number, and it is the zone line's: the old rows asked 10% for
        /// Charlotte and 5% for town, so a tank between the two offered a drive
        /// that the very next screen refused. Every destination is chosen at
        /// the line now, and the line has always asked 5.</summary>
        public const float DriveFuelPct = 5f;

        /// <summary>
        /// What is waiting out there, for the line under DRIVE and the top of
        /// the DRIVE page.
        ///
        /// Strictly news. The destinations themselves are the zone line's
        /// business, so this can say "CAR MEET" without owning a button that
        /// has to agree with CarMeets about whether there is one.
        /// </summary>
        string DriveLine()
        {
            var bits = new System.Collections.Generic.List<string>();
            var bookedNow = LifeRules.BookingAt(S, S.day, S.slotIndex);
            if (bookedNow != null)
                bits.Add("RACE — " + TrackCatalog.At(bookedNow.trackIndex).name.ToUpperInvariant());
            // WHAT IS REQUIRED NOW comes first (v23): a scheduled shift, the
            // club's meet or its race. Everything else is an option.
            string required = Duty.RequiredNow(S);
            // ALONE: it is the line that matters, and the button has room for
            // one short line and no more (no text may clip).
            if (required != null) return Duty.RequiredLine(S);
            if (CarMeets.OnNow(S)) bits.Add("CAR MEET");
            else if (Clubs.AnyMeetNow(S) && required == null) bits.Add("CLUB MEET AT THE LOT");
            // Short, because it is drawn INSIDE the DRIVE button at Tiny and a
            // sentence there is a clipped sentence. The long version of this
            // thought lives on the DRIVE page, which has the width for it.
            if (bits.Count == 0) return "NOTHING BOOKED — GO WHERE YOU LIKE";
            return Clip(string.Join("   ·   ", bits.ToArray()), 52);
        }

        /// <summary>A meet is the rare one, so it gets the colour; a booked
        /// race is the loud one. Anything else is a note.</summary>
        Color DriveLineInk() =>
            Duty.RequiredNow(S) != null ? MenuKit.Accent
            : CarMeets.OnNow(S) || Clubs.AnyMeetNow(S) ? MeetInk
            : LifeRules.BookingAt(S, S.day, S.slotIndex) != null ? MenuKit.Accent
            : MenuKit.Dim;

        /// <summary>
        /// Put the calendar's cursor where the clock is, unless the player has
        /// deliberately moved it since the clock last moved.
        ///
        /// calClockDay/calClockSlot remember the clock the cursor was placed
        /// under. If the clock has moved since — a sleep rolled the day, a race
        /// spent the block — the cursor is stale and goes back to NOW, and so
        /// does the view: a new block is a new decision, and the page that
        /// makes it is the day view. A deliberate look at next Tuesday survives
        /// a Rebuild, because the clock did not move under it.
        /// </summary>
        void SeedCalendar()
        {
            bool clockMoved = calClockDay != S.day || calClockSlot != S.slotIndex;
            if (calSelDay <= 0 || calSelSlot < 0 || clockMoved)
            {
                LookAtNow();
                if (clockMoved) calView = CalView.Day;
            }
            if (calMonthDay <= 0) calMonthDay = S.day;
            if (calWeekDay <= 0) calWeekDay = S.day;
            if (calVenue < 0 || calVenue >= TrackCatalog.Count)
                calVenue = Mathf.Clamp(S.trackIndex, 0, TrackCatalog.Count - 1);
            // Not the open city, and not the other edition's venue.
            if (!TrackCatalog.Offered(calVenue)) StepVenue(1);
        }

        void LookAtNow() => LookAt(S.day, S.slotIndex);

        /// <summary>Point the cursor at a block. The week and the month pages
        /// follow it, so opening a day from the month and pressing WEEK shows
        /// the week that day is in rather than the week you started from.</summary>
        void LookAt(int day, int slot)
        {
            calSelDay = Mathf.Max(1, day);
            calSelSlot = Mathf.Clamp(slot, 0, LifeRules.SlotNames.Length - 1);
            calWeekDay = calSelDay;
            calMonthDay = calSelDay;
            calClockDay = S.day;
            calClockSlot = S.slotIndex;
        }

        bool LookingAtNow => calSelDay == S.day && calSelSlot == S.slotIndex;

        /// <summary>The hour a DRIVE out of this block runs at — free roam, the
        /// town, a meet, a test drive: the block's own
        /// (<see cref="TimeOfDay.ForSlot"/>). A RACE asks
        /// <see cref="PreRaceHour"/> instead, because a race can be written
        /// into the diary with an hour of its own.</summary>
        int RaceHour() => TimeOfDay.ForSlot(S.slotIndex, S.day);

        /// <summary>
        /// The hour the race on the pre-race page runs at.
        ///
        /// The owner, 2026-09-21: "There should be an option when scheduling a
        /// race what time it is." The calendar still decides WHEN a race is —
        /// it is in blocks, and a race lives in one — and the hour is a choice
        /// INSIDE the block (<see cref="TimeOfDay.HoursIn"/>): a night race is
        /// DUSK or NIGHT, never noon. A race in the diary runs at the hour
        /// written in with it; with nothing booked it is this page's own pick,
        /// and failing that the block's own.
        /// </summary>
        int PreRaceHour()
        {
            var booked = LifeRules.BookingAt(S, S.day, S.slotIndex);
            if (booked != null) return LifeRules.BookingHour(booked);
            return TimeOfDay.InSlot(raceHourPick, S.slotIndex) ? raceHourPick : RaceHour();
        }

        /// <summary>The hour the planner would book into a block: its pick
        /// when the pick is one of that block's hours, the block's own
        /// otherwise.</summary>
        int PlanHour(int day, int slot) =>
            TimeOfDay.InSlot(calHour, slot) ? calHour : TimeOfDay.ForSlot(slot, day);

        /// <summary>The traffic the planner would book: its pick, or the level
        /// the planned hour puts on the road.</summary>
        int PlanTraffic(int day, int slot) =>
            TrafficLevels.Valid(calTraffic) ? calTraffic : TrafficLevels.ForClock(day, PlanHour(day, slot));

        /// <summary>The traffic the race on the pre-race page runs with: the
        /// booking's, else this page's pick, else the hour's own level.</summary>
        int PreRaceTraffic()
        {
            var booked = LifeRules.BookingAt(S, S.day, S.slotIndex);
            if (booked != null) return LifeRules.BookingTraffic(booked);
            return TrafficLevels.Valid(raceTrafficPick) ? raceTrafficPick : TrafficLevels.ForClock(S.day, PreRaceHour());
        }

        /// <summary>"HEAVY TRAFFIC", "NO TRAFFIC" - for the lines that say what
        /// a race will be. Empty where the venue has none to speak of.</summary>
        static string TrafficWords(TrackCatalog.TrackDef t, int level)
        {
            if (!TrafficLevels.VenueHasTraffic(t)) return "";
            return level == TrafficLevels.None ? "NO TRAFFIC" : TrafficLevels.Name(level) + " TRAFFIC";
        }

        /// <summary>
        /// A setting stepped with one press - its NAME small and dim on top,
        /// its VALUE under it. TIME and TRAFFIC share one row this way: a
        /// one-line "TRAFFIC  ·  RUSH HOUR" is wider than half the planner's
        /// column at the type floor, and a second 42-unit row is one the
        /// planner does not have on a phone once a busy block's notes are
        /// above it. A null <paramref name="act"/> is a dead button, its value
        /// the reason (a strip: ROAD CLOSED).
        /// </summary>
        Button StepperButton(string name, string caption, string value, float left, float y,
                             float w, float h, UnityEngine.Events.UnityAction act)
        {
            var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, w), y),
                new Vector2(w, h), act, 17, act == null ? MenuKit.BtnBgDisabled : (Color?)null);
            b.gameObject.name = "Btn_" + name;
            var rt = (RectTransform)b.transform;
            MenuKit.Label(rt, caption, MenuKit.Tiny, new Vector2(0.5f, 0.5f), new Vector2(0f, 10.5f),
                TextAnchor.MiddleCenter, MenuKit.Dim, w - 8f, height: 20f);
            MenuKit.Label(rt, value, 17, new Vector2(0.5f, 0.5f), new Vector2(0f, -10.5f),
                TextAnchor.MiddleCenter, act == null ? MenuKit.Dim : Color.white, w - 8f, height: 20f,
                bold: true);
            return b;
        }

        /// <summary>The TRAFFIC stepper for a venue: live, or dead with the
        /// reason where the venue has no traffic to set.</summary>
        Button TrafficStepper(TrackCatalog.TrackDef t, int level, float left, float y, float w, float h,
                              System.Action<int> set)
        {
            bool has = TrafficLevels.VenueHasTraffic(t);
            return StepperButton("TRAFFIC", "TRAFFIC", has ? TrafficLevels.Name(level) : "ROAD CLOSED",
                left, y, w, h,
                has ? (UnityEngine.Events.UnityAction)(() => { set(TrafficLevels.Step(level)); Rebuild(); }) : null);
        }

        /// <summary>
        /// What the venue measures, short enough for half a column.
        ///
        /// A CIRCUIT gives up its total distance, because lap length times laps
        /// is the same claim said twice. The one thing that stays everywhere is
        /// dragLabel: it is what the HUD will call the run, and "1/4 MILE" is
        /// the only thing separating the quarter from the eighth once both have
        /// been rounded into the same units. Short runs are quoted in metres,
        /// because the bridges and the quarter mile all round to "0.4 km"
        /// otherwise.
        /// </summary>
        static string VenueNumbers(TrackCatalog.TrackDef t) =>
            t.IsDragEvent
                ? (t.RaceMeters < 1000f
                       ? Mathf.RoundToInt(t.RaceMeters) + " m"
                       : (t.RaceMeters / 1000f).ToString("0.00") + " km")
                  + "  ·  " + t.dragLabel
            : (t.stage || t.IsCityRace)
                ? (t.RaceMeters / 1000f).ToString("0.0") + " km  ·  " + t.dragLabel +
                  // A loop stage (the 277 belt) is a lap, not a run with ends.
                  (t.loop ? "  ·  " + t.laps + (t.laps == 1 ? " lap" : " laps")
                          : "  ·  point to point")
                : Mathf.RoundToInt(t.LengthM) + " m  ·  " + t.laps + " laps";

        /// <summary>Step the save's default venue — the one an UNBOOKED race
        /// opens on — skipping the open city, which is not a race venue, and
        /// every venue this edition does not carry (TrackCatalog.Offered).</summary>
        void StepTrack(int step)
        {
            int idx = TrackCatalog.StepOffered(S.trackIndex, step);
            S.trackIndex = idx;
            LifeSimManager.Save();
            Rebuild();
        }

        /// <summary>
        /// The launch screen — which is the CALENDAR now.
        ///
        /// The owner's brief (2026-09-17): the calendar is the main interface;
        /// the left of the screen is the current day in its three blocks with
        /// the block the clock is standing in lit; under it a button that opens
        /// the week, and from the week the month; the shifts are on it; races
        /// are put ON it, and when the clock reaches one the screen offers
        /// RACE; the venue picker, the hour picker and GET IN CAR are gone from
        /// this page. Everything that used to be a tab of its own (EAT, BILLS,
        /// JOBS, OPTIONS) is a tile on the right instead.
        ///
        /// Three views share the page: DAY (two columns), WEEK and MONTH (a
        /// grid across the whole width). WEEK and MONTH are overviews; tapping a
        /// cell in either opens that block in the DAY view, which is the one
        /// place a race is booked or cancelled — one planner, not three.
        ///
        /// Nothing in the DAY view scrolls on any canvas the game runs on, and
        /// the preview harness holds it to that (mustFit). The grids are sized
        /// to the column too, and fit on a monitor; a phone's month view gives
        /// up a unit or two to the scroll rather than its type.
        /// </summary>
        void BuildMain()
        {
            // Back at the house, so the pre-race page is a planner again. BACK
            // and Escape from it both land here (ParentTabOf), which makes this
            // the one place that has to remember to let go.
            raceFromLine = false;
            // And the drive out that was riding on a race nobody started is
            // settled here, before anything reads the clock: spending the block
            // can roll the day, and the calendar below has to be seeded against
            // the day it rolled to.
            if (driveUnpaid)
            {
                driveUnpaid = false;
                LifeRules.SpendActivitySlot(S, LifeRules.ActDrive);
                LifeSimManager.Save();
            }
            SeedCalendar();
            float top = -14f;

            // PARKED IN TOWN, reading a page. The way back sits above the whole
            // page and across its width, because it is not one of the day's
            // choices — it is the door out of a shop the player is standing in,
            // and every other row on this screen assumes they are at home when
            // they are not.
            if (Town.TownReturn.Pending)
            {
                MenuKit.Button(body,
                    "OUT TO THE CAR — " + Clip(Town.TownReturn.VenueName, 30),
                    new Vector2(0.5f, 1f), new Vector2(0f, top), new Vector2(520f, 46f),
                    () => Town.TownReturn.Go(), 18, GoBg);
                top -= 52f;
                MenuKit.Label(body, "The car is where you left it. Everything here can wait.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(0f, top),
                    TextAnchor.MiddleCenter, MenuKit.Dim, 700f, height: 24f);
                top -= 30f;
            }

            switch (calView)
            {
                case CalView.Week: BuildWeekView(top); break;
                case CalView.Month: BuildMonthView(top); break;
                default:
                    float left = top, right = top;
                    BuildDayBlocks(ref left, MainLeftX, MainColW);
                    if (LookingAtNow) BuildHub(ref right, MainRightX, MainColW);
                    else BuildPlanner(ref right, MainRightX, MainColW);
                    break;
            }
        }

        /// <summary>
        /// Height of one block row in the day view, sized so the three of them,
        /// the date above and the buttons under fill the column on whatever
        /// canvas this is. A phone column is 437 units and a monitor's 562; a
        /// fixed row either scrolls the one or leaves the other half empty.
        /// </summary>
        float BlockRowH(bool backRow)
        {
            // date + rule (38), the WEEK row (50; BACK TO NOW shares it since
            // the day became six blocks), the gaps between the rows and the
            // gap under the last one (6).
            int n = LifeRules.SlotCount;
            float fixedH = 38f + 50f + (n - 1) * BlockGap + 6f;
            float avail = (BodyH - MenuKit.ScrollPad) - 14f - fixedH;
            return Mathf.Clamp(avail / n, 46f, 104f);
        }

        /// <summary>Gap between two block rows: six of them on a phone's
        /// column leave no room for the six units three could afford.</summary>
        const float BlockGap = 4f;

        /// <summary>
        /// Left column: the day the cursor is on, as its three blocks.
        ///
        /// Each block is a BUTTON, because a block is the unit a race is
        /// planned into: tap tonight and the right-hand column becomes the
        /// planner for tonight; tap the block the clock is in and it becomes
        /// the hub again. The block the clock is standing in carries the orange
        /// rule and the NOW tag; a block already spent says what it went on,
        /// and a shift block spent on anything else says SHIFT SKIPPED — which
        /// is the whole of what the owner asked the calendar to make visible.
        /// </summary>
        void BuildDayBlocks(ref float y, float x, float w)
        {
            float cx = MenuKit.ColLeft(x, w);
            bool backRow = !LookingAtNow;
            float rowH = BlockRowH(backRow);

            // The date, and how far from today it is. The header already
            // carries today's date; this is the CURSOR's, and the two only
            // agree when the player is looking at now.
            MenuKit.Label(body, LifeRules.DateLabel(calSelDay), 22, new Vector2(0.5f, 1f),
                new Vector2(x, y), TextAnchor.MiddleLeft,
                calSelDay == S.day ? MenuKit.Accent : Color.white, w * 0.62f,
                height: 26f, bold: true);
            MenuKit.Label(body, RelativeDay(calSelDay), MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(x + w, y), TextAnchor.MiddleRight, MenuKit.Dim, w * 0.38f, height: 26f);
            y -= 30f;
            MenuKit.Rect(body, "Rule", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(x, y), new Vector2(w, 2f), MenuKit.Line);
            y -= 8f;

            for (int slot = 0; slot < LifeRules.SlotCount; slot++)
            {
                DrawBlockRow(calSelDay, slot, cx, y, w, rowH);
                y -= rowH + BlockGap;
            }
            y -= 6f - BlockGap;

            // The way UP: the week, and from the week the month. One button, as
            // asked — "under that day should be a button that says Week".
            // BACK TO NOW sits beside it rather than under it: six blocks take
            // the height a second row had.
            if (backRow)
            {
                float half = (w - 6f) * 0.5f;
                MenuKit.Button(body, "<  BACK TO NOW", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(x, half), y), new Vector2(half, 44f),
                    () => { LookAtNow(); Rebuild(); }, 17);
                MenuKit.Button(body, "WEEK", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(x + half + 6f, half), y), new Vector2(half, 44f),
                    () => { calView = CalView.Week; Rebuild(); }, 18);
            }
            else if (!WeekAndEventsRow(x, y, w))   // v29: WEEK | EVENTS
                MenuKit.Button(body, "WEEK", new Vector2(0.5f, 1f), new Vector2(cx, y),
                    new Vector2(w, 44f), () => { calView = CalView.Week; Rebuild(); }, 18);
            y -= 50f;
        }

        /// <summary>"TODAY", "TOMORROW", "IN 3 DAYS", "YESTERDAY", "3 DAYS AGO".</summary>
        string RelativeDay(int day)
        {
            int d = day - S.day;
            if (d == 0) return "TODAY";
            if (d == 1) return "TOMORROW";
            if (d == -1) return "YESTERDAY";
            return d > 0 ? "IN " + d + " DAYS" : (-d) + " DAYS AGO";
        }

        /// <summary>Where a block stands against the clock.</summary>
        enum BlockWhen { Past, Now, Future }

        BlockWhen WhenIs(int day, int slot)
        {
            if (day < S.day) return BlockWhen.Past;
            if (day > S.day) return BlockWhen.Future;
            return slot < S.slotIndex ? BlockWhen.Past
                 : slot == S.slotIndex ? BlockWhen.Now : BlockWhen.Future;
        }

        /// <summary>
        /// What a block holds, as two short lines and their colours. One answer
        /// feeds the day view and the week grid, which is what keeps a block
        /// that says SHIFT on Tuesday saying SHIFT in the week. The words come
        /// from <see cref="LifeRules.SlotAct"/> for a block already spent and
        /// from the diary and the roster for one still ahead.
        /// </summary>
        (string line1, Color c1, string line2, Color c2) BlockLines(int day, int slot)
        {
            var when = WhenIs(day, slot);
            if (EventBlockLines(day, slot, when == BlockWhen.Past, out var evLines)) return evLines;   // v29
            var booking = LifeRules.BookingAt(S, day, slot);
            string act = LifeRules.SlotAct(S, day, slot);
            string venue = booking != null ? TrackCatalog.At(booking.trackIndex).name : null;

            if (when == BlockWhen.Past)
            {
                if (act.Length == 0) return ("—", MenuKit.Dim, "", MenuKit.Dim);
                string did = LifeRules.ActLabel(act);
                Color dc = act == LifeRules.ActRace ? MenuKit.Good : Color.white;
                // THE RECORD FIRST (v23): a missed shift, meet or club race is
                // the loudest thing a past block can say, and it stays.
                var recs = Duty.RecordsAt(S, day, slot);
                if (recs.Count > 0 && recs[0].IsMiss) return (did, dc, Duty.MissShort(recs[0]), MenuKit.Bad);
                if (act == LifeRules.ActRace && venue != null) return (did, dc, venue, MenuKit.Dim);
                if (booking != null) return (did, dc, "RACE MISSED", MenuKit.Bad);
                if (recs.Count > 0)
                    return (did, dc, recs[0].kind == Duty.KindShift ? S.playerJob : recs[0].kind,
                            recs[0].kind == Duty.KindShift ? MenuKit.Dim : MeetInk);
                return (did, dc, "", MenuKit.Dim);
            }

            // THE ENFORCED WEEK (v23): what the job and the club REQUIRE in
            // this block. Two at once is a CONFLICT, said before it happens.
            var obs = Duty.At(S, day, slot);
            if (obs.Count >= 2)
            {
                var words = new System.Collections.Generic.List<string>();
                foreach (var o in obs)
                    words.Add(o.kind == Duty.KindShift ? "SHIFT"
                              : Clubs.ById(o.club) != null ? Clubs.ById(o.club).shortName : o.kind);
                return ("CONFLICT", MenuKit.Bad, string.Join(" + ", words.ToArray()), MenuKit.Bad);
            }
            Duty.Obligation? ob = obs.Count == 1 ? obs[0] : (Duty.Obligation?)null;

            // Two things the calendar writes in BY ITSELF, from rules rather
            // than from anything the player booked: a car meet (Friday and
            // Saturday nights, see CarMeets) and a car coming back from a shop
            // (the job queue's own promised block, see CarWhere). Each takes
            // the first line when nothing louder wants it and the second when
            // something does — a shift night with a meet on it says both.
            bool meet = CarMeets.MeetAt(day, slot);
            var back = CarWhere.ReturnsAt(S, day, slot);
            string backLine = back.Count == 0 ? null
                : back.Count == 1 ? "CAR READY · " + LifeRules.ShortName(back[0].car)
                                  : back.Count + " CARS READY";

            // (A race in a shift block no longer says SKIPS THE SHIFT here:
            // since the day became six blocks a shift is two of the shop's
            // four, so a race at night beside a worked afternoon skips
            // nothing. What is SKIPPED is read back afterwards, per day -
            // LifeRules.ShiftSkipped - and the planner's button says
            // IN SHIFT HOURS at the moment of booking.)
            if (booking != null)
                return ("RACE · " + venue, MenuKit.Good,
                        // A race booked over something required clashes with it.
                        ob.HasValue ? "CLASHES WITH " + Duty.Word(ob.Value)
                        : meet ? MeetLine2
                             : backLine ?? "AT " + TimeOfDay.Label(LifeRules.BookingHour(booking)),
                        ob.HasValue ? MenuKit.Bad : meet ? MeetInk : MenuKit.Good);
            if (ob.HasValue)
            {
                var o = ob.Value;
                var rec = Duty.RecordFor(S, o);
                if (o.kind == Duty.KindShift)
                    // "SHIFT · TONY'S": the job's name is long and the row is
                    // narrow beside the NOW tag; no text may clip.
                    return ("SHIFT · TONY'S", MenuKit.Accent,
                            meet ? MeetLine2 : backLine ?? WorkSchedule.HoursLine(o.slot),
                            meet ? MeetInk : backLine != null ? MenuKit.Good : MenuKit.Dim);
                var club = Clubs.ById(o.club);
                string cname = club != null ? club.shortName : "CLUB";
                if (o.kind == Duty.KindMeet)
                    return (cname + " MEET", MeetInk,
                            rec != null ? (rec.IsMiss ? Duty.MissShort(rec) : "SIGNED IN") : "EASTSIDE LOT",
                            rec != null && rec.IsMiss ? MenuKit.Bad : MenuKit.Dim);
                int cv = Clubs.RaceVenue(club, day);
                var opp = Clubs.RaceOpponent(S, club, day);
                string vs = Clubs.IsFixtureWeek(day)
                    ? "VS " + (opp.club != null ? opp.club.shortName : "A CLUB")
                    : opp.Valid ? "VS #" + opp.rank + " " + opp.alias : "RACE";
                return (cname + " RACE", MenuKit.Good,
                        rec != null ? (rec.IsMiss ? Duty.MissShort(rec) : "ON THE GRID") : vs,
                        rec != null && rec.IsMiss ? MenuKit.Bad : MenuKit.Good);
            }
            // Laid off: the day's shift is not there to be worked.
            if (WorkSchedule.Employed(S) && S.laidOff &&
                WorkSchedule.ShiftStartAt(S.playerJob, day, slot) >= 0)
                return ("LAID OFF", MenuKit.Dim, S.callBackOffered ? "CALLED BACK" : "NO SHIFT", MenuKit.Dim);
            // No club yet: the clubs' own meets are where you join one.
            if (!meet && Clubs.MeetingAt(day, slot).Exists(c => !c.elite && !Clubs.IsMember(S, c)))
                return ("CLUB MEETS", MeetInk, backLine ?? "JOIN AT THE LOT",
                        backLine != null ? MenuKit.Good : MenuKit.Dim);
            if (meet)
                return ("CAR MEET", MeetInk, backLine ?? CarMeets.PlaceName,
                        backLine != null ? MenuKit.Good : MenuKit.Dim);
            if (backLine != null)
                return (backLine, MenuKit.Good,
                        "FROM " + CarWhere.ShopName(back[0].from), MenuKit.Dim);
            return (when == BlockWhen.Now ? "NOTHING PLANNED" : "—", MenuKit.Dim, "", MenuKit.Dim);
        }

        /// <summary>The meet, as a block's SECOND line — under a shift or a
        /// booked race, which is where it lands on every night of a working
        /// career. One string because the week grid's CellWord matches on it.
        /// </summary>
        const string MeetLine2 = "CAR MEET · EASTSIDE LOT";
        const string MeetLine2Short = "+ CAR MEET";

        /// <summary>One block of the day view: a button carrying the block's
        /// name and hours on the left and what it holds on the right.</summary>
        void DrawBlockRow(int day, int slot, float cx, float y, float w, float h)
        {
            var when = WhenIs(day, slot);
            bool selected = day == calSelDay && slot == calSelSlot;
            bool now = when == BlockWhen.Now;
            Color bg = now ? MenuKit.TabOnBg : selected ? SelectedBg
                     : when == BlockWhen.Past ? PastBg : MenuKit.BtnBg;
            int capturedDay = day, capturedSlot = slot;
            var row = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(cx, y),
                new Vector2(w, h), () => { LookAt(capturedDay, capturedSlot); Rebuild(); },
                MenuKit.Tiny, bg);
            // Named after the block, not after an empty caption: the cursor is
            // restored BY NAME across every rebuild, and three buttons all
            // called "Btn_" would put it on the morning whatever was pressed.
            row.gameObject.name = "Btn_BLOCK_" + LifeRules.SlotNames[slot];
            var rt = (RectTransform)row.transform;
            if (now) NowBar(rt);

            const float NameW = 150f;
            Color nameColor = now ? MenuKit.Accent : when == BlockWhen.Past ? MenuKit.Dim : Color.white;
            MenuKit.Label(rt, LifeRules.SlotNames[slot], 20, new Vector2(0f, 0.5f),
                new Vector2(16f, 11f), TextAnchor.MiddleLeft, nameColor, NameW, height: 24f, bold: true);
            MenuKit.Label(rt, LifeRules.SlotHours[slot], MenuKit.Tiny, new Vector2(0f, 0.5f),
                new Vector2(16f, -12f), TextAnchor.MiddleLeft, MenuKit.Dim, NameW, height: 22f);

            var (l1, c1, l2, c2) = BlockLines(day, slot);
            // The block the clock is in gives seventy units of its right edge
            // to the NOW tag, and the meet's full second line does not fit in
            // what is left of a phone's half-column.
            if (now && l2 == MeetLine2) l2 = MeetLine2Short;
            float tx = 16f + NameW, tw = w - tx - (now ? 70f : 16f);
            // Held to tw, which already leaves the NOW tag its room: a label
            // ignores its width, and on a 4:3 half-column "SHIFT · FOOD
            // DELIVERY" ran under the tag.
            MenuKit.FitOneLine(MenuKit.Label(rt, Clip(l1, 24), MenuKit.Tiny, new Vector2(0f, 0.5f),
                new Vector2(tx, 11f), TextAnchor.MiddleLeft, c1, tw, height: 24f, bold: true), tw);
            if (l2.Length > 0)
                MenuKit.FitOneLine(MenuKit.Label(rt, Clip(l2, 26), MenuKit.Tiny, new Vector2(0f, 0.5f),
                    new Vector2(tx, -12f), TextAnchor.MiddleLeft, c2, tw, height: 22f), tw);
            if (now)
                MenuKit.Label(rt, "NOW", MenuKit.Tiny, new Vector2(1f, 0.5f),
                    new Vector2(-14f, 0f), TextAnchor.MiddleRight, MenuKit.Active, 60f,
                    height: 24f, bold: true);
        }

        /// <summary>The orange rule down the left edge of the block the clock is
        /// standing in — GT2's "active" colour, and the one mark no button tint
        /// can wash out.</summary>
        static void NowBar(RectTransform rt)
        {
            var bar = MenuKit.Stretch(rt, "NowBar", new Vector2(0f, 0f), new Vector2(0f, 1f),
                0f, -6f, 3f, -3f, MenuKit.Active);
            var img = bar.GetComponent<Image>();
            if (img != null) img.raycastTarget = false;
        }

        /// <summary>
        /// Right column when the cursor is on NOW: what you can do with this
        /// block. The race row first — it is the reason the game exists — then
        /// the shift, the two drives, the four things that used to be tabs, and
        /// sleep; the log takes whatever is left.
        /// </summary>
        void BuildHub(ref float y, float x, float w)
        {
            float cx = MenuKit.ColLeft(x, w);
            bool racedToday = LifeRules.RacedToday(S);
            var bookedNow = LifeRules.BookingAt(S, S.day, S.slotIndex);
            var bookedToday = LifeRules.BookingOn(S, S.day);
            bool shiftNow = !string.IsNullOrEmpty(S.playerJob) && LifeRules.ShiftSlot(S.slotIndex);

            // ---- the race ----
            // A LIVE CALL-OUT RIDES IN THIS ROW, not above it. It is the only
            // thing on this screen with a clock running on it — every block
            // that passes without a leg raced is a leg that goes to the other
            // driver, and a series that expires costs a rank — so the house has
            // to mention it. But it cannot mention it in a row of its own: MAIN
            // is "all of it on one screen" by requirement, and on a phone that
            // column has about thirty spare units in it. Fifty more put SLEEP
            // under the fold, which the preview caught as
            // "home_callout/phone_wide MUST FIT ON ONE SCREEN, and does not".
            //
            // So the race row grows a second line instead, and the booking
            // keeps the first one when there is one: a call-out must never
            // swallow the only way into a race the player planned.
            var live = S.blChallenge != null && S.blChallenge.Live ? S.blChallenge : null;
            // The calendar is the boss of this row. A race written into THIS
            // block is the gold button; one written into a later block today is
            // named and waits (cancel it in the planner to race sooner); nothing
            // written is GO RACING, which opens the same pre-race page with the
            // venue still to choose.
            string raceLabel;
            UnityEngine.Events.UnityAction raceAct = null;
            Color raceBg = MenuKit.BtnBgDisabled;
            // The call-out takes the row outright when nothing was booked into
            // this block, and the second line when something was. RacedToday is
            // deliberately NOT a reason to stand down: a challenge leg does not
            // burn the one-purse-race-a-day cap, so "RACED TODAY — BACK
            // TOMORROW" would be the house refusing a race it is perfectly
            // happy to run.
            // THE CLUB RACE (v23) is REQUIRED, so it takes the row over
            // anything merely booked or offered.
            var dueClub = Clubs.RaceDueNow(S);
            bool clubDue = dueClub != null;
            bool calloutLeads = live != null && bookedNow == null && !clubDue;
            if (clubDue)
            {
                // The club and nothing else: the road is on the page behind.
                raceLabel = dueClub.shortName + " CLUB RACE";
                raceAct = () => { tab = "prerace"; Rebuild(); };
                raceBg = RaceBg;
            }
            else if (calloutLeads)
            {
                raceLabel = Clip((live.incoming ? "DEFEND #" + Blacklist.StakeRank(S) + " vs "
                                                : "CALL-OUT — ") + live.alias, 28);
                raceAct = () => { tab = "rivals"; Rebuild(); };
                raceBg = live.incoming ? new Color(0.44f, 0.16f, 0.14f, 1f) : RaceBg;
            }
            else if (racedToday) raceLabel = "RACED TODAY — BACK TOMORROW";
            else if (bookedNow != null)
            {
                raceLabel = Clip("RACE — " + TrackCatalog.At(bookedNow.trackIndex).name, 28);
                raceAct = () => { tab = "prerace"; Rebuild(); };
                raceBg = RaceBg;
            }
            else if (bookedToday != null && bookedToday.slot > S.slotIndex)
                raceLabel = Clip("RACE " + LifeRules.SlotNames[bookedToday.slot] + " — " +
                                 TrackCatalog.At(bookedToday.trackIndex).name, 30);
            else
            {
                // BOOK, not GO. Nothing launches out of the house any more: the
                // pre-race page reached from here sets the venue and writes it
                // into the block, and START lives at the zone line, where the
                // player is actually sitting in the car. See BuildPreRace.
                raceLabel = "BOOK A RACE";
                raceAct = () => { tab = "prerace"; Rebuild(); };
                raceBg = RaceBg;
            }
            EventRaceRow(clubDue, ref raceLabel, ref raceAct, ref raceBg);   // v29
            var raceRow = MenuKit.Button(body, live == null ? raceLabel : "",
                new Vector2(0.5f, 1f), new Vector2(cx, y),
                new Vector2(w, 56f), raceAct, 20, raceBg);
            if (live != null)
            {
                // Two lines in one button, the way a calendar block draws. The
                // name has to be set by hand: an empty caption makes every such
                // button "Btn_", and the cursor is restored BY NAME across a
                // rebuild — three of them and every press lands on the first.
                raceRow.gameObject.name = "Btn_RACE";
                int daysLeft = live.deadlineDay - S.day;
                // Greyed when the row is not pressable, the same as the caption
                // MenuKit would have drawn: a white line on a dead button reads
                // as one that ought to work.
                MenuKit.Label(raceRow.transform, raceLabel, 20, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 11f), TextAnchor.MiddleCenter,
                    raceAct != null ? Color.white : new Color(0.60f, 0.60f, 0.68f),
                    w - 24f, height: 24f, bold: true);
                MenuKit.Label(raceRow.transform,
                    (calloutLeads ? "" : live.alias + "  ·  ") + Blacklist.SeriesLine(S) +
                    "  ·  " + (daysLeft <= 0 ? "LAST DAY" : daysLeft + " DAYS LEFT"),
                    MenuKit.Tiny, new Vector2(0.5f, 0.5f), new Vector2(0f, -12f),
                    TextAnchor.MiddleCenter,
                    daysLeft <= 0 ? MenuKit.Bad : live.incoming ? MenuKit.Bad : MenuKit.Accent,
                    w - 24f, height: 22f);
            }
            y -= 62f;

            // ---- THE ONE DOOR OUT OF THE HOUSE ----
            //
            // This row used to be four: CLOCK ON, FREE ROAM, DRIVE INTO TOWN,
            // and the race row's own launch. Every one of them was the same
            // act — get in a car and drive down your own street — and every one
            // of them then met the zone line at the end of that street and was
            // asked where it was going. The owner reported the duplication:
            // "there is a redundancy to selecting Go to Work or Go to Car meet
            // in menu, driving out of neighborhood, then being asked again
            // where to go. The option on menu should just be Drive, select car
            // (from available), drive to end of neighborhood, select
            // destination."
            //
            // So the HOUSE asks which car and the LINE asks where. Nothing is
            // declared up front: the lot is full on a meet night because it is
            // a meet night, and Tony's will take a run because the shop is
            // open — not because a button was pressed on the way out. Both of
            // those were already true of the world; all the buttons did was
            // make the player promise in advance.
            //
            // Gated on ANY car being drivable, not on the active one: the page
            // behind this row is where a car is chosen, so refusing it because
            // the last car driven is on a ramp would hide the two in the
            // driveway.
            bool anyCarHere = false, anyCarFuelled = false;
            foreach (var c in S.cars)
            {
                if (!CarWhere.Available(S, c)) continue;
                anyCarHere = true;
                if (c.fuel > DriveFuelPct) anyCarFuelled = true;
            }
            string driveLabel = S.cars.Count == 0 ? "DRIVE — NO CAR"
                : !anyCarHere ? "DRIVE — EVERY CAR IS AT A SHOP"
                : !anyCarFuelled ? "DRIVE — NEEDS FUEL"
                : "DRIVE";
            // TWO LINES IN ONE BUTTON, the way the race row above draws a live
            // call-out. What is waiting out there is NEWS — the player reads it
            // and then decides at the line — so its natural home was a label
            // under the button. Drawn that way it sat directly on top of the
            // EAT/BILLS/JOB tile row and read as a caption for THOSE, which is
            // the one thing it is not about. Inside the button it can only be
            // about the button, and the column gets 26 units back.
            var driveRow = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(cx, y),
                new Vector2(w, 56f),
                anyCarFuelled
                    ? (UnityEngine.Events.UnityAction)(() => { tab = "drive"; Rebuild(); })
                    : null,
                20, anyCarFuelled ? DriveBg : MenuKit.BtnBgDisabled);
            // By hand: an empty caption names every such button "Btn_", and the
            // cursor is restored BY NAME across a rebuild.
            driveRow.gameObject.name = "Btn_DRIVE";
            MenuKit.Label(driveRow.transform, driveLabel, 20, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 11f), TextAnchor.MiddleCenter,
                anyCarFuelled ? Color.white : new Color(0.60f, 0.60f, 0.68f),
                w - 24f, height: 24f, bold: true);
            // Fitted to the button's own width, not a character count: a long
            // venue booked at shift time ("RACE - CHIMNEY ROCK - PARK ROAD II
            // . SHIFT AT TONY'S") ran 38 px past the button at 4:3 at 52
            // characters (menu-preview CLIP home_night/tablet_4x3).
            MenuKit.FitOneLine(MenuKit.Label(driveRow.transform, DriveLine(), MenuKit.Tiny,
                new Vector2(0.5f, 0.5f), new Vector2(0f, -12f), TextAnchor.MiddleCenter,
                DriveLineInk(), w - 24f, height: 22f), w - 24f);
            y -= 62f;

            // ---- the shift, ON FOOT ----
            // Only when there is no car to drive to it in. Clocking on is
            // something you do at Tony's counter now, which is a place you
            // reach by driving — but a career whose only car is on a ramp for
            // three days still has to be able to earn, and DoWork's walking
            // branch is that floor. It is not a second way out of the house: it
            // never leaves it.
            // THE SCHEDULE (v23): only inside a scheduled shift.
            bool shopOpen = WorkSchedule.CanClockOn(S);
            if (!anyCarFuelled && !string.IsNullOrEmpty(S.playerJob))
            {
                MenuKit.Button(body,
                    shopOpen ? "WALK TO WORK — " + Clip(S.playerJob, 14)
                             : S.laidOff ? "LAID OFF — NO SHIFTS" : "NO SHIFT NOW",
                    new Vector2(0.5f, 1f), new Vector2(cx, y), new Vector2(w, 46f),
                    shopOpen ? DoWork : (UnityEngine.Events.UnityAction)null,
                    17, shopOpen ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 52f;
            }

            // ---- the four that used to be tabs ----
            // One row of tiles, and two of them carry their state as a tint:
            // EAT goes red on a day nothing has been eaten, BILLS goes amber in
            // the last three days before the 1st. A tab strip could not say
            // either; a tile can, and that is most of what the fold bought.
            int daysToBills = LifeRules.DaysInMonth(S.day) - LifeRules.DayOfMonth(S.day) + 1;
            const float TileGap = 6f;
            float tw = (w - TileGap * 4f) / 5f;
            float tileY = y;
            void Tile(int i, string label, string page, Color? bg) =>
                MenuKit.Button(body, label, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(x + i * (tw + TileGap), tw), tileY),
                    new Vector2(tw, 42f), () => { tab = page; Rebuild(); }, 16, bg);
            Tile(0, "EAT", "eat", S.ateToday ? (Color?)null : HungryBg);
            Tile(1, "BILLS", "bills", daysToBills <= 3 ? (Color?)DueSoonBg : null);
            Tile(2, "JOB", "jobs", null);
            Tile(3, "OPTIONS", "options", null);
            // The door to the house, moved here off MY CARS (owner, 2026-11-06).
            MenuKit.Button(body, "HOUSE", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(x + 4 * (tw + TileGap), tw), tileY),
                new Vector2(tw, 42f), PSXRacing.OnFoot.HomeWalk.Enter, 16);
            y -= 48f;

            // ---- sleep ----
            // A night's sleep (two blocks) or a nap (one) — see LifeRules.Sleep.
            // Which, and where it wakes, goes in the caption, and so does the
            // thing the owner asked the calendar to make plain: sleeping
            // through a shift block skips the shift.
            MenuKit.Button(body, "SLEEP", new Vector2(0.5f, 1f), new Vector2(cx, y),
                new Vector2(w, 46f), DoSleep, 17);
            y -= 52f;
            MenuKit.Label(body, LifeRules.SleepCaption(S), MenuKit.Tiny,
                new Vector2(0.5f, 1f), new Vector2(cx, y), TextAnchor.MiddleCenter,
                MenuKit.Dim, w, height: 22f);
            y -= 22f;
            // Only while today has no shift in it: a driver who worked the
            // afternoon skips nothing by sleeping the night (ShiftSkipped).
            // THE SCHEDULE (v23): whatever is REQUIRED now and not yet done.
            string owedNow = Duty.RequiredNow(S);
            if (owedNow != null)
            {
                string what = owedNow.StartsWith("SHIFT") ? "THE SHIFT" : "THE " + owedNow;
                if (owedNow.Contains(" + ")) what = "WHAT IS REQUIRED";
                MenuKit.Label(body, "SLEEPING NOW MISSES " + what, MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(cx, y), TextAnchor.MiddleCenter,
                    MenuKit.Accent, w, height: 22f);
                y -= 22f;
            }
            y -= 12f;

            // However many lines the column has left, up to five, clipped to
            // its width. The block that gives way: it takes the room nothing
            // else wanted and never a unit more.
            const float LogRow = 21f, LogHead = 26f;
            int room = Mathf.FloorToInt((y - LogHead - MainFloor) / LogRow);
            int take = Mathf.Clamp(Mathf.Min(room, 5), 0, S.calendarLog.Count);
            if (take > 0)
            {
                MenuKit.Label(body, "RECENTLY", MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(x, y), TextAnchor.MiddleLeft, MenuKit.Dim, w, height: 22f);
                y -= LogHead;
                for (int i = S.calendarLog.Count - take; i < S.calendarLog.Count; i++)
                {
                    var logLine = MenuKit.Label(body, Clip(S.calendarLog[i], 44), MenuKit.Tiny,
                        new Vector2(0.5f, 1f), new Vector2(x, y), TextAnchor.MiddleLeft,
                        Color.white, w, height: LogRow);
                    MenuKit.FitOneLine(logLine, w);
                    y -= LogRow;
                }
            }
        }

        /// <summary>
        /// Right column when the cursor is on any block but NOW: what is in
        /// that block, and the one thing you can do to it — put a race in it,
        /// or take one out.
        ///
        /// Booking is refused for a block behind the clock, for a day beyond
        /// the horizon, and for a day that already holds a race: a race costs
        /// a block and there are three in a day, so two on one day is a day
        /// already lost by lunchtime.
        /// </summary>
        void BuildPlanner(ref float y, float x, float w)
        {
            float cx = MenuKit.ColLeft(x, w);
            int day = calSelDay, slot = calSelSlot;
            var when = WhenIs(day, slot);
            var bk = LifeRules.BookingOn(S, day);
            var owed = Duty.At(S, day, slot);
            bool shift = owed.Exists(o => o.kind == Duty.KindShift);

            MenuKit.Label(body, LifeRules.SlotNames[slot] + "  ·  " + LifeRules.SlotHours[slot], 22,
                new Vector2(0.5f, 1f), new Vector2(x, y), TextAnchor.MiddleLeft, MenuKit.Accent, w,
                height: 26f, bold: true);
            y -= 30f;
            MenuKit.Rect(body, "Rule", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(x, y), new Vector2(w, 2f), MenuKit.Line);
            y -= 10f;

            // What is on the block. A local copy of y, because a local function
            // cannot capture a ref parameter.
            float ny = y;
            int lines = 0;
            void Note(string s, Color c)
            {
                // Fitted to the column, not just counted: the club lines are
                // capitals, and forty capitals run past a 4:3 half-column.
                MenuKit.FitOneLine(MenuKit.Label(body, Clip(s, 44), MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(x, ny), TextAnchor.MiddleLeft, c, w, height: 24f), w);
                ny -= 26f; lines++;
            }

            if (when == BlockWhen.Past)
            {
                string act = LifeRules.SlotAct(S, day, slot);
                if (act.Length > 0) Note(LifeRules.ActLabel(act), Color.white);
                // What was owed here and what came of it (v23).
                foreach (var r in Duty.RecordsAt(S, day, slot))
                    Note(r.IsMiss ? Duty.MissLine(r) + (r.note.Length > 0 ? " — " + r.note : "")
                                  : r.kind + " — " + (r.kind == Duty.KindShift ? "WORKED"
                                    : r.kind == Duty.KindMeet ? "SIGNED IN"
                                    : r.result.Length > 0 ? r.result : "RACED"),
                         r.IsMiss ? MenuKit.Bad : MenuKit.Good);
                if (bk != null && bk.slot == slot && act != LifeRules.ActRace)
                    Note("RACE MISSED — " + TrackCatalog.At(bk.trackIndex).name, MenuKit.Bad);
            }
            else
            {
                if (bk != null && bk.slot == slot)
                {
                    Note("RACE — " + TrackCatalog.At(bk.trackIndex).name, MenuKit.Good);
                    string trafficNote = TrafficWords(TrackCatalog.At(bk.trackIndex), LifeRules.BookingTraffic(bk));
                    Note("RUN AT " + TimeOfDay.Label(LifeRules.BookingHour(bk)) +
                         (trafficNote.Length > 0 ? "  ·  " + trafficNote : ""), MenuKit.Good);
                }
                else if (bk != null)
                    Note("Race booked for the " + LifeRules.SlotNames[bk.slot] + " block", MenuKit.Dim);
                // REQUIRED (v23): the shift, the club's meet or race. Two at
                // once is a conflict, said here before it happens.
                if (owed.Count >= 2) Note("CONFLICT — KEEP ONE, MISS THE OTHER", MenuKit.Bad);
                foreach (var o in owed)
                {
                    var c = Clubs.ById(o.club);
                    if (o.kind == Duty.KindShift)
                        Note("SHIFT — " + S.playerJob + "  " + WorkSchedule.HoursLine(o.slot), MenuKit.Accent);
                    else if (o.kind == Duty.KindMeet)
                        Note(c.shortName + " MEET — IN A " + c.rule + " CAR", MeetInk);
                    else
                    {
                        var opp = Clubs.RaceOpponent(S, c, day);
                        Note(c.shortName + " RACE — " + TrackCatalog.At(Clubs.RaceVenue(c, day)).name, MenuKit.Good);
                        if (owed.Count < 2)
                            Note((Clubs.IsFixtureWeek(day) ? "FIXTURE · " : "") + "VS " +
                                 (opp.club != null ? opp.club.shortName + " " : "") + "#" + opp.rank + " " + opp.alias +
                                 "  ·  " + c.rule + " CAR", MenuKit.Good);
                    }
                }
            }
            // (A club meet in the same block already says where: the lot.)
            bool clubMeetHere = owed.Exists(o => o.kind == Duty.KindMeet);
            if (when != BlockWhen.Past && CarMeets.MeetAt(day, slot) && !clubMeetHere)
                Note("CAR MEET — " + CarMeets.PlaceName, MeetInk);
            // A live call-out runs out on a DAY, not in a block — any of the
            // three will do to race a leg in — so it is noted on every block of
            // the days it is still alive, and loudly on the last one.
            var callout = S.blChallenge != null && S.blChallenge.Live ? S.blChallenge : null;
            if (callout != null && when != BlockWhen.Past &&
                day >= S.day && day <= callout.deadlineDay)
                Note((day == callout.deadlineDay ? "LAST DAY — " : "CALL-OUT — ") + callout.alias +
                     ", " + Blacklist.SeriesLine(S),
                     day == callout.deadlineDay ? MenuKit.Bad : MenuKit.Accent);
            if (LifeRules.DayOfMonth(day) == 1) Note("BILLS DUE", MenuKit.Bad);
            else if (LifeRules.IsPayday(day)) Note("PAYDAY — whatever the week banked", MenuKit.Good);
            // What comes back in THIS block. A car at a shop is one line
            // however many jobs are on it — it comes home once — and names
            // the door it comes out of; work in your own garage is a line per
            // job, in the morning it is done.
            foreach (var r in CarWhere.ReturnsAt(S, day, slot))
                Note("READY AT " + CarWhere.ShopName(r.from) + " — " + LifeRules.ShortName(r.car),
                     MenuKit.Good);
            if (S.pendingParts != null)
                foreach (var p in S.pendingParts)
                    if (p != null && p.venue <= CarWhere.VenueDiy && p.readyDay == day &&
                        Mathf.Clamp(p.readySlot, 0, LifeRules.SlotCount - 1) == slot)
                        Note("GARAGE — " + Clip(p.label, 22) + " fitted", MenuKit.Good);
            if (S.mail != null)
                foreach (var m in S.mail)
                    if (m != null && m.expiresDay == day)
                        Note("LAST DAY — " + Clip(m.subject, 26), MenuKit.Bad);
            if (lines == 0)
                Note(when == BlockWhen.Past ? "Before the record starts." : "Nothing planned.",
                     MenuKit.Dim);
            // Nothing to book and nothing to pay: a meet is somewhere you turn
            // up. The one line says how, because the calendar is the only
            // place a player learns that meets exist.
            if (when != BlockWhen.Past && CarMeets.MeetAt(day, slot) && !clubMeetHere)
                Note("Drive into town and walk up to a car.", MenuKit.Dim);
            y = ny - 8f;

            if (when == BlockWhen.Past)
            {
                Hint("A block you cannot get back.", ref y, x, w);
                return;
            }
            if (bk != null && bk.slot == slot)
            {
                MenuKit.Button(body, "CANCEL THIS RACE", new Vector2(0.5f, 1f), new Vector2(cx, y),
                    new Vector2(w, 48f), () =>
                    {
                        LifeRules.Unbook(S, day);
                        LifeSimManager.Save(); Rebuild();
                        Toast("cleared " + LifeRules.DateLabel(day));
                    }, 17);
                y -= 54f;
                return;
            }
            if (bk != null)
            {
                Hint("One race a day. Cancel the " + LifeRules.SlotNames[bk.slot] +
                     " one to move it.", ref y, x, w);
                return;
            }
            if (day > S.day + LifeRules.BookingHorizonDays)
            {
                Hint("Too far out — the diary reaches " + LifeRules.BookingHorizonDays + " days.",
                     ref y, x, w);
                return;
            }

            // The venue picker lives HERE, for the reason calVenue exists at
            // all: a diary holding three races at three circuits cannot be
            // written with one shared index.
            var t = TrackCatalog.At(calVenue);
            MenuKit.Label(body, "BOOK A RACE", 20, new Vector2(0.5f, 1f), new Vector2(x, y),
                TextAnchor.MiddleLeft, Color.white, w, height: 24f, bold: true);
            y -= 28f;
            MenuKit.Label(body, Clip(t.name, 30), MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(x, y), TextAnchor.MiddleLeft, MenuKit.Accent, w, height: 24f, bold: true);
            y -= 24f;
            MenuKit.Label(body, VenueSummary(t), MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(x, y), TextAnchor.MiddleLeft, MenuKit.Dim, w, height: 24f);
            y -= 30f;
            float half = (w - 6f) * 0.5f;
            MenuKit.Button(body, "<  VENUE", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(x, half), y), new Vector2(half, 42f),
                () => { StepVenue(-1); Rebuild(); }, 17);
            MenuKit.Button(body, "VENUE  >", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(x + half + 6f, half), y), new Vector2(half, 42f),
                () => { StepVenue(1); Rebuild(); }, 17);
            y -= 48f;
            // WHAT TIME, inside the block. One button that steps through the
            // block's own hours rather than a pair of arrows: a block holds two
            // or three, and a second 48-unit row is one this column does not
            // have on a phone once a busy block's notes are above it.
            // And the TRAFFIC beside it (owner, 2026-09-30: "a toggle to
            // determine traffic amount for each race"), on the same row: the
            // planner has no second row to give it.
            int planHour = PlanHour(day, slot);
            int planTraffic = PlanTraffic(day, slot);
            StepperButton("TIME", "TIME", TimeOfDay.Label(planHour), x, y, half, 44f,
                () => { calHour = TimeOfDay.StepHour(slot, planHour); Rebuild(); });
            TrafficStepper(t, planTraffic, x + half + 6f, y, half, 44f, v => calTraffic = v);
            y -= 48f;
            // The shift warning rides ON the button now, where it was a line
            // of its own under it: the TIME row above took the 48 units that
            // line was standing in, and on a phone the busiest block there is
            // (shift + meet + payday) put the warning 15 units off the bottom
            // of a column that must not scroll. It is also the better place
            // for it — it is read at the moment of pressing, not after.
            MenuKit.Button(body, shift ? "WRITE IT IN  ·  MISSES THE SHIFT"
                                 : owed.Count > 0 ? "WRITE IT IN  ·  MISSES THE CLUB" : "WRITE IT IN",
                new Vector2(0.5f, 1f), new Vector2(cx, y),
                new Vector2(w, 50f), () =>
                {
                    // Always a real race. PRACTICE was a second, quieter race
                    // button and it is gone from the game; the FLAG survives
                    // in the save format for careers booked before that.
                    if (LifeRules.Book(S, day, slot, calVenue, false, planHour,
                                       TrafficLevels.VenueHasTraffic(t) ? planTraffic : -1))
                    {
                        LifeSimManager.Save(); Rebuild();
                        Toast(Clip(TrackCatalog.At(calVenue).name, 22) + " — " +
                              LifeRules.DateLabel(day) + " " + TimeOfDay.Label(planHour));
                    }
                }, 18, GoBg);
            y -= 56f;
        }

        /// <summary>One quiet line of explanation under a control, or where a
        /// control would have been.</summary>
        void Hint(string s, ref float y, float x, float w, Color? c = null)
        {
            MenuKit.Label(body, s, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y),
                TextAnchor.MiddleLeft, c ?? MenuKit.Dim, w, height: 24f);
            y -= 28f;
        }

        /// <summary>
        /// Start over. <see cref="LifeSimManager.DeleteSave"/> had existed since
        /// the save format did and nothing ever called it, so a career could be
        /// entered and never left — and the new-game wizard, which is the only
        /// place a name can be typed, only appears when there is NO save. That
        /// is why "no option to restart game" and "no way to enter a name" are
        /// the same bug.
        ///
        /// It lives on OPTIONS. It used to sit directly under SLEEP on the
        /// launch screen, which was the right answer to the wrong question: the
        /// problem then was an activity log that grew a line a day and pushed
        /// everything after it below the fold, so the fix was to put this ABOVE
        /// the log. The real fix is that a control which erases the career has
        /// no business one press away from the button the player hits every
        /// morning. OPTIONS is a tab on the strip, so it is still two presses
        /// from anywhere, and it is where a player looks for meta.
        /// </summary>
        void BuildStartOverBlock(ref float y)
        {
            if (!confirmNewGame)
            {
                // Muted and behind a confirm: it destroys the save and the
                // player is now one stray press from it.
                MenuKit.Button(body, "NEW GAME (ERASE SAVE)", new Vector2(0.5f, 1f),
                    new Vector2(0f, y), new Vector2(460f, 44f),
                    () =>
                    {
                        confirmNewGame = true;
                        // Hand the pad the button it just asked for. This row is
                        // near the bottom of the longest page in the game, and
                        // the confirm does not exist until this rebuild — so
                        // without naming it the player walked the whole page
                        // down twice to erase one save.
                        focusAfterRebuild = "YES — START OVER";
                        Rebuild();
                    }, 15, MenuKit.BtnBgDisabled);
                y -= 52f;
                return;
            }

            MenuKit.Label(body, "ERASE THIS CAREER? Money, cars, faults and rep are gone.",
                15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Bad, ColW);
            y -= 34f;
            MenuKit.Button(body, "YES — START OVER", new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(460f, 46f), () =>
                {
                    LifeSimManager.DeleteSave();
                    RaceHandoff.ClearAll();
                    SceneManager.LoadScene(0);   // reboots straight into the wizard
                }, 16, new Color(0.42f, 0.12f, 0.12f, 1f));
            y -= 54f;
            MenuKit.Button(body, "CANCEL", new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(460f, 44f), () =>
                {
                    confirmNewGame = false;
                    focusAfterRebuild = "NEW GAME (ERASE SAVE)";
                    Rebuild();
                }, 15);
            y -= 52f;
        }

        /// <summary>
        /// Test tools, on OPTIONS with the other meta controls.
        ///
        /// The first cut of this put the debug career behind the new-game wizard
        /// and nothing else, which had two problems reported straight back: the
        /// wizard only appears when there is NO save, so an existing career had
        /// no way in at all short of erasing itself; and the NEW GAME button
        /// that would have erased it sat below the fold. A debug switch nobody
        /// can find is a debug switch that does not exist — so it is reachable
        /// from a tab caption, and it works on the save you are already playing.
        ///
        /// It was on MAIN for exactly that findability, and MAIN is the one page
        /// in this menu that has to fit on a phone without scrolling. A rung the
        /// player never presses is a poor use of the fifty units it costs there;
        /// on OPTIONS it costs nothing that matters.
        /// </summary>
        void BuildDebugBlock(ref float y)
        {
            if (!S.debugMode)
            {
                MenuKit.Button(body, "DEBUG MODE — $999,999 + 6 GARAGE SLOTS",
                    new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(460f, 40f),
                    () =>
                    {
                        LifeRules.EnableDebug(S);
                        LifeSimManager.Save();
                        Rebuild();
                        Toast("DEBUG MODE ON — " + MenuKit.Money(S.money) + ", " +
                              S.garageSlots + " garage slots, top credit");
                    }, 15, new Color(0.26f, 0.14f, 0.34f, 1f));
                y -= 50f;
                return;
            }

            // Height 24, not the default 40. A MenuKit label hangs DOWN from its
            // y (pivot follows the anchor), so a 40-tall box needs 40 units of
            // clearance — step less than that and the text descends through
            // whatever comes next. Harmless between two labels, visible when the
            // next thing has a background, which is what the preview caught here.
            MenuKit.Label(body, "DEBUG — " + MenuKit.Money(S.money) + "  ·  garage " +
                    S.cars.Count + "/" + Room.GarageSlots(S) + "  ·  credit " + S.creditScore,
                15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, ColW, height: 24f);
            y -= 32f;

            // Three across. Positioned from ColL/ColW, which derive from the real
            // canvas — never from a measured rect, which on a page built this
            // frame has not resolved yet.
            const float Gap = 10f;
            float w = (ColW - Gap * 2f) / 3f;
            float rowY = y;   // a copy: a local function cannot capture a ref parameter
            void Cell(int i, string label, UnityEngine.Events.UnityAction act) =>
                MenuKit.Button(body, label, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL + i * (w + Gap), w), rowY),
                    new Vector2(w, 38f), act, 14, new Color(0.26f, 0.14f, 0.34f, 1f));

            Cell(0, "TOP UP CASH", () =>
            {
                LifeRules.EnableDebug(S);
                LifeSimManager.Save(); Rebuild();
            });
            // The two gates that stop a tester racing back to back: one paying
            // race per day, and a tank a 3-lap race mostly empties.
            Cell(1, "RESET DAY", () =>
            {
                S.lastRaceDay = 0;
                S.workedToday = false;
                S.slotsActiveToday = 0;
                LifeSimManager.Save(); Rebuild();
                Toast("DEBUG: day limits cleared");
            });
            Cell(2, "FIX & FUEL CAR", () =>
            {
                var c = S.ActiveCar;
                if (c != null)
                {
                    c.fuel = 100f; c.engine = 100f; c.tires = 100f;
                    c.carHP = 100f; c.paint = 100f;
                    c.faults.Clear();
                }
                LifeSimManager.Save(); Rebuild();
                Toast("DEBUG: car restored");
            });
            y -= 46f;

            // Hidden faults only arrive with a car bought off the newspaper, so
            // a debug career granted its whole fleet for free has nothing to
            // find and INSPECT reads as doing nothing. This puts something under
            // the car to be found.
            float row2 = y;
            void Cell2(int i, string label, UnityEngine.Events.UnityAction act) =>
                MenuKit.Button(body, label, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL + i * (w + Gap), w), row2),
                    new Vector2(w, 38f), act, 14, new Color(0.26f, 0.14f, 0.34f, 1f));

            Cell2(0, "PLANT FAULTS", () =>
            {
                var c = S.ActiveCar;
                int n = c == null ? 0
                      : Inspection.SeedHidden(S, c, CarCatalog.Get(c.specId), 55);
                LifeSimManager.Save(); Rebuild();
                Toast(n > 0 ? "DEBUG: " + n + " hidden fault" + (n == 1 ? "" : "s") +
                              " planted — go and find them"
                            : "DEBUG: nothing planted (the lanes are already full)");
            });
            Cell2(1, "GRANT TOOLS", () =>
            {
                foreach (var t in Toolbox.All)
                    if (!Toolbox.Owned(S, t.id)) S.tools.Add(t.id);
                LifeSimManager.Save(); Rebuild();
                Toast("DEBUG: full toolbox");
            });
            Cell2(2, "CLEAR LATCH", () =>
            {
                var c = S.ActiveCar;
                if (c != null) { c.inspectDay = -1; c.floorCheckedDay = -1; c.inspectedSubs.Clear(); }
                LifeSimManager.Save(); Rebuild();
                Toast("DEBUG: inspection reset");
            });
            y -= 46f;
            // Round RELATIONS: the next order at Tony's is a special delivery / a business's.
            BuildRelationsDebug(ref y, w, Gap);
            y -= 4f;
        }

        /// <summary>
        /// Every car you own, one condensed status bar each: what it is, WHERE
        /// it is, and what state it is in.
        ///
        /// The owner's brief (2026-09-18): "All cars possessed should show
        /// their current location on these condensed status bar. Garage,
        /// Driveway, Yard, Mechanic, Dealership, Paint Shop. If cars are
        /// currently undergoing repairs ... they should state that they are
        /// currently unavailable and estimated time when they will be ready."
        /// So a row has three zones — the car on the left, the place in the
        /// middle, the condition on the right — and the middle one is
        /// <see cref="CarWhere"/>'s answer, never a second opinion: the page
        /// and the walk-in lot read the same rule, so a car the page says is
        /// on the drive is the car standing on the drive.
        ///
        /// A row OPENS the car rather than taking its keys. Switching was all
        /// a row could do while the page below it was about the active car;
        /// with a page per car, "which one am I driving" is one of the things
        /// you decide once you are looking at it, and it is the first button
        /// there. (The switch used to live under the classifieds, and the
        /// reporter SOLD their main car to change which one they drove: a
        /// destructive workaround for a control that was in the wrong room.)
        /// </summary>
        void BuildGarageSwitcher(ref float y)
        {
            // The list draws even with ONE car: "your cars" is the heading of
            // the whole screen, and a page that shows no list at all reads as
            // broken rather than as uncluttered.
            MenuKit.Label(body, "YOUR CARS (" + S.cars.Count + ")   ·   TAP A CAR", 16,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, ColW * 0.6f, height: 24f);
            // The debug switch rides the heading's own line, on the right. It
            // had a row to itself above the list, and on a 437-unit phone
            // column fifty units is most of a car.
            if (S.debugMode)
                MenuKit.Button(body, "DEBUG — ADD ANY CAR", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColRight(ColR, 300f), y + 6f), new Vector2(300f, 34f),
                    () => { tab = "debugcars"; debugCarPage = 0; Rebuild(); }, 15,
                    new Color(0.26f, 0.14f, 0.34f, 1f));
            y -= 34f;

            // Three zones, sized off the real column. The PLACE zone has to
            // hold "MECHANIC · UNAVAILABLE" in bold capitals and the narrowest
            // canvas (a 4:3 desktop) is 912 units across, so it takes a third
            // of the row and the car's name is clipped to whatever is left —
            // Text has no ellipsis mode, and an over-long label does not clip,
            // it runs into the zone beside it.
            // nameX clears the swatch, which runs 30..74: at 64 it sat on the
            // first two letters of every car's name.
            const float rowH = 56f, nameX = 84f, condW = 170f, edge = 22f;
            float whereW = Mathf.Min(340f, ColW * 0.33f);
            float nameW = ColW - nameX - condW - whereW - edge - 20f;
            int nameChars = Mathf.Max(14, Mathf.FloorToInt(nameW / 10.5f));

            foreach (var owned in S.cars)
            {
                var captured = owned;
                bool active = owned.id == S.activeCar;
                bool away = CarWhere.Away(S, owned);
                var spec = CarCatalog.Get(owned.specId);

                var row = MenuKit.Button(body, "", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, ColW), y), new Vector2(ColW, rowH),
                    () =>
                    {
                        garageCarId = captured.id;
                        tab = "carmenu";
                        Rebuild();
                    },
                    14, active ? new Color(0.42f, 0.34f, 0.10f, 1f)
                      : away ? PastBg : (Color?)null);
                // Named after the CAR, not after an empty caption: the cursor
                // is restored by name across every rebuild, and ten buttons all
                // called "Btn_" would put it back on the first one.
                row.gameObject.name = "Btn_CAR_" + owned.id;

                // The button's own caption is left empty and the row is drawn
                // into it instead: MenuKit.Button centres one stretched label,
                // and this row needs a swatch and three zones of type.
                // Children of the button still take its click.
                var rt = (RectTransform)row.transform;
                var swatch = MenuKit.Rect(rt, "Paint", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(30f, 0f), new Vector2(44f, 30f), PaintOf(spec, captured));
                swatch.GetComponent<Image>().raycastTarget = false;

                // ---- the car ----
                MenuKit.Label(rt, (active ? "> " : "") + Clip(owned.displayName, nameChars),
                    16, new Vector2(0f, 0.5f), new Vector2(nameX, 10f), TextAnchor.MiddleLeft,
                    active ? MenuKit.Accent : away ? MenuKit.Dim : Color.white, nameW, height: 22f);
                string drv = spec != null ? DrvSide(spec, owned) + "  ·  " + CarSpec.ToHp(spec.hp) + " hp  ·  " : "";
                MenuKit.Label(rt, drv + owned.odoMiles.ToString("N0") + " mi",
                    14, new Vector2(0f, 0.5f), new Vector2(nameX, -12f), TextAnchor.MiddleLeft,
                    MenuKit.Dim, nameW, height: 20f);

                // ---- where it is ----
                DrawWhere(rt, owned, -(edge + condW + 10f), whereW, active);

                // ---- what state it is in ----
                // Worst condition stat — the one thing that decides whether
                // this car is the one you should be racing. A WORD, for the
                // same reason the bars carry words: see DrawBar.
                float worst = Mathf.Min(Mathf.Min(owned.engine, owned.tires),
                                        Mathf.Min(owned.carHP, owned.paint));
                MenuKit.Label(rt, S.debugMode ? Mathf.RoundToInt(worst) + "%"
                                              : LifeRules.ConditionLabel(worst),
                    16, new Vector2(1f, 0.5f), new Vector2(-edge, 10f), TextAnchor.MiddleRight,
                    worst > 60f ? MenuKit.Good : worst > 30f ? MenuKit.Accent : MenuKit.Bad,
                    condW, height: 22f);

                int known = KnownFaults(owned);
                MenuKit.Label(rt, known > 0
                        ? known + " known fault" + (known == 1 ? "" : "s")
                        : "no known faults",
                    14, new Vector2(1f, 0.5f), new Vector2(-edge, -12f), TextAnchor.MiddleRight,
                    known > 0 ? MenuKit.Bad : MenuKit.Dim, condW, height: 20f);

                y -= rowH + 6f;
            }
            y -= 6f;
        }

        /// <summary>The colour a place is printed in: home is calm, a shop is
        /// the amber every "this needs your attention" on these pages wears.
        /// </summary>
        static Color PlaceColor(CarPlace p) =>
            p == CarPlace.Garage || p == CarPlace.Driveway || p == CarPlace.Yard
                ? new Color(0.62f, 0.82f, 1f) : MenuKit.Accent;

        /// <summary>
        /// The PLACE zone of a status bar: where the car is, and — for one
        /// that is away — that it is unavailable and when it is ready. Two
        /// right-aligned lines hung off the row's right edge at
        /// <paramref name="right"/> (negative, inward).
        /// </summary>
        void DrawWhere(RectTransform rt, OwnedCar car, float right, float width, bool active)
        {
            var place = CarWhere.PlaceOf(S, car);
            bool away = CarWhere.Away(S, car);
            MenuKit.Label(rt, CarWhere.Label(place) + (away ? "  ·  UNAVAILABLE" : ""),
                16, new Vector2(1f, 0.5f), new Vector2(right, 10f), TextAnchor.MiddleRight,
                away ? MenuKit.Bad : PlaceColor(place), width, height: 22f, bold: true);
            MenuKit.Label(rt, away ? CarWhere.ReadyLabel(S, car)
                                   : active ? "YOU ARE DRIVING THIS" : "parked",
                14, new Vector2(1f, 0.5f), new Vector2(right, -12f), TextAnchor.MiddleRight,
                away ? MenuKit.Accent : active ? MenuKit.Good : MenuKit.Dim, width, height: 20f);
        }

        /// <summary>Faults the player has actually been told about. Every list
        /// on these screens counts through here, because a hidden fault is on
        /// the car and is already costing them lap time — it is just not
        /// something anyone has said out loud yet.</summary>
        static int KnownFaults(OwnedCar car) => FaultView.KnownCount(car);   // R0b: the one gate

        /// <summary>The colour a car's catalog entry claims, for the list
        /// swatch. Falls back to a neutral grey rather than to black, which on
        /// this background would read as a missing swatch.</summary>
        /// <param name="owned">When the row is about a car the player owns,
        /// the swatch has to show the colour it is ACTUALLY wearing — the
        /// catalog's nominal hex is what it left the factory in, and a garage
        /// list still showing that after a respray is the one place the player
        /// would look to check the work.</param>
        static Color PaintOf(CarSpec spec, OwnedCar owned = null)
        {
            if (owned != null && !string.IsNullOrEmpty(owned.paintSkin))
            {
                var def = Paint.DefFor(spec);
                int skin = Paint.IndexOf(def, owned.paintSkin);
                if (skin >= 0) return Paint.ColorOf(def, skin);
            }
            if (spec != null && !string.IsNullOrEmpty(spec.color) &&
                ColorUtility.TryParseHtmlString(spec.color, out var c))
                return c;
            // An OWNED car with no catalog row is the seeded starter FD, which
            // is written by hand rather than baked — so it has no nominal
            // colour to parse, and its swatch was the fallback grey beside a
            // turntable showing it bright yellow. Its shell knows: ask Paint
            // what livery it is wearing, the way the turntable does.
            if (owned != null && spec == null)
            {
                var def = Paint.DefFor(null);
                if (def != null && def.SkinCount > 0)
                    return Paint.ColorOf(def, Paint.SkinFor(owned, null, def));
            }
            return new Color(0.45f, 0.45f, 0.5f, 1f);
        }

        /// <summary>
        /// A viewport onto the turntable, plus the caption naming which of the
        /// sixteen shells the car is wearing.
        ///
        /// 16:10 to match the render texture. A viewport at a different ratio
        /// would either letterbox or stretch, and a stretched car in a garage is
        /// worse than no car at all.
        /// </summary>
        /// <param name="fallbackKey">Shell to draw when the car has no catalog
        /// entry. The seeded starter RX-7 carries an EMPTY specId — it is the
        /// built-in car the whole game was tuned on rather than a catalog row —
        /// so a garage that only drew catalog cars would show nothing at all
        /// until the player bought their second one. Null means draw nothing,
        /// which is what the market's buy page wants: inventing a shell for a
        /// listing whose spec failed to resolve would be a lie about what is
        /// for sale.</param>
        /// <param name="owned">The car this is a picture OF, when the player
        /// owns it. Only owned cars can have been resprayed, and a turntable
        /// showing the factory colour of a car the player painted last week is
        /// the body shop appearing not to have done the work.</param>
        /// <param name="skinOverride">Force a livery, for the paint page's own
        /// preview.</param>
        void DrawCarView(CarSpec spec, ref float y, float height = 230f,
                         string fallbackKey = null, OwnedCar owned = null,
                         int skinOverride = -1)
        {
            // The car panel draws it: it stays put while the page scrolls.
            if (CarSidePage(tab)) { sideSkin = skinOverride; return; }
            // A car for sale is shown on the showroom stage (the viewing, BUY).
            if (Showroom.On && owned == null && skinOverride < 0 && (tab == "viewing" || tab == "buy") &&
                ViewHero(spec, ref y)) return;
            float w = Mathf.Min(ColW, height * 1.6f);
            if (CarViewPanel(spec, 0f, y, w, height, fallbackKey, owned, skinOverride) == null)
                return;
            y -= height + 6f;

            var shell = Viewer.Shown;
            MenuKit.Label(body,
                (shell != null ? shell.displayName + "  ·  " : "") + "DRAG TO TURN, TAP TO SPIN",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(0f, y),
                TextAnchor.MiddleCenter, MenuKit.Dim, ColW, height: 24f);
            y -= 32f;
        }

        RectTransform carSide, viewParent;
        int sideSkin = -1;
        static float SideW => Mathf.Min(360f, MenuKit.HalfWidth * 0.6f);

        /// <summary>The pages about one owned car. The car stays on screen on
        /// all of them, in a panel the page scrolls beside (owner, 2026-11-06).</summary>
        /// The tuning pages' rows need the full width, so on a 4:3 window they
        /// go without it: a value hidden under the panel can't be adjusted.
        static bool CarSidePage(string t) =>
            t == "specs" || t == "service" || t == "paint" ||
            ((t == "tune" || t == "setup") && MenuKit.HalfWidth >= 600f);

        void BuildCarSide()
        {
            if (!CarSidePage(tab) || carSide != null) return;
            var car = GarageCar;
            if (car == null) return;
            var spec = CarCatalog.Get(car.specId);
            carSide = MenuKit.Stretch(canvas.transform, "CarSide",
                new Vector2(1f, 0f), new Vector2(1f, 1f), 0f, 0f, 0f, 0f, new Color(0.07f, 0.06f, 0.12f, 1f));
            carSide.offsetMin = new Vector2(-SideW, 0f);
            carSide.offsetMax = new Vector2(0f, -(HeaderH + TabH));

            float w = SideW - 24f, left = -w * 0.5f, y = -10f, h = w / 1.6f;
            viewParent = carSide;
            var view = CarViewPanel(spec, 0f, y, w, h, CarModelLibrary.Default, car, sideSkin);
            viewParent = null;
            if (view != null)
            {
                y -= h + 2f;
                MenuKit.Label(carSide, "DRAG TO TURN", MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(0f, y),
                    TextAnchor.MiddleCenter, MenuKit.Dim, w, height: 22f);
                y -= 24f;
            }
            // Wrapped, never cut: the full name on two lines where the panel is
            // narrow (4:3) - "no text may clip" (the mechanic's page lives here).
            MenuKit.Para(carSide, car.displayName, 16, new Vector2(0.5f, 1f),
                new Vector2(left, y - 2f), out float nameH, TextAnchor.UpperLeft, MenuKit.Accent, w, bold: true);
            y -= nameH + 6f;
            void Row(string name, string value)
            {
                MenuKit.Label(carSide, name, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(left, y),
                    TextAnchor.MiddleLeft, MenuKit.Dim, w * 0.5f, height: 22f);
                MenuKit.Label(carSide, value, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(-left, y),
                    TextAnchor.MiddleRight, Color.white, w * 0.6f, height: 22f);
                y -= 23f;
            }
            if (spec != null)
            {
                Row("DRIVETRAIN", DrvSide(spec, car));
                Row("POWER", CarSpec.ToHp(Upgrades.EffectiveHp(car, spec)) + " hp");
                Row("WEIGHT", Upgrades.EffectiveKg(car, spec) + " kg");
            }
            Row("ODOMETER", car.odoMiles.ToString("N0") + " mi");
            Row("ENGINE", car.engineBlown ? "DESTROYED" : Mathf.RoundToInt(car.engine) + "%");
            Row("BODY", Mathf.RoundToInt(car.carHP) + "%");
        }

        /// <summary>
        /// The turntable's window, anywhere on the page: a dark panel with a
        /// gold hairline round it and the viewer's render texture inside,
        /// dragging turns the car and a tap flips it end for end (CarViewerDrag).
        /// Split out of <see cref="DrawCarView"/> when MY CARS wanted the car
        /// beside its own name rather than centred above it — width is the
        /// resource these pages have, and a 16:10 window in the middle of a
        /// 1100-unit column is three quarters empty.
        /// </summary>
        /// <param name="centreX">Centre of the panel, in canvas units from the
        /// middle of the page. MenuKit.ColLeft turns a left edge into one.</param>
        /// <returns>The panel, or null when there is no shell to show — the
        /// caller then draws nothing and does not reserve the space.</returns>
        /// <summary>The car a for-sale page is about, as the game holds it: the
        /// visit's car on the VIEWING page, or on the BUY page a listing the
        /// player has already been to see; else null (the advert alone holds no
        /// car: shown mint). DamageView dresses it with its rows and paint.</summary>
        OwnedCar VisitCar()
        {
            if (S == null) return null;
            if (tab == "viewing") return Viewings.ByKey(S, S.activeViewing)?.car;
            if (tab == "buy" && buyTarget != null) return Viewings.Find(S, buyTarget)?.car;
            return null;
        }

        RectTransform CarViewPanel(CarSpec spec, float centreX, float y, float w, float height,
                                   string fallbackKey = null, OwnedCar owned = null,
                                   int skinOverride = -1)
        {
            if (owned != null || skinOverride >= 0) Viewer.ShowOwned(owned, spec, skinOverride);
            else if (spec != null) { Viewer.Show(spec); Viewer.Dress(VisitCar()); }
            else if (fallbackKey != null) Viewer.Show(CarModelLibrary.Load(fallbackKey), 0);
            else return null;
            if (Viewer.Shown == null) return null;

            var panel = MenuKit.Rect(viewParent != null ? viewParent : body, "CarViewPanel",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(centreX, y), new Vector2(w, height), new Color(0f, 0f, 0f, 0.6f));
            Viewer.AttachTo(panel);
            // A gold hairline round the viewport. Without it a dark panel on a
            // dark page reads as blank space, which is how a player scrolls
            // straight past their own car and reports that the garage does not
            // show one — the same reason every other block on these screens has
            // a rule on it.
            foreach (var edge in new[]
            {
                new[] { 0f, 0f, 1f, 0f },   // bottom
                new[] { 0f, 1f, 1f, 1f },   // top
                new[] { 0f, 0f, 0f, 1f },   // left
                new[] { 1f, 0f, 1f, 1f },   // right
            })
            {
                var line = MenuKit.Stretch(panel, "Edge",
                    new Vector2(edge[0], edge[1]), new Vector2(edge[2], edge[3]),
                    0f, 0f, 0f, 0f, MenuKit.Line);
                var rt = line;
                // Two units thick whichever way it runs, grown inward from the
                // edge it was anchored to.
                if (edge[1] == edge[3]) rt.offsetMin = new Vector2(0f, edge[1] > 0.5f ? -2f : 0f);
                if (edge[1] == edge[3]) rt.offsetMax = new Vector2(0f, edge[1] > 0.5f ? 0f : 2f);
                if (edge[0] == edge[2]) rt.offsetMin = new Vector2(edge[0] > 0.5f ? -2f : 0f, 0f);
                if (edge[0] == edge[2]) rt.offsetMax = new Vector2(edge[0] > 0.5f ? 0f : 2f, 0f);
                var img = line.GetComponent<Image>();
                if (img != null) img.raycastTarget = false;
            }
            return panel;
        }

        /// <summary>
        /// Which car the garage's detail pages are about.
        ///
        /// NOT necessarily the active one, and that is the point of the split:
        /// the garage is a list of everything you own, and a player looking at
        /// the specs of the car in the next bay should not have to take its keys
        /// first. Empty falls back to the active car, which covers every entry
        /// that arrived from somewhere other than the list — the walk-in garage,
        /// a tab-strip press, a save resumed onto this page.
        /// </summary>
        string garageCarId = "";

        OwnedCar GarageCar
        {
            get
            {
                var c = string.IsNullOrEmpty(garageCarId) ? null : S.FindCar(garageCarId);
                return c ?? S.ActiveCar;
            }
        }

        // ---- the debug bench (debug careers only) ----
        DebugCarPanel bench;
        const string BenchCaption = "DEBUG BENCH";

        /// <summary>
        /// Any fault, any stage, any part, onto THIS car — the same page the
        /// pause menu opens mid-drive (see <see cref="DebugCarOps"/>), reached
        /// from the garage so a car can be set up BEFORE it goes out as well as
        /// while it is out. Named for the car on the page rather than for the
        /// active one: the garage opens cars nobody has the keys to.
        /// </summary>
        void OpenBench(OwnedCar car)
        {
            if (!S.debugMode || car == null) return;
            if (bench == null)
            {
                bench = gameObject.AddComponent<DebugCarPanel>();
                bench.onClosed = () =>
                {
                    if (this == null) return;   // torn down with the scene
                    // The condition lines, the fault list and the parts page
                    // all describe a car the bench may just have rebuilt.
                    focusAfterRebuild = BenchCaption;
                    Rebuild();
                };
            }
            bench.target = car;
            bench.Open();
        }

        /// <summary>
        /// MY CARS: the car you are in at the top, turning on its table, and
        /// under it every car you own with where it is standing.
        ///
        /// The owner's brief (2026-09-18): "Garage tab should be 'My Cars'.
        /// The car you are currently 'in' or last drove should be displayed at
        /// the top with a visual of the car that can be rotated. All cars
        /// possessed should show their current location."
        ///
        /// It used to be one page per ACTIVE car — turntable, condition bars,
        /// fuel, faults, and the four things you can do to a car stacked at
        /// the very bottom — reported, correctly, as those options being
        /// hidden; then it became a bare list with a door above it, which
        /// fixed that and lost the car. This is both: the list IS the page and
        /// picking a row opens a page about that car (the shape the HTML game
        /// had), and the one car the player is actually sitting in is drawn,
        /// named and located above the list, because it is the answer to the
        /// first question anybody brings here — "what am I driving, and is it
        /// all right?".
        /// </summary>
        void BuildGarage()
        {
            // Standing at the garage screen spends the walk-in hand-off: an
            // inspection backed out of rather than finished must not leave a
            // flag behind that teleports a LATER inspection into the bays.
            InspectReturnScene = -1;
            inspectCarId = "";

            float y = -16f;

            if (S.cars.Count == 0)
            {
                HouseDoor(0f, y, Mathf.Min(ColW, 460f), 52f);
                y -= 62f;
                MenuKit.Label(body, "No cars. The classifieds are in the paper.", 20,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, 800f);
                return;
            }

            // THE HOUSE MENU, round COMPUTER 3 (no option below the fold): the stage, and
            // under it one row - TOOLBOX, the fuel truck, ALL MY CARS (the list, a page
            // of its own that turns in screens), THE TAPE SHELF (LifeHomeScreen.Pager.cs).
            if (HomeMenu.On && Showroom.On)
            {
                if (garageList) { BuildGarageList(ref y); return; }
                heroReserve = GarageRowReserve();
                bool staged = GarageHero(ref y);
                heroReserve = -1f;
                if (staged) return;
            }
            // THE SHOWROOM: one car at a time over the list (LifeHomeScreen.Showroom.cs).
            if (!(Showroom.On && GarageHero(ref y))) BuildDrivingBlock(ref y);
            BuildGarageSwitcher(ref y);
            TapeShelfDoor(ref y);   // the camcorder tapes (LifeHomeScreen.Tapes.cs)
        }

        /// <summary>The house is a PLACE, and this is the door. One button, so
        /// the page with cars on it and the page without say it the same way.
        /// </summary>
        void HouseDoor(float centreX, float y, float w, float h) =>
            MenuKit.Button(body, "WALK INTO THE HOUSE  >>",
                new Vector2(0.5f, 1f), new Vector2(centreX, y), new Vector2(w, h),
                // The house on YOUR STREET - the one DRIVE leaves from.
                PSXRacing.OnFoot.HomeWalk.Enter, 17, new Color(0.20f, 0.30f, 0.24f, 1f));

        /// <summary>
        /// The top of MY CARS: the car the player is in — or was in last, if it
        /// has since gone in for work — on the turntable, with its name, where
        /// it is, and the four numbers a driver wants. The row in the list below
        /// is the way into the car's own page.
        ///
        /// The car on the LEFT and the words on the RIGHT, because a 16:10
        /// window centred in an 1100-unit column is three quarters empty and
        /// the column is only 437 units tall on a phone: width is the thing
        /// these pages have and height is the thing they do not. The window is
        /// sized off the column, so a phone gets a 262-wide car and a monitor a
        /// 320-wide one and the list under it starts above the fold on both.
        /// </summary>
        void BuildDrivingBlock(ref float y)
        {
            var car = S.ActiveCar ?? S.cars[0];
            var spec = CarCatalog.Get(car.specId);
            bool away = CarWhere.Away(S, car);
            var place = CarWhere.PlaceOf(S, car);

            float viewH = Mathf.Clamp((BodyH - MenuKit.ScrollPad) * 0.40f, 150f, 200f);
            float viewW = viewH * 1.6f;
            var view = CarViewPanel(spec, MenuKit.ColLeft(ColL, viewW), y, viewW, viewH,
                                    fallbackKey: CarModelLibrary.Default, owned: car);
            if (view != null)
                // Twelve characters, because the phone's window is 262 units
                // wide and the longer caption ("... TAP TO FLIP") ran out of
                // both sides of it, into the button beside it. The tap still
                // flips the car; a turntable that turns when dragged is the
                // one thing that has to be said.
                MenuKit.Label(body, "DRAG TO TURN", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, viewW), y - viewH - 4f),
                    TextAnchor.MiddleCenter, MenuKit.Dim, viewW, height: 22f);

            // The words start beside the window, or at the margin when this
            // car has no shell to draw.
            float tx = view != null ? ColL + viewW + 18f : ColL;
            float tw = ColR - tx;
            float ty = y;

            MenuKit.Label(body, away ? "YOU LAST DROVE" : "YOU ARE DRIVING", MenuKit.Tiny,
                new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft, MenuKit.Dim,
                tw, height: 22f);
            ty -= 24f;
            MenuKit.Label(body, Clip(car.displayName, Mathf.Max(16, Mathf.FloorToInt(tw / 13f))), 22,
                new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft, MenuKit.Accent,
                tw, height: 28f, bold: true);
            ty -= 32f;

            // WHERE IT IS, and whether the player can have it. The one line on
            // this block that changes what the rest of the game will let them
            // do, so it is bold and it is the colour of its news.
            MenuKit.Label(body, away
                    ? CarWhere.Label(place) + "  ·  UNAVAILABLE  ·  " + CarWhere.ReadyLabel(S, car)
                    : CarWhere.Label(place) + (car.noWheels ? "  ·  NO WHEELS ON IT" : "  ·  READY TO DRIVE"),
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft,
                away || car.noWheels ? MenuKit.Bad : PlaceColor(place), tw, height: 24f, bold: true);
            ty -= 26f;
            if (away)
            {
                var job = CarWhere.AwayJob(S, car);
                MenuKit.Label(body, Clip("AT " + CarWhere.ShopName(place) + " FOR: " + job.label,
                                         Mathf.FloorToInt(tw / 11f)),
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft,
                    MenuKit.Accent, tw, height: 24f);
                ty -= 26f;
            }

            string drv = spec != null ? DrvSide(spec, car) + "  ·  " + CarSpec.ToHp(spec.hp) + " hp  ·  " : "";
            MenuKit.Label(body, drv + car.odoMiles.ToString("N0") + " mi  ·  FUEL " +
                    Mathf.RoundToInt(car.fuel) + "%",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft,
                Color.white, tw, height: 24f);
            ty -= 26f;

            float worst = Mathf.Min(Mathf.Min(car.engine, car.tires), Mathf.Min(car.carHP, car.paint));
            int known = KnownFaults(car);
            MenuKit.Label(body,
                (S.debugMode ? "CONDITION " + Mathf.RoundToInt(worst) + "%"
                             : "CONDITION " + LifeRules.ConditionLabel(worst)) + "  ·  " +
                (known > 0 ? known + " known fault" + (known == 1 ? "" : "s") : "no known faults"),
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft,
                known > 0 || worst <= 30f ? MenuKit.Bad : worst > 60f ? MenuKit.Good : MenuKit.Accent,
                tw, height: 24f);
            ty -= 32f;

            // Not about any one car's page (owner, 2026-11-06): the toolbox, and
            // the truck for the car you are in.
            float dw = Mathf.Min(320f, (tw - 10f) * 0.5f);
            MenuKit.Button(body, "TOOLBOX", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(tx, dw), ty), new Vector2(dw, 46f),
                () => { garageCarId = S.activeCar; tab = "toolbox"; Rebuild(); }, 17);
            int truck = LifeRules.CallOutRefuelCost(car);
            bool canFill = car.fuel < 99.5f && S.money >= truck;
            var truckCar = car;
            MenuKit.Button(body, car.fuel >= 99.5f ? "TANK FULL" : "CALL FUEL TRUCK - " + MenuKit.Money(truck),
                new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx + dw + 10f, dw), ty), new Vector2(dw, 46f),
                canFill ? (UnityEngine.Events.UnityAction)(() =>
                {
                    S.money -= truck;
                    truckCar.fuel = 100f;
                    S.calendarLog.Add(LifeRules.LogDate(S.day) + ": fuel truck call-out - " + MenuKit.Money(truck));
                    LifeSimManager.Save(); Rebuild();
                    Toast("TANK FILLED - " + MenuKit.Money(truck));
                }) : null, 17, canFill ? (Color?)null : MenuKit.BtnBgDisabled);
            ty -= 52f;
            // The parts shelf and the wheel rack, also not about one car (v24).
            if (!HomeMenu.On) StorageDoors(tx, tw, ref ty);   // the house menu: they are INVENTORY

            // Whichever side ran longer decides where the list starts.
            y = Mathf.Min(ty, y - viewH - (view != null ? 30f : 0f)) - 8f;
        }

        /// <summary>
        /// One car, and everything you can do to it.
        ///
        /// The order is the order the HTML game had, and it is not arbitrary:
        /// what the car IS at the top (picture, name, odometer), what state it
        /// is IN next (condition, fuel, faults), and what you can DO about it at
        /// the bottom — because every one of those actions is a decision taken
        /// on the strength of the block above it.
        /// </summary>
        void BuildCarMenu()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            bool driving = car.id == S.activeCar;
            // AWAY: at a shop, being worked on. The page still opens — what is
            // being done to it and when it is back is exactly what somebody
            // opens it to find out — but nothing on it can be driven,
            // inspected or put on stands, because it is not here.
            bool away = CarWhere.Away(S, car);
            var place = CarWhere.PlaceOf(S, car);

            // The car top left, its figures beside it, what can be done under
            // them with no scrolling, and only then the notes (owner, 2026-11-06).
            float y = -10f;
            var spec0 = CarCatalog.Get(car.specId);
            // THE SHOWROOM (owner, 2026-11-15): the car big and turning at the
            // top, LEFT / RIGHT through the garage, the page under it.
            if (HomeMenu.On) heroReserve = PagerFoot + 100f;   // the two rows of actions stay on the first screen, under the stage
            bool hero = Showroom.On && CarMenuHero(car, ref y);
            heroReserve = -1f;
            float viewW = Mathf.Min(300f, ColW * 0.42f), viewH = viewW / 1.6f;
            var view = hero ? null : CarViewPanel(spec0, MenuKit.ColLeft(ColL, viewW), y, viewW, viewH,
                                    CarModelLibrary.Default, car);
            if (view != null)
                MenuKit.Label(body, "DRAG TO TURN", MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, viewW), y - viewH - 2f),
                    TextAnchor.MiddleCenter, MenuKit.Dim, viewW, height: 20f);

            void StatusBlock()
            {
            float tx = view != null ? ColL + viewW + 18f : ColL;
            float tw = ColR - tx;
            float ty = y;
            if (!hero)   // (the stage has the name)
            {
                MenuKit.Label(body, Clip(car.displayName, Mathf.Max(16, Mathf.FloorToInt(tw / 12f))), 20,
                    new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft, MenuKit.Accent,
                    tw, height: 26f, bold: true);
                ty -= 26f;
            }
            MenuKit.Label(body, away
                    ? CarWhere.Label(place) + "  ·  UNAVAILABLE  ·  " + CarWhere.ReadyLabel(S, car)
                    : CarWhere.Label(place) + (driving ? "  ·  YOU ARE DRIVING THIS ONE" : "  ·  PARKED"),
                14, new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft,
                away ? MenuKit.Bad : driving ? MenuKit.Good : PlaceColor(place), tw,
                height: 22f, bold: true);
            ty -= 22f;
            MenuKit.Label(body, car.odoMiles.ToString("N0") + " mi   ·   paid " + MenuKit.Money(car.paidPrice),
                14, new Vector2(0.5f, 1f), new Vector2(tx, ty), TextAnchor.MiddleLeft, MenuKit.Dim, tw, height: 22f);
            // A debug affordance goes at the TOP of its page, every time.
            if (S.debugMode)
            {
                var benchCar = car;
                MenuKit.Button(body, BenchCaption, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColRight(ColR, 200f), ty), new Vector2(200f, 26f),
                    () => OpenBench(benchCar), 14, new Color(0.26f, 0.14f, 0.34f, 1f));
            }
            ty -= 26f;
            if (car.engineBlown)
            {
                MenuKit.Label(body, "ENGINE", 14, new Vector2(0.5f, 1f), new Vector2(tx, ty),
                    TextAnchor.MiddleLeft, MenuKit.Dim, 100f, height: 20f);
                MenuKit.Label(body, "DESTROYED", 14, new Vector2(0.5f, 1f), new Vector2(tx + 100f, ty),
                    TextAnchor.MiddleLeft, MenuKit.Bad, 200f, height: 20f, bold: true);
                ty -= 20f;
            }
            else CompactBar("ENGINE", car.engine, tx, tw, ref ty);
            CompactBar("COOLING", CoolingModel.Health(car), tx, tw, ref ty);
            CompactBar("TIRES", car.tires, tx, tw, ref ty);
            CompactBar("BODY", car.carHP, tx, tw, ref ty);
            CompactBar("PAINT", car.paint, tx, tw, ref ty);
            // R0b: a word, not a percentage - no cooling figure outside inspection.
            CompactBar("COOLANT", car.coolant, tx, tw, ref ty);
            CompactBar("FUEL", car.fuel, tx, tw, ref ty, exact: true);
            y = (hero ? ty : Mathf.Min(ty, y - viewH - 22f)) - 8f;
            }

            void ActionRows()
            {
            float gBtnW = Mathf.Min(300f, (ColW - 20f) / 3f);
            float gMid = ColL + gBtnW + 10f;
            float gRight = gMid + gBtnW + 10f;
            float plateRowY = y;   // PLATES-1220: the plate beside the two rows of actions
            MenuKit.Button(body, away ? "NOT HERE  ·  " + CarWhere.Label(place)
                                 : driving ? "IN THIS CAR" : "GET IN  ·  switch",
                new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, gBtnW), y),
                new Vector2(gBtnW, 44f),
                away
                    ? (UnityEngine.Events.UnityAction)(() =>
                        Toast(CarWhere.BlockedReason(S, car)))
                : driving
                    ? (UnityEngine.Events.UnityAction)(() =>
                        Toast("already driving " + Clip(car.displayName, 30)))
                    : () =>
                    {
                        S.activeCar = car.id;
                        LifeSimManager.Save(); Rebuild();
                        Toast("now driving " + Clip(car.displayName, 30));
                    },
                16, away ? MenuKit.BtnBgDisabled
                  : driving ? new Color(0.42f, 0.34f, 0.10f, 1f)
                            : new Color(0.20f, 0.30f, 0.24f, 1f));
            MenuKit.Button(body, "SPECS", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(gMid, gBtnW), y), new Vector2(gBtnW, 44f),
                () => { tab = "specs"; Rebuild(); }, 16);
            MenuKit.Button(body, "PARTS + TUNING", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(gRight, gBtnW), y), new Vector2(gBtnW, 44f),
                () => { tab = "tune"; Rebuild(); }, 16);
            y -= 52f;
            bool openToday = Inspection.OpenToday(S, car);
            MenuKit.Button(body,
                away ? "CAN'T INSPECT: NOT HERE"
                : openToday ? "CONTINUE INSPECTION" : "INSPECT (1 TIME SLOT)",
                new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, gBtnW), y), new Vector2(gBtnW, 44f),
                away ? (UnityEngine.Events.UnityAction)null : () =>
                {
                    bool wasOpen = Inspection.OpenToday(S, car);
                    Inspection.Enter(S, car);
                    inspectComp = Inspection.Comp.Engine;
                    inspectLine = null;
                    // Opened from the menu, so FINISH goes back to the menu.
                    inspectCarId = car.id;
                    InspectReturnScene = -1;
                    tab = "inspect";
                    LifeSimManager.Save();
                    Rebuild();
                    // Always toasts, even on a resume: Toast is what drains the
                    // pager, and spending the last slot of the day here rolls
                    // the calendar over exactly like going to work does.
                    Toast(wasOpen ? "back under " + Clip(car.displayName, 30)
                                  : "inspecting " + Clip(car.displayName, 30));
                }, 16, away ? MenuKit.BtnBgDisabled : new Color(0.16f, 0.30f, 0.34f, 1f));
            // (spray-fix2) a clean car can be washed too, and is seen washing on the turntable
            bool clean = car.dirt < 0.02f && !TireSpray.CarDrops2;
            bool canWash = !away && !clean && S.money >= LifeRules.WashCost;
            MenuKit.Button(body,
                clean ? "WASH" : "WASH  " + MenuKit.Money(LifeRules.WashCost),
                new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(gMid, gBtnW), y), new Vector2(gBtnW, 44f),
                !canWash ? (UnityEngine.Events.UnityAction)null : () =>
                {
                    string why = LifeRules.WashCar(S, car);
                    if (why == null) LifeSimManager.Save();
                    Rebuild();
                    Toast(why ?? "washed " + Clip(car.displayName, 30));
                }, 16, canWash ? (Color?)null : MenuKit.BtnBgDisabled);
            // Not shown on the last car in the garage: CarMarket refuses that
            // sale, and a button whose only outcome is a refusal is no button.
            if (S.cars.Count > 1)
                MenuKit.Button(body, "SELL / LIST AD", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(gRight, gBtnW), y), new Vector2(gBtnW, 44f),
                    () => { tab = "market"; Rebuild(); }, 16);
            PlateDoor(car, gRight + gBtnW + 10f, plateRowY, ref y);
            y -= 56f;
            }
            // THE HOUSE MENU (round COMPUTER 3): what you can DO with the car is on the first screen, under
            // the stage; how it IS (the bars, the notes) follows on the next. LAB OFF: the old order.
            if (HomeMenu.On && hero) { ActionRows(); StatusBlock(); } else { StatusBlock(); ActionRows(); }

            // The notes, under the buttons, where a long list may scroll. What to
            // do about a dead engine comes before how it died.
            EngineJobBlock(car, ref y, away);
            if (car.engineBlown)
            {
                MenuKit.Label(body, "It let go out on the road. Nothing else on this car " +
                    "matters until there is an engine in it.", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, ColW, height: 22f);
                y -= 24f;
                // WHY, for a player who is not a car guy: the chain the engine
                // recorded on the way to letting go (EngineTemp.Story).
                if (!string.IsNullOrEmpty(car.engineStory))
                    foreach (var line in car.engineStory.Split('\n'))
                    {
                        MenuKit.Label(body, line, MenuKit.Tiny, new Vector2(0.5f, 1f),
                            new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, ColW, height: 22f);
                        y -= 22f;
                    }
                y -= 6f;
            }
            CoolingLine(car, ref y);
            var fuel = FuelProfile.For(car);
            MenuKit.Label(body,
                fuel.tankGal.ToString("0.0") + " gal   ·   " + Mathf.RoundToInt(fuel.mpg) +
                " mpg   ·   about " +
                Mathf.RoundToInt(fuel.RangeKm(FuelModel.RacePaceLoad) * car.fuel / 100f) +
                " km left, driven hard",
                14, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, ColW);
            y -= 30f;

            // Work in progress, and WHERE. A job at a shop keeps the car — RG2's
            // rule, and since 2026-09-18 this game's too (see CarWhere) — so
            // each line says whose premises it is on and the block it is
            // promised for, which is the same block the calendar has written
            // it into. A job in your own garage keeps nothing: the car is on
            // your drive with a part waiting to go on it.
            foreach (var p in S.pendingParts)
            {
                if (p == null || p.carId != car.id) continue;
                string whose = p.venue > CarWhere.VenueDiy
                    ? "AT " + CarWhere.ShopNameOf(p.venue) : "IN YOUR GARAGE";
                MenuKit.Label(body, Clip(whose + ": " + p.label, 52) + " — ready " +
                    CarWhere.WhenLabel(S, p.readyDay, p.readySlot).ToLowerInvariant(), 15,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, p.venue > CarWhere.VenueDiy ? MenuKit.Accent : MenuKit.Good,
                    ColW, height: 24f);
                y -= 26f;
            }

            SpareSummaryLine(car, ref y);

            if (KnownFaults(car) > 0)
            {
                MenuKit.Label(body, "FAULTS", 15, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Bad, 300f, bold: true);
                y -= 30f;
                // v32 (house menu on): MECH and DLR repairs are paid at those
                // counters; the car's page says so once, with the way there.
                if (HomeMenu.On && CarWhere.HerePlace(S) == null)
                {
                    MenuKit.Para(body, "MECH and DLR repairs are ordered and paid at " + CarWhere.MechanicName + "'s or " +
                        CarWhere.DealerName + "'s counter, with the car there: DRIVE IT THERE or CALL THE TOW TRUCK (the MECHANIC page).",
                        MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), out float cnH, TextAnchor.UpperLeft, MenuKit.Accent, ColW);
                    y -= cnH + 8f;
                }
                // Hidden faults are on this car and are already slowing it down;
                // listing them here would hand the player the answer INSPECT
                // exists to make them work for.
                foreach (var f in FaultView.KnownList(car)) DrawFaultRow(car, f, ref y);
            }
            else
            {
                // Not "no faults" — nothing on this car is ever diagnosed by
                // driving it, so an empty list means nobody has looked, which
                // is a different claim and the one the screen can honestly make.
                MenuKit.Label(body, "Nothing found. Only an inspection says more.", 15,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Dim, 700f);
                y -= 30f;
            }

            y -= 6f;
        }

        /// <summary>A condition bar small enough to sit beside the car.</summary>
        void CompactBar(string label, float value, float x, float w, ref float y, bool exact = false)
        {
            const float NameW = 98f, ReadW = 86f;
            float trackW = Mathf.Min(300f, w - NameW - ReadW - 8f);
            MenuKit.Label(body, label, 14, new Vector2(0.5f, 1f), new Vector2(x, y),
                TextAnchor.MiddleLeft, MenuKit.Dim, NameW, height: 20f);
            var track = MenuKit.Rect(body, "bar", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(x + NameW, y - 4f), new Vector2(trackW, 12f), new Color(0f, 0f, 0f, 0.5f));
            Color c = value > 60f ? MenuKit.Good : value > 30f ? MenuKit.Accent : MenuKit.Bad;
            bool figures = exact || S.debugMode;
            if (figures)
                MenuKit.Rect(track, "fill", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(1f, 0f), new Vector2((trackW - 2f) * Mathf.Clamp01(value / 100f), 10f), c);
            else
            {
                const int Segments = 5;
                const float Gap = 3f;
                float seg = (trackW - 2f - Gap * (Segments - 1)) / Segments;
                int lit = LifeRules.ConditionBand(value) + 1;
                for (int i = 0; i < lit; i++)
                    MenuKit.Rect(track, "seg", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                        new Vector2(1f + i * (seg + Gap), 0f), new Vector2(seg, 10f), c);
            }
            MenuKit.Label(body, figures ? Mathf.RoundToInt(value) + "%" : LifeRules.ConditionLabel(value), 14,
                new Vector2(0.5f, 1f), new Vector2(x + NameW + trackW + 8f, y), TextAnchor.MiddleLeft, c, ReadW, height: 20f);
            y -= 20f;
        }

        /// <summary>
        /// SPECS: what this car is on paper, and how it compares.
        ///
        /// Everything here is already in the catalog and most of it was already
        /// being printed — in the classifieds, on the tuning page, in the
        /// inspection's X-ray. What it did not have was a page of its own for a
        /// car you already OWN, which is the one place the question "is this the
        /// car for that race" gets asked. The built figures sit beside the
        /// factory ones for the same reason the tuning page leads with them: on
        /// a modified car the factory number is history, not a spec.
        /// </summary>
        void BuildSpecs()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car.specId);

            float y = -20f;
            MenuKit.Label(body, "SPECS — " + Clip(car.displayName, 34), 22,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, 820f, bold: true);
            y -= 36f;

            if (spec == null)
            {
                MenuKit.Label(body, "This car has no catalog entry, so there is nothing " +
                    "on paper to show.", 16, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Dim, 820f);
                y -= 44f;
                MenuKit.Button(body, "< BACK", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, 280f), y), new Vector2(280f, 44f),
                    () => { tab = "carmenu"; Rebuild(); }, 16);
                return;
            }

            int effHp = Upgrades.EffectiveHp(car, spec);
            int effKg = Upgrades.EffectiveKg(car, spec);

            MenuKit.Label(body, "PERFORMANCE", 15, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, 300f, bold: true);
            y -= 28f;
            // Stock, and as built: the build adds a percentage of the stock
            // GT4 figure (CarTune.TopSpeedMult), which is what the car does.
            int topStock = Mathf.RoundToInt(SpeedUnits.FromKmh(spec.topSpeedMps * 3.6f));
            int topBuilt = Mathf.RoundToInt(SpeedUnits.FromKmh(
                Upgrades.EffectiveTopSpeedMps(car, spec) * 3.6f));
            SpecRow("TOP SPEED", (topBuilt == topStock ? topStock + " "
                                                      : topStock + " → " + topBuilt + " ") +
                    SpeedUnits.Label, ref y, topBuilt != topStock);
            SpecRow("POWER", effHp == spec.hp ? CarSpec.ToHp(spec.hp) + " hp"
                                              : CarSpec.ToHp(spec.hp) + " → " + CarSpec.ToHp(effHp) + " hp", ref y,
                    effHp != spec.hp);
            int effTqNm = Upgrades.EffectiveTorqueNm(car, spec);
            SpecRow("TORQUE", effTqNm == spec.peakTorqueNm ? Upgrades.TorqueText(spec.peakTorqueNm)
                                              : Upgrades.TorqueIn(spec.peakTorqueNm) + " → " +
                                                Upgrades.TorqueText(effTqNm), ref y,
                    effTqNm != spec.peakTorqueNm);
            SpecRow("MASS", effKg == spec.kg ? spec.kg + " kg"
                                             : spec.kg + " → " + effKg + " kg", ref y,
                    effKg != spec.kg);
            SpecRow("POWER TO WEIGHT", effKg > 0
                    ? (CarSpec.ToHp(effHp) / (float)effKg * 1000f).ToString("0") + " hp/tonne" : "—", ref y);

            y -= 12f;
            MenuKit.Label(body, "DETAILS", 15, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, 300f, bold: true);
            y -= 28f;
            SpecRow("DRIVETRAIN", spec.drv, ref y);
            // Which side the wheel is on (owner, 2026-10-16). A debug pick
            // that moved it is said so, in the "changed" colour; a car sold
            // both ways says that, because the other side is not a mistake.
            bool sidePicked = DebugCarOps.IsRHD(S, car) != DriveSide.IsRHD(spec.id);
            SpecRow("DRIVE SIDE", DebugCarOps.SideLabel(S, car) +
                    (sidePicked ? "  ·  debug pick" : DriveSide.Either(spec.id) ? "  ·  sold both ways" : ""),
                    ref y, sidePicked);
            bool kit = car != null && car.turbo && spec.CanFitTurboKit;
            string boost = spec.IsTurbo ? "turbocharged"
                         : spec.IsSupercharged ? "supercharged"
                         : kit ? "turbocharged (turbo kit)"
                         : car != null && car.supercharged ? "supercharged (Roots blower)"
                         : "naturally aspirated";
            SpecRow("ENGINE", (spec.dispCc > 0 ? spec.dispCc + "cc  " : "") +
                    (string.IsNullOrEmpty(spec.eType) ? "" : spec.eType), ref y);
            SpecRow("ASPIRATION", boost, ref y);
            SpecRow("REDLINE", spec.redline.ToString("N0") + " rpm", ref y);
            SpecRow("GEARS", spec.gears.ToString(), ref y);
            SpecRow("YEAR", spec.modelYear.ToString(), ref y);
            SpecRow("BUILD CEILING", spec.IsBuiltToTune ? Upgrades.AlreadyBuilt(spec).ToLowerInvariant()
                : !spec.CanFitTurboKit ? CarSpec.ToHp(spec.builtHp) + " hp at stage 4"
                : CarSpec.ToHp(spec.CeilingHp(false)) + " hp NA  ·  " + CarSpec.ToHp(spec.CeilingHp(true)) + " hp turbo", ref y);

            y -= 14f;
            float sBtnW = Mathf.Min(300f, (ColW - 12f) / 2f);
            // The X-ray is the same diagram the inspection draws, and it belongs
            // beside the paper figures: this page is what the car IS, and the
            // layout of its drivetrain is as much a spec as its power.
            MenuKit.Button(body, "X-RAY VIEW", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, sBtnW), y), new Vector2(sBtnW, 44f),
                () =>
                {
                    inspectCarId = car.id;
                    InspectReturnScene = -1;
                    tab = "inspect";
                    Rebuild();
                }, 16);
            MenuKit.Button(body, "< BACK", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL + sBtnW + 12f, sBtnW), y),
                new Vector2(sBtnW, 44f), () => { tab = "carmenu"; Rebuild(); }, 16);
            y -= 54f;
        }

        /// <summary>One label-and-value line on the specs page. Right-aligned
        /// values so a column of figures reads as a column.</summary>
        /// <summary>"FR · RHD": the layout and the side the wheel is on, the
        /// compact pair every one-line car row carries. An owned car's side
        /// includes a debug career's bench pick (DebugCarOps.SideLabel).</summary>
        string DrvSide(CarSpec spec, OwnedCar car) =>
            spec.drv + " · " + (car != null ? DebugCarOps.SideLabel(S, car) : DriveSide.Label(spec.id));

        void SpecRow(string label, string value, ref float y, bool changed = false)
        {
            float w = Mathf.Min(700f, ColW);
            MenuKit.Label(body, label, 15, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Dim, w * 0.55f);
            MenuKit.Label(body, value, 16, new Vector2(0.5f, 1f),
                new Vector2(ColL + w, y), TextAnchor.MiddleRight,
                changed ? MenuKit.Good : Color.white, w * 0.55f);
            y -= 28f;
        }

        // =================== inspection ===================
        /// <summary>
        /// Which car the inspection screens are about. Not necessarily the
        /// active one: the walk-in garage lets the player inspect the car they
        /// are STANDING at, and "take the keys to it first" would be a strange
        /// thing to demand of somebody who only wants to look underneath it.
        /// Empty falls back to the active car, which is every menu-side entry.
        /// </summary>
        string inspectCarId = "";
        /// <summary>Set by the garage world on its way out, read once. Same
        /// hand-off contract as <see cref="PendingTab"/>.</summary>
        public static string PendingInspectCar;
        /// <summary>
        /// Build index FINISH INSPECTION should return to, or -1 to stay in
        /// the menu.
        ///
        /// Was a bool meaning "the garage". There are two rooms a player can
        /// be standing in when they get under a car now — their own bay and a
        /// stranger's driveway — and a second bool would have been a second
        /// chance for the two to disagree about which one they were in.
        /// </summary>
        public static int InspectReturnScene = -1;

        /// <summary>
        /// The car the inspection screens are about.
        ///
        /// Looks in the VIEWINGS as well as the garage, and the order matters:
        /// FindCar only walks the cars the player owns, so a phantom fell
        /// through to "?? S.ActiveCar" and the screen quietly inspected the
        /// player's own car while printing a stranger's name over it.
        /// </summary>
        OwnedCar InspectTarget
        {
            get
            {
                if (string.IsNullOrEmpty(inspectCarId)) return S.ActiveCar;
                var c = S.FindCar(inspectCarId);
                if (c != null) return c;
                foreach (var v in S.viewings)
                    if (v.car != null && v.car.id == inspectCarId) return v.car;
                return S.ActiveCar;
            }
        }

        /// <summary>True when the inspection is running on a car the player
        /// does not own — which changes where FINISHING puts them.</summary>
        bool InspectingAVisit =>
            !string.IsNullOrEmpty(inspectCarId) && S.FindCar(inspectCarId) == null;

        Inspection.Comp inspectComp = Inspection.Comp.Engine;
        /// <summary>Prose from the last sub-check, printed under the diagram.
        /// Held on the screen rather than in a toast because the player is
        /// meant to read it and then decide where to look next.</summary>
        string inspectLine;
        readonly System.Collections.Generic.List<string> inspectFound =
            new System.Collections.Generic.List<string>();

        /// <summary>
        /// The X-ray plan view of the car being inspected. The geometry is
        /// <see cref="CarXray"/>, ported from the HTML game — this car's
        /// drivetrain layout, its engine's real cylinder count and arrangement,
        /// and the wheelbase and track of the shell it is actually wearing. The
        /// first version here was a generic front-engined box diagram, which is
        /// a lie about every mid-engined car in a 317-car catalog.
        /// </summary>
        void DrawChassis(RectTransform panel, float panelW, float panelH,
                         Inspection.Comp? highlight, OwnedCar car)
        {
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            var shell = spec != null ? CarModelLibrary.LoadFor(spec)
                                     : CarModelLibrary.Load(CarModelLibrary.Default);
            // THE CAR ITSELF under the x-ray (owner, 2026-11-06): from above and
            // half see-through, or side-on for the wheels and brakes.
            bool side = highlight == Inspection.Comp.Wheels;
            bool overCar = false;
            if (car != null && shell != null)
            {
                Viewer.SetPose(side ? CarViewer.ViewPose.Side : CarViewer.ViewPose.Plan, panelW / panelH,
                               panelH / CarXray.PlanScale(panelW, panelH, spec, shell));
                Viewer.ShowOwned(car, spec);
                if (Viewer.Shown != null)
                {
                    var raw = Viewer.AttachTo(panel);
                    if (side) { Viewer.SetWheelsOff(inspectWheelsOff || car.noWheels); return; }
                    raw.color = new Color(1f, 1f, 1f, 0.55f);
                    overCar = true;
                }
            }
            CarXray.Draw(panel, panelW, panelH, spec, shell, highlight,
                         car == null ? (System.Func<Inspection.Comp, bool>)null
                                     : c => Inspection.ComponentDone(S, car, c), overCar);
        }

        /// <summary>The whole car, with the eight places worth looking.</summary>
        void BuildInspect()
        {
            var car = InspectTarget;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            float y = -16f;

            MenuKit.Label(body, "INSPECT — " + Clip(car.displayName, 34), 22,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, ColW, height: 28f, bold: true);
            y -= 34f;

            // What the diagram is showing. The layout code is the single most
            // useful thing on this screen for reading the picture — the block
            // sits behind the cabin on an MR and across the axle on an FF, and
            // a player who does not know which they are looking at will read
            // either as the diagram being wrong.
            var carSpec = CarCatalog.Get(car.specId);
            string layout = carSpec != null && !string.IsNullOrEmpty(carSpec.drv)
                ? carSpec.drv.ToUpperInvariant() : "FR";
            string eng = carSpec != null && !string.IsNullOrEmpty(carSpec.eType) ? carSpec.eType : "";
            MenuKit.Label(body, layout + "   ·   " + DebugCarOps.SideLabel(S, car) + (eng.Length > 0 ? "   ·   " + eng : ""),
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, Color.white, ColW, height: 22f);
            y -= 24f;

            var tools = Toolbox.AccessFor(S, car);
            MenuKit.Label(body,
                "TOOLS: JACK" + (tools.lift ? " · LIFT" : "") + (tools.impact ? " · IMPACT" : "") +
                (tools.scope ? " · SCOPE" : "") + (tools.lamp ? " · LAMP" : "") +
                "   ·   SKILL " + Mathf.RoundToInt(S.mechSkill),
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 22f);
            y -= 26f;

            BuildRaiseRow(car, ref y);

            // Say what a clean result MEANS. Most checks find nothing, and
            // without this line a thorough inspection of a sound car reads as a
            // screen that does not work rather than as good news.
            void Intro()
            {
                MenuKit.Para(body,
                    "A used car carries problems nobody told you about. Better tools and a "
                    + "steadier hand find more of them; a clean check is worth having.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), out float introH,
                    TextAnchor.UpperLeft, MenuKit.Dim, ColW);
                y -= introH + 8f;
            }
            // THE HOUSE MENU, round COMPUTER 3 (the owner's rule: no option below the fold): on
            // a short wide page (a phone, his 2000x1077 window) the car and the eight places to
            // look did not fit one screen, and the first screen was the heading alone. There the
            // places stand BESIDE the car, and the line of words goes under them. Elsewhere: as it was.
            bool inspBeside = HomeMenu.On && MenuKit.DesignHeight < 700f && ColW >= 940f;
            if (!inspBeside) Intro();

            // Sized near the plan-view aspect of a real car (about 2.4:1) so the
            // diagram fills the panel instead of sitting in two black bars.
            float diagW = Mathf.Min(ColW, 460f), diagH = diagW / 2.4f;
            var panel = MenuKit.Rect(body, "Chassis", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(inspBeside ? ColL + diagW * 0.5f : 0f, y), new Vector2(diagW, diagH),
                new Color(0f, 0f, 0f, 0.55f));
            DrawChassis(panel, diagW, diagH, null, car);
            float inspBlockTop = y;
            if (!inspBeside) y -= diagH + 12f;

            float inspLeft = inspBeside ? ColL + diagW + 16f : ColL;
            float inspPitch = inspBeside ? 44f : 50f, inspBtnH = inspBeside ? 40f : 42f;
            MenuKit.Label(body, "WHERE DO YOU WANT TO LOOK?", MenuKit.Tiny,
                new Vector2(0.5f, 1f), new Vector2(inspLeft, y), TextAnchor.MiddleLeft,
                Color.white, inspBeside ? ColW - diagW - 16f : ColW, height: 22f);
            y -= 28f;

            float w = Mathf.Min(300f, ((inspBeside ? ColW - diagW - 16f : ColW) - 12f) / 2f);
            for (int i = 0; i < Inspection.Order.Length; i++)
            {
                var c = Inspection.Order[i];
                var captured = c;
                bool done = Inspection.ComponentDone(S, car, c);
                float x = (i % 2 == 0) ? inspLeft : inspLeft + w + 12f;
                MenuKit.Button(body, (done ? "* " : "") + Inspection.Name(c),
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, w), y),
                    new Vector2(w, inspBtnH),
                    () =>
                    {
                        inspectComp = captured;
                        inspectLine = Inspection.FloorCheck(S, car);
                        tab = "inspectfocus";
                        LifeSimManager.Save();
                        Rebuild();
                    }, 15, done ? new Color(0.14f, 0.24f, 0.16f, 1f) : (Color?)null);
                if (i % 2 == 1) y -= inspPitch;
            }
            if (Inspection.Order.Length % 2 == 1) y -= inspPitch;
            if (inspBeside)
            {
                y = Mathf.Min(y, inspBlockTop - diagH - 12f);
                Intro();
            }
            y -= 8f;

            BuildInspectFindings(ref y);

            MenuKit.Button(body, "FINISH INSPECTION", new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(Mathf.Min(ColW, 460f), 48f),
                () =>
                {
                    string msg = inspectFound.Count == 0
                        ? "inspection done — nothing new found"
                        : "INSPECTION: " + string.Join(", ", inspectFound.ToArray());
                    inspectFound.Clear();
                    inspectLine = null;
                    // Back to THIS car's page, not to whichever one the garage
                    // list last opened: an inspection started from the walk-in
                    // bays is about the car the player was standing at, and it
                    // is the only entry point that does not come through that
                    // list in the first place.
                    // A car you do not own has no garage page to back out to.
                    if (InspectingAVisit) tab = "viewing";
                    else { garageCarId = inspectCarId; tab = "carmenu"; }
                    LifeSimManager.Save();
                    // Walked in here from a room? Then FINISHING is putting
                    // your tools down and standing up, not leaving the
                    // building — go back to where the player was stood.
                    if (InspectReturnScene >= 0 &&
                        InspectReturnScene < SceneManager.sceneCountInBuildSettings)
                    {
                        int back = InspectReturnScene;
                        InspectReturnScene = -1;
                        // Home is a street you arrive on, with a car to put
                        // in its garage - not a scene index to load bare.
                        if (back == TrackCatalog.NeighborhoodSceneIndex || back == TrackCatalog.GarageSceneIndex)
                            PSXRacing.OnFoot.HomeWalk.Enter();
                        else
                            SceneGate.Load(back);
                        return;
                    }
                    InspectReturnScene = -1;
                    Rebuild();
                    Toast(msg);
                }, 17, new Color(0.16f, 0.30f, 0.34f, 1f));
            y -= 58f;
        }

        /// <summary>
        /// Where the car is standing, and the one control that changes it.
        ///
        /// On BOTH inspection screens, because the map is where a player
        /// decides how thorough to be and the component screen is where they
        /// find out they cannot reach something. A control that only existed on
        /// the first would mean backing out of a greyed-out check to press it.
        ///
        /// One button, not a menu of heights: there is no reason to choose jack
        /// stands over a lift you have already bought, so the button raises to
        /// whatever the player owns and the label says which that is.
        /// </summary>
        void BuildRaiseRow(OwnedCar car, ref float y)
        {
            var now = Toolbox.RaiseOf(S, car);
            bool up = now != Toolbox.Raise.Ground;
            var best = Toolbox.BestRaise(S);

            float bw = Mathf.Min(200f, ColW * 0.46f);

            // SOMEBODY ELSE'S DRIVEWAY: raising the car is a REQUEST, and the
            // seller can turn it down. Once, for the visit — and a no locks
            // the underside checks out and banks leverage for the haggle,
            // which is the trade the whole refusal mechanic exists to offer.
            // The dealership never refuses (it is their hoist), and a car the
            // player owns never asks.
            Viewing visit = null;
            foreach (var vv in S.viewings)
                if (vv.car != null && vv.car.id == car.id) { visit = vv; break; }
            bool paper = visit != null && visit.source != "lot";

            if (paper && !up && visit.standsRefused)
            {
                MenuKit.Label(body, "THE CAR STAYS ON ITS WHEELS — SELLER SAYS SO",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Bad, ColW, height: 36f, bold: true);
                y -= 26f;
                MenuKit.Label(body,
                    "No stands, no underside. That is leverage in the haggle.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 22f);
                y -= 26f;
                return;
            }

            MenuKit.Label(body, "THE CAR IS " + Toolbox.RaiseName(now), MenuKit.Tiny,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                up ? MenuKit.Good : MenuKit.Dim, ColW - bw - 12f, height: 36f, bold: true);

            bool mustAsk = paper && !up && !visit.standsAsked;
            MenuKit.Button(body,
                up && car.noWheels ? "FIT WHEELS FIRST"
                : up ? "SET IT DOWN"
                   : mustAsk ? "ASK FOR STANDS"
                   : best == Toolbox.Raise.Lift ? "PUT IT ON THE LIFT" : "PUT IT ON STANDS",
                new Vector2(0.5f, 1f), new Vector2(MenuKit.ColRight(ColR, bw), y),
                new Vector2(bw, 36f),
                () =>
                {
                    // It has nothing to come down on.
                    if (up && car.noWheels) { Toast("no wheels on it - fit a set from STORED WHEELS"); return; }
                    if (!up && paper && !Viewings.AskStands(S, visit))
                    {
                        LifeSimManager.Save();
                        Rebuild();
                        Toast("\"it stays on its wheels.\" — that refusal is leverage now");
                        return;
                    }
                    var to = Toolbox.ToggleRaise(S, car);
                    // The caption changes and the wheels button comes and goes above it,
                    // so its old name and place would drop the cursor on a check.
                    focusAfterRebuild = to != Toolbox.Raise.Ground ? "SET IT DOWN"
                        : best == Toolbox.Raise.Lift ? "PUT IT ON THE LIFT" : "PUT IT ON STANDS";
                    LifeSimManager.Save();
                    Rebuild();
                    Toast(to == Toolbox.Raise.Ground ? "wheels back on the floor"
                                                     : "car is up " + Toolbox.RaiseName(to).ToLowerInvariant());
                }, 14, up ? (Color?)null : new Color(0.16f, 0.30f, 0.34f, 1f));
            y -= 44f;
        }

        /// <summary>Everything this session has turned up, kept on screen so the
        /// player can see the inspection paying for itself as they go.</summary>
        void BuildInspectFindings(ref float y)
        {
            if (inspectFound.Count == 0) return;
            MenuKit.Label(body, "FOUND SO FAR", MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Bad, ColW,
                height: 22f, bold: true);
            y -= 26f;
            foreach (var f in inspectFound)
            {
                MenuKit.Label(body, "! " + f, MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Bad, ColW, height: 22f);
                y -= 24f;
            }
            y -= 8f;
        }

        /// <summary>One component, zoomed: what you can reach, and what you find
        /// when you reach it.</summary>
        bool inspectWheelsOff;

        /// <summary>Wheels off, onto the rack, and any set from the rack on.</summary>
        void WheelsOffBlock(OwnedCar car, bool can, ref float y)
        {
            float w = Mathf.Min(ColW, 460f);
            if (!can)
            {
                bool atShop = CarWhere.Away(S, car);
                MenuKit.Button(body, atShop ? "AT THE SHOP UNTIL IT IS BACK"
                                   : car.noWheels ? "TO FIT A SET: STANDS OR THE LIFT" : "WHEELS OFF: WRENCH + STANDS, OR LIFT",
                    new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(w, 42f),
                    () => Toast(atShop ? CarWhere.BlockedReason(S, car)
                              : car.noWheels ? "put it back up first, the button is just below"
                                             : "buy the wrench in the toolbox, then put it on stands"), 15, MenuKit.BtnBgDisabled);
                y -= 50f;
                return;
            }
            var own = S.FindCar(car.id) != null;
            var spec = CarCatalog.Get(car.specId);
            if (!car.noWheels)
            {
                MenuKit.Button(body, inspectWheelsOff ? "PUT THE WHEELS BACK ON" : "TAKE THE WHEELS OFF",
                    new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(w, 42f),
                    () => { inspectWheelsOff = !inspectWheelsOff; Rebuild(); }, 16);
                y -= 50f;
            }
            // No spec is fine: the seeded starter has none, a save can outlive a
            // catalog row, and WheelSets reads either as the default shell.
            if (!own || !(inspectWheelsOff || car.noWheels)) return;
            if (!car.noWheels)
            {
                MenuKit.Button(body, "PUT THESE WHEELS IN STORAGE",
                    new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(w, 42f),
                    () => { WheelSets.Store(S, car, spec); LifeSimManager.Save(); Rebuild(); }, 16);
                y -= 50f;
            }
            MenuKit.Button(body, "STORED WHEELS (" + S.wheelRack.Count + ")",
                new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(w, 42f),
                () => { wheelTargetId = car.id; wheelsFromInspect = true; tab = "wheels"; Rebuild(); }, 16);
            y -= 50f;
        }

        string wheelTargetId;
        bool wheelsFromInspect;

        /// <summary>
        /// The owner's tab: every set in storage, one place, and the car they
        /// would go on, side-on, so a fit is seen as it happens.
        /// </summary>
        void BuildStoredWheels()
        {
            float y = -14f;
            // Came from an inspection: back to that car, not to MAIN.
            if (wheelsFromInspect)
                MenuKit.Button(body, "<  BACK TO THE INSPECTION", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColRight(ColR, 300f), y - 1f), new Vector2(300f, 38f),
                    () => { tab = "inspectfocus"; Rebuild(); }, 15);
            MenuKit.Label(body, "STORED WHEELS", MenuKit.Head, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, ColW, height: 40f, bold: true);
            y -= 46f;
            var car = S.FindCar(wheelTargetId) ?? S.ActiveCar;
            if (car == null && S.cars.Count > 0) car = S.cars[0];
            if (car == null)
            {
                MenuKit.Label(body, "No cars to fit them to.", 16, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 24f);
                return;
            }
            wheelTargetId = car.id;
            var spec = CarCatalog.Get(car.specId);

            // Which car, stepped through what the player owns.
            float navW = 60f;
            MenuKit.Button(body, "<", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, navW), y),
                new Vector2(navW, 36f), () => StepWheelTarget(-1), 16);
            MenuKit.Button(body, ">", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColRight(ColR, navW), y),
                new Vector2(navW, 36f), () => StepWheelTarget(1), 16);
            MenuKit.Label(body, Clip(car.displayName, Mathf.FloorToInt((ColW - 2f * navW) / 12f)), 18,
                new Vector2(0.5f, 1f), new Vector2(0f, y), TextAnchor.MiddleCenter, Color.white,
                ColW - 2f * navW - 20f, height: 36f, bold: true);
            y -= 44f;

            float vw = Mathf.Min(ColW, 460f), vh = vw / 2.6f;
            var panel = MenuKit.Rect(body, "WheelCar", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(vw, vh), new Color(0f, 0f, 0f, 0.55f));
            Viewer.SetPose(CarViewer.ViewPose.Side, vw / vh);
            Viewer.ShowOwned(car, spec);
            if (Viewer.Shown != null) Viewer.AttachTo(panel);
            y -= vh + 8f;

            bool can = WheelSets.CanFit(S, car);
            string state = car.noWheels ? "ON STANDS WITH NO WHEELS" : "WEARING " + Clip(WheelSets.Label(WheelSets.Current(car, spec)), 30);
            MenuKit.Label(body, state, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, car.noWheels ? MenuKit.Bad : MenuKit.Dim, ColW, height: 22f);
            y -= 24f;
            if (CarWhere.Away(S, car))
            {
                MenuKit.Label(body, "It is at the shop. Sets go on when it is back.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Accent, ColW, height: 22f);
                y -= 26f;
            }
            else if (!can)
            {
                MenuKit.Label(body, car.noWheels ? "To fit a set: raise it under INSPECT."
                                                 : "To fit a set: an impact wrench and stands, or a lift. Raise it under INSPECT.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Accent, ColW, height: 22f);
                y -= 26f;
            }
            if (S.wheelRack.Count == 0)
            {
                MenuKit.Label(body, "Nothing in storage. Take a set off a car under INSPECT > WHEELS & BRAKES.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, ColW, height: 22f);
                y -= 26f;
            }
            float bw = Mathf.Min(ColW, 460f);
            foreach (var key in new System.Collections.Generic.List<string>(S.wheelRack))
            {
                var k = key;
                MenuKit.Button(body, "FIT " + Clip(WheelSets.Label(k), 32),
                    new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(bw, 40f),
                    can ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        WheelSets.Fit(S, car, spec, k);
                        // BACK TO THE INSPECTION keeps a wheels-off view, but not past a new set.
                        if (car == InspectTarget) inspectWheelsOff = false;
                        LifeSimManager.Save();
                        Rebuild();
                        Toast("fitted " + Clip(WheelSets.Label(k), 30));
                    }) : () => Toast(CarWhere.Away(S, car) ? "it is at the shop. sets go on when it is back"
                              : car.noWheels ? "raise it first, under INSPECT"
                                                  : "needs an impact wrench and stands, or a lift"),
                    15, can ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 46f;
            }
        }

        void StepWheelTarget(int step)
        {
            int i = S.cars.FindIndex(c => c.id == wheelTargetId);
            wheelTargetId = S.cars[((i < 0 ? 0 : i) + step + S.cars.Count) % S.cars.Count].id;
            Rebuild();
        }

        void BuildInspectFocus()
        {
            var car = InspectTarget;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            float y = -16f;

            int idx = System.Array.IndexOf(Inspection.Order, inspectComp);
            MenuKit.Label(body, Inspection.Name(inspectComp) + "   " + (idx + 1) + "/8",
                22, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, ColW, height: 28f, bold: true);

            // Step through the components without going back to the map — the
            // spec's own switcher, and the difference between an inspection and
            // eight separate errands.
            float navW = 70f;
            MenuKit.Button(body, "<", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColRight(ColR - navW - 10f, navW), y), new Vector2(navW, 32f),
                () => StepComponent(-1), 16);
            MenuKit.Button(body, ">", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColRight(ColR, navW), y), new Vector2(navW, 32f),
                () => StepComponent(1), 16);
            y -= 38f;

            float diagW = Mathf.Min(ColW, 460f), diagH = diagW / 2.6f;
            var panel = MenuKit.Rect(body, "Chassis", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(diagW, diagH),
                new Color(0f, 0f, 0f, 0.55f));
            bool canWheelsOff = Inspection.WheelsComeOff(Toolbox.AccessFor(S, car));
            if (!canWheelsOff) inspectWheelsOff = false;
            DrawChassis(panel, diagW, diagH, inspectComp, car);
            y -= diagH + 10f;

            // The wheels come off to show the brakes behind them.
            // Only by the same rule the checks use: an impact wrench, the car raised.
            if (inspectComp == Inspection.Comp.Wheels)
                WheelsOffBlock(car, WheelSets.CanFit(S, car), ref y);

            MenuKit.Para(body, Inspection.AccessLine(S, car, inspectComp), MenuKit.Tiny,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), out float accessH, TextAnchor.UpperLeft,
                MenuKit.Dim, ColW);
            y -= accessH + 6f;

            BuildRaiseRow(car, ref y);

            if (!string.IsNullOrEmpty(inspectLine))
            {
                MenuKit.Label(body, inspectLine, MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, Color.white, ColW, height: 22f);
                y -= 30f;
            }

            var tools = Toolbox.AccessFor(S, car);
            float w = Mathf.Min(300f, (ColW - 12f) / 2f);
            var subs = Inspection.SubsOf(inspectComp);
            for (int i = 0; i < subs.Length; i++)
            {
                var sub = subs[i];
                bool reachable = Inspection.Reachable(sub, tools);
                bool done = Inspection.AlreadyChecked(car, inspectComp, sub);
                float x = (i % 2 == 0) ? ColL : ColL + w + 12f;
                var captured = sub;
                MenuKit.Button(body, (done ? "* " : "") + sub.label,
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, w), y),
                    new Vector2(w, 40f),
                    done || !reachable
                        ? (UnityEngine.Events.UnityAction)(() =>
                            Toast(reachable ? "already looked at that today"
                                            : Inspection.RefusalFor(captured, tools)))
                        : () =>
                        {
                            var res = Inspection.Check(S, car, inspectComp, captured);
                            inspectLine = res.line;
                            foreach (var f in res.revealed)
                                if (!inspectFound.Contains(f)) inspectFound.Add(f);
                            LifeSimManager.Save();
                            Rebuild();
                        },
                    14, done ? new Color(0.14f, 0.24f, 0.16f, 1f)
                             : !reachable ? MenuKit.BtnBgDisabled : (Color?)null);
                if (i % 2 == 1) y -= 48f;
            }
            if (subs.Length % 2 == 1) y -= 48f;
            y -= 10f;

            BuildInspectFindings(ref y);

            MenuKit.Button(body, "< BACK TO CAR", new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(Mathf.Min(ColW, 460f), 44f),
                () => { tab = "inspect"; Rebuild(); }, 16);
            y -= 54f;
        }

        void StepComponent(int step)
        {
            int i = System.Array.IndexOf(Inspection.Order, inspectComp);
            if (i < 0) i = 0;
            inspectComp = Inspection.Order[
                (i + step + Inspection.Order.Length) % Inspection.Order.Length];
            inspectLine = null;
            Rebuild();
        }

        // =================== toolbox ===================
        void BuildToolbox()
        {
            float y = -16f;
            MenuKit.Label(body, "TOOLBOX", 22, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, ColW, height: 28f, bold: true);
            y -= 32f;
            MenuKit.Label(body, "Tools decide what an inspection can reach.",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 22f);
            y -= 32f;

            foreach (var t in Toolbox.All)
            {
                bool owned = Toolbox.Owned(S, t.id);
                bool afford = S.money >= t.price;
                var captured = t;
                MenuKit.Button(body,
                    t.name + (owned ? "   — OWNED" : "   " + MenuKit.Money(t.price)),
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, ColW), y),
                    new Vector2(ColW, 40f),
                    owned || !afford
                        ? (UnityEngine.Events.UnityAction)(() =>
                            Toast(owned ? "already in the box" : "need " + MenuKit.Money(captured.price)))
                        : () =>
                        {
                            string err = Toolbox.Buy(S, captured.id);
                            LifeSimManager.Save();
                            Rebuild();
                            Toast(err ?? ("bought " + captured.name));
                        },
                    15, owned ? new Color(0.14f, 0.24f, 0.16f, 1f)
                              : !afford ? MenuKit.BtnBgDisabled : (Color?)null);
                y -= 44f;
                MenuKit.Label(body, t.blurb, MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 22f);
                y -= 30f;
            }

            y -= 54f;
        }

        // =================== debug: the whole catalog ===================
        int debugCarPage;
        /// <summary>"" = every origin. "eur" folds ger/gbr/fra/ita/eur together —
        /// four of the seven origin codes have barely a dozen cars each, and a
        /// filter row with seven buttons costs more than it saves.</summary>
        string debugCarOrigin = "";
        bool debugCarByHp = true;
        const int DebugCarsPerPage = 14;

        static bool OriginMatches(string origin, string filter)
        {
            if (filter.Length == 0) return true;
            if (filter != "eur") return origin == filter;
            return origin == "ger" || origin == "gbr" || origin == "fra" ||
                   origin == "ita" || origin == "eur";
        }

        /// <summary>
        /// Every car in the catalog, grantable for nothing.
        ///
        /// Buying is the normal way in, and buying 317 cars is not a test plan.
        /// Sorted by power by DEFAULT rather than alphabetically: a tester
        /// reaching for this wants the extremes — the 660 cc kei car and the
        /// race V8 — and hp-descending puts one of those on page one instead of
        /// twenty pages apart.
        /// </summary>
        void BuildDebugCars()
        {
            float y = -16f;
            MenuKit.Label(body, "DEBUG — ADD ANY CAR", 20, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, ColW,
                height: 26f, bold: true);
            y -= 34f;

            if (!CarCatalog.Ready)
            {
                MenuKit.Label(body, "Catalog not loaded.", 16, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Bad, ColW);
                return;
            }

            var pool = new System.Collections.Generic.List<CarSpec>();
            foreach (var spec in CarCatalog.All)
                if (OriginMatches(spec.origin, debugCarOrigin)) pool.Add(spec);
            if (debugCarByHp) pool.Sort((a, b) => b.hp.CompareTo(a.hp));
            else pool.Sort((a, b) => string.Compare(a.name, b.name,
                                                    System.StringComparison.OrdinalIgnoreCase));

            // Round MENUS-1214 (owner, PC119: "23 pages of cars, but I can only view two of them"): the
            // list's own PREV / NEXT sat over a list of fourteen rows that no screen held, so the screen's
            // pager cut each list page in two and hid them. Now the rows of a page are what the room over
            // the pager's foot holds, and the list turns with THE pager's row (ListPagerFoot): one list
            // page is one screen. Over the list, and never moving: the title, SORT, BACK, the origins, the count.
            bool house = HomeMenu.On;
            float ctlW = Mathf.Min(150f, (ColW - 24f) / 4f);
            float sortX = ColL;
            if (!house)
            {
                // (The old scrolling page, LAB row homemenu OFF: its own two buttons, fourteen rows.)
                MenuKit.Button(body, "< PREV", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, ctlW), y), new Vector2(ctlW, 38f),
                    () => { debugCarPage--; Rebuild(); }, 14);
                MenuKit.Button(body, "NEXT >", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL + ctlW + 8f, ctlW), y), new Vector2(ctlW, 38f),
                    () => { debugCarPage++; Rebuild(); }, 14);
                sortX = ColL + (ctlW + 8f) * 2f;
            }
            MenuKit.Button(body, debugCarByHp ? "SORT: POWER" : "SORT: NAME", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(sortX, ctlW + 40f), y),
                new Vector2(ctlW + 40f, 38f),
                () => { debugCarByHp = !debugCarByHp; debugCarPage = 0; Rebuild(); }, 14);
            MenuKit.Button(body, "BACK", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColRight(ColR, ctlW), y), new Vector2(ctlW, 38f),
                () => { tab = "garage"; Rebuild(); }, 14);
            y -= 46f;

            const float RowH = 36f, RowPitch = 42f;
            // Round MENUS-1214 part B: with the car pictures on (LAB "dealerpics"), the list is CARDS in two
            // columns, each with the picture of the model that car is given (CarPics).
            bool cards = house && DealerPics.On;
            const float CardH = 72f, CardPitch = 76f, CardGap = 10f;
            int cardRows = cards ? ListRowsThatFit(y - 46f, CardPitch, CardPitch - CardH) : 0;
            int perPage = cards ? cardRows * 2 : house ? ListRowsThatFit(y - 46f, RowPitch, RowPitch - RowH) : DebugCarsPerPage;
            int pages = Mathf.Max(1, Mathf.CeilToInt(pool.Count / (float)perPage));
            debugCarPage = Mathf.Clamp(debugCarPage, 0, pages - 1);

            float fW = Mathf.Min(120f, (ColW - 24f) / 4f);
            string[] origins = { "", "jpn", "usa", "eur" };
            string[] originNames = { "ALL", "JPN", "USA", "EUR" };
            for (int i = 0; i < origins.Length; i++)
            {
                string captured = origins[i];
                bool on = debugCarOrigin == captured;
                MenuKit.Button(body, originNames[i], new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL + i * (fW + 8f), fW), y),
                    new Vector2(fW, 36f),
                    () => { debugCarOrigin = captured; debugCarPage = 0; Rebuild(); }, 14,
                    on ? new Color(0.42f, 0.34f, 0.10f, 1f) : (Color?)null);
            }
            int start = debugCarPage * perPage;
            int end = Mathf.Min(pool.Count, start + perPage);
            MenuKit.Label(body, house ? pool.Count + " cars  ·  " + (start + 1) + " to " + end
                                      : pool.Count + " cars  ·  page " + (debugCarPage + 1) + "/" + pages,
                15, new Vector2(0.5f, 1f), new Vector2(ColR, y - 8f), TextAnchor.MiddleRight,
                MenuKit.Dim, ColW * 0.45f, height: 24f);
            y -= 46f;
            FrameEndsAt(y + 2f);

            float cardW = Mathf.Floor((ColW - CardGap) * 0.5f);
            for (int i = start; cards && i < end; i++)
            {
                // Down the left column, then down the right.
                var spec = pool[i];
                int k = i - start, col = k / cardRows, row = k % cardRows;
                var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL + col * (cardW + CardGap), cardW), y - row * CardPitch),
                    new Vector2(cardW, CardH), () => GrantCar(spec), 14);
                b.gameObject.name = "Car_" + spec.id;
                float L = -cardW * 0.5f, picH = CardH - 8f, picW = Mathf.Round(picH * 1.6f);
                LotPicFill(LotPicture(b.transform, L + 4f, -5f, picW, picH), spec);
                float tx = L + picW + 14f, tw = cardW - picW - 22f;
                // Three lines, as the dealer's cards: the maker and model, the grade, the figures (no name is cut).
                LotNameLines(spec.name, out string cardModel, out string cardGrade);
                LotFit(MenuKit.Label(b.transform, cardModel, 20, new Vector2(0.5f, 1f), new Vector2(tx, -2f),
                    TextAnchor.MiddleLeft, Color.white, tw, 24f, bold: true), tw);
                if (cardGrade.Length > 0)
                    LotFit(MenuKit.Label(b.transform, cardGrade, 20, new Vector2(0.5f, 1f), new Vector2(tx, -24f),
                        TextAnchor.MiddleLeft, Color.white, tw, 24f), tw);
                var factT = MenuKit.Label(b.transform, DebugCarFacts(spec), 20, new Vector2(0.5f, 1f), new Vector2(tx, -46f),
                    TextAnchor.MiddleLeft, MenuKit.Dim, tw, 24f);
                LotFit(factT, tw);
            }
            for (int i = start; !cards && i < end; i++)
            {
                var spec = pool[i];
                MenuKit.Button(body,
                    Clip(spec.name, 40) + "   ·   " + CarSpec.ToHp(spec.hp) + " hp · " + spec.drv +
                    " · " + DriveSide.Label(spec.id) + " · " + spec.modelYear,
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, ColW), y),
                    new Vector2(ColW, RowH), () => GrantCar(spec), 14).gameObject.name = "Car_" + spec.id;
                y -= RowPitch;
            }
            if (house)
                ListPagerFoot(debugCarPage, pages, pool.Count, end - start, d => { debugCarPage += d; Rebuild(); });
        }
        /// <summary>A debug card's line of figures: power, drivetrain, drive side, year, list price.</summary>
        static string DebugCarFacts(CarSpec spec) =>
            CarSpec.ToHp(spec.hp) + " hp · " + spec.drv + " · " + DriveSide.Label(spec.id) + " · " + spec.modelYear + " · " + MenuKit.Money(spec.price);

        /// <summary>Put a catalog car in the garage for nothing and drive it.</summary>
        void GrantCar(CarSpec spec)
        {
            var car = CarMarket.MakeOwnedCar(S, spec, 100, 0f, 0);
            car.fuel = 100f;                  // MakeOwnedCar rolls a used-car tank
            S.activeCar = car.id;
            // Never let the one-slot garage refuse a debug grant. This is the
            // same cap that makes buying a second car impossible in normal play.
            S.garageSlots = Mathf.Max(S.garageSlots, S.cars.Count);
            LifeSimManager.Save();
            tab = "garage";
            Rebuild();
            Toast("added " + spec.name);
        }

        /// <summary>
        /// The parts shop: five categories, four stages each, per car.
        ///
        /// Two prices per row rather than one, because the choice between them
        /// IS the mechanic skill progression — DIY is the parts alone and needs
        /// the skill; the shop is 1.6x and needs nothing. A row you cannot DIY
        /// shows the gate rather than hiding the button, so the ladder is
        /// visible from the first cheap car.
        /// </summary>
        void BuildTune()
        {
            // The car the garage list opened, not whichever one has the keys:
            // every one of these pages is reached from that car's own menu.
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car.specId);

            float y = -20f;
            MenuKit.Label(body, "PARTS + TUNING — " + car.displayName, 20, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, 820f, bold: true);
            y -= 34f;

            if (spec == null)
            {
                MenuKit.Label(body, "This car has no catalog entry, so it cannot be tuned.", 16,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, 820f);
                y -= 40f;
                ExitRow(ref y, "BACK TO THE CAR", () => { tab = "carmenu"; Rebuild(); });
                return;
            }

            // The built figures, next to the factory ones. This line is the whole
            // reason to buy anything, so it goes above the shop rather than
            // inside it.
            int effHp = Upgrades.EffectiveHp(car, spec);
            int effKg = Upgrades.EffectiveKg(car, spec);
            int effTq = Upgrades.EffectiveTorqueNm(car, spec);
            string power = effHp == spec.hp
                ? CarSpec.ToHp(spec.hp) + " hp / " + Upgrades.TorqueText(spec.peakTorqueNm)
                : CarSpec.ToHp(spec.hp) + " -> " + CarSpec.ToHp(effHp) + " hp  ·  " + Upgrades.TorqueIn(spec.peakTorqueNm) + " -> " +
                  Upgrades.TorqueText(effTq);
            string weight = effKg == spec.kg ? spec.kg + " kg" : spec.kg + " -> " + effKg + " kg";
            MenuKit.Label(body, power + "   ·   " + weight + "   ·   " +
                (effKg > 0 ? (CarSpec.ToHp(effHp) / (float)effKg * 1000f).ToString("0") + " hp/tonne" : ""),
                16, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                Upgrades.IsStock(car) ? MenuKit.Dim : MenuKit.Good, 820f);
            y -= 26f;
            // THE TOP SPEED, stock and as built: the stock figure is GT4's,
            // and the build adds a percentage of it — the rule the physics is
            // solved to, so this line and a stopwatch cannot disagree.
            int stockTop = Mathf.RoundToInt(SpeedUnits.FromKmh(spec.topSpeedMps * 3.6f));
            int builtTop = Mathf.RoundToInt(SpeedUnits.FromKmh(
                Upgrades.EffectiveTopSpeedMps(car, spec) * 3.6f));
            int topPct = Upgrades.EffectiveTopSpeedPct(car, spec);
            MenuKit.Label(body, "Top speed " + (builtTop == stockTop
                    ? stockTop + SpeedUnits.Suffix
                    : stockTop + " -> " + builtTop + SpeedUnits.Suffix + " (+" + topPct + "%)") +
                (spec.IsBuiltToTune ? "   ·   " + Upgrades.AlreadyBuilt(spec).ToLowerInvariant()
                                : "   ·   engine ceiling " + CarSpec.ToHp(spec.CeilingHp(car.turbo)) + " hp at stage 4" +
                                  (spec.OnTurboPath(car.turbo) ? " (turbo)" : spec.CanFitTurboKit ? " (NA)" : "")) +
                "   ·   mech skill " + Mathf.RoundToInt(S.mechSkill), 14,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, 820f);
            y -= 36f;

            if (spec.IsBuiltToTune)
            {
                // A BUILT car (race, rally, touring - CarSpec.IsBuiltToTune)
                // takes no parts and drives on its spec sheet. Say so, instead
                // of five ladders and eight parts refusing to be sold; the seat
                // is the one thing left, because it is the pizza's, not the car's.
                MenuKit.Label(body, Upgrades.AlreadyBuilt(spec), 17, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Good, 820f, bold: true);
                y -= 28f;
                MenuKit.Para(body, "It runs the hardware on its spec sheet, and every tuning row " +
                    "is open. There is nothing to buy for it but a seat.", 14,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y - 8f), out float rcH, TextAnchor.UpperLeft,
                    MenuKit.Dim, ColW);
                y -= rcH + 16f;
                DrawUpgradeRow(car, spec, Upgrades.Kind.Seat, ref y);
            }
            else
            {
                // To LastKind, not to a kind by name: the loop used to end at
                // Tires, and a sixth category added to the ladder simply did not
                // appear here.
                for (int i = 0; i <= (int)Upgrades.LastKind; i++)
                    DrawUpgradeRow(car, spec, (Upgrades.Kind)i, ref y);

                y -= 6f;
                MenuKit.Label(body, "MODS", 15, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Accent, 300f, bold: true);
                y -= 28f;
                foreach (var mod in Upgrades.AllMods) DrawModRow(car, spec, mod, ref y);
            }

            // How much of the setup screen this car has actually earned. It is
            // the reason every one of those parts is worth buying, so it goes
            // right underneath them.
            y -= 6f;
            int open = CarSetupGate.UnlockedCount(car, spec);
            int all = CarSetupGate.AdjustableCount(car, spec);
            MenuKit.Label(body, "TUNING UNLOCKED: " + open + " of " + all + " adjustments", 15,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                open > 0 ? MenuKit.Good : MenuKit.Dim, 560f);
            y -= 34f;

            // Always enabled, even on a bone-stock car: a dead primary action
            // reads as broken, and the screen behind it — thirty padlocked rows,
            // each naming the part that opens it — explains the situation far
            // better than a greyed-out button ever could. It is also the best
            // advertisement the parts list above has.
            float bw = Mathf.Min(280f, (ColW - 12f) / 2f);
            MenuKit.Button(body, "ADVANCED TUNING", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, bw), y), new Vector2(bw, 44f),
                () => { tab = "setup"; Rebuild(); }, 16);
            MenuKit.Button(body, "BACK TO THE CAR", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL + bw + 12f, bw), y), new Vector2(bw, 44f),
                () => { tab = "carmenu"; Rebuild(); }, 16);
        }

        // =================== advanced tuning ===================

        /// <summary>Which of the six sub-pages the setup screen is showing.
        /// Sticky across a rebuild, so nudging a value does not throw the
        /// player back to the tyres page.</summary>
        SetupPage setupPage;
        /// <summary>The row the help line is describing. Moves when a value is
        /// nudged rather than on focus, because the pad graph gives no focus
        /// callback and the row you just changed is the one you want explained.
        /// </summary>
        SetupParam setupSel;
        /// <summary>Set when a value changes; flushed to disk by Update after a
        /// short quiet period and unconditionally on the way out. A save per
        /// keypress writes PlayerPrefs thirty times while somebody walks a
        /// slider across, which is far too heavy for what it buys.</summary>
        bool setupDirty;
        float setupSaveAt;

        void SetupTouched()
        {
            setupDirty = true;
            setupSaveAt = Time.unscaledTime + 0.4f;
        }

        /// <summary>Write the setup out now. Called on the way off the screen —
        /// leaving is the one moment a pending save absolutely must not still be
        /// pending.</summary>
        void FlushSetup()
        {
            if (!setupDirty) return;
            setupDirty = false;
            LifeSimManager.Save();
        }

        void BuildSetup()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car.specId);

            float y = -16f;
            MenuKit.Label(body, "ADVANCED TUNING — " + car.displayName, 20,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, 820f, bold: true);
            y -= 30f;

            // The same fallback the parts page uses. It is not a corner case:
            // the preview tool's seeded car has no catalog entry, and so does a
            // pre-v3 save, and every per-vehicle range starts from the spec.
            if (spec == null)
            {
                MenuKit.Label(body, "This car has no catalog entry, so it cannot be tuned.", 16,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, 820f);
                y -= 40f;
                MenuKit.Button(body, "BACK TO PARTS", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, 280f), y), new Vector2(280f, 44f),
                    () => { tab = "tune"; Rebuild(); }, 16);
                return;
            }

            var setup = CarSetupGate.SetupOf(car);
            var basis = CarSetupGate.BasisFor(car, spec);
            setup.EnsureGears(basis.GearCount);

            int open = CarSetupGate.UnlockedCount(car, spec);
            MenuKit.Label(body, spec.name + "   ·   " + CarSpec.ToHp(Upgrades.EffectiveHp(car, spec)) + " hp   ·   " +
                Upgrades.EffectiveKg(car, spec) + " kg   ·   " + open + " adjustments unlocked",
                MenuKit.Small, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Dim, 820f);
            y -= 34f;

            DrawSetupStrip(ref y);
            y -= 8f;

            // Keep the help line talking about a row that is actually on this
            // page. The strip's own handler moves the selection, but the page
            // can also be entered with it already set — a resumed save, or the
            // preview tool setting it directly — and a gearing page explaining
            // tyre pressure is worse than no help at all.
            var pageRows = CarSetupTable.Page(setupPage);
            if (pageRows.Length > 0 &&
                System.Array.IndexOf(pageRows, setupSel) < 0) setupSel = pageRows[0];

            MenuKit.Label(body, SetupReadout(car, spec, setup, basis), MenuKit.Small,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Good, 900f);
            y -= 28f;
            MenuKit.Label(body, CarSetupTable.Help(setupSel), MenuKit.Small,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, 900f);
            y -= 30f;

            // The gearbox as it will actually be built. A gear row must show the
            // ratio the car ends up with, not the one the slider asked for: the
            // descending-order clamp bites on the top pair of every gear shape,
            // so the most obvious edit on the page is also the one that would
            // silently disagree with the car.
            var built = setupPage == SetupPage.Gearing ? TunedRatios(setup, basis) : null;

            foreach (var p in pageRows)
            {
                // A gear this car does not have is not drawn at all — see
                // CarSetupGate.Absent. Row order is unaffected: the missing
                // gears are always the LAST rows on the page.
                if (CarSetupGate.Absent(car, spec, p)) continue;
                string blocked = CarSetupGate.BlockedReason(car, spec, p);
                if (!string.IsNullOrEmpty(blocked))
                {
                    // A locked row still says what the car is AT. The parts you
                    // have already bought moved several of these — a suspension
                    // stage lowers the car, a weight stage rewrites every spring
                    // rate — and a screen that shows only a padlock reads as the
                    // parts having done nothing.
                    var lr = CarSetupRanges.Of(basis, p);
                    SetupRow.DrawLocked(body, ColL, y, p, blocked,
                                        lr.absent ? null : lr.Text(0f));
                    y -= SetupRow.RowH + 8f;
                    continue;
                }
                var range = CarSetupRanges.Of(basis, p);
                var captured = p;
                int gi = CarSetupTable.GearIndex(p);
                float? shown = built != null && gi >= 0 && gi < built.Length
                    ? built[gi] : (float?)null;
                SetupRow.Draw(body, ColL, y, p, range, setup.Get(p), p == setupSel,
                    t =>
                    {
                        setup.Set(captured, t);
                        setupSel = captured;
                        SetupTouched();
                    }, shown);
                y -= SetupRow.RowStep;
            }

            if (setupPage == SetupPage.Gearing)
            {
                y -= 4f;
                float gw = Mathf.Min(ColW, 820f);
                SetupGraph.Draw(body, ColL, y, gw, 190f, basis,
                                TunedRatios(setup, basis), basis.finalDrive);
                y -= 200f;
            }

            y -= 8f;
            float bw = Mathf.Min(280f, (ColW - 12f) / 2f);
            MenuKit.Button(body, "RESET THIS PAGE", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, bw), y), new Vector2(bw, 44f),
                () =>
                {
                    foreach (var p in CarSetupTable.Page(setupPage)) setup.Set(p, 0f);
                    SetupTouched();
                    Rebuild();
                    Toast("back to factory");
                }, 16);
            MenuKit.Button(body, "BACK TO PARTS", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL + bw + 12f, bw), y), new Vector2(bw, 44f),
                () => { FlushSetup(); tab = "tune"; Rebuild(); }, 16);
        }

        /// <summary>The six-cell page selector. One press per screen, rather
        /// than a &lt; / &gt; pager that costs up to three — and it fits, because
        /// the captions are four to seven characters.</summary>
        void DrawSetupStrip(ref float y)
        {
            int n = CarSetupTable.PageNames.Length;
            float gap = 6f;
            float cw = (ColW - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                bool on = (int)setupPage == i;
                int captured = i;
                var b = MenuKit.Button(body, CarSetupTable.PageNames[i], new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL + (cw + gap) * i, cw), y - 19f),
                    new Vector2(cw, 38f),
                    () =>
                    {
                        // Leaving a page is a commit point: the value the player
                        // just set must be on disk before the page it lives on
                        // is torn down.
                        FlushSetup();
                        setupPage = (SetupPage)captured;
                        var rows = CarSetupTable.Page(setupPage);
                        if (rows.Length > 0) setupSel = rows[0];
                        Rebuild();
                    },
                    MenuKit.Body);
                b.gameObject.name = "Btn_setuppage" + i;
                MenuKit.MarkTab(b, on);
            }
            y -= 46f;
        }

        /// <summary>The gearbox as tuned, for the plot, the readout and the row
        /// values. Straight through to the physics' own function rather than a
        /// second copy of it: this has to agree with what the car will actually
        /// be built with, down to the descending-order clamp, or the screen is
        /// quoting a gearbox nobody drives.</summary>
        static float[] TunedRatios(CarSetup s, in CarSetupBasis basis) =>
            CarController.TunedRatios(basis, s);

        /// <summary>
        /// The derived numbers for the current page — what the settings above
        /// actually add up to. This is the line that turns a screen of sliders
        /// into a screen you can reason about: "22 deg of lock at 108 km/h, and
        /// the front tyres saturate at 6.6" is the difference between guessing
        /// and tuning.
        /// </summary>
        // Taken BY VALUE, not `in`: the local function below closes over it, and
        // C# forbids capturing a by-reference parameter. CarSetupBasis is a
        // handful of floats, so the copy is free.
        string SetupReadout(OwnedCar car, CarSpec spec, CarSetup s, CarSetupBasis basis)
        {
            var b = basis;
            float V(SetupParam p) => CarSetupRanges.Of(basis, p).Value(s.Get(p));
            float load = Mathf.Max(1f, b.staticWheelLoad);
            float mass = Mathf.Max(1f, b.massKg);

            switch (setupPage)
            {
                case SetupPage.TiresBrakes:
                {
                    // The pressure penalty, exactly as ApplySetup computes it.
                    float nF = (V(SetupParam.TyrePressureFront) -
                                CarSetupRanges.Of(basis, SetupParam.TyrePressureFront).def)
                               / CarSetupRanges.PressureDownPsi;
                    float nR = (V(SetupParam.TyrePressureRear) -
                                CarSetupRanges.Of(basis, SetupParam.TyrePressureRear).def)
                               / CarSetupRanges.PressureDownPsi;
                    float muF = b.tireMuFront * (1f - 0.08f * nF * nF);
                    float muR = b.tireMuRear * (1f - 0.08f * nR * nR);
                    float stop = b.brakeDemandG * V(SetupParam.BrakePressure);
                    return "grip " + (muF * 1.25f).ToString("0.00") + " g front · " +
                           (muR * 1.25f).ToString("0.00") + " g rear   ·   stops at " +
                           stop.ToString("0.00") + " g   ·   " +
                           Mathf.RoundToInt(V(SetupParam.BrakeBalance) * 100f) + "% front brake";
                }
                case SetupPage.Alignment:
                {
                    // How much of the lock the tyres can actually use. This is
                    // the single most useful number on the whole screen: past
                    // the saturation angle the front axle makes no more grip, so
                    // everything beyond it is dead travel.
                    float lock0 = V(SetupParam.SteerLock);
                    float lockHi = Mathf.Lerp(lock0, b.maxSteerHighSpeedDeg,
                                              Mathf.Clamp01(30f / 55f));
                    float circle = 1.25f * b.tireMuFront * load;
                    float satDeg = circle / Mathf.Max(1f, b.corneringStiffness * load) *
                                   Mathf.Rad2Deg;
                    return "lock " + lock0.ToString("0") + " deg at rest, " +
                           lockHi.ToString("0") + " at 108 km/h   ·   front saturates at " +
                           satDeg.ToString("0.0") + " deg   ·   " +
                           (lock0 / Mathf.Max(0.1f, V(SetupParam.SteerRate))).ToString("0.00") +
                           " s lock to lock";
                }
                case SetupPage.Springs:
                {
                    // Ride frequency and damping ratio, which is how anybody who
                    // tunes suspension for real actually reads a spring change —
                    // and it is what shows the player that stiffening springs
                    // without touching dampers drops the ratio.
                    float kF = V(SetupParam.SpringFront), kR = V(SetupParam.SpringRear);
                    float cF = V(SetupParam.DamperFront), cR = V(SetupParam.DamperRear);
                    float mCorner = mass * 0.25f;
                    float hzF = Mathf.Sqrt(kF / mCorner) / (2f * Mathf.PI);
                    float hzR = Mathf.Sqrt(kR / mCorner) / (2f * Mathf.PI);
                    float zF = cF / (2f * Mathf.Sqrt(Mathf.Max(1f, kF * mCorner)));
                    float zR = cR / (2f * Mathf.Sqrt(Mathf.Max(1f, kR * mCorner)));
                    // Ride height, ABSOLUTE, with the change measured against
                    // the FACTORY figure rather than against this build's own
                    // baseline. A stage-3 car whose slider is centred is 50 mm
                    // lower than it left the showroom, and quoting that as
                    // "+0 mm" was the screen hiding the part the player bought.
                    float rideM = V(SetupParam.RideHeight);
                    float fromStock = (rideM - CarController.DefaultRestLength) * 1000f;
                    return hzF.ToString("0.00") + " Hz  d " + zF.ToString("0.00") + " front   ·   " +
                           hzR.ToString("0.00") + " Hz  d " + zR.ToString("0.00") + " rear   ·   ride " +
                           (rideM * 1000f).ToString("0") + " mm (" +
                           (fromStock >= 0f ? "+" : "") + fromStock.ToString("0") +
                           " from stock)";
                }
                case SetupPage.Differential:
                {
                    string drv = spec != null && !string.IsNullOrEmpty(spec.drv) ? spec.drv : "FR";
                    if (car != null && car.welded) return "diff is welded — fully locked, both ways   ·   " + drv;
                    float pre = V(SetupParam.DiffPreload);
                    return "accel " + Mathf.RoundToInt(V(SetupParam.DiffAccel) * 100f) +
                           "% · decel " + Mathf.RoundToInt(V(SetupParam.DiffDecel) * 100f) +
                           "% locked   ·   preload " + pre.ToString("0") + " N of " +
                           Mathf.RoundToInt(b.firstGearForceN) + " N in first   ·   " + drv;
                }
                case SetupPage.Gearing:
                {
                    var r = TunedRatios(s, basis);
                    if (r == null || r.Length == 0) return "no gearbox data for this car";
                    float circ = 2f * Mathf.PI * b.wheelRadius;
                    float Kmh(int g) => b.redlineRPM / Mathf.Max(1e-3f, r[g] * b.finalDrive)
                                        * circ / 60f * 3.6f;
                    var rFd = CarSetupRanges.Of(basis, SetupParam.FinalDrive);
                    return "1st runs to " + Kmh(0).ToString("0") + " km/h   ·   top gear " +
                           Kmh(r.Length - 1).ToString("0") + " km/h at redline   ·   final drive " +
                           rFd.Value(s.finalDriveScale).ToString("0.00");
                }
                default:
                {
                    // Downforce as a real force at this car's own top speed, and
                    // as a fraction of its weight, because 4400 N means nothing
                    // on its own.
                    float frac = V(SetupParam.AeroLevel);
                    float n = frac * mass * 9.81f;
                    return "at " + (b.topSpeedMps * 3.6f).ToString("0") + " km/h: " +
                           n.ToString("0") + " N, " + Mathf.RoundToInt(frac * 100f) +
                           "% of the car's weight   ·   " +
                           Mathf.RoundToInt(V(SetupParam.AeroBalance) * 100f) + "% front";
                }
            }
        }

        /// <summary>A one-off bolt-on: fitted, buyable, or refused with the
        /// reason showing (a turbo car cannot take a blower, and saying so is
        /// more use than hiding the row).</summary>
        void DrawModRow(OwnedCar car, CarSpec spec, Upgrades.Mod mod, ref float y)
        {
            var o = Upgrades.OfferFor(S, car, spec, mod);
            MenuKit.Label(body, (o.owned ? "# " : "- ") + o.name + "   " + o.effect, 15,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                o.owned ? MenuKit.Good : MenuKit.Dim, 560f);

            if (!o.available)
            {
                MenuKit.Label(body, o.blockedReason, 15, new Vector2(0.5f, 1f),
                    new Vector2(ColR, y), TextAnchor.MiddleRight,
                    o.owned ? MenuKit.Good : MenuKit.Dim, 300f);
                y -= 30f;
                return;
            }

            float btnW = Mathf.Min(280f, ColW * 0.42f);
            bool afford = S.money >= o.price;
            bool usable = afford && o.canDiy;
            var capturedMod = mod;
            MenuKit.Button(body,
                o.canDiy ? "FIT — " + MenuKit.Money(o.price) : "needs skill " + o.skillReq,
                new Vector2(0.5f, 1f), new Vector2(MenuKit.ColRight(ColR, btnW), y),
                new Vector2(btnW, 38f),
                usable ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string err = Upgrades.OrderMod(S, car, spec, capturedMod);
                    LifeSimManager.Save();
                    Rebuild();
                    Toast(err ?? "fitted");
                }) : null, 14, usable ? (Color?)null : MenuKit.BtnBgDisabled);
            y -= 46f;
        }

        void DrawUpgradeRow(OwnedCar car, CarSpec spec, Upgrades.Kind kind, ref float y)
        {
            int stage = Upgrades.GetStage(car, kind);
            var pending = Upgrades.PendingFor(S, car, kind);
            var plan = Upgrades.NextStagePlan(S, car, spec, kind);

            // Stage pips read faster than "STAGE 2 OF 4" at a glance, and the
            // whole screen is five of these stacked.
            string pips = "";
            for (int i = 1; i <= Upgrades.MaxStage; i++) pips += i <= stage ? "#" : "-";

            string rowName = Upgrades.KindLabels[(int)kind];
            if (kind == Upgrades.Kind.Power && !spec.IsBuiltToTune)
                rowName += spec.OnTurboPath(car.turbo) ? " · TURBO" : spec.CanFitTurboKit ? " · NA" : "";
            MenuKit.Label(body, rowName + "  [" + pips + "]  " +
                Upgrades.StageName(car, spec, kind, stage), 17, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft,
                stage > 0 ? MenuKit.Good : Color.white, 500f, bold: true);
            // The other path sits right under the POWER row it competes with.
            if (kind == Upgrades.Kind.Power && spec.CanFitTurboKit)
            {
                DrawUpgradeRowBody(car, spec, kind, stage, pending, plan, ref y);
                DrawTurboPathRow(car, spec, ref y);
                return;
            }
            DrawUpgradeRowBody(car, spec, kind, stage, pending, plan, ref y);
        }

        void DrawUpgradeRowBody(OwnedCar car, CarSpec spec, Upgrades.Kind kind, int stage,
                              PendingPart pending, Upgrades.Plan plan, ref float y)
        {

            if (pending != null)
            {
                // Whose ramp it is on, and the block it is promised for — the
                // same words the car's own page and the calendar use.
                MenuKit.Label(body, (pending.venue > CarWhere.VenueDiy
                        ? "AT " + CarWhere.ShopNameOf(pending.venue) : "FITTING") + " — ready " +
                    CarWhere.WhenLabel(S, pending.readyDay, pending.readySlot).ToLowerInvariant(),
                    15, new Vector2(0.5f, 1f),
                    new Vector2(ColR, y), TextAnchor.MiddleRight, MenuKit.Accent, 420f);
                y -= 44f;
                return;
            }
            if (!plan.valid)
            {
                MenuKit.Label(body, "FULLY BUILT", 15, new Vector2(0.5f, 1f),
                    new Vector2(ColR, y), TextAnchor.MiddleRight, MenuKit.Good, 380f);
                y -= 44f;
                return;
            }

            y -= 24f;
            string gain, span;
            if (plan.unit == "cg")
            {
                // The seat quotes the g a box takes sideways before it moves,
                // in hundredths. "+12 cg (70 -> 82 cg)" is a unit nobody has
                // heard of; "holds 0.82 g" is the thing being bought.
                gain = "holds " + (plan.toVal / 100f).ToString("0.00") + " g";
                span = (plan.fromVal / 100f).ToString("0.00") + " -> " +
                       (plan.toVal / 100f).ToString("0.00") + " g sideways";
            }
            else
            {
                // A power plan's numbers are PS (CarSpec.hp); shown as hp.
                gain = plan.unit == "kg" ? "-" + plan.delta + " kg"
                     : plan.unit == "hp" ? "+" + (CarSpec.ToHp(plan.toVal) - CarSpec.ToHp(plan.fromVal)) + " hp"
                                         : "+" + plan.delta + " " + plan.unit;
                span = plan.unit == "hp"
                    ? CarSpec.ToHp(plan.fromVal) + " -> " + CarSpec.ToHp(plan.toVal) + " hp"
                    : plan.fromVal + " -> " + plan.toVal + " " + plan.unit;
                if (plan.unit == "hp" && plan.toTqNm > 0)
                {
                    // Torque beside the horsepower (owner, 2026-09-26).
                    gain += " / +" + (Upgrades.TorqueIn(plan.toTqNm) - Upgrades.TorqueIn(plan.fromTqNm)) +
                            " " + Upgrades.TorqueUnit;
                    span += ", " + Upgrades.TorqueIn(plan.fromTqNm) + " -> " + Upgrades.TorqueText(plan.toTqNm);
                }
            }
            // The days are said once and mean two different things: done at
            // home the car stays on the drive, done at the shop it is THEIRS
            // for that long — which on a one-car career is the whole cost of
            // choosing the shop, so it is said before the button is pressed.
            // Wrapped to the column: with the torque beside the horsepower
            // (2026-09-26) this line outgrew a 4:3 tablet's column.
            MenuKit.Para(body, "  next: " + plan.stageName + "   " + gain +
                "   (" + span + ")   " + plan.days + "d — the shop keeps the car",
                14, new Vector2(0.5f, 1f),
                new Vector2(ColL, y - 8f), out float nextH, TextAnchor.UpperLeft, MenuKit.Dim, ColW);
            y -= nextH + 2f;
            if (!string.IsNullOrEmpty(plan.sideEffect))
            {
                MenuKit.Para(body, "  " + plan.sideEffect, 14, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y - 8f), out float sideH, TextAnchor.UpperLeft, MenuKit.Dim, ColW);
                // Clear of the two buttons below it (the seat's bolster line
                // and the power row's top-speed line both sat under them once).
                y -= sideH + 8f;
            }

            float btnW = Mathf.Min(280f, (ColW - 12f) / 2f);
            float x = MenuKit.ColLeft(ColL, btnW);
            for (int venue = 0; venue < 2; venue++)
            {
                bool shop = venue == 1;
                int price = shop ? plan.shopPrice : plan.diyPrice;
                bool afford = S.money >= price;
                // DIY shows the skill it wants rather than a bare dead button —
                // seeing "DIY needs 45" is what tells the player mechanical skill
                // is worth raising.
                bool usable = afford && (shop || plan.canDiy);
                string label = shop
                    ? "SHOP " + MenuKit.Money(price)
                    : (plan.canDiy ? "DIY " + MenuKit.Money(price)
                                   : "DIY needs skill " + plan.skillReq);
                if (usable && CarWhere.RefuseWork(S, car,
                        shop ? CarWhere.VenueMechanic : CarWhere.VenueDiy, counter: false) != null) usable = false;

                var capturedKind = kind;
                bool capturedShop = shop;
                MenuKit.Button(body, label, new Vector2(0.5f, 1f),
                    new Vector2(x, y), new Vector2(btnW, 40f),
                    usable ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = Upgrades.Order(S, car, spec, capturedKind, capturedShop);
                        Booked(err, Upgrades.KindLabels[(int)capturedKind] + " ordered");
                    }) : null, 14,
                    usable ? (Color?)null : MenuKit.BtnBgDisabled);
                x += btnW + 12f;
            }
            y -= 52f;
            // The next stage is on the shelf already (v24).
            SpareForUpgradeRow(car, kind, ref y);
        }

        /// <summary>
        /// The other POWER PATH, under the POWER row of an NA road car
        /// (CarTune, "two ladders"). Until a path is chosen it sells the first
        /// turbo stage beside the NA ladder's; after, it says which path the
        /// engine is on and how to change it - put the engine back to stock,
        /// parts sold for half.
        /// </summary>
        void DrawTurboPathRow(OwnedCar car, CarSpec spec, ref float y)
        {
            var kit = Upgrades.TurboKitPlan(S, car, spec);
            if (kit.valid)
            {
                MenuKit.Label(body, "OR TURBO  [----]  " + kit.stageName + " — the other path", 17,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Accent, 600f, bold: true);
                y -= 24f;
                MenuKit.Para(body, "  +" + (CarSpec.ToHp(kit.toVal) - CarSpec.ToHp(kit.fromVal)) + " hp / +" +
                    (Upgrades.TorqueIn(kit.toTqNm) - Upgrades.TorqueIn(kit.fromTqNm)) + " " + Upgrades.TorqueUnit +
                    " (" + CarSpec.ToHp(kit.fromVal) + " -> " + CarSpec.ToHp(kit.toVal) + " hp, " + Upgrades.TorqueIn(kit.fromTqNm) + " -> " +
                    Upgrades.TorqueText(kit.toTqNm) + ")   " +
                    kit.days + "d   ·   builds to " + CarSpec.ToHp(spec.CeilingHp(true)) + " hp, against " +
                    CarSpec.ToHp(spec.CeilingHp(false)) + " hp naturally aspirated", 14, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y - 8f), out float kitH, TextAnchor.UpperLeft, MenuKit.Dim, ColW);
                y -= kitH + 2f;
                MenuKit.Para(body, "  The boost comes in with the revs, with lag that grows with each stage. " +
                    "Commits the engine to the turbo path.", 14, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y - 8f), out float lagH, TextAnchor.UpperLeft, MenuKit.Dim, ColW);
                y -= lagH + 8f;

                float btnW = Mathf.Min(280f, (ColW - 12f) / 2f);
                float x = MenuKit.ColLeft(ColL, btnW);
                for (int venue = 0; venue < 2; venue++)
                {
                    bool shop = venue == 1;
                    int price = shop ? kit.shopPrice : kit.diyPrice;
                    bool usable = S.money >= price && (shop || kit.canDiy);
                    string label = shop ? "SHOP " + MenuKit.Money(price)
                        : (kit.canDiy ? "DIY " + MenuKit.Money(price) : "DIY needs skill " + kit.skillReq);
                    if (usable && CarWhere.RefuseWork(S, car,
                            shop ? CarWhere.VenueMechanic : CarWhere.VenueDiy, counter: false) != null) usable = false;
                    bool capturedShop = shop;
                    MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(btnW, 40f),
                        usable ? (UnityEngine.Events.UnityAction)(() =>
                        {
                            string err = Upgrades.Order(S, car, spec, Upgrades.Kind.Power, capturedShop, turboKit: true);
                            Booked(err, "TURBO KIT ordered");
                        }) : null, 14, usable ? (Color?)null : MenuKit.BtnBgDisabled);
                    x += btnW + 12f;
                }
                y -= 52f;
                return;
            }

            if (Upgrades.RevertRefuses(S, car, spec) != null) return;
            int refund = Upgrades.RevertRefund(S, car, spec);
            string other = spec.OnTurboPath(car.turbo) ? "naturally aspirated" : "turbo";
            MenuKit.Para(body, "  To build it " + other + " instead, put the engine back to stock first " +
                "(the parts sell for half).", 14, new Vector2(0.5f, 1f), new Vector2(ColL, y - 8f),
                out float revH, TextAnchor.UpperLeft, MenuKit.Dim, ColW);
            y -= revH + 6f;
            float w = Mathf.Min(360f, ColW);
            MenuKit.Button(body, "REVERT ENGINE TO STOCK  +" + MenuKit.Money(refund), new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, w), y), new Vector2(w, 40f),
                () =>
                {
                    string err = Upgrades.RevertEngine(S, car, spec, out int back);
                    Booked(err, "ENGINE BACK TO STOCK (+" + MenuKit.Money(back) + ")");
                }, 14);
            y -= 52f;
        }

        /// <summary>One fault: what it is, what it does on track, and the three
        /// venue quotes side by side. DIY is skill-gated and shows the gate when
        /// it is out of reach, so the player can see the progression rather than
        /// just a dead button.</summary>
        void DrawFaultRow(OwnedCar car, CarFault f, ref float y)
        {
            // R0b: no effect numbers on a player's screen - a debug career keeps them.
            string fx = S.debugMode ? FaultCatalog.EffectSummary(f.id) : "";
            MenuKit.Label(body, "> " + f.label + (fx.Length > 0 ? "   (" + fx + ")" : ""), 16,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                f.severity >= 2f ? MenuKit.Bad : MenuKit.Accent, 820f, height: 24f);
            y -= 26f;

            float btnW = Mathf.Min(258f, (ColW - 16f) / 3f);
            float btnStep = btnW + 8f;
            float x = MenuKit.ColLeft(ColL, btnW);
            foreach (FaultCatalog.Venue v in new[] { FaultCatalog.Venue.Diy,
                                                     FaultCatalog.Venue.Mechanic,
                                                     FaultCatalog.Venue.Dealer })
            {
                // INSPECT-1220: doing it yourself is the bench's skill check, not a queue.
                if (v == FaultCatalog.Venue.Diy && BenchDiyButton(car, f, x, y, btnW)) { x += btnStep; continue; }
                var q = FaultCatalog.GetQuote(S, car, f, v);
                string name = v == FaultCatalog.Venue.Diy ? "DIY"
                            : v == FaultCatalog.Venue.Mechanic ? "MECH" : "DLR";
                bool booked = S.pendingParts.Exists(p => p.carId == car.id && p.faultId == f.id);
                bool afford = S.money >= q.price;
                bool usable = q.available && afford && !booked;

                // The dealership quotes no days: it has the car for one block
                // of the day — about four hours since the day became six
                // blocks — and "4h" is what fits a 258-unit button beside a price.
                string label = q.available
                    ? name + " " + MenuKit.Money(q.price) +
                      (q.days > 0 ? " · " + q.days + "d" : " · 4h")
                    : name + " sk" + q.difficulty;
                // A car already at one shop can only be given more work THERE.
                if (usable && CarWhere.RefuseWork(S, car, (int)v) != null) usable = false;
                // Nothing to do this to on a car with no wheels.
                if (car.noWheels && f.stat == "tires") { usable = false; label = name + " · NO WHEELS"; }

                var captured = f;
                var capturedVenue = v;
                MenuKit.Button(body, label, new Vector2(0.5f, 1f),
                    new Vector2(x, y), new Vector2(btnW, 40f),
                    usable ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        // R1c-B: a crash repair at a shop on a fully covered car asks
                        // FILE A CLAIM or PAY IT YOURSELF first.
                        if (Insurance.ClaimOffered(S, car, captured, capturedVenue))
                        { OpenClaim(car, captured, capturedVenue); return; }
                        string err = LifeRules.OrderRepair(S, car, captured, capturedVenue);
                        Booked(err, captured.label + " booked");
                    }) : null, 14,
                    usable ? (Color?)null : MenuKit.BtnBgDisabled);
                x += btnStep;
            }
            y -= 50f;
            // A spare on the shelf that replaces this (v24).
            SpareForFaultRow(car, f, ref y);
        }

        /// <summary>
        /// The tail of every press that books work on a car: save, redraw, and
        /// say what happened — which, for work at a shop, is that THE CAR HAS
        /// GONE (LifeRules.DropOff leaves the line).
        ///
        /// And one thing only this screen can know. The shops' pages are also
        /// reached from their forecourts in town, with the car parked outside
        /// and a way back out to it armed (Town.TownReturn). Leave that car
        /// with them and there is no car to walk back out to: the way back is
        /// struck, the trip into town is over — it cost its block of the day,
        /// like any drive that ends — and somebody ran the player home, which
        /// is where this menu is.
        /// </summary>
        void Booked(string err, string ok)
        {
            string left = LifeRules.lastDropOff;
            LifeRules.lastDropOff = null;
            var there = Town.TownReturn.Pending ? S.FindCar(Town.TownReturn.CarId) : null;
            if (err == null && left != null && there != null && CarWhere.Away(S, there))
            {
                var job = CarWhere.AwayJob(S, there);
                CarWhere.NextBlock(S, out int nextDay, out int nextSlot);
                if (job != null && job.readyDay == nextDay && job.readySlot == nextSlot)
                {
                    // THE DEALERSHIP, IN PERSON: the job is one block long and
                    // the player is standing in the showroom, so they WAIT for
                    // it. The block goes on the waiting room, the job is done
                    // when it ends, and the car is outside where they left it
                    // — a lift home to fetch a car that would be ready before
                    // they got there is nobody's idea of a plan. The keys come
                    // back too: DropOff moved them, and this is the car the
                    // player is about to drive away in.
                    LifeRules.SpendActivitySlot(S, LifeRules.ActErrand);
                    LifeRules.lastCarBack = null;
                    // v32: waited for, so collected - it is outside, not left there.
                    if (CarWhere.AwayJob(S, there) == null) there.standAt = "";
                    if (!CarWhere.Away(S, there)) S.activeCar = there.id;
                    left = LifeRules.ShortName(there) + " — DONE WHILE YOU WAITED, ONE BLOCK";
                }
                else
                {
                    Town.TownReturn.Clear();
                    LifeRules.SpendActivitySlot(S, LifeRules.ActDrive);
                    left += "  ·  GOT A LIFT HOME";
                }
            }
            LifeSimManager.Save();
            Rebuild();
            Toast(err ?? left ?? ok);
        }

        // =================== the week and the month ===================
        //
        // Two overviews of the same diary, across the whole page. Both start
        // the week on SUNDAY (LifeRules.WeekDayNames) — the owner's own
        // reference for the week view is a work planner that does — and both
        // hand a tapped cell to the DAY view, which is the one place a race is
        // written or crossed out.
        //
        // Cells are laid out by fractional ANCHOR inside one container, so
        // nothing measures a rect that has not resolved yet — the trap that
        // produced a bunched tab bar and an overlapping job list before it.

        /// <summary>A real date for ANY day number, including the days before
        /// the career that fill the first week's blank cells. LifeRules.DateOf
        /// clamps to day 1, which is right everywhere but inside a grid.</summary>
        static System.DateTime DateAt(int day) => LifeRules.Epoch.AddDays(day - 1);

        string WeekTitle(int start)
        {
            var a = DateAt(start);
            var b = DateAt(start + 6);
            return LifeRules.WeekDayNames[0] + " " + a.Day + " " + LifeRules.MonthShort[a.Month - 1] +
                   "  –  " + LifeRules.WeekDayNames[6] + " " + b.Day + " " +
                   LifeRules.MonthShort[b.Month - 1] + " " + LifeRules.YearOnScreen(b);   // (12-13) "199X"
        }

        void StepWeek(int step)
        {
            int next = calWeekDay + 7 * step;
            // Never a week with none of the career in it.
            if (LifeRules.WeekStart(next) + 6 < 1) return;
            calWeekDay = next;
        }

        void StepMonth(int step)
        {
            var d = LifeRules.DateOf(calMonthDay);
            var m = new System.DateTime(d.Year, d.Month, 1).AddMonths(step);
            // Never before the career started. A 1998 page of an empty calendar
            // is somewhere a player can get lost with nothing on screen telling
            // them how far back they have paged.
            if (LifeRules.DayNumber(m) < 1) return;
            calMonthDay = LifeRules.DayNumber(m);
        }

        /// <summary>The short word a week cell has room for — about nine
        /// capitals at the type floor on the narrowest canvas.</summary>
        string CellWord(string line)
        {
            if (string.IsNullOrEmpty(line)) return "";
            string evWord = EventCellWord(line);   // v29
            if (evWord != null) return evWord;
            if (line.StartsWith("RACE · ")) return "RACE";
            if (line.StartsWith("SHIFT · ")) return "SHIFT";
            if (line == "SHIFT SKIPPED") return "SKIPPED";
            // The enforced week (v23).
            foreach (var cl in Clubs.All)
            {
                if (line == cl.shortName + " MEET") return "CLUB MEET";
                if (line == cl.shortName + " RACE") return "CLUB RACE";
            }
            if (line.StartsWith("VS #")) { int sp = line.IndexOf(' ', 4); return sp > 0 ? line.Substring(0, sp) : line; }
            if (line.StartsWith("VS ")) return "FIXTURE";   // VS AMERICAN is 11 capitals; a cell holds 10
            if (line == "EASTSIDE LOT") return "";
            if (line.EndsWith(" MISSED")) return "MISSED";
            if (line.EndsWith(" - " + Duty.WrongCar) || line.EndsWith(": " + Duty.WrongCar)) return "WRONG CAR";
            if (line.EndsWith(" - " + Duty.NoCar) || line.EndsWith(": " + Duty.NoCar)) return "NO CAR";
            if (line.StartsWith("CLASHES WITH")) return "CLASH";
            if (line.StartsWith("FIXTURE VS ")) return "FIXTURE";
            if (line.Contains(" + ")) return "2 AT ONCE";   // a conflict's clubs
            if (line == "JOIN AT THE LOT") return "";
            if (line == "SIGNED IN") return "SIGNED IN";
            if (line == "ON THE GRID") return "RACED";
            if (line.Contains(" - ") && line.Contains(":")) return line.Replace(":00", "");   // a shift's hours
            if (line == "SKIPS THE SHIFT") return "NO SHIFT";
            if (line == "VIEWED A CAR") return "VIEWING";
            // A booked race's hour, "AT NIGHT 23:15": the row already names
            // the block, so the cell keeps the clock.
            if (line.StartsWith("AT ") && line.LastIndexOf(' ') > 2)
                return line.Substring(line.LastIndexOf(' ') + 1);
            if (line == "RACE MISSED") return "MISSED";
            if (line == "NOTHING PLANNED") return "—";
            if (line == "INSPECTED") return "INSPECT";   // nine bold capitals fill a 4:3 cell edge to edge
            if (line == MeetLine2 || line == MeetLine2Short || line == "CAR MEET" ||
                line == "AT THE MEET") return "MEET";
            if (line == CarMeets.PlaceName) return "";   // the week cell has the word; the lot's name is the day view's
            if (line.StartsWith("CAR READY") || line.EndsWith("CARS READY")) return "CAR BACK";
            if (line.StartsWith("FROM ")) return "";
            if (line == S.playerJob) return "SHIFT";
            return line;
        }

        /// <summary>
        /// The week: seven days across, the three blocks down, every cell
        /// saying what is in it — SHIFT, RACE, or for a block already spent,
        /// what it went on. The block the clock is in carries the orange rule
        /// and says NOW.
        /// </summary>
        void BuildWeekView(float top)
        {
            float y = top;
            int start = LifeRules.WeekStart(calWeekDay);

            MenuKit.Label(body, WeekTitle(start), MenuKit.Small, new Vector2(0.5f, 1f),
                new Vector2(0f, y), TextAnchor.MiddleCenter, MenuKit.Accent, ColW - 160f,
                height: 40f, bold: true);
            MenuKit.Button(body, "<", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, 64f), y), new Vector2(64f, 40f),
                () => { StepWeek(-1); Rebuild(); }, 20);
            MenuKit.Button(body, ">", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColRight(ColR, 64f), y), new Vector2(64f, 40f),
                () => { StepWeek(1); Rebuild(); }, 20);
            y -= 46f;

            const int Cols = 7;
            int rows = LifeRules.SlotNames.Length;
            // 108, not 96: MORNING in bold at the type floor is ~100 units,
            // and at 96 it touched the Sunday cell on a 4:3 canvas. 136 since
            // the six blocks: AFTERNOON is ~125 and ran under Sunday at 108.
            const float Gutter = 136f, HeadH = 28f;
            // Rows share what the column has left after the header, the grid's
            // own header and the button row under it, capped at 100 on a
            // monitor. Six blocks on a phone is ~43 a row: room for ONE line
            // per cell (the word) and one in the gutter (the block's name),
            // so the second lines are drawn only where a row has the height.
            float rowH = Mathf.Clamp(((BodyH - MenuKit.ScrollPad) + top - 46f - HeadH - 10f - 52f) / rows,
                                     40f, 100f);
            bool twoLines = rowH >= 50f;
            float gridW = Mathf.Min(ColW, 1100f);
            float gridH = HeadH + rows * rowH;
            var grid = MenuKit.Rect(body, "WeekGrid", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(gridW, gridH));
            float cellW = (gridW - Gutter) / Cols;

            // The gutter: block names and their hours, the current block in amber.
            for (int r = 0; r < rows; r++)
            {
                float mid = -(HeadH + r * rowH + rowH * 0.5f);
                bool nowRow = r == S.slotIndex;
                MenuKit.Label(grid, LifeRules.SlotNames[r], MenuKit.Tiny, new Vector2(0f, 1f),
                    new Vector2(6f, mid + (twoLines ? 22f : 11f)), TextAnchor.MiddleLeft,
                    nowRow ? MenuKit.Accent : Color.white, Gutter - 8f, height: 22f, bold: true);
                if (twoLines)
                    MenuKit.Label(grid, LifeRules.SlotHours[r].Replace(":00", ""), MenuKit.Tiny,
                        new Vector2(0f, 1f), new Vector2(6f, mid), TextAnchor.MiddleLeft,
                        MenuKit.Dim, Gutter - 8f, height: 22f);
            }

            // Column headers: the day, with payday and the bills marked.
            for (int c = 0; c < Cols; c++)
            {
                int day = start + c;
                string head = LifeRules.WeekDayNames[c] + " " + DateAt(day).Day;
                if (day >= 1 && LifeRules.DayOfMonth(day) == 1) head += " !";
                else if (day >= 1 && LifeRules.IsPayday(day)) head += " $";
                Color hc = day == S.day ? MenuKit.Active : day < S.day ? MenuKit.Dim : Color.white;
                var h = MenuKit.Label(grid, head, MenuKit.Tiny,
                    new Vector2((Gutter + (c + 0.5f) * cellW) / gridW, 1f), Vector2.zero,
                    TextAnchor.MiddleCenter, hc, cellW, height: HeadH, bold: day == S.day);
                h.rectTransform.pivot = new Vector2(0.5f, 1f);
            }

            for (int r = 0; r < rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int day = start + c;
                    float ax0 = (Gutter + c * cellW) / gridW, ax1 = (Gutter + (c + 1) * cellW) / gridW;
                    float ay1 = 1f - (HeadH + r * rowH) / gridH, ay0 = 1f - (HeadH + (r + 1) * rowH) / gridH;
                    if (day < 1)
                    {
                        // Before the career: a dark cell, and not a button.
                        var blank = MenuKit.Stretch(grid, "Blank", new Vector2(ax0, ay0),
                            new Vector2(ax1, ay1), 2f, 2f, 2f, -2f, BlankBg);
                        var bi = blank.GetComponent<Image>();
                        if (bi != null) bi.raycastTarget = false;
                        continue;
                    }
                    var when = WhenIs(day, r);
                    bool now = when == BlockWhen.Now;
                    bool selected = day == calSelDay && r == calSelSlot;
                    var (l1, c1, l2, c2) = BlockLines(day, r);
                    Color bg = now ? MenuKit.TabOnBg : selected ? SelectedBg
                             : when == BlockWhen.Past ? PastBg : MenuKit.BtnBg;
                    int cd = day, cs = r;
                    var btn = MenuKit.Button(grid, "", new Vector2(0f, 1f), Vector2.zero, Vector2.zero,
                        () => { LookAt(cd, cs); calView = CalView.Day; Rebuild(); }, MenuKit.Tiny, bg);
                    btn.gameObject.name = "Btn_WEEK_" + c + "_" + r;
                    var rt = (RectTransform)btn.transform;
                    rt.anchorMin = new Vector2(ax0, ay0);
                    rt.anchorMax = new Vector2(ax1, ay1);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.offsetMin = new Vector2(2f, 2f);
                    rt.offsetMax = new Vector2(-2f, -2f);
                    if (now) NowBar(rt);
                    // One line a cell on a phone: a skipped shift has no second
                    // line to say so, so the word itself goes red.
                    Color w1 = !twoLines && c2 == MenuKit.Bad ? MenuKit.Bad : c1;
                    // ...and on one line a miss or a clash says ITSELF, not
                    // what the block went on.
                    string first = !twoLines && c2 == MenuKit.Bad && l2.Length > 0 && l1 != "CONFLICT"
                        ? CellWord(l2) : CellWord(l1);
                    MenuKit.Label(btn.transform, Clip(first, 10), MenuKit.Tiny,
                        new Vector2(0.5f, 0.5f), new Vector2(now ? 3f : 0f, twoLines ? 11f : 0f),
                        TextAnchor.MiddleCenter, w1, cellW - 10f, height: 22f, bold: true);
                    string second = now ? "NOW" : CellWord(l2);
                    if (twoLines && second.Length > 0)
                        MenuKit.Label(btn.transform, Clip(second, 10), MenuKit.Tiny,
                            new Vector2(0.5f, 0.5f), new Vector2(now ? 3f : 0f, -11f),
                            TextAnchor.MiddleCenter, now ? MenuKit.Active : c2, cellW - 10f, height: 22f);
                }
            y -= gridH + 10f;

            BuildViewSwitch(ref y, "<  DAY", () => { calView = CalView.Day; Rebuild(); },
                "MONTH  >", () => { calView = CalView.Month; calMonthDay = calWeekDay; Rebuild(); },
                LifeRules.WeekStart(calWeekDay) != LifeRules.WeekStart(S.day));
        }

        /// <summary>The row of buttons under a grid: the view either side of
        /// this one, and TODAY when the page has been turned away from it.</summary>
        void BuildViewSwitch(ref float y, string prevLabel, UnityEngine.Events.UnityAction prev,
                             string nextLabel, UnityEngine.Events.UnityAction next, bool showToday)
        {
            float wide = Mathf.Min(ColW, 760f);
            int n = showToday ? 3 : 2;
            float bw = (wide - 8f * (n - 1)) / n;
            float x0 = -wide * 0.5f;
            float rowY = y;
            int i = 0;
            void Cell(string label, UnityEngine.Events.UnityAction act)
            {
                MenuKit.Button(body, label, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(x0 + i * (bw + 8f), bw), rowY),
                    new Vector2(bw, 46f), act, 18);
                i++;
            }
            Cell(prevLabel, prev);
            if (showToday) Cell("TODAY", () => { LookAtNow(); Rebuild(); });
            Cell(nextLabel, next);
            y -= 52f;
        }

        /// <summary>What is on a day, as one or two characters, for a month
        /// cell whose date is already using half of it. The race is a word of
        /// its own, drawn along the bottom edge.</summary>
        string DayMarks(int day)
        {
            string m = "";
            if (LifeRules.DayOfMonth(day) == 1) m += "!";
            else if (LifeRules.IsPayday(day)) m += "$";
            if (S.pendingParts != null &&
                S.pendingParts.Exists(p => p != null && p.readyDay == day)) m += "P";
            if (S.mail != null &&
                S.mail.Exists(x => x != null && x.expiresDay == day)) m += ">";
            return m;
        }

        /// <summary>
        /// The month: six weeks of seven, the races written in, today ruled in
        /// orange. Tapping a day opens it — on the block its race is in, or on
        /// the clock's block if it is today, or on the DAY block otherwise.
        /// </summary>
        void BuildMonthView(float top)
        {
            float y = top;
            MenuKit.Label(body, LifeRules.MonthLabel(calMonthDay), MenuKit.Head, new Vector2(0.5f, 1f),
                new Vector2(0f, y), TextAnchor.MiddleCenter, MenuKit.Accent, ColW - 160f,
                height: 40f, bold: true);
            MenuKit.Button(body, "<", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, 64f), y), new Vector2(64f, 40f),
                () => { StepMonth(-1); Rebuild(); }, 20);
            MenuKit.Button(body, ">", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColRight(ColR, 64f), y), new Vector2(64f, 40f),
                () => { StepMonth(1); Rebuild(); }, 20);
            y -= 46f;

            const int Cols = 7, Rows = 6;
            const float HeadH = 22f;
            // Six rows share the column; on a phone that is 40 a cell, which is
            // a date and one marker line and no more.
            float cellH = Mathf.Clamp(
                ((BodyH - MenuKit.ScrollPad) + top - 46f - HeadH - 10f - 26f - 52f) / Rows, 40f, 60f);
            float gridW = Mathf.Min(ColW, 900f);
            float gridH = HeadH + Rows * cellH;
            var grid = MenuKit.Rect(body, "MonthGrid", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(gridW, gridH));
            float cellW = gridW / Cols;

            for (int c = 0; c < Cols; c++)
            {
                var head = MenuKit.Label(grid, LifeRules.WeekDayNames[c], MenuKit.Tiny,
                    new Vector2((c + 0.5f) / Cols, 1f), Vector2.zero, TextAnchor.MiddleCenter,
                    MenuKit.Dim, cellW, height: HeadH);
                head.rectTransform.pivot = new Vector2(0.5f, 1f);
            }

            // The first cell of the grid is the 1st of this month, in the column
            // its own day of the week names.
            var first = LifeRules.DateOf(calMonthDay);
            int firstDay = LifeRules.DayNumber(new System.DateTime(first.Year, first.Month, 1));
            int lead = LifeRules.WeekCol(firstDay);
            int len = System.DateTime.DaysInMonth(first.Year, first.Month);

            for (int i = 0; i < len; i++)
            {
                int day = firstDay + i;
                if (day < 1) continue;
                int cell = lead + i, col = cell % Cols, row = cell / Cols;
                if (row >= Rows) break;   // no month reaches a seventh row

                bool today = day == S.day, past = day < S.day, sel = day == calSelDay;
                var bk = LifeRules.BookingOn(S, day);
                Color bg = today ? MenuKit.TabOnBg : sel ? SelectedBg : past ? PastBg : MenuKit.BtnBg;
                int cd = day;
                var dueFirst = Duty.StartingOn(S, day);
                int cslot = bk != null ? bk.slot : today ? S.slotIndex
                          : dueFirst.Count > 0 ? dueFirst[0].slot
                          : CarMeets.MeetOn(day) ? CarMeets.MeetSlot : LifeRules.NoonSlot;
                var btn = MenuKit.Button(grid, "", new Vector2(0f, 1f), Vector2.zero, Vector2.zero,
                    () => { LookAt(cd, cslot); calView = CalView.Day; Rebuild(); }, MenuKit.Tiny, bg);
                btn.gameObject.name = "Btn_MONTH_" + day;
                var rt = (RectTransform)btn.transform;
                rt.anchorMin = new Vector2(col / (float)Cols, 1f - (HeadH + (row + 1) * cellH) / gridH);
                rt.anchorMax = new Vector2((col + 1) / (float)Cols, 1f - (HeadH + row * cellH) / gridH);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = new Vector2(2f, 2f);
                rt.offsetMax = new Vector2(-2f, -2f);
                if (today) NowBar(rt);

                // Date top-left, markers top-right, the race along the bottom.
                MenuKit.Label(btn.transform, LifeRules.DayOfMonth(day).ToString(), MenuKit.Tiny,
                    new Vector2(0f, 1f), new Vector2(today ? 12f : 6f, -2f), TextAnchor.MiddleLeft,
                    today ? MenuKit.Active : past ? MenuKit.Dim : Color.white, 44f, height: 20f,
                    bold: today);
                string marks = DayMarks(day);
                if (marks.Length > 0)
                    MenuKit.Label(btn.transform, marks, MenuKit.Tiny, new Vector2(1f, 1f),
                        new Vector2(-6f, -2f), TextAnchor.MiddleRight, MenuKit.Accent,
                        cellW * 0.6f, height: 20f);
                // One word along the bottom: a race you booked beats a meet
                // that is merely on, and a day behind the clock says what was
                // DONE with it rather than what was available.
                string word = "";
                Color wordInk = MenuKit.Good;
                if (past)
                {
                    for (int s = 0; s < LifeRules.SlotNames.Length; s++)
                    {
                        string act = LifeRules.SlotAct(S, day, s);
                        if (act == LifeRules.ActRace) word = "RACED";
                        else if (act == LifeRules.ActMeet && word.Length == 0) word = "MEET";
                    }
                }
                else if (bk != null) word = "RACE";
                // THE ENFORCED WEEK (v23): a clash first, then the club's
                // race and meet, then the regular meet, then a shift.
                if (past)
                {
                    if (Duty.MissedOn(S, day)) { word = "MISSED"; wordInk = MenuKit.Bad; }
                }
                else
                {
                    var due = Duty.StartingOn(S, day);
                    bool clash = false;
                    for (int s = 0; s < LifeRules.SlotCount && !clash; s++)
                        clash = Duty.ConflictAt(S, day, s);
                    if (clash) { word = "CONFLICT"; wordInk = MenuKit.Bad; }
                    else if (bk == null)
                    {
                        // Short: a 4:3 month cell is ~115 units, and CLUB RACE
                        // in bold at the type floor is ~120.
                        if (due.Exists(o => o.kind == Duty.KindRace)) { word = "C.RACE"; wordInk = MenuKit.Good; }
                        else if (due.Exists(o => o.kind == Duty.KindMeet)) { word = "C.MEET"; wordInk = MeetInk; }
                        else if (CarMeets.MeetOn(day)) { word = "MEET"; wordInk = MeetInk; }
                        else if (due.Exists(o => o.kind == Duty.KindShift)) { word = "SHIFT"; wordInk = MenuKit.Accent; }
                    }
                }
                if (word.Length > 0)
                    MenuKit.Label(btn.transform, word, MenuKit.Tiny, new Vector2(0.5f, 0f),
                        new Vector2(today ? 3f : 0f, 2f), TextAnchor.MiddleCenter, wordInk,
                        cellW - 8f, height: 20f, bold: true);
            }
            y -= gridH + 8f;

            MenuKit.Label(body, "RACE booked  ·  MEET  ·  $ payday  ·  ! bills  ·  P car or part ready  ·  > call-out ends",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(0f, y), TextAnchor.MiddleCenter,
                MenuKit.Dim, ColW, height: 22f);
            y -= 26f;

            BuildViewSwitch(ref y, "<  WEEK", () => { calView = CalView.Week; Rebuild(); },
                "DAY  >", () => { calView = CalView.Day; Rebuild(); },
                LifeRules.MonthOf(calMonthDay) != LifeRules.MonthOf(S.day) ||
                LifeRules.YearOf(calMonthDay) != LifeRules.YearOf(S.day));
        }

        /// <summary>A venue in one line — the same three shapes the MAIN screen
        /// quotes (strip, stage, circuit), because a booking is a commitment to
        /// drive the thing and the diary should describe it the way the launch
        /// screen does.</summary>
        public static string VenueSummary(TrackCatalog.TrackDef t) =>
            t.IsDragEvent
                ? (t.RaceMeters < 1000f
                      ? Mathf.RoundToInt(t.RaceMeters) + " m"
                      : (t.RaceMeters / 1000f).ToString("0.00") + " km")
                  + "  ·  " + t.dragLabel
            : (t.stage || t.IsCityRace)
                ? (t.RaceMeters / 1000f).ToString("0.0") + " km  ·  " +
                  (t.loop ? t.laps + (t.laps == 1 ? " lap" : " laps") : "point to point")
                : Mathf.RoundToInt(t.LengthM) + " m  ·  " + t.laps + " laps";

        /// <summary>Step the diary's venue, skipping the open city. Charlotte

        /// has no finish line, so a race booked there is an appointment that
        /// could never end — the same rule the delivery router keeps.</summary>
        void StepVenue(int step)
        {
            // Skipping the other edition's venues too: MAIN's diary cannot
            // write in a Charlotte race it has no scene for.
            calVenue = TrackCatalog.StepOffered(calVenue, step);
        }

        /// <summary>
        /// The evening paper.
        /// A shell around the classifieds, and it is a shell on purpose. The
        /// owner asked for the market to be reached "from Newspaper or Computer"
        /// rather than from a tab of its own, and they are right: a MARKET tab
        /// is a shop menu, whereas a used car in 1999 was something you found in
        /// a paper on a Saturday morning. It costs no slot to read — picking up
        /// the paper is not an activity — and there is nothing else in it yet.
        /// The other sections are named rather than hidden so the page reads as
        /// a paper with more to come rather than as one button in a frame.
        /// </summary>
        void BuildNews()
        {
            float y = -16f;
            MenuKit.Label(body, "THE CHARLOTTE HERALD", MenuKit.Head, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, ColW, bold: true);
            y -= 34f;
            MenuKit.Label(body, LifeRules.DateLabel(S.day) + "   ·   50c", 17,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, ColW, height: 24f);
            // A label's box hangs its full HEIGHT below the y it is given, so a
            // rule drawn 22 units under this one was drawn straight through it.
            // The masthead line is the only piece of chrome on this page; it has
            // to clear the type it underlines.
            y -= 34f;
            MenuKit.Rect(body, "Rule", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(ColL, y), new Vector2(ColW, 2f), MenuKit.Accent);
            y -= 28f;

            int forSale = S.newspaper != null ? S.newspaper.Count : 0;
            MenuKit.Button(body, "CLASSIFIEDS — CARS FOR SALE (" + forSale + ")",
                new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(Mathf.Min(ColW, 460f), 52f),
                () => { tab = "market"; Rebuild(); }, 18);
            y -= 64f;

            // The yard is an ADVERT, which is why it is in the paper and not on
            // the strip: a scrapyard in 1999 is a quarter-page in the back of
            // the classifieds with a phone number on it, and the strip is full
            // at eight anyway. Same shape as the classifieds above — a button
            // into a page — so the paper reads as two things you can act on
            // rather than one button and a frame.
            int onShelf = S.junkyard != null ? S.junkyard.Count : 0;
            MenuKit.Button(body, "JUNKYARD — USED PARTS (" + onShelf + ")",
                new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(Mathf.Min(ColW, 460f), 52f),
                () => { tab = "junkyard"; Rebuild(); }, 18);
            // 58, not 40: a MenuKit button is pivoted at the anchor it is given
            // and this page anchors at the TOP, so the button hangs its whole
            // 52 units DOWN from y — a 40-unit step printed the strapline
            // through the caption. Same trap as the masthead rule above, which
            // is why the classifieds button steps 64.
            y -= 58f;
            MenuKit.Label(body, "   " + Junkyard.YardName + " — U-PULL-IT · CASH ONLY · NO RETURNS",
                15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, ColW, height: 24f);
            y -= 34f;

            // SPORT is the BLACKLIST. It used to be a placeholder line — "see
            // the board at the meet" — and there was nothing to report, because
            // the ten names on the board did nothing until the player turned
            // up. They race each other every night now, so the paper has
            // results to print, and printing them here is how a player who has
            // not opened RIVALS all week still notices the order has changed
            // under them.
            // MOTORING is the CLUBS (v23): their races, their fixtures, and a
            // way in to who meets where.
            var clubWire = S.clubNews;
            if (clubWire != null && clubWire.Count > 0)
            {
                MenuKit.Label(body, "MOTORING — the clubs:", 17, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, ColW);
                y -= 26f;
                for (int i = clubWire.Count - 1, shown = 0; i >= 0 && shown < 2; i--, shown++)
                {
                    MenuKit.FitOneLine(MenuKit.Label(body, "   " + Clip(clubWire[i], 60), 17, new Vector2(0.5f, 1f),
                        new Vector2(ColL, y), TextAnchor.MiddleLeft, Color.white, ColW), ColW);
                    y -= 24f;
                }
            }
            else
            {
                MenuKit.Label(body, "MOTORING — nothing filed this week.", 17,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, ColW);
                y -= 26f;
            }
            y -= 6f;
            MenuKit.Button(body, Clubs.Mine(S).Count > 0 ? "YOUR CLUBS (" + Clubs.Mine(S).Count + ")" : "CAR CLUBS — WHO MEETS WHERE",
                new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(Mathf.Min(ColW, 460f), 52f),
                () => { tab = "club"; clubView = ""; Rebuild(); }, 18);
            y -= 64f;
            var wire = S.blNews;
            if (wire != null && wire.Count > 0)
            {
                MenuKit.Label(body, "SPORT — off the street:", 17, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, ColW);
                y -= 26f;
                for (int i = wire.Count - 1, shown = 0; i >= 0 && shown < 3; i--, shown++)
                {
                    MenuKit.Label(body, "   " + Clip(wire[i], 60), 17, new Vector2(0.5f, 1f),
                        new Vector2(ColL, y), TextAnchor.MiddleLeft, Color.white, ColW);
                    y -= 24f;
                }
            }
            else
            {
                MenuKit.Label(body, "SPORT — quiet week on the board.", 17,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, ColW);
                y -= 26f;
            }
            // The real forecast, not the one the placeholder always printed:
            // "clear, cold, dry roads after dark" read as a lie in July, and
            // the save has known the day's weather since the seasons landed.
            // And since the weather layers (2026-10-25) the sky, the ground
            // and the three temperatures at home this block - two short
            // lines, the menus' no-clip rule.
            var wx = Seasons.At(S.day, TimeOfDay.ForSlot(S.slotIndex, S.day), "Charlotte");
            MenuKit.Label(body, "WEATHER — " + Seasons.SkyLine(wx) + ", " +
                    Seasons.Of(S.day).ToString().ToUpperInvariant(), 17,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, ColW);
            y -= 26f;
            MenuKit.Label(body, Seasons.TempLine(wx, hiLo: true), 17,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, ColW);
            y -= 26f;
        }

        /// <summary>
        /// The salvage yard: three shelves on three clocks, and what each pull
        /// would cost and do TO THE CAR YOU ARE DRIVING.
        ///
        /// Quoted against the active car rather than shown as a bare price
        /// list, because neither number on a used part means anything without
        /// one — a service part's price scales with the car and a hardware
        /// pull has no price at all until it knows what stage it is serving.
        /// That is also what lets a row say "you are past this" instead of
        /// selling you something that would do nothing.
        /// </summary>
        void BuildJunkyard()
        {
            float y = -16f;
            var car = S.ActiveCar;
            var spec = car != null ? CarCatalog.Get(car.specId) : null;

            MenuKit.Label(body, Junkyard.YardName, 20, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, 600f, bold: true);
            MenuKit.Label(body, LifeRules.DateLabel(S.day), 15, new Vector2(0.5f, 1f),
                new Vector2(ColR, y), TextAnchor.MiddleRight, MenuKit.Dim, ColW * 0.4f);
            y -= 30f;
            MenuKit.Label(body, car != null
                    ? "quoting for " + car.displayName + "  ·  skill " +
                      Mathf.RoundToInt(S.mechSkill) + "  ·  you fit it yourself"
                    : "no car — anything here goes on your shelf as a spare",
                15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                car != null ? MenuKit.Dim : MenuKit.Bad, ColW, height: 24f).raycastTarget = false;
            y -= 30f;
            RelationsDealLine("junkyard", ref y);   // why the prices are what they are (round RELATIONS)
            MenuKit.Rect(body, "Rule", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(ColL, y), new Vector2(ColW, 2f), MenuKit.Accent);
            y -= 26f;

            for (int sh = 0; sh < Junkyard.ShelfNames.Length; sh++)
            {
                var shelf = (Junkyard.Shelf)sh;
                var rows = Junkyard.OnShelf(S, shelf);
                // Height 26 and NOT a raycast target. A label's box is 40 tall
                // by default and hangs its full height below y, so a 30-unit
                // step put an invisible, clickable rectangle over the top ten
                // units of the first row's button — a shelf heading eating
                // presses meant for the part under it.
                MenuKit.Label(body, Junkyard.ShelfNames[sh] + "   (" + rows.Count + "/" +
                        Junkyard.SlotsOn(shelf) + ")",
                    18, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Accent, ColW, height: 26f, bold: true).raycastTarget = false;
                y -= 30f;

                if (rows.Count == 0)
                {
                    MenuKit.Label(body, "   picked clean. Something turns up.", 15,
                        new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                        MenuKit.Dim, ColW, height: 24f);
                    y -= 34f;
                    continue;
                }
                foreach (var part in rows) DrawYardRow(car, spec, part, ref y);
                y -= 10f;
            }

            // The shelves are the yard's RACKED stock, read from the advert.
            // The cars in the compound are a different shop and they are not on
            // this page — walk the rows for those. Saying so matters: driving
            // to the yard used to open this page, and a page of tidy priced
            // rows is the opposite of what a salvage yard is for.
            y -= 8f;
            // round MENU-OPEN: a paragraph (it was one line, cut by the screen's edge at 4:3).
            MenuKit.Para(body,
                "This is what the yard has already pulled and racked. What is " +
                "still bolted to the shells in the compound is yours to find — " +
                "drive out and walk the rows.",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), out float rackedH,
                TextAnchor.UpperLeft, MenuKit.Dim, ColW);
            y -= rackedH + 12f;
            JunkBlock(ref y);   // R0c: JUNK IT
            if (HomeMenu.On) ExitRow(ref y, "BACK", GoBack);   // the paper is on the computer: back to the phone
            else ExitRow(ref y, "BACK TO THE PAPER", () => { tab = "news"; Rebuild(); });
        }

        /// <summary>One pull on the shelf: what it is and how rough, what it
        /// would do to your car, and one button carrying the price — or, when
        /// it cannot be bought, the reason, on a dead button rather than on no
        /// button at all. The gate is information: "needs skill 45" is what
        /// tells a player mechanical skill is worth raising.</summary>
        void DrawYardRow(OwnedCar car, CarSpec spec, YardPart part, ref float y)
        {
            var q = Junkyard.GetQuote(S, car, spec, part);
            int daysLeft = Mathf.Max(0, part.expiresDay - S.day);
            string grade = Junkyard.GradeWord(part.grade);

            // The whole row is the button, the way a classified listing is, so
            // there is one target per part rather than a caption and a hit box
            // that disagree about where the part ends.
            // A part that cannot go on THIS car is still a part (v24): the row
            // keeps it as a spare instead of refusing it.
            bool keepOnly = !q.available;
            int keepPrice = Junkyard.RackKeepPrice(part);
            bool usable = keepOnly ? S.money >= keepPrice && !Spares.Full(S)
                                   : S.money >= q.price;
            var captured = part;
            // round MENU-OPEN: the row's second line, measured before the row is
            // made. It ran past the row's right end at 4:3 for a spare that also
            // carries a fault risk; a line that does not fit now wraps onto a
            // second line and the row is that much taller. Never cut.
            string riskWords = q.risk > 0 ? "  ·  " + q.risk + "% it brings something with it" : "";
            string detail = (keepOnly ? "not for this car (" + (q.blockedReason ?? "no car") + ") - a spare for the shelf"
                                      : (q.effect ?? part.label) + "  ·  " + q.days + "d to fit") + riskWords +
                            "  ·  " + part.donorHint + "  ·  " + daysLeft + "d left";
            float detailW = ColW - 28f;
            bool detailWraps = EvTextW(detail, MenuKit.MinLabelSize, false) > detailW - 4f;
            float rowH = detailWraps ? 84f : 56f;
            var row = MenuKit.Button(body, "", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, ColW), y), new Vector2(ColW, rowH),
                usable ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string err = keepOnly
                        ? Junkyard.BuyToShelf(S, captured)
                        : Junkyard.Buy(S, S.ActiveCar,
                            S.ActiveCar != null ? CarCatalog.Get(S.ActiveCar.specId) : null, captured);
                    LifeSimManager.Save();
                    Rebuild();
                    Toast(err ?? (captured.label + (keepOnly ? " — on your shelf at home" : " — home in the boot")));
                }) : null, 14,
                usable ? (Color?)null : MenuKit.BtnBgDisabled);
            // Named after the PART, because the caption is empty and MenuKit
            // names a button after its caption. Twelve rows all called "Btn_"
            // is twelve rows the cursor-restore cannot tell apart, so every
            // purchase would throw the cursor back to the top of the yard —
            // which is the same complaint that put CaptureNavCursor here in the
            // first place, on a page where it costs the most.
            row.gameObject.name = "Btn_yard_" + part.shelf + "_" + part.label;

            // Explicit heights on both lines, and they sum to the row. A label
            // hangs its FULL height below the y it is given, and the default is
            // 40 — two of those in a 56-unit row put the detail line ten units
            // into the row underneath, which reads as a tight page rather than
            // as the overlap it is.
            MenuKit.Label(body, part.label + "   [" + grade + "]", 16, new Vector2(0.5f, 1f),
                new Vector2(ColL + 14f, y - 8f), TextAnchor.MiddleLeft,
                part.grade >= 70 ? MenuKit.Good : part.grade >= 40 ? Color.white : MenuKit.Bad,
                ColW * 0.62f, height: 26f).raycastTarget = false;

            // Price on the right of the headline, where a price belongs, and
            // the refusal in its place when there is one — the row still has to
            // say something about money or the player cannot tell a part they
            // cannot afford from one that does not fit.
            MenuKit.Label(body,
                (Junkyard.IsHeld(S, part) ? "HELD FOR YOU  ·  " : "") +   // round MENU-OPEN
                (q.available ? MenuKit.Money(q.price) + (S.money >= q.price ? "" : "  (short)")
                            : "KEEP " + MenuKit.Money(keepPrice) + (S.money >= keepPrice ? "" : "  (short)")),
                16, new Vector2(0.5f, 1f), new Vector2(ColR - 14f, y - 8f),
                TextAnchor.MiddleRight,
                Junkyard.IsHeld(S, part) && usable ? MenuKit.Good : usable ? MenuKit.Accent : MenuKit.Bad,
                ColW * 0.36f, height: 26f).raycastTarget = false;

            if (detailWraps)
                MenuKit.Para(body, detail, 13, new Vector2(0.5f, 1f), new Vector2(ColL + 14f, y - 34f), out float _,
                    TextAnchor.UpperLeft, q.risk >= 20 ? MenuKit.Bad : MenuKit.Dim, detailW).raycastTarget = false;
            else
                MenuKit.Label(body, detail,
                    13, new Vector2(0.5f, 1f), new Vector2(ColL + 14f, y - 34f),
                    TextAnchor.MiddleLeft, q.risk >= 20 ? MenuKit.Bad : MenuKit.Dim,
                    detailW, height: 22f).raycastTarget = false;
            y -= rowH + 8f;
        }

        // =================== the settings menu (2026-10-04) ===================
        SettingsPanel settings;
        Button tabBack;

        /// <summary>
        /// One door to the settings menu. It was a row of its page names, and
        /// pressing one opened the same row again on top (owner, 2026-11-06).
        /// </summary>
        void SettingsDoors(ref float y)
        {
            MenuKit.Button(body, "GAME SETTINGS", new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(Mathf.Min(ColW, 460f), 52f), () => OpenSettings((SettingsTab)0), MenuKit.Small)
                .name = "Btn_options";
            y -= 66f;
        }

        void OpenSettings(SettingsTab at)
        {
            if (settings == null)
            {
                settings = gameObject.AddComponent<SettingsPanel>();
                // Back onto the button that opened the page, or the pad comes
                // home to nothing selected.
                settings.onClosed = () =>
                {
                    if (this == null || body == null) return;
                    var b = body.Find("Btn_options");
                    if (b != null) MenuNav.Select(b.GetComponent<Selectable>());
                };
            }
            settings.Open(at);
        }

        /// <summary>
        /// Settings, in the one place a player can reach without being in a car.
        ///
        /// The settings themselves are the four-tab settings menu
        /// (<see cref="SettingsPanel"/>), the same one the pause menu opens -
        /// the pause menu only exists inside a race, and the walk-in scenes
        /// have no menu at all, so this is the door to it outside a car.
        /// </summary>
        void BuildOptions()
        {
            float y = -14f;
            PageHeader(ref y, "OPTIONS");

            SettingsDoors(ref y);

            // The meta: the career itself, and the test switch. Both were on the
            // launch screen and neither belonged there — one is pressed once
            // ever and the other is pressed never, and MAIN is the page that has
            // to fit a phone without scrolling.
            MenuKit.Rect(body, "Rule", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(ColL, y), new Vector2(ColW, 2f), MenuKit.Line);
            y -= 26f;
            BuildDebugBlock(ref y);
            BuildStartOverBlock(ref y);
        }

        /// <summary>
        /// The classifieds, plus your own garage as a sell list. Listings expire

        /// after a few days, so this is a page worth checking rather than a shop
        /// that is always the same.
        /// </summary>
        void BuildMarket()
        {
            float y = -16f;
            MenuKit.Label(body, "CLASSIFIEDS — " + LifeRules.DateLabel(S.day), 20,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, 600f, bold: true);
            MenuKit.Label(body, "CREDIT " + S.creditScore + " (" +
                    CarMarket.CreditTier(S.creditScore).name + ")   ·   GARAGE " +
                    S.cars.Count + "/" + Room.GarageSlots(S),
                15, new Vector2(0.5f, 1f), new Vector2(ColR, y), TextAnchor.MiddleRight,
                MenuKit.Dim, ColW * 0.55f);
            y -= 34f;

            // A conversation LEFT OPEN is the first thing on the page. Backing
            // out of a viewing has never thrown the visit away — the faults
            // found, the price talked down, all of it stays on the save — but
            // there was no door back to it, so it READ as lost ("I lose the
            // option to view/discuss the car"). This is the door back.
            var open = Viewings.ByKey(S, S.activeViewing);
            if (open != null && open.car != null && Viewings.ListingFor(S, open) != null)
            {
                MenuKit.Button(body, "BACK TO THE SELLER — " +
                        Clip(open.car.displayName.ToUpperInvariant(), 26),
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, ColW), y),
                    new Vector2(ColW, 46f),
                    () => { tab = "viewing"; Rebuild(); }, 15,
                    new Color(0.45f, 0.75f, 1f, 0.22f));
                y -= 54f;
            }

            if (S.newspaper.Count == 0)
            {
                MenuKit.Label(body, "Nothing for sale today. Sleep and check again.", 16,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, 700f);
                y -= 34f;
            }
            foreach (var listing in S.newspaper)
            {
                var captured = listing;
                int daysLeft = Mathf.Max(0, listing.expiresDay - S.day);
                MenuKit.Button(body, "", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, ColW), y),
                    new Vector2(ColW, 54f),
                    () => { buyTarget = captured; buyFrom = "market"; tab = "buy"; Rebuild(); }, 14);
                MenuKit.Label(body, (listing.isNew ? "NEW  " : "") + listing.displayName, 16,
                    new Vector2(0.5f, 1f), new Vector2(ColL + 14f, y - 8f), TextAnchor.MiddleLeft,
                    listing.isNew ? MenuKit.Good : Color.white, ColW - 28f).raycastTarget = false;
                MenuKit.Label(body, MenuKit.Money(listing.price) + "  ·  " +
                        listing.odoMiles.ToString("N0") + " mi  ·  cond " + listing.cond +
                        (listing.problem.Length > 0 ? "  ·  " + listing.problem : "") +
                        "  ·  " + daysLeft + "d left",
                    13, new Vector2(0.5f, 1f), new Vector2(ColL + 14f, y - 32f), TextAnchor.MiddleLeft,
                    listing.problem.Length > 0 ? MenuKit.Bad : MenuKit.Dim,
                    ColW - 28f).raycastTarget = false;
                y -= 62f;
            }

            // ---- your garage: switch, advertise, quick-sell ----
            //
            // Continues DOWN the same column rather than sitting in a second one
            // beside the listings. The two-column version needed a canvas wider
            // than a phone has: the listings ran to +104 units and this started
            // at +120, so on a handheld they were one long car name from
            // overlapping. The body scrolls now, so length is free and width is
            // not.
            float sy = y - 24f;
            MenuKit.Label(body, "YOUR GARAGE", 18, new Vector2(0.5f, 1f),
                new Vector2(ColL, sy), TextAnchor.MiddleLeft, MenuKit.Accent, 400f, bold: true);
            sy -= 32f;
            foreach (var car in S.cars)
            {
                var captured = car;
                bool active = car.id == S.activeCar;
                var ad = S.carAds.Find(a => a.carId == car.id);
                MenuKit.Label(body, (active ? "> " : "  ") + car.displayName, 15,
                    new Vector2(0.5f, 1f), new Vector2(ColL, sy), TextAnchor.MiddleLeft,
                    active ? MenuKit.Accent : Color.white, 500f);
                sy -= 22f;
                MenuKit.Label(body, "worth " + MenuKit.Money(CarMarket.CarValue(car)) +
                        (CarMarket.LoanPayoff(S, car.id) > 0
                            ? "  ·  owes " + MenuKit.Money(CarMarket.LoanPayoff(S, car.id)) : ""),
                    13, new Vector2(0.5f, 1f), new Vector2(ColL, sy), TextAnchor.MiddleLeft,
                    MenuKit.Dim, 500f);
                sy -= 26f;

                if (!active)
                {
                    MenuKit.Button(body, "DRIVE", new Vector2(0.5f, 1f),
                        new Vector2(MenuKit.ColLeft(ColL, 120f), sy),
                        new Vector2(120f, 34f), () =>
                        {
                            S.activeCar = captured.id;
                            LifeSimManager.Save(); Rebuild();
                            Toast("now driving " + captured.displayName);
                        }, 13);
                }
                if (ad != null && ad.offerAmount > 0)
                {
                    MenuKit.Button(body, "ACCEPT " + MenuKit.Money(ad.offerAmount),
                        new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL + 132f, 190f), sy), new Vector2(190f, 34f),
                        () =>
                        {
                            string err = CarMarket.AcceptOffer(S, ad);
                            LifeSimManager.Save(); Rebuild();
                            Toast(err ?? "sold");
                        }, 13, new Color(0.4f, 1f, 0.5f, 0.22f));
                }
                else if (ad != null)
                {
                    MenuKit.Label(body, "listed " + MenuKit.Money(ad.askPrice) +
                            " — " + ad.daysListed + "d, no offer yet",
                        13, new Vector2(0.5f, 1f), new Vector2(ColL + 132f, sy - 8f),
                        TextAnchor.MiddleLeft, MenuKit.Dim, 320f);
                }
                else if (S.cars.Count > 1)
                {
                    MenuKit.Button(body, "ADVERTISE", new Vector2(0.5f, 1f),
                        new Vector2(MenuKit.ColLeft(ColL + 132f, 150f), sy), new Vector2(150f, 34f), () =>
                        {
                            string err = CarMarket.ListForSale(S, captured);
                            LifeSimManager.Save(); Rebuild();
                            Toast(err ?? "listed for sale");
                        }, 13);
                    // R0c: selling to the trade is Crestline's, by a visit (Room.TradeIn).
                    if (!Room.TradeInOn)
                    MenuKit.Button(body, "QUICK-SELL 50%", new Vector2(0.5f, 1f),
                        new Vector2(MenuKit.ColLeft(ColL + 294f, 180f), sy), new Vector2(180f, 34f), () =>
                        {
                            string err = CarMarket.QuickSell(S, captured);
                            LifeSimManager.Save(); Rebuild();
                            Toast(err ?? "sold");
                        }, 13);
                }
                sy -= 46f;
            }
        }

        /// <summary>Listing detail: the spec sheet and the ways to pay for it.</summary>
        void BuildBuyDetail()
        {
            if (buyTarget == null) { tab = "market"; Rebuild(); return; }
            // THE HOUSE MENU (owner, 2026-12-13, PC113: "player should never have to
            // scroll down to see options off screen"): the advert on one screen,
            // the car on the left, its words and GO AND SEE IT / BACK on the right
            // (LifeHomeScreen.Desktop.cs). LAB OFF: the page below, as it was.
            if (HomeMenu.On) { BuildAdvertOneScreen(); return; }
            var listing = buyTarget;
            var spec = CarCatalog.Get(listing.specId);
            float y = -20f;

            MenuKit.Label(body, listing.displayName, 24, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, 820f, bold: true);
            y -= 40f;
            // Shorter than the garage's: the buy page is a wall of numbers and
            // the car is one of them, not the whole page.
            DrawCarView(spec, ref y, 160f);
            if (spec != null)
            {
                MenuKit.Label(body, CarSpec.ToHp(spec.hp) + " hp  ·  " + spec.kg + " kg  ·  " + spec.drv +
                        " · " + DriveSide.Label(spec.id) +
                        "  ·  " + spec.gears + "-speed  ·  " + spec.modelYear +
                        "  ·  " + Mathf.RoundToInt(SpeedUnits.FromKmh(spec.topSpeedMps * 3.6f)) +
                            SpeedUnits.Suffix,
                    16, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    Color.white, 820f);
                y -= 26f;
                // The engine line. Every car in here wears the same body, so
                // what it IS mechanically — layout, boost, how far it can be
                // taken — is the only thing distinguishing one listing from the
                // next, and it is also what the buyer is actually shopping for.
                string boost = spec.IsTurbo ? "turbo" : spec.IsSupercharged ? "supercharged"
                                                                            : "naturally aspirated";
                string engine = string.IsNullOrEmpty(spec.eType) ? "engine" : spec.eType;
                MenuKit.Label(body, engine + (spec.dispCc > 0 ? "  ·  " + spec.dispCc + "cc" : "") +
                        "  ·  " + boost + (spec.IsBuiltToTune ? "  ·  " + Upgrades.AlreadyBuilt(spec).ToLowerInvariant()
                                                           : "  ·  builds to " + CarSpec.ToHp(spec.builtHp) + " hp"),
                    15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, 820f);
                y -= 30f;
            }
            MenuKit.Label(body, listing.odoMiles.ToString("N0") + " miles  ·  condition " +
                    listing.cond + "  ·  asking " + MenuKit.Money(listing.price),
                16, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, 820f);
            y -= 30f;
            if (listing.problem.Length > 0)
            {
                MenuKit.Label(body, "! SELLER DISCLOSES: " + listing.problem +
                        " — priced 45% under book, and you will be fixing it.",
                    15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Bad, 820f);
                y -= 30f;
            }
            y -= 12f;

            // Quoted against the NEGOTIATED price when the player has already
            // been to see it. Otherwise a deal talked down on the driveway
            // would be a smaller cash payment and the same monthly one, which
            // is a loan against a price nobody agreed to.
            var visit = Viewings.Find(S, listing);
            // THE HOUSE MENU (owner, 2026-12-13: "I'd like car purchases ... to
            // be done in person (on-site) not over computer or phone"): the
            // advert is not a till. The car is bought at the seller's, on the
            // viewing page GO AND SEE IT opens. LAB OFF: bought here, as before.
            var buyOpts = visit != null ? Viewings.FinanceFor(S, visit) : CarMarket.FinanceOptions(S, listing);
            if (HomeMenu.On)
            {
                buyOpts = new System.Collections.Generic.List<CarMarket.FinanceOption>();
                MenuKit.Label(body, "You buy it at the seller's, in person: GO AND SEE IT.", 15, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, ColW, height: 26f);
                y -= 34f;
            }
            foreach (var opt in buyOpts)
            {
                var captured = opt;
                bool afford = S.money >= opt.downPayment && S.cars.Count < Room.GarageSlots(S);
                string label = opt.isCash
                    ? "CASH — " + MenuKit.Money(opt.downPayment)
                    : opt.label + " — " + MenuKit.Money(opt.downPayment) + " down, " +
                      MenuKit.Money(opt.monthlyPayment) + "/mo";
                MenuKit.Button(body, label, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, Mathf.Min(660f, ColW)), y),
                    new Vector2(Mathf.Min(660f, ColW), 48f),
                    afford ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = CarMarket.Buy(S, listing, captured);
                        LifeSimManager.Save();
                        if (err == null) { buyTarget = null; tab = "market"; }
                        Rebuild();
                        Toast(err ?? ("bought the " + listing.displayName));
                    }) : null, 16, afford ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 58f;
            }

            if (S.cars.Count >= Room.GarageSlots(S))
            {
                MenuKit.Label(body, "Garage is full (" + Room.GarageSlots(S) +
                        " slot" + (Room.GarageSlots(S) == 1 ? "" : "s") + "). Sell something first.",
                    15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Bad, 820f);
                y -= 30f;
            }

            // ---- go and look at it ----
            //
            // The advert is a photograph and a phone number. Everything that
            // separates a good used car from a bad one is a thing you find
            // standing next to it, so this is the row that matters on this
            // page: it drives you over there, spends the afternoon, and hands
            // you the walk-round, the keys and the conversation.
            //
            // Lot cars are excluded on purpose — the dealership is a PLACE in
            // town and you go and see those by driving to it.
            bool paper = S.newspaper.Contains(listing);
            if (paper)
            {
                var target = listing;
                MenuKit.Button(body, "GO AND SEE IT  (an afternoon)", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, Mathf.Min(660f, ColW)), y),
                    new Vector2(Mathf.Min(660f, ColW), 48f),
                    () => DriveToSeller(target), 16);
                y -= 58f;
            }

            MenuKit.Button(body, "BACK", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, 200f), y - 8f),
                new Vector2(200f, 44f),
                () => { buyTarget = null; tab = buyFrom; Rebuild(); }, 16);
        }

        /// <summary>Which list the open listing came out of, so BACK from the
        /// detail page returns to the page the player was reading.</summary>
        string buyFrom = "market";

        /// <summary>
        /// Drive over and look at it. Opens the visit (which is where the car's
        /// real faults are rolled), spends the afternoon, and loads the
        /// seller's driveway.
        /// </summary>
        void DriveToSeller(CarListing listing)
        {
            var v = Viewings.Open(S, listing, "paper");
            string err = Viewings.Arrive(S, v);
            if (err != null) { Toast(err); return; }
            // Arriving spends a slot, and spending the last slot of the night
            // rolls the calendar — which sweeps expired adverts. Turning up on
            // the day a listing dies is a real outcome and worth saying out
            // loud, but it is not a reason to load a scene with nothing in it.
            if (Viewings.ListingFor(S, v) == null)
            {
                S.activeViewing = "";
                LifeSimManager.Save();
                Rebuild();
                Toast("you got there and it had already gone");
                return;
            }
            S.activeViewing = v.key;
            buyTarget = null;
            LifeSimManager.Save();

            // Clamped, because a bad index reaching LoadScene is a black screen
            // with no error at all — the guard PizzaShift carries for the same
            // reason. Falling back to the menu page means a build without the
            // scene still lets the player do the deal, just without the drive.
            int idx = TrackCatalog.SellerLotSceneIndex;
            if (idx <= 0 || idx >= SceneManager.sceneCountInBuildSettings)
            {
                tab = "viewing"; Rebuild();
                return;
            }
            SceneGate.Load(idx);
        }

        // =================== looking at somebody else's car ===================
        /// <summary>
        /// The seller's driveway, as a screen: what you can see, what you have
        /// found, and the five things you can do about it.
        ///
        /// The five rows are RG2's private-seller overlay, in its order —
        /// PURCHASE, HAGGLE, INSPECT, TEST DRIVE, WALK AWAY — because that
        /// order is what makes the screen readable: the thing you came to do
        /// first, then the two ways to pay less for it, then the way out.
        /// </summary>
        void BuildViewing()
        {
            var v = Viewings.ByKey(S, S.activeViewing);
            if (v == null || v.car == null)
            {
                tab = "market"; Rebuild(); return;
            }
            var listing = Viewings.ListingFor(S, v);
            var spec = CarCatalog.Get(v.car.specId);
            bool lot = v.source == "lot";

            float y = -16f;
            MenuKit.Label(body, (lot ? "ON THE LOT — " : "PRIVATE SELLER — ") +
                v.car.displayName, 20, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, 820f, bold: true);
            y -= 34f;

            if (listing == null)
            {
                MenuKit.Label(body, "The advert has gone. Somebody else got there first.",
                    16, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Bad, 820f);
                y -= 40f;
                MenuKit.Button(body, "BACK TO THE PAPER", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, 320f), y), new Vector2(320f, 46f),
                    () => { S.activeViewing = ""; tab = "market"; Rebuild(); }, 16);
                return;
            }

            DrawCarView(spec, ref y, 160f);

            MenuKit.Label(body, v.car.odoMiles.ToString("N0") + " miles   ·   condition " +
                    listing.cond + "   ·   asking " + MenuKit.Money(v.askPrice),
                16, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, 820f);
            y -= 28f;

            // The one number the whole page is about. Green when it has moved,
            // because a price that has come down is the reward for the work.
            MenuKit.Label(body, "THEY WILL TAKE " + MenuKit.Money(v.offerPrice) +
                    (v.offerPrice < v.askPrice
                        ? "   (" + MenuKit.Money(v.askPrice - v.offerPrice) + " under the ad)"
                        : ""),
                18, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                v.offerPrice < v.askPrice ? MenuKit.Good : Color.white, 820f, bold: true);
            y -= 32f;

            int known = Viewings.KnownFaults(v);
            MenuKit.Label(body, known == 0
                    ? (v.lookedOver || v.testDrove
                        ? "Nothing wrong that you have found."
                        : "You have not looked at it yet.")
                    : known + (known == 1 ? " problem" : " problems") + " out in the open:",
                15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                known == 0 ? MenuKit.Dim : MenuKit.Bad, 820f);
            y -= 26f;
            foreach (var f in FaultView.KnownList(v.car))
            {
                string fx = S.debugMode ? FaultCatalog.EffectSummary(f.id) : "";   // R0b: no effect numbers
                MenuKit.Label(body, "  - " + f.label + "   " + MenuKit.Money(f.cost) +
                        " to put right" + (fx.Length > 0 ? "   ·   " + fx : ""),
                    14, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, 820f);
                y -= 24f;
            }
            y -= 10f;

            float bw = Mathf.Min(660f, ColW);
            float bx = MenuKit.ColLeft(ColL, bw);

            // ---- buy ----
            foreach (var opt in Viewings.FinanceFor(S, v))
            {
                var captured = opt;
                bool afford = S.money >= opt.downPayment && S.cars.Count < Room.GarageSlots(S);
                string label = opt.isCash
                    ? "BUY IT — " + MenuKit.Money(v.offerPrice) + " CASH"
                    : opt.label + " — " + MenuKit.Money(opt.downPayment) + " down, " +
                      MenuKit.Money(opt.monthlyPayment) + "/mo";
                MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(bx, y),
                    new Vector2(bw, 46f),
                    afford ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = Viewings.Adopt(S, v, captured);
                        LifeSimManager.Save();
                        if (err == null) { S.activeViewing = ""; tab = "garage"; }
                        Rebuild();
                        Toast(err ?? ("bought the " + v.car.displayName));
                    }) : null, 16, afford ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 52f;
            }
            // R0c: off Crestline's lot, the appraised car can go in part exchange.
            PartExchangeRows(v, bx, bw, ref y);

            // ---- haggle ----
            // The label says when the player is holding cards: every access
            // refusal banked on the visit makes this press likelier to land
            // and worth more — see Viewing.leverage.
            MenuKit.Button(body,
                v.haggled ? "THEY HAVE SAID THEIR PIECE TODAY"
                : v.leverage > 0 ? "HAGGLE — PRESS THE ADVANTAGE" : "HAGGLE",
                new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 44f),
                v.haggled ? null : (UnityEngine.Events.UnityAction)(() =>
                {
                    string msg = Viewings.Haggle(S, v);
                    LifeSimManager.Save(); Rebuild(); Toast(msg);
                }), 16, v.haggled ? MenuKit.BtnBgDisabled : (Color?)null);
            y -= 50f;

            // ---- the walk-round ----
            bool lookedToday = Viewings.LookedOverToday(S, v);   // HIDDEN-1222: another day, another look
            MenuKit.Button(body, lookedToday ? "YOU HAVE LOOKED IT OVER" : v.lookedOver ? "LOOK IT OVER AGAIN" : "LOOK IT OVER",
                new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 44f),
                lookedToday ? null : (UnityEngine.Events.UnityAction)(() =>
                {
                    int n = Viewings.LookOver(S, v);
                    LifeSimManager.Save(); Rebuild();
                    Toast(n == 0 ? "looks clean from the outside"
                                 : n + (n == 1 ? " problem found" : " problems found"));
                }), 16, lookedToday ? MenuKit.BtnBgDisabled : (Color?)null);
            y -= 50f;

            // ---- under it properly ----
            // The full component map, on somebody else's car. It works because
            // the visit carries a real OwnedCar — which is the entire reason
            // the phantom exists rather than a handful of fields on a listing.
            MenuKit.Button(body, "GET UNDER IT  (the full inspection)",
                new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 44f),
                () =>
                {
                    Inspection.Enter(S, v.car);
                    inspectCarId = v.car.id;
                    LifeSimManager.Save();
                    tab = "inspect"; Rebuild();
                }, 16);
            y -= 50f;

            // ---- the keys ----
            // The dealership hands them over (the salesman rides along, at the
            // owner's instruction — test drives are half the point of a lot).
            // A PRIVATE seller is a person, and a person can say no: that no
            // is permanent for the visit, and it is worth money in the haggle,
            // because a car you were not allowed to drive is a car priced on
            // trust — 21 of the 36 used-car faults only show up at speed.
            bool canDrive = v.car.fuel > 5f;
            if (v.driveRefused)
            {
                MenuKit.Button(body, "NO TEST DRIVE — THEY SAID SO",
                    new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 46f),
                    null, 16, MenuKit.BtnBgDisabled);
                y -= 52f;
                MenuKit.Label(body,
                    "\"Not insured for strangers.\" A no like that is worth money in the haggle.",
                    14, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Bad, 820f);
                y -= 30f;
            }
            else
            {
                // R0b: one test drive per visit-day (PSX_FAULT_FELT=0: any number).
                bool droveToday = Viewings.DriveRefusedToday(S, v) != null;
                if (droveToday) canDrive = false;
                MenuKit.Button(body,
                    droveToday ? "DRIVEN TODAY — AGAIN TOMORROW"
                    : v.testDrove ? "TEST DRIVE IT AGAIN" : "TEST DRIVE IT",
                    new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 46f),
                    canDrive ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        if (!Viewings.AskTestDrive(S, v))
                        {
                            LifeSimManager.Save(); Rebuild();
                            Toast("they will not hand a stranger the keys — that is leverage now");
                            return;
                        }
                        StartTestDrive(v);
                    }) : null,
                    16, canDrive ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 52f;
                MenuKit.Label(body, droveToday
                        ? "You have had it out today."
                        : !canDrive
                        ? "There is not enough fuel in it to go anywhere."
                        : lot
                            ? "The salesman rides along. Nothing you do out there is banked."
                            : "Some things only show up at speed. Nothing you do out there is banked.",
                    14, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, 820f);
                y -= 30f;
            }

            // ---- NAME WHAT YOU FELT (R0b) ----
            // After the day's drive the player may tell the seller what they
            // felt, from one fixed list (the same chips for every car). A true
            // claim brings the price down, naming nothing; a false one ends the
            // haggle for the day. Saying nothing costs nothing.
            if (Viewings.ClaimsOpen(S, v))
            {
                MenuKit.Label(body, "NAME WHAT YOU FELT", 15, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, 400f, bold: true);
                y -= 30f;
                float cw = (bw - 8f) / 2f;
                for (int i = 0; i < FaultSymptoms.Chips.Length; i++)
                {
                    int chip = i;
                    bool said = (v.saidChips & (1 << chip)) != 0;
                    float cx = MenuKit.ColLeft(ColL + (i % 2) * (cw + 8f), cw);   // buttons sit by their centre
                    MenuKit.Button(body, FaultSymptoms.Chips[chip], new Vector2(0.5f, 1f),
                        new Vector2(cx, y), new Vector2(cw, 40f),
                        said ? null : (UnityEngine.Events.UnityAction)(() =>
                        {
                            string msg = Viewings.Claim(S, v, chip);
                            LifeSimManager.Save(); Rebuild(); Toast(msg);
                        }), 14, said ? MenuKit.BtnBgDisabled : (Color?)null);
                    if (i % 2 == 1 || i == FaultSymptoms.Chips.Length - 1) y -= 46f;
                }
                y -= 6f;
            }

            // ---- the way out, with a hand on the door ----
            // Leaving by accident was the reported wound ("I lose the option
            // to view/discuss the car"), so giving up is TWO presses: arm,
            // then confirm — with the safe row first for a pad player.
            if (walkAwayArmed == v.key)
            {
                MenuKit.Label(body,
                    "Give up on this car? What you have found stays in your notebook while the ad runs.",
                    14, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Bad, 820f);
                y -= 28f;
                MenuKit.Button(body, "KEEP TALKING", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, 280f), y), new Vector2(280f, 44f),
                    () => { walkAwayArmed = null; Rebuild(); }, 16);
                y -= 50f;
                MenuKit.Button(body, "YES — WALK AWAY", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, 280f), y), new Vector2(280f, 44f),
                    () =>
                    {
                        // The visit STAYS in the save. Everything found on it
                        // is knowledge the player paid an afternoon for, and
                        // coming back tomorrow to a car whose problems had
                        // been forgotten would make going the first time
                        // pointless.
                        walkAwayArmed = null;
                        S.activeViewing = "";
                        LifeSimManager.Save();
                        tab = lot ? "dealer" : "market"; Rebuild();
                    }, 16, new Color(0.45f, 0.16f, 0.16f, 1f));
            }
            else
            {
                MenuKit.Button(body, "WALK AWAY", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, 280f), y), new Vector2(280f, 44f),
                    () =>
                    {
                        walkAwayArmed = v.key;
                        focusAfterRebuild = "KEEP TALKING";
                        Rebuild();
                    }, 16);
            }
        }

        /// <summary>The viewing whose WALK AWAY is one press from happening.
        /// Keyed to the visit rather than a bool so a stale arm cannot carry
        /// from one car's page onto another's.</summary>
        string walkAwayArmed;

        /// <summary>
        /// Take it out. A SOLO PRACTICE run in the seller's car, on the
        /// seller's problems, banking nothing.
        ///
        /// Solo has to be asked for out loud: an empty opponent list means
        /// "leave the track's own grid standing", which is four cars, and
        /// racing three strangers to evaluate a used Civic is not the errand.
        /// </summary>
        void StartTestDrive(Viewing v)
        {
            if (v == null || v.car == null) return;
            // The same shortlist the delivery job rolls from: venues this car
            // can actually finish on the fuel it has. A test drive that runs
            // dry halfway round a mountain is a bug, not a discovery. (The
            // roll only ever returns this edition's venues; checked anyway,
            // because the alternative to a refusal is a black screen.)
            int venue = Mathf.Clamp(LifeRules.DeliveryTrackIndex(S), 0, TrackCatalog.Count - 1);
            if (!VenueHere(venue)) return;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TestDrive = true;
            RaceHandoff.TestDriveKey = v.key;
            RaceHandoff.Solo = true;
            RaceHandoff.IsPractice = true;
            RaceHandoff.CarId = v.car.id;
            RaceHandoff.CarSpecId = v.car.specId;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.TimeOfDayIndex = RaceHour();
            RaceHandoff.StartFuelPct = v.car.fuel;
            // THE OVERLOAD. The one-argument version reads S.ActiveCar
            // throughout and ends by dropping it off its jack stands — routed
            // through that, the seller's car would carry the player's parts,
            // the player's tune and the player's faults, and the player's own
            // car would come off the lift in a garage they are not in.
            FillCarRequestFor(S, v.car);
            LifeSimManager.Save();
            SceneGate.Load(TrackCatalog.SceneIndex(RaceHandoff.TrackIndex));
        }

        // =================== the dealership lot ===================
        /// <summary>
        /// Crestline Motors. Eight cars, no expiry, nothing disclosed and no
        /// keys — see <see cref="CarMarket.RefreshLot"/> for why it is a
        /// second market rather than a second page onto the same one.
        /// </summary>
        void BuildDealer()
        {
            float y = -16f;
            MenuKit.Label(body, "CRESTLINE MOTORS — NEW & USED", 20,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, 600f, bold: true);
            MenuKit.Label(body, "CREDIT " + S.creditScore + " (" +
                    CarMarket.CreditTier(S.creditScore).name + ")   ·   GARAGE " +
                    S.cars.Count + "/" + Room.GarageSlots(S),
                15, new Vector2(0.5f, 1f), new Vector2(ColR, y), TextAnchor.MiddleRight,
                MenuKit.Dim, ColW * 0.55f);
            y -= 34f;

            MenuKit.Label(body,
                "Test drives with the salesman riding along. Nothing disclosed — bring questions.",
                15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, 820f);
            y -= 30f;
            RelationsDealLine("dealer", ref y);   // the salesman's price follows the standing (round RELATIONS)

            // THE SHOWROOM: the lot one car at a time first, the trade-in under it
            // (LifeHomeScreen.Showroom.cs).
            if (Showroom.On && S.dealerLot.Count == 0) CarMarket.RefreshLot(S);
            bool lotHero = Showroom.On && DealerHero(ref y);

            // R0c: the appraisal and trade-in of the car the player came in.
            TradeInBlock(ref y);

            if (S.dealerLot.Count == 0) CarMarket.RefreshLot(S);

            // The showroom, then the forecourt: two sections rather than one
            // shuffled list, because "new and used" is the shop's whole pitch
            // and a NEW tag lost in a column of trade-ins is not a showroom.
            if (!lotHero)
            {
                DealerSection(ref y, "IN THE SHOWROOM — NEW", true);
                DealerSection(ref y, "ON THE LOT — USED", false);
            }

            y -= 10f;
            ExitRow(ref y, "BACK", () => { tab = "main"; Rebuild(); });
        }

        void DealerSection(ref float y, string heading, bool wantNew)
        {
            bool any = false;
            foreach (var l in S.dealerLot) if (l.isNew == wantNew) { any = true; break; }
            if (!any) return;

            MenuKit.Label(body, heading, 15, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, 500f, bold: true);
            y -= 28f;

            foreach (var listing in S.dealerLot)
            {
                if (listing.isNew != wantNew) continue;
                var captured = listing;
                var seen = Viewings.Find(S, listing);
                MenuKit.Button(body, "", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, ColW), y), new Vector2(ColW, 54f),
                    () =>
                    {
                        var v = Viewings.Open(S, captured, "lot");
                        // Walking the lot is free — you drove here, and the
                        // slot went on the journey. Only a PRIVATE viewing
                        // costs an afternoon, because that one is a journey.
                        S.activeViewing = v.key;
                        LifeSimManager.Save();
                        tab = "viewing"; Rebuild();
                    }, 14);
                MenuKit.Label(body, (listing.isNew ? "NEW  " : "") + listing.displayName, 16,
                    new Vector2(0.5f, 1f), new Vector2(ColL + 14f, y - 8f), TextAnchor.MiddleLeft,
                    listing.isNew ? MenuKit.Good : Color.white, ColW - 28f).raycastTarget = false;
                MenuKit.Label(body, MenuKit.Money(seen != null ? seen.offerPrice : Relations.Price(S, "dealer", listing.price)) +
                        (listing.isNew
                            ? "  ·  delivery miles only"
                            : "  ·  " + listing.odoMiles.ToString("N0") + " mi  ·  cond " +
                              listing.cond) +
                        (seen != null ? "  ·  you have looked at this one" : ""),
                    13, new Vector2(0.5f, 1f), new Vector2(ColL + 14f, y - 32f),
                    TextAnchor.MiddleLeft, MenuKit.Dim, ColW - 28f).raycastTarget = false;
                y -= 62f;
            }
            y -= 8f;
        }

        /// <summary>The flat-rate counterpart to fault repair: no skill gate, no
        /// waiting, and it clears the fault lane it touches.</summary>
        /// <summary>
        /// The way out of a page a TOWN VENUE may have opened, offered as a way
        /// BACK when one did.
        ///
        /// Every shop in the town is a menu page and every menu page lives in
        /// scene 0, which is the house. So driving to a body shop teleported the
        /// player home, and finishing there left them at home with the car
        /// parked a hundred and fifty metres up a street they were no longer
        /// standing in — reported as "everything I do warps me back home to the
        /// garage... paint car, warp back home to driveway. This should not
        /// happen."
        ///
        /// The page cannot know it was opened from a kerb, so
        /// <see cref="Town.TownReturn"/> tells it. When the answer is yes, the
        /// door out of the shop is a door back onto its forecourt and it goes
        /// FIRST, because that is the one the player wants.
        /// </summary>
        void ExitRow(ref float y, string stayLabel, UnityEngine.Events.UnityAction stay)
        {
            if (Town.TownReturn.Pending)
            {
                MenuKit.Button(body,
                    "OUT TO THE CAR — " + Clip(Town.TownReturn.VenueName, 24),
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, 400f), y),
                    new Vector2(400f, 46f), () => Town.TownReturn.Go(), 17,
                    new Color(0.20f, 0.30f, 0.24f, 1f));
                y -= 54f;
            }
            if (stay != null)
            {
                MenuKit.Button(body, stayLabel, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, 280f), y), new Vector2(280f, 44f),
                    stay, 16);
                y -= 50f;
            }
        }

        void BuildService()
        {
            var car = GarageCar;
            if (car == null) return;
            float y = -20f;
            // Two lines rather than past the column on a narrow screen.
            var headT = MenuKit.Para(body, "MECHANIC — " + car.displayName, 20, new Vector2(0.5f, 1f),
                new Vector2(ColL, y - 8f), out float headH, TextAnchor.UpperLeft, MenuKit.Accent, ColW, bold: true);
            // Round MENUS-1214 part B: the title is one line or two, and its box a whole number of lines tall.
            // Its measured height was a unit different on a rebuild, so the title's box (the page's frame)
            // and every row under it stood a unit lower after the first page turn.
            headH = Mathf.Max(1, Mathf.RoundToInt((headH - 2f) / 24f)) * 24f + 2f;
            headT.rectTransform.sizeDelta = new Vector2(headT.rectTransform.sizeDelta.x, headH);
            y -= headH + 16f;

            // A car standing at the dealership or in the spray booth cannot
            // be serviced here until it is back. Said once, above the rows it
            // greys out, rather than as seven refusals.
            string elsewhere = CarWhere.RefuseWork(S, car, CarWhere.VenueMechanic);
            // v32 (house menu on): where the work is paid for, and the ways there.
            CounterPanel(ref y, car, CarWhere.VenueMechanic);
            if (elsewhere != null && CarWhere.CounterRefusal(S, car, CarWhere.VenueMechanic) == null)
            {
                MenuKit.Label(body, "The " + elsewhere + " — " +
                    CarWhere.ReadyLabel(S, car).ToLowerInvariant() + ". Nothing here until then.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Bad, ColW, height: 24f);
                y -= 30f;
            }
            // THE CLUB MECHANIC (Clubs.Perks): a club perk on a car that club takes.
            float clubOff = Clubs.BestPerk(S, car, Clubs.PerkMechanic, out ClubDef mechClub);
            if (clubOff > 0f)
            {
                MenuKit.FitOneLine(MenuKit.Label(body, "THE " + mechClub.shortName + " CLUB'S MECHANIC: " +
                        Mathf.RoundToInt(clubOff * 100f) + "% OFF, +" + Mathf.RoundToInt(Clubs.MechanicSkillBonus * 100f) +
                        "% WORK", MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Good, ColW, height: 24f), ColW);
                y -= 30f;
            }

            for (int i = 0; i < LifeRules.MechanicServices.Length; i++)
            {
                var svc = LifeRules.MechanicServices[i];
                // Nothing to rotate or replace on a car with no wheels.
                if (car.noWheels && svc.stat == "tires") continue;
                int price = Clubs.MechanicPrice(S, car, LifeRules.ServiceCost(car, svc.cost));
                bool afford = S.money >= price && elsewhere == null;
                int idx = i;
                MenuKit.Button(body, svc.name + " — " + MenuKit.Money(price) +
                        "  (+" + Mathf.RoundToInt(svc.add * Clubs.MechanicWork(S, car)) + " " + svc.stat + ")",
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, Mathf.Min(560f, ColW)), y), new Vector2(Mathf.Min(560f, ColW), 44f),
                    afford ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = LifeRules.BuyService(S, car, idx);
                        LifeSimManager.Save(); Rebuild();
                        Toast(err ?? (LifeRules.MechanicServices[idx].name + " done"));
                    }) : null, 15, afford ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 52f;
            }

            // Spares off the player's own shelf, for labour only (v24).
            MechanicSpareRows(car, elsewhere, ref y);

            // ---- the cooling system, in its own group -----------------------
            //
            // Separate from the services above because it reads differently:
            // those are "+35 engine" jobs bought when a bar looks low, and
            // these are PARTS, each replacing one named thing whose condition
            // is printed on the button. A player who has watched their
            // temperature gauge climb comes to this page knowing which row they
            // want, and the row has to be findable by that name.
            MenuKit.Label(body, "COOLING SYSTEM", 15, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, 400f,
                height: 26f, bold: true);
            y -= 28f;
            for (int i = 0; i < LifeRules.CoolingServices.Length; i++)
            {
                var svc = LifeRules.CoolingServices[i];
                int price = Clubs.MechanicPrice(S, car, LifeRules.ServiceCost(car, svc.cost));
                float cond = LifeRules.CoolPartCond(car, svc.part);
                bool fresh = cond >= 99.5f;
                bool afford = S.money >= price && elsewhere == null && !fresh;
                int idx = i;
                // R0b: the price, not the part's condition - no cooling figure
                // outside inspection (a part just fitted still says so).
                MenuKit.Button(body, svc.name + " — " + MenuKit.Money(price) + (fresh ? "  (new)" : ""),
                    new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, Mathf.Min(560f, ColW)), y),
                    new Vector2(Mathf.Min(560f, ColW), 44f),
                    afford ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = LifeRules.BuyCoolingService(S, car, idx);
                        LifeSimManager.Save(); Rebuild();
                        Toast(err ?? (LifeRules.CoolingServices[idx].name + " fitted"));
                    }) : null, 15, afford ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 52f;
            }

            // The other two people who are allowed to find a fault. Nothing on
            // this car is ever diagnosed by driving it, so if the player has no
            // toolbox and no lift these buttons ARE the fault system.
            y -= 12f;
            MenuKit.Label(body, "INSPECTIONS", 15, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, 400f, bold: true);
            y -= 30f;
            // The TIME cost, said out loud. Booking either of these has always
            // spent an activity slot - the car has to go somewhere and come
            // back - but only the money was ever printed, so the day quietly
            // got shorter and the screen took no responsibility for it. The
            // player's own inspection has advertised its slot for months; these
            // two are the same errand.
            MenuKit.Label(body,
                "Costs a time slot. They tell you what is wrong; fixing it is still a bill.",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Dim, ColW);
            y -= 32f;

            foreach (var who in new[] { Inspection.Pro.Mechanic, Inspection.Pro.Dealer })
            {
                var captured = who;
                int fee = Inspection.ProCost(car, who);
                // Booking one takes the car somewhere and brings it back, and
                // a car that is already away cannot be taken anywhere.
                bool canPay = S.money >= fee && (HomeMenu.On
                    ? Inspection.ProRefusal(S, car, captured) == null   // v32: at that place's counter, the car there
                    : !CarWhere.Away(S, car));
                string note = who == Inspection.Pro.Dealer
                    ? "  ·  finds everything" : "  ·  finds most of it";
                MenuKit.Button(body, Inspection.ProLabel(who) + " — " + MenuKit.Money(fee) + note,
                    new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL, Mathf.Min(560f, ColW)), y),
                    new Vector2(Mathf.Min(560f, ColW), 44f),
                    canPay ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string line = Inspection.BookPro(S, car, captured);
                        LifeSimManager.Save(); Rebuild();
                        Toast(line);
                    }) : null, 15, canPay ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 52f;
            }

            y -= 6f;
            ExitRow(ref y, "BACK TO THE CAR", () => { tab = "carmenu"; Rebuild(); });
        }

        /// <summary>
        /// Which colour the player is LOOKING at on the paint page, as an
        /// index into the shell's liveries. -1 is "the one it is wearing".
        ///
        /// Page state rather than save state on purpose: choosing a colour and
        /// then walking away should leave the car the colour it was. Reset
        /// whenever the page is entered from anywhere.
        /// </summary>
        int paintPick = -1;

        /// <summary>
        /// COLOURWORKS — the body shop.
        ///
        /// The owner's ask: cars "have multiple options" and there was no way
        /// to pick one. Every shell the pack ships carries a handful of baked
        /// liveries with a name and a mean colour each; until now the only
        /// thing that ever chose between them was the catalog's nominal colour,
        /// matched once at spawn.
        ///
        /// The turntable is the whole page. A grid of swatches is a colour
        /// picker; a colour picker plus the actual car in the actual colour is
        /// a body shop — so selecting a chip repaints the car on the
        /// turntable and nothing is charged until BUY. That is also why the
        /// price is quoted on the button rather than in a corner: the one
        /// number the player needs is what this costs, and it is next to the
        /// press that spends it.
        /// </summary>
        void BuildPaint()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car.specId);
            var def = Paint.DefFor(spec);
            int worn = Paint.SkinFor(car, spec, def);
            int show = paintPick >= 0 && def != null && paintPick < def.SkinCount ? paintPick : worn;

            float y = -20f;
            MenuKit.Label(body, "COLOURWORKS — " + Clip(car.displayName, 30), 20,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, 800f, bold: true);
            y -= 36f;

            if (def == null || def.SkinCount == 0)
            {
                MenuKit.Label(body, "This shell came with one finish and no book of " +
                    "colours. Nothing to spray.", 16, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, 820f);
                y -= 44f;
                ExitRow(ref y, "BACK TO THE CAR", () => { tab = "carmenu"; Rebuild(); });
                return;
            }

            DrawCarView(spec, ref y, 210f, fallbackKey: CarModelLibrary.Default,
                        owned: car, skinOverride: show);

            MenuKit.Label(body,
                "ON THE CAR: " + Paint.LabelOf(def, worn) +
                (show == worn ? "" : "      ON THE GUN: " + Paint.LabelOf(def, show)),
                16, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                show == worn ? MenuKit.Dim : MenuKit.Good, 820f);
            y -= 32f;
            DrawBar("PAINT", car.paint, ref y);
            y -= 6f;

            // The chips. Two columns of a swatch and a name, because a phone
            // column is 445 units wide and a livery name is most of it.
            float chipW = Mathf.Min(360f, (ColW - 12f) / 2f);
            for (int i = 0; i < def.SkinCount; i++)
            {
                int idx = i;
                bool picked = idx == show;
                float x = (i % 2 == 0) ? ColL : ColL + chipW + 12f;
                if (i % 2 == 0 && i > 0) y -= 46f;
                var chip = MenuKit.Button(body, "", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(x, chipW), y), new Vector2(chipW, 40f),
                    () => { paintPick = idx; Rebuild(); }, 14,
                    picked ? new Color(0.42f, 0.34f, 0.10f, 1f) : (Color?)null);
                var rt = (RectTransform)chip.transform;
                var sw = MenuKit.Rect(rt, "Chip", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(26f, 0f), new Vector2(40f, 24f), Paint.ColorOf(def, idx));
                sw.GetComponent<Image>().raycastTarget = false;
                // Clear of the swatch, which runs 26..66. The first cut put the
                // caption at 56 and the chip sat on top of its first letter.
                MenuKit.Label(rt, (idx == worn ? "· " : "") + Paint.LabelOf(def, idx), 15,
                    new Vector2(0f, 0.5f), new Vector2(78f, 0f), TextAnchor.MiddleLeft,
                    picked ? MenuKit.Accent : Color.white, chipW - 88f, height: 22f);
            }
            y -= 52f;

            int price = Clubs.PaintPrice(S, car, Paint.Cost(car));
            bool sameColour = show == worn;
            // IN THE BOOTH ALREADY, or standing at somebody else's shop: the
            // button becomes the reason, because a press that can only be
            // refused is worse than no press.
            var booth = Paint.InBooth(S, car);
            string elsewhere = CarWhere.RefuseWork(S, car, CarWhere.VenuePaint);
            // v32 (house menu on): where the respray is paid for, and the ways there.
            CounterPanel(ref y, car, CarWhere.VenuePaint);
            bool afford = S.money >= price && booth == null && elsewhere == null;
            string label = booth != null
                    ? "IN THE BOOTH — " + CarWhere.ReadyLabel(S, car)
                : elsewhere != null ? (elsewhere.StartsWith("car is") ? "THE " : "") + elsewhere.ToUpperInvariant()
                : sameColour
                    ? "REFINISH IT — " + MenuKit.Money(price)
                    : "SPRAY IT " + Paint.LabelOf(def, show) + " — " + MenuKit.Money(price);
            MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(Mathf.Min(ColW, 520f), 50f),
                afford ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string err = Paint.Respray(S, car, show);
                    if (err == null) paintPick = -1;
                    Booked(err, "BOOKED IN — " + Paint.LabelOf(def, show));
                }) : null, 17, afford ? new Color(0.30f, 0.18f, 0.30f, 1f)
                                      : MenuKit.BtnBgDisabled);
            y -= 58f;
            MenuKit.Label(body, booth != null
                    ? "It comes back " + Paint.LabelOf(def, Paint.IndexOf(def, booth.paintSkin) >= 0
                          ? Paint.IndexOf(def, booth.paintSkin) : worn) +
                      ", panels at 100%. It is on the calendar."
                    : "They keep the car overnight: back tomorrow morning, panels at 100%.",
                MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, ColW);
            y -= 32f;

            ExitRow(ref y, "BACK TO THE CAR",
                () => { paintPick = -1; tab = "carmenu"; Rebuild(); });
        }

        /// <summary>
        /// One condition bar.
        ///
        /// The readout on the right is a WORD, not a percentage. A driver can
        /// tell that a car is rough; they cannot tell that it is at 29. Printing
        /// the save's own float was the game showing its working, and it turned
        /// every repair decision into arithmetic instead of a judgement — which
        /// is also why the number comes back under DEBUG, where reading the
        /// state exactly is the entire point.
        ///
        /// FUEL keeps its percentage either way: a fuel gauge is an instrument
        /// the driver really does have, the line under this block already quotes
        /// gallons and kilometres off it, and "how far can I get" is a question
        /// with a numeric answer.
        ///
        /// AND SO DOES THE BAR. Hiding the figure and then drawing a bar filled
        /// to value/100 beside it was the number printed twice, once in digits
        /// and once in pixels — a player counting how far along the fill sits is
        /// reading the save just as exactly, only slower. A condition bar is
        /// five segments with as many lit as the word has bands, so the picture
        /// and the word carry identical information. Fuel and DEBUG keep the
        /// continuous fill, because there the exact figure is the point.
        /// </summary>
        void DrawBar(string label, float value, ref float y, bool exact = false)
        {
            MenuKit.Label(body, label, 14, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, 170f);
            var track = MenuKit.Rect(body, "bar", new Vector2(0.5f, 1f),
                new Vector2(0f, 1f), new Vector2(-220f, y - 4f),
                new Vector2(430f, 16f), new Color(0f, 0f, 0f, 0.5f));
            Color c = value > 60f ? MenuKit.Good : value > 30f ? MenuKit.Accent : MenuKit.Bad;
            bool figures = exact || S.debugMode;
            if (figures)
            {
                MenuKit.Rect(track, "fill", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(1f, 0f), new Vector2(428f * Mathf.Clamp01(value / 100f), 14f), c);
            }
            else
            {
                // Five segments, the lit ones counted off ConditionBand so the
                // bar can never say something the word does not. The gap is a
                // gap in the TRACK, which is already dark, rather than a drawn
                // divider — one rect per segment and nothing else.
                const int Segments = 5;
                const float Gap = 3f;
                float seg = (428f - Gap * (Segments - 1)) / Segments;
                int lit = LifeRules.ConditionBand(value) + 1;
                for (int i = 0; i < lit; i++)
                    MenuKit.Rect(track, "seg", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                        new Vector2(1f + i * (seg + Gap), 0f), new Vector2(seg, 14f), c);
            }
            string read = figures
                ? Mathf.RoundToInt(value) + "%"
                : LifeRules.ConditionLabel(value);
            MenuKit.Label(body, read, 14, new Vector2(0.5f, 1f),
                new Vector2(226f, y), TextAnchor.MiddleLeft, c, 150f);
            y -= 38f;
        }

        /// <summary>
        /// The one line under the COOLING bar, and the jug beside it.
        ///
        /// Coolant is the only condition in the game that goes back up for
        /// pocket change, and it is the one the player has to learn to LOOK at
        /// — so the button is here, on the page they are already on, rather
        /// than buried with the mechanic's work. A leak they top up is an
        /// afternoon's inconvenience; the same leak ignored is an engine.
        /// </summary>
        void CoolingLine(OwnedCar car, ref float y)
        {
            float health = CoolingModel.Health(car);
            bool low = car.coolant < CoolingModel.CoolantLowPct;
            // One claim per line. MenuKit text overflows rather than clipping,
            // so two sentences on one row is two sentences running off the
            // right-hand edge of the page on a phone.
            // R0a: with the crash stop-gap on a crash takes the radiator down,
            // so the line says the system, not the part - no part named with
            // nobody having looked (CoolingModel.PreRaceWarning, same rule).
            // R0b: no cooling part named and no figure outside inspection,
            // whatever PSX_FAULT_CRASH says, and no line saying what it means.
            MenuKit.Label(body, health > 70f
                    ? "The cooling looks serviceable."
                    : "Cooling system tired — the mechanic replaces cooling parts.",
                14, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, Mathf.Min(ColW, 760f));
            y -= 24f;
            if (low)
            {
                MenuKit.Label(body, "The overflow tank reads low.",
                    14, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Bad, Mathf.Min(ColW, 760f));
                y -= 24f;
            }

            if (car.coolant >= 99.5f) { y -= 4f; return; }
            bool can = S.money >= CoolingModel.CoolantTopUpCost;
            MenuKit.Button(body, "TOP UP COOLANT — " +
                    MenuKit.Money(CoolingModel.CoolantTopUpCost),
                new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, 300f), y),
                new Vector2(300f, 40f),
                can ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string err = LifeRules.TopUpCoolant(S, car);
                    LifeSimManager.Save(); Rebuild();
                    Toast(err ?? "COOLANT TOPPED UP");
                }) : null, 15, can ? (Color?)null : MenuKit.BtnBgDisabled);
            y -= 48f;
        }

        /// <summary>
        /// REBUILD or SWAP — the bottom end.
        ///
        /// Drawn high on the page rather than down with the shop errands,
        /// because when it is offered it is the only decision on the page worth
        /// making: everything below it is work on a car that does not move.
        /// It is also offered BEFORE the engine dies, to a car whose condition
        /// says it is going to — which is the only chance the player ever gets
        /// to make this choice with a working car and a full wallet.
        /// </summary>
        void EngineJobBlock(OwnedCar car, ref float y, bool away)
        {
            if (!LifeRules.EngineJobOffered(car)) return;
            bool booked = S.pendingParts.Exists(p => p != null && p.carId == car.id && p.IsEngineJob);
            if (booked)
            {
                MenuKit.Label(body, "The engine is out. See the job above.", 14,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                    MenuKit.Accent, 800f);
                y -= 30f;
                return;
            }

            MenuKit.Label(body, car.engineBlown ? "THE BOTTOM END" : "THIS ENGINE IS NEARLY DONE",
                15, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                car.engineBlown ? MenuKit.Bad : MenuKit.Accent, 500f, bold: true);
            y -= 28f;

            float w = Mathf.Min(300f, (ColW - 12f) / 2f);
            float right = ColL + w + 12f;
            for (int i = 0; i < LifeRules.EngineJobs.Length; i++)
            {
                var job = LifeRules.EngineJobs[i];
                int price = LifeRules.EngineJobPrice(car, job.job);
                bool can = !away && S.money >= price;
                string key = job.job;
                MenuKit.Button(body, job.name + "\n" + MenuKit.Money(price) + "  ·  " +
                        (key == LifeRules.JobSwap ? LifeRules.SwapDays : LifeRules.RebuildDays) + "d",
                    new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(i == 0 ? ColL : right, w), y),
                    new Vector2(w, 52f),
                    can ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = LifeRules.OrderEngineJob(S, car, key);
                        LifeSimManager.Save(); Rebuild();
                        Toast(err ?? LifeRules.lastDropOff ?? "booked");
                        LifeRules.lastDropOff = null;
                    }) : null, 15,
                    can ? (i == 0 ? new Color(0.20f, 0.30f, 0.24f, 1f) : (Color?)null)
                        : MenuKit.BtnBgDisabled);
            }
            y -= 60f;
            // A line each, under the two buttons, rather than both on one:
            // MenuKit text OVERFLOWS rather than clipping, and the two blurbs
            // side by side are a hundred and twenty characters running off the
            // right-hand edge of the page.
            foreach (var j in LifeRules.EngineJobs)
            {
                MenuKit.Label(body, j.blurb, MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim,
                    Mathf.Min(ColW, 760f), height: 22f);
                y -= 22f;
            }
            y -= 10f;
        }

        void BuildEat()
        {
            float y = -14f;
            PageHeader(ref y, "EAT");
            MenuKit.Label(body, "FOOD STOCK: " + S.foodStock + " meals" +
                (S.ateToday ? "   ·   eaten today: yes" : "   ·   NOT EATEN TODAY"),
                18, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                S.ateToday ? MenuKit.Good : MenuKit.Bad, 620f);
            y -= 52f;

            bool canEat = S.foodStock > 0 && !S.ateToday;
            MenuKit.Button(body, S.ateToday ? "ALREADY ATE TODAY" : "EAT A MEAL",
                new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(420f, 56f),
                canEat ? (UnityEngine.Events.UnityAction)(() =>
                {
                    Toast(LifeRules.EatMeal(S, S.lastMealTier == "" ? "regular" : S.lastMealTier));
                    LifeSimManager.Save(); Rebuild();
                }) : null, 18, canEat ? (Color?)null : MenuKit.BtnBgDisabled);
            y -= 84f;

            MenuKit.Label(body, "BUY GROCERIES", 15, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, 400f);
            y -= 30f;
            MenuKit.Para(body, "Also sold out in the world: the " + PSXRacing.OnFoot.StationBrand.Name + " at the pumps, " +
                "STACK BURGER drive-thrus and SLICE HOUSE pizzerias around Charlotte " +
                "and Emerald Isle.", MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), out float soldH, TextAnchor.UpperLeft, MenuKit.Dim, ColW);
            y -= soldH + 8f;
            foreach (var g in LifeRules.Groceries)
            {
                var captured = g;
                bool afford = S.money >= g.cost;
                MenuKit.Button(body,
                    g.tier.ToUpper() + "  $" + g.cost + " → " + g.meals + " meals",
                    new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(420f, 50f),
                    afford ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        S.money -= captured.cost;
                        S.foodStock += captured.meals;
                        S.lastMealTier = captured.tier;
                        LifeSimManager.Save(); Rebuild();
                    }) : null, 17, afford ? (Color?)null : MenuKit.BtnBgDisabled);
                y -= 62f;
            }
        }

        // =================== the ladder (L4) ===================
        /// <summary>Cached so the taunt does not reroll on every Rebuild — a
        /// rival whose line changes each time you glance at the board reads as
        /// noise rather than as a person. Keyed on the NAME, not the rung: the
        /// rung under a name changes overnight and the person does not.</summary>
        string tauntLine;
        string tauntAlias;
        /// <summary>Second press arms the walk-away. Declining hands over a
        /// rank, which is the single most expensive button on this screen and
        /// the only one with no undo.</summary>
        bool confirmDecline;

        /// <summary>Characters of car name a row shows. 22B-STi Impreza spells
        /// itself out over sixty characters and would run straight through the
        /// record column, and Text has no ellipsis mode to lean on.</summary>
        const int RivalCarChars = 28;

        /// <summary>
        /// THE BOARD: eleven names, one of them yours.
        ///
        /// Column geometry is FRACTIONS of the real span, resolved at build
        /// time against this screen. Two traps stacked there: a label takes the
        /// EDGE its text starts from while a button takes its CENTRE, and
        /// absolute offsets are only ever right for one canvas — the design
        /// column is 720 units tall on a desktop and 560 on a handheld, and the
        /// width follows the height, so a column hard-coded at -460 fits a
        /// monitor and runs off a phone.
        /// </summary>
        /// <summary>
        /// Name the next leg's road. The owner's rule, 2026-10-31: the driver
        /// who was CHALLENGED names the first road and the LOSER of each race
        /// names the next. Every venue this build carries is on the list except
        /// the roads this series has already raced — a road's reverse (its
        /// "II") is a different road, so a series can go back the other way.
        /// </summary>
        void BuildRivalRoad()
        {
            var ch = S.blChallenge;
            if (!Blacklist.AwaitingYourPick(S)) { tab = "rivals"; BuildRivals(); return; }
            float y = -14f, span = ColW;
            MenuKit.Label(body, "RACE " + ch.LegNumber + " vs " + ch.alias + "  ·  YOUR PICK",
                MenuKit.Small, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, span, height: 26f, bold: true);
            y -= 28f;
            string raced = "";
            foreach (int r in ch.legRoads)
                raced += (raced.Length > 0 ? ", " : "") + TrackCatalog.At(r).name;
            MenuKit.Label(body, ch.LegNumber == 1
                    ? "You were called out, so the first road is yours."
                    : "You lost the last one, so this road is yours." +
                      (raced.Length > 0 ? " Raced already: " + raced + "." : ""),
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Dim, span, height: 24f);
            y -= 32f;

            const float RowH = 58f;
            foreach (int idx in Blacklist.RoadChoices(S))
            {
                if (!TrackCatalog.SceneShipped(TrackCatalog.SceneIndex(idx))) continue;
                var def = TrackCatalog.At(idx);
                int captured = idx;
                var row = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(0f, y),
                    new Vector2(span, RowH - 6f), () =>
                    {
                        if (!Blacklist.PickRoad(S, captured)) return;
                        LifeSimManager.Save();
                        tab = "rivals"; Rebuild();
                        Toast(Clip(TrackCatalog.At(captured).name, 26).ToUpperInvariant() + " - RACE " +
                              S.blChallenge.LegNumber + " IS SET");
                    }, MenuKit.Tiny);
                row.gameObject.name = "Btn_ROAD_" + def.id;
                var rt = (RectTransform)row.transform;
                MenuKit.Label(rt, def.name.ToUpperInvariant(), 20, new Vector2(0f, 0.5f),
                    new Vector2(16f, 10f), TextAnchor.MiddleLeft, Color.white, span * 0.7f,
                    height: 24f, bold: true);
                string kind = def.drag || def.dragEvent ? "DRAG"
                            : def.loop ? def.laps + (def.laps == 1 ? " LAP" : " LAPS") : "SPRINT";
                float m = def.RaceMeters;
                string len = m >= 1000f ? (m / 1000f).ToString("0.0") + " KM" : Mathf.RoundToInt(m) + " M";
                MenuKit.Label(rt, kind + "  ·  " + len + (def.Reversed ? "  ·  REVERSE" : ""),
                    MenuKit.Tiny, new Vector2(0f, 0.5f), new Vector2(16f, -13f),
                    TextAnchor.MiddleLeft, MenuKit.Dim, span * 0.7f, height: 22f);
                y -= RowH;
            }
        }

        void BuildRivals()
        {
            float y = -14f;
            var ch = S.blChallenge;
            bool live = ch != null && ch.Live;
            var opponent = Blacklist.Opponent(S);
            var above = Blacklist.Above(S);
            int myRank = Blacklist.PlayerRank(S);
            var board = Blacklist.Board(S);

            float span = ColW;
            float aliasW = span * 0.24f, carW = span * 0.33f;
            float recW = span * 0.14f, btnW = span * 0.26f;
            float colAlias = ColL;
            float colCar = ColL + aliasW;
            float colRec = ColL + aliasW + carW + recW;        // right-aligned edge
            float colBtn = MenuKit.ColRight(ColR, btnW);       // a button: centre

            // ELEVEN ROWS HAVE TO FIT, and the column they fit in is 534 units
            // on a monitor and nearer 400 on a phone. A row height that suits
            // one leaves two names under the fold on the other — and the two
            // that go are #10 and #11, which is exactly where a new career is
            // standing and where its CHALLENGE button lives. So the row gives
            // way to the fixed furniture instead, the same rule the day view's
            // blocks follow. The reserve is what the news strip needs to show
            // two lines; the floor is where 20-unit type stops being a row.
            const float HeadH = 52f, NewsReserve = 70f;
            float roomForRows = (BodyH - MenuKit.ScrollPad) - 14f - HeadH - NewsReserve -
                                (live ? SeriesCardH + 6f : 0f);
            float rowH = Mathf.Clamp(roomForRows / Mathf.Max(1, board.Count), 32f, 44f);

            var mine = Blacklist.EntryOf(S, Blacklist.PlayerKey);
            // A label hangs its full HEIGHT below the y it is given, so these
            // two carry one: at the default 40 the header printed through the
            // line under it and the line under that printed through the first
            // name on the board.
            MenuKit.Label(body, "BLACKLIST", MenuKit.Small, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Accent, aliasW * 1.6f, height: 26f, bold: true);
            MenuKit.Label(body, "YOU ARE #" + myRank + " OF " + board.Count + "  ·  " +
                    (mine != null ? mine.wins + "W " + mine.losses + "L" : "0W 0L") +
                    "  ·  REP " + Mathf.RoundToInt(S.streetRep),
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColR, y),
                TextAnchor.MiddleRight, MenuKit.Dim, span * 0.62f, height: 26f);
            y -= 26f;

            // The line under the header is the whole reason the board has names
            // on it. It says one of three things: somebody is coming for you,
            // you are mid-series, or here is what the name above thinks of you.
            string blurb;
            Color blurbInk = MenuKit.Accent;
            if (live && ch.incoming)
            {
                blurb = ch.alias + " WANTS YOUR SPOT — every race you skip is one you lose.";
                blurbInk = MenuKit.Bad;
            }
            else if (live) blurb = TauntFor(opponent);
            else if (above != null)
            {
                string no = Blacklist.ChallengeRefusal(S);
                blurb = no ?? TauntFor(above);
                blurbInk = no != null ? MenuKit.Dim : MenuKit.Accent;
            }
            else { blurb = "The whole board is yours. Nobody left to call out."; blurbInk = MenuKit.Good; }
            MenuKit.Label(body, blurb, MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, blurbInk, span, height: 24f);
            y -= 26f;

            // Pre-race gates. RacedToday deliberately is NOT one of them: a
            // challenge does not spend the daily purse race.
            var car = S.ActiveCar;
            // Same gate as the main screen, and for the same reason: enough to
            // REACH the forecourt, not enough to finish without one. Measured
            // against the SERIES road, not the player's own picked venue —
            // those are different places now.
            var road = TrackCatalog.At(live ? Blacklist.SeriesTrack(S)
                                            : Mathf.Clamp(S.trackIndex, 0, TrackCatalog.Count - 1));
            bool lowFuel = car == null || car.fuel <= LifeRules.RequiredFuelPct(road, car);
            // And a car that is HERE. One at the mechanic's cannot answer a
            // call-out, and the button says which of the two it is.
            bool noCar = !CarWhere.Available(S, car);
            string blocked = noCar ? "NO CAR" : lowFuel ? "LOW FUEL" : null;

            if (live) BuildSeriesCard(ref y, ch, opponent, blocked, span);

            // Top of the ladder first, the way a wanted list reads.
            for (int rank = 1; rank <= board.Count; rank++)
            {
                var entry = board[rank - 1];
                bool isYou = entry.IsPlayer;
                bool inSeries = live && entry.alias == ch.alias;
                bool challengeable = !live && above != null && entry.alias == above.alias;
                var rival = isYou ? null : Blacklist.ByAlias(entry.alias);

                // The series row takes the ink of the DIRECTION: red is what a
                // spot being taken off you looks like, and a call-out you made
                // is not that — it is the same amber as the button that opened
                // it.
                Color tone = isYou ? MenuKit.Active
                           : inSeries ? (ch.incoming ? MenuKit.Bad : MenuKit.Accent)
                           : challengeable ? MenuKit.Accent
                           : rank < myRank ? Color.white : MenuKit.Dim;

                string name = isYou ? "#" + rank + " " + Clip(S.playerName, 11) + " (YOU)"
                                    : "#" + rank + " " + entry.alias;
                MenuKit.Label(body, name, MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(colAlias, y), TextAnchor.MiddleLeft, tone, aliasW,
                    bold: isYou || inSeries || challengeable);

                string carName = isYou
                    ? (car != null ? car.displayName : "no car")
                    : Blacklist.CarName(rival);
                MenuKit.Label(body, Clip(carName, RivalCarChars), MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(colCar, y), TextAnchor.MiddleLeft,
                    isYou ? MenuKit.Accent : rank < myRank ? Color.white : MenuKit.Dim, carW);

                // The record is what makes the churn legible: a name three rungs
                // up this month has the results to show for it.
                MenuKit.Label(body, entry.wins + "W " + entry.losses + "L", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(colRec, y), TextAnchor.MiddleRight,
                    inSeries ? tone : MenuKit.Dim, recW);

                if (inSeries)
                    MenuKit.Label(body, ch.incoming ? "CHALLENGING YOU" : "YOUR CALL-OUT",
                        MenuKit.Tiny, new Vector2(0.5f, 1f),
                        new Vector2(ColR, y), TextAnchor.MiddleRight, tone, btnW);
                else if (challengeable)
                {
                    // Three ways this row refuses, and the button says which:
                    // no car, no fuel, or a name that is not taking your calls
                    // after the last time you could not beat them.
                    var captured = rival;
                    string stop = Blacklist.CanChallengeUp(S) ? blocked : "NOT TAKING CALLS";
                    MenuKit.Button(body, stop ?? "CHALLENGE", new Vector2(0.5f, 1f),
                        new Vector2(colBtn, y), new Vector2(btnW, rowH * 0.82f),
                        stop != null ? (UnityEngine.Events.UnityAction)null
                            : () =>
                            {
                                Blacklist.ChallengeUp(S);
                                LifeSimManager.Save();
                                confirmDecline = false;
                                Rebuild();
                                Toast("BEST OF " + Blacklist.SeriesRaces + " vs " +
                                      captured.alias + " — " + Blacklist.ChallengeDays + " DAYS");
                            },
                        MenuKit.Tiny, stop != null ? MenuKit.BtnBgDisabled
                            : (Color?)new Color(1f, 0.84f, 0.4f, 0.28f));
                }
                else if (!isYou && rank == myRank + 1)
                    MenuKit.Label(body, "CAN CALL YOU OUT", MenuKit.Tiny, new Vector2(0.5f, 1f),
                        new Vector2(ColR, y), TextAnchor.MiddleRight, MenuKit.Dim, btnW);
                y -= rowH;
            }

            y -= 6f;
            BuildLadderNews(ref y, span);
        }

        /// <summary>
        /// The live series, as the loudest thing on the page: who, where, how it
        /// stands, how long is left, and the two buttons that settle it.
        ///
        /// A card rather than two more buttons on the rival's own row, because
        /// the row has no width left for them and because a call-out for your
        /// rank is not a line item — it is the state the whole screen is in.
        /// </summary>
        /// <summary>
        /// Card height, and the reason it is a named number: the row height
        /// above is computed against it, and the three things INSIDE it are
        /// placed against it too. Two lines of 24 and 20 from the top, a
        /// 38-unit button row 6 off the bottom, and 8 units of air between —
        /// at 86 the second line was printed straight through the buttons.
        /// </summary>
        const float SeriesCardH = 96f;

        void BuildSeriesCard(ref float y, RankChallenge ch, BlacklistRival opponent,
                             string blocked, float span)
        {
            int daysLeft = ch.deadlineDay - S.day;
            var box = MenuKit.Rect(body, "Series", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(ColL, y), new Vector2(span, SeriesCardH),
                ch.incoming ? new Color(0.34f, 0.12f, 0.11f, 1f)
                            : new Color(0.30f, 0.23f, 0.09f, 1f));

            MenuKit.Label(box, (ch.incoming ? "DEFEND #" : "TAKING #") +
                    Blacklist.StakeRank(S) + "  ·  " + ch.alias,
                MenuKit.Small, new Vector2(0f, 1f), new Vector2(14f, -6f),
                TextAnchor.MiddleLeft, ch.incoming ? MenuKit.Bad : MenuKit.Accent,
                span * 0.55f, height: 24f, bold: true);
            MenuKit.Label(box, Blacklist.SeriesLine(S) + "  ·  " +
                    (daysLeft <= 0 ? "LAST DAY" : daysLeft + (daysLeft == 1 ? " DAY LEFT" : " DAYS LEFT")),
                MenuKit.Tiny, new Vector2(1f, 1f), new Vector2(-14f, -6f),
                TextAnchor.MiddleRight, daysLeft <= 0 ? MenuKit.Bad : Color.white,
                span * 0.42f, height: 24f, bold: true);
            // Whose road it is: the challenged names the first, the loser of
            // each race names the next (owner, 2026-10-31).
            MenuKit.Label(box, Blacklist.PickerLine(S) +
                    "  ·  " + MenuKit.Money(Blacklist.Purse(Blacklist.StakeRank(S))) + " A RACE",
                MenuKit.Tiny, new Vector2(0f, 1f), new Vector2(14f, -30f),
                TextAnchor.MiddleLeft, MenuKit.Dim, span * 0.6f, height: 20f);

            // A BUTTON IS PIVOTED ON ITS ANCHOR, not centred — so these two are
            // placed by the corner they hang from: bottom-left and bottom-right
            // of the card. Handing the left one a centre x (the labels' rule)
            // is how a button ends up half-way off the panel it lives in.
            float bw = span * 0.46f, dw = span * 0.32f;
            // Your pick and not named yet: the button names the road first.
            // Picking needs no car or fuel, so it is never blocked.
            bool toPick = Blacklist.AwaitingYourPick(S);
            MenuKit.Button(box, toPick ? "PICK RACE " + ch.LegNumber + "'S ROAD"
                                       : blocked ?? ("RACE " + ch.LegNumber + " OF " + Blacklist.SeriesRaces),
                new Vector2(0f, 0f), new Vector2(14f, 6f), new Vector2(bw, 38f),
                toPick ? () => { tab = "rivalroad"; Rebuild(); }
                : blocked != null ? (UnityEngine.Events.UnityAction)null
                    : () => StartRace(false, opponent),
                17, !toPick && blocked != null ? MenuKit.BtnBgDisabled : (Color?)RaceBg);
            // Second press arms it. This button gives away a rank.
            MenuKit.Button(box, confirmDecline ? "SURE? THAT IS A LOSS" : "WALK AWAY",
                new Vector2(1f, 0f), new Vector2(-14f, 6f), new Vector2(dw, 38f),
                () =>
                {
                    if (!confirmDecline)
                    {
                        confirmDecline = true; Rebuild();
                        Toast("walking away forfeits every race left");
                        return;
                    }
                    confirmDecline = false;
                    string line = Blacklist.Decline(S);
                    LifeSimManager.Save(); Rebuild();
                    Toast(line ?? "call-out withdrawn");
                }, 16, confirmDecline ? (Color?)HungryBg : null);
            y -= SeriesCardH + 6f;
        }

        /// <summary>
        /// What the board has been doing without you. However many lines the
        /// page has left, up to five — the same "take the room nothing else
        /// wanted" rule MAIN's diary follows, and for the same reason: a fixed
        /// count either overflows a phone or wastes a monitor.
        /// </summary>
        void BuildLadderNews(ref float y, float span)
        {
            var news = S.blNews;
            if (news == null || news.Count == 0) return;
            const float Row = 22f, Head = 26f;
            int room = Mathf.FloorToInt((y - Head - MainFloor) / Row);
            int take = Mathf.Clamp(Mathf.Min(room, 5), 0, news.Count);
            if (take <= 0) return;

            MenuKit.Label(body, "WORD ON THE STREET", MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, span, height: 22f);
            y -= Head;
            for (int i = news.Count - take; i < news.Count; i++)
            {
                MenuKit.Label(body, Clip(news[i], 64), MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(ColL, y), TextAnchor.MiddleLeft, Color.white, span, height: Row);
                y -= Row;
            }
        }

        /// <summary>A rival's line, held steady across rebuilds. The taunt names
        /// the player's car, and catalog names carry a chassis code, a market
        /// and a year — "Mazda RX-7" is what someone would actually sneer at
        /// you across a car park.</summary>
        string TauntFor(BlacklistRival rival)
        {
            if (rival == null) return "";
            if (tauntAlias != rival.alias || tauntLine == null)
            {
                tauntAlias = rival.alias;
                tauntLine = Blacklist.Taunt(rival, ShortCarName(S.ActiveCar));
            }
            return rival.alias + ": \"" + tauntLine + "\"";
        }

        /// <summary>Truncate to fit a column. UGUI Text has no ellipsis mode —
        /// horizontalOverflow is either clip or run over the neighbour — so the
        /// string has to arrive the right length.</summary>
        static string Clip(string s, int max) =>
            string.IsNullOrEmpty(s) || s.Length <= max
                ? s : s.Substring(0, max - 1).TrimEnd() + "…";

        /// <summary>"Mazda RX-7 Type RS (FD) '98" → "Mazda RX-7". Catalog names
        /// carry chassis code, market and year; a spoken line wants the badge.
        /// </summary>
        static string ShortCarName(OwnedCar car)
        {
            if (car == null || string.IsNullOrEmpty(car.displayName)) return null;
            var parts = car.displayName.Split(' ');
            return parts.Length <= 2 ? car.displayName : parts[0] + " " + parts[1];
        }

        void BuildBills()
        {
            float y = -14f;
            PageHeader(ref y, "BILLS");
            int housing = LifeRules.MonthlyHousing(S);
            int insurance = LifeRules.MonthlyInsurance(S);
            int loans = LifeRules.MonthlyLoanPayments(S);
            int due = housing + insurance + loans;
            int daysLeft = LifeRules.DaysInMonth(S.day) - LifeRules.DayOfMonth(S.day) + 1;

            Row(LifeRules.HousingLabel(S.housingType), MenuKit.Money(housing), ref y);
            // R1c-B: one policy a car, each with its own cover (Insurance).
            if (Insurance.On) InsuranceBills(ref y);
            else Row("INSURANCE", MenuKit.Money(insurance), ref y);
            if (loans > 0) Row("LOAN PAYMENTS", MenuKit.Money(loans), ref y);
            y -= 12f;
            Row("DUE ON THE 1st (" + daysLeft + " days)", MenuKit.Money(due), ref y, MenuKit.Accent);
            y -= 24f;
            Row("CREDIT SCORE", S.creditScore.ToString(), ref y,
                S.creditScore >= 660 ? MenuKit.Good : S.creditScore >= 550 ? MenuKit.Accent : MenuKit.Bad);
            if (S.missedPayments > 0)
                Row("MISSED PAYMENTS", S.missedPayments.ToString(), ref y, MenuKit.Bad);
            if (S.pendingSalary > 0)
                Row("PAY PENDING (Friday)", MenuKit.Money(S.pendingSalary), ref y, MenuKit.Good);
            if (Insurance.On) InsuranceRecordRows(ref y);   // R1c-B
            MoveHouseBlock(ref y);   // R0c
        }

        void Row(string label, string value, ref float y, Color? valueColor = null)
        {
            MenuKit.Label(body, label, 17, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, 480f);
            MenuKit.Label(body, value, 17, new Vector2(0.5f, 1f),
                new Vector2(160f, y), TextAnchor.MiddleRight, valueColor ?? Color.white, 200f, bold: true);
            y -= 38f;
        }

        // =================== the pre-race screen ===================
        /// <summary>
        /// The venue, the hour, the purse, and the car — the page the RACE and
        /// GO RACING buttons open, and the only page that starts a race.
        ///
        /// "When it's time to race, it gives option to Race, then player selects
        /// car from garage." So the car list is here rather than a tab away,
        /// and the row that is DRIVING is the one START takes. With a race
        /// written into this block the venue is fixed and says so; with none,
        /// the two arrows step the save's default venue — the picker that used
        /// to sit on the launch screen, on the one page where it is a
        /// decision rather than furniture.
        /// </summary>
        void BuildPreRace()
        {
            // THE CLUB RACE, when it is due in this block (v23): the club's
            // road, opponent and purse. Still this page, still the one launcher.
            // AN EVENT RACE (v29) signed up for this block: the event's page.
            if (EventPreRaceFirst()) { BuildEventPreRace(); return; }
            if (Clubs.RaceDueNow(S) != null) { BuildClubPreRace(); return; }
            var bookedNow = LifeRules.BookingAt(S, S.day, S.slotIndex);
            bool booked = bookedNow != null;
            int venue = booked ? bookedNow.trackIndex
                               : Mathf.Clamp(S.trackIndex, 0, TrackCatalog.Count - 1);
            // Saves never point races at the open city, nor at a venue this
            // edition does not carry.
            if (!TrackCatalog.Offered(venue)) { venue = TrackCatalog.FirstOffered(); S.trackIndex = venue; }
            var t = TrackCatalog.At(venue);

            float y = -14f;
            PageHeader(ref y, booked ? "RACE DAY" : raceFromLine ? "GO RACING" : "BOOK A RACE");

            // ---- the venue, from above ----
            // THE VIEW FROM ABOVE (owner, 2026-10-19: "When selecting races, I
            // want it to show a view from above"): the route on the left as
            // big as the venue's own facts are tall - where it starts, which
            // way it runs, where it ends - and the venue's words, the steppers
            // and the hour beside it. It replaced a 92-unit amber thumbnail.
            float vw = Mathf.Min(ColW, 760f);
            float vx = -vw * 0.5f;
            float mapSize = Mathf.Clamp(vw * 0.31f, 180f, 236f);
            RouteMap.Build(body, t, new Vector2(0.5f, 1f), new Vector2(vx, y), mapSize);
            float top = y;
            float tx = vx + mapSize + 14f;
            float tw = vw - mapSize - 14f;
            var vname = MenuKit.Label(body, t.name, 22, new Vector2(0.5f, 1f),
                new Vector2(tx, y), TextAnchor.MiddleLeft, MenuKit.Accent, tw, height: 26f, bold: true);
            MenuKit.FitOneLine(vname, tw);
            // The purse rides on the numbers line: it is the third fact about
            // the venue, and a line of its own is thirty units a phone column
            // does not have once the car list is under it.
            int tier = LifeRules.StreetTier(S.streetRep).idx;
            var nums = MenuKit.Label(body, VenueNumbers(t), MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(tx, y - 28f), TextAnchor.MiddleLeft, Color.white, tw, height: 24f);
            MenuKit.FitOneLine(nums, tw);
            var purse = MenuKit.Label(body, "WIN " + MenuKit.Money(LifeRules.WinPrize[tier]) + "  ·  " +
                    LifeRules.StreetTier(S.streetRep).name + " tier",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(tx, y - 52f), TextAnchor.MiddleLeft,
                Color.white, tw, height: 24f);
            MenuKit.FitOneLine(purse, tw);
            int raceHour = PreRaceHour();
            int raceTraffic = PreRaceTraffic();
            string trafficWords = TrafficWords(t, raceTraffic);
            var whenLbl = MenuKit.Label(body, "RACING AT " + TimeOfDay.Label(raceHour) +
                    (trafficWords.Length > 0 ? "  ·  " + trafficWords : ""),
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(tx, y - 76f),
                TextAnchor.MiddleLeft, MenuKit.Accent, tw, height: 24f);
            MenuKit.FitOneLine(whenLbl, tw);
            y -= 106f;

            float half = (tw - 6f) * 0.5f;
            if (booked)
            {
                // The venue and the hour are the diary's and are not asked
                // again; the TRAFFIC can still be changed here, into the diary.
                var diary = MenuKit.Label(body, "IN THE DIARY — " + LifeRules.DateLabel(S.day) + "  ·  " +
                        LifeRules.SlotNames[bookedNow.slot], MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(tx, y), TextAnchor.MiddleLeft, MenuKit.Good, tw, height: 26f, bold: true);
                MenuKit.FitOneLine(diary, tw);
                y -= 32f;
                var bookedRef = bookedNow;
                TrafficStepper(t, raceTraffic, tx, y, half, 44f, v =>
                {
                    LifeRules.SetBookingTraffic(bookedRef, v);
                    LifeSimManager.Save();
                });
                y -= 50f;
            }
            else
            {
                // 44 tall, the steppers' height: a NAME-over-VALUE button in
                // 40 put its caption against the top rule on a phone.
                MenuKit.Button(body, "<  VENUE", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(tx, half), y), new Vector2(half, 44f),
                    () => StepTrack(-1), 17);
                MenuKit.Button(body, "VENUE  >", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(tx + half + 6f, half), y), new Vector2(half, 44f),
                    () => StepTrack(1), 17);
                y -= 50f;
                // WHAT TIME steps through the hours of the block the clock is
                // in (a race already in the diary carries its hour with it and
                // is not asked again, exactly as its venue is not); TRAFFIC
                // beside it (owner, 2026-09-30), each a NAME-over-VALUE stepper.
                StepperButton("TIME", "TIME", TimeOfDay.Label(raceHour), tx, y, half, 44f,
                    () => { raceHourPick = TimeOfDay.StepHour(S.slotIndex, raceHour); Rebuild(); });
                TrafficStepper(t, raceTraffic, tx + half + 6f, y, half, 44f, v => raceTrafficPick = v);
                y -= 50f;
            }
            // Whole: a stage's words end on its OpenStreetMap credit, which
            // the map beside them now needs.
            MenuKit.Para(body, t.blurb ?? "", MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(tx, y - 2f), out float blurbH, TextAnchor.UpperLeft, MenuKit.Dim, tw);
            y -= blurbH + 4f;
            y = Mathf.Min(y, top - mapSize - 10f);

            // ---- the car ----
            // Pre-race fuel gate, off the circuit actually picked and the car
            // actually chosen. The bar is deliberately LOW: every circuit has a
            // forecourt on it, so the question is only whether the car can
            // REACH one. Running on a half-tank and planning a stop is a
            // strategy, not a mistake — but the player is told.
            var car = S.ActiveCar;
            bool racedToday = LifeRules.RacedToday(S);
            float burn = car != null ? LifeRules.RaceFuelBurnPct(t.RaceMeters, car) : 0f;
            float need = car != null ? LifeRules.RequiredFuelPct(t, car) : 0f;
            bool lowFuel = car != null && car.fuel <= need;
            bool needsStop = !lowFuel && car != null && car.fuel <= burn;

            MenuKit.Rect(body, "Rule", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(vx, y), new Vector2(vw, 2f), MenuKit.Line);
            y -= 8f;
            // WHICH CAR — but only while that question is still open. Reached
            // from the zone line the player is already sitting in one; they
            // drove it down their own street to get here. So the list collapses
            // to the single row naming it, and it is not tappable: a list that
            // could swap the car under the driver, from a menu opened at the
            // kerb, would be offering something the world cannot do.
            if (raceFromLine)
            {
                MenuKit.Label(body, "THE CAR YOU DROVE OUT", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(vx, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, vw, height: 22f);
                y -= 24f;
                if (car != null) CarPickRow(ref y, vx, vw, car, true, "THIS ONE", null);
            }
            else
            {
                int here = 0;
                foreach (var c in S.cars) if (CarWhere.Available(S, c)) here++;
                MenuKit.Label(body, "PICK A CAR  ·  " + here + " OF " + S.cars.Count + " AT HOME",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(vx, y), TextAnchor.MiddleLeft,
                    MenuKit.Dim, vw, height: 22f);
                y -= 24f;
                foreach (var owned in S.cars)
                {
                    var captured = owned;
                    bool driving = owned.id == S.activeCar;
                    CarPickRow(ref y, vx, vw, owned, driving,
                        driving ? "THIS ONE" : "tap to take it",
                        CarWhere.Away(S, owned) ? null : (UnityEngine.Events.UnityAction)(() =>
                        {
                            S.activeCar = captured.id;
                            LifeSimManager.Save();
                            Rebuild();
                        }));
                }
            }
            if (S.cars.Count == 0)
            {
                MenuKit.Label(body, "No cars. The classifieds are in the paper.", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(vx, y), TextAnchor.MiddleLeft, MenuKit.Dim, vw,
                    height: 24f);
                y -= 28f;
            }
            y -= 6f;

            // Told BEFORE the race rather than discovered halfway round it.
            if (needsStop || lowFuel)
            {
                MenuKit.Label(body,
                    lowFuel
                        ? (t.hasFuelStop
                            ? "Not enough to reach the pumps."
                            : t.drag
                                ? "A strip has no pumps. Fill up first."
                                : "No services out there. Fill up first.")
                        : "Burns more than the tank holds — plan a stop at the pumps.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(vx, y),
                    TextAnchor.MiddleLeft, lowFuel ? MenuKit.Bad : MenuKit.Accent, vw, height: 24f);
                y -= 28f;
            }
            // THE WEATHER, but only when it is about to matter.
            //
            // A temperature gauge the player only meets halfway round the race
            // is a gauge that teaches them nothing until the bill arrives, and
            // the ambient is the one input to it they cannot change and can
            // plan around: the same marginal radiator is a warm lap in April
            // and a destroyed engine on a July afternoon. So the page that
            // launches the race says so — and says nothing at all about a
            // healthy car on a mild day, because a permanent weather line is
            // chrome.
            // THE FORECAST at the venue for the hour booked (weather layers,
            // 2026-10-25): the sky and the ground, then the air, the road and
            // the bridges - a July afternoon on Bogue Banks is not one on
            // Mount Mitchell, and a bridge can be ice when the road is wet.
            var fc = Seasons.At(S.day, raceHour, t.id);
            MenuKit.Label(body, "WEATHER  " + Seasons.SkyLine(fc), MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(vx, y), TextAnchor.MiddleLeft, MenuKit.Dim, vw, height: 24f);
            y -= 26f;
            MenuKit.Label(body, Seasons.TempLine(fc), MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(vx, y), TextAnchor.MiddleLeft, MenuKit.Dim, vw, height: 24f);
            y -= 26f;
            string heat = CoolingModel.PreRaceWarning(car, fc.airC);
            if (heat != null)
            {
                MenuKit.Label(body, heat, MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(vx, y), TextAnchor.MiddleLeft, MenuKit.Accent, vw, height: 24f);
                y -= 26f;
            }

            // Faults are the reason a race can go wrong, so they are on the
            // page you launch from. Three at most; the rest are in the garage.
            var seen = FaultView.KnownList(car);   // R0b: the one gate
            for (int i = 0; i < seen.Count && i < 3; i++)
            {
                string fx = S.debugMode ? FaultCatalog.EffectSummary(seen[i].id) : "";   // no effect numbers
                MenuKit.Label(body, Clip("! " + seen[i].label + (fx.Length > 0 ? " — " + fx : ""), 60),
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(vx, y), TextAnchor.MiddleLeft,
                    MenuKit.Bad, vw, height: 22f);
                y -= 22f;
            }
            if (seen.Count > 3)
            {
                MenuKit.Label(body, "+" + (seen.Count - 3) + " more — see MY CARS", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(vx, y), TextAnchor.MiddleLeft, MenuKit.Bad, vw,
                    height: 22f);
                y -= 22f;
            }
            y -= 4f;

            // ---- the door ----
            //
            // TWO DOORS, and which one is drawn depends on where the player is
            // standing. This page is reached from the house, where it is the
            // planner for the block the clock is in — set the venue, write it
            // into the diary, come back to it when you drive out — and from the
            // ZONE LINE at the end of your own street, where the player is in
            // the car with the engine running and the only thing left to do is
            // go. START is the line's button and only the line's; a house that
            // could start a race would be the teleport the drive out replaced.
            if (!raceFromLine)
            {
                BuildRacePlanDoor(ref y, vx, vw, venue, booked, bookedNow, raceHour,
                                  TrafficLevels.VenueHasTraffic(t) ? raceTraffic : -1);
                return;
            }

            // The car the keys are on is at a shop, and nothing else was
            // picked. It is the first refusal because it is the only one the
            // player can fix from this page: tap a car that is at home.
            bool carGone = CarWhere.Away(S, car);
            string startLabel = car == null ? "NO CAR TO RACE"
                : carGone ? "YOUR CAR IS AT " + CarWhere.ShopName(CarWhere.PlaceOf(S, car))
                : racedToday ? "RACED TODAY — BACK TOMORROW"
                : lowFuel ? (t.hasFuelStop ? "TOO LOW TO REACH THE PUMPS"
                             : t.drag ? "LOW FUEL — NO PUMPS ON A STRIP"
                                      : "LOW FUEL — NO PUMPS OUT THERE")
                : "START  >>";
            bool canRace = car != null && !carGone && !racedToday && !lowFuel;
            int capturedVenue = venue;
            bool capturedBooked = booked;
            // Read off the booking BEFORE it is struck out below: the hour is
            // written in the diary with the race, and a StartRace that asked
            // for it afterwards would find no booking and run the block's own.
            int capturedHour = raceHour;
            int capturedTraffic = TrafficLevels.VenueHasTraffic(t) ? raceTraffic : -1;
            MenuKit.Button(body, startLabel, new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(Mathf.Min(vw, 560f), 64f),
                canRace ? (UnityEngine.Events.UnityAction)(() =>
                {
                    // The appointment is over the moment you set off for it: a
                    // booking that survived a race the player quit out of would
                    // sit there claiming to still be due.
                    S.trackIndex = capturedVenue;
                    if (capturedBooked) LifeRules.Unbook(S, S.day);
                    LifeSimManager.Save();
                    StartRace(false, null, capturedHour, capturedTraffic);
                }) : null, 21, canRace ? RaceBg : MenuKit.BtnBgDisabled);
            y -= 70f;
        }

        /// <summary>
        /// The pre-race page's door WHEN IT IS OPENED FROM THE HOUSE: write the
        /// race into this block, or strike it out again. No START — the house
        /// cannot start a race any more, and saying so plainly beats a greyed
        /// button that looks like a bug.
        /// </summary>
        void BuildRacePlanDoor(ref float y, float vx, float vw, int venue, bool booked,
                               RaceBooking bookedNow, int raceHour, int raceTraffic)
        {
            float bw = Mathf.Min(vw, 560f);
            if (booked)
            {
                MenuKit.Button(body, "CANCEL THIS RACE", new Vector2(0.5f, 1f), new Vector2(0f, y),
                    new Vector2(bw, 56f), () =>
                    {
                        LifeRules.Unbook(S, S.day);
                        LifeSimManager.Save(); Rebuild();
                        Toast("struck out of the diary");
                    }, 19);
                y -= 62f;
                // Centred on the column's CENTRE: vx is its left edge, and a
                // centred label placed there hung half off the page.
                MenuKit.Para(body,
                    "Booked for " + LifeRules.SlotNames[bookedNow.slot].ToLowerInvariant() +
                    ". DRIVE out and the line at the end of the street starts it.",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(vx + vw * 0.5f, y - 2f), out float hintH,
                    TextAnchor.UpperCenter, MenuKit.Accent, vw);
                y -= hintH + 6f;
                return;
            }

            // RacedToday is the one refusal worth spelling out here rather than
            // at the line: it is a fact about the DAY, and the day is what this
            // page is for. The rest — fuel, a car on a ramp — are conditions of
            // setting off and belong to the screen you set off from.
            bool racedToday = LifeRules.RacedToday(S);
            bool canBook = !racedToday && LifeRules.CanBookAt(S, S.day, S.slotIndex);
            int capturedVenue = venue;
            MenuKit.Button(body,
                racedToday ? "RACED TODAY — BACK TOMORROW"
                           : canBook ? "WRITE IT IN" : "NOT THIS BLOCK",
                new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(bw, 56f),
                canBook ? (UnityEngine.Events.UnityAction)(() =>
                {
                    S.trackIndex = capturedVenue;
                    LifeRules.Book(S, S.day, S.slotIndex, capturedVenue, false, raceHour, raceTraffic);
                    LifeSimManager.Save(); Rebuild();
                    Toast("in the diary — drive out when you are ready");
                }) : null, 19, canBook ? RaceBg : MenuKit.BtnBgDisabled);
            y -= 62f;
            MenuKit.Para(body,
                racedToday ? "One purse a day. The diary is open from tomorrow."
                           : "Sets the venue and the money. DRIVE out to start it.",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(vx + vw * 0.5f, y - 2f), out float bookH,
                TextAnchor.UpperCenter, MenuKit.Dim, vw);
            y -= bookH + 6f;
        }

        /// <summary>
        /// One car on a picking list: paint swatch, name, numbers, condition,
        /// and what is known to be wrong with it.
        ///
        /// Shared by the pre-race page and the DRIVE page, because two lists of
        /// the player's own cars that must agree will not — the same shape that
        /// once shipped a player holding thirteen scenes against an editor
        /// holding fourteen. The DRIVE page exists precisely because four
        /// launchers each had their own idea of which car was going.
        ///
        /// A null <paramref name="act"/> is a dead row: a car at a shop, or a
        /// list that is only being read.
        /// </summary>
        void CarPickRow(ref float y, float vx, float vw, OwnedCar owned, bool driving,
                        string hint, UnityEngine.Events.UnityAction act)
        {
            // A car at a shop stays IN the list — it is one of the player's
            // cars and leaving it out would read as the game having lost it —
            // but it is not a row that can be taken.
            bool gone = CarWhere.Away(S, owned);
            var spec = CarCatalog.Get(owned.specId);
            const float rowH = 54f;
            var row = MenuKit.Button(body, "", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(vx, vw), y), new Vector2(vw, rowH), act, 14,
                gone ? MenuKit.BtnBgDisabled
                     : driving ? new Color(0.42f, 0.34f, 0.10f, 1f) : (Color?)null);
            row.gameObject.name = "Btn_CAR_" + owned.id;
            var rt = (RectTransform)row.transform;
            var swatch = MenuKit.Rect(rt, "Paint", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(30f, 0f), new Vector2(44f, 30f), PaintOf(spec, owned));
            swatch.GetComponent<Image>().raycastTarget = false;
            MenuKit.Label(rt, (driving ? "> " : "") + Clip(owned.displayName, 40), 16,
                new Vector2(0f, 0.5f), new Vector2(84f, 9f), TextAnchor.MiddleLeft,
                gone ? MenuKit.Dim : driving ? MenuKit.Accent : Color.white, vw * 0.62f,
                height: 22f);
            string drv = spec != null ? DrvSide(spec, owned) + "  ·  " + CarSpec.ToHp(spec.hp) + " hp  ·  " : "";
            // Where a car that cannot be taken IS, in the line the fuel would
            // have been on (a tank nobody can drive is not news). WHEN it is
            // back goes on the right, under the condition: this column is 760
            // units at most, and both facts on one line ran straight through
            // the label at the other end of it.
            MenuKit.Label(rt, gone
                    ? CarWhere.Label(CarWhere.PlaceOf(S, owned)) + "  ·  UNAVAILABLE"
                    : drv + owned.odoMiles.ToString("N0") + " mi  ·  FUEL " +
                      Mathf.RoundToInt(owned.fuel) + "%",
                14, new Vector2(0f, 0.5f), new Vector2(84f, -11f), TextAnchor.MiddleLeft,
                gone ? MenuKit.Bad : MenuKit.Dim, vw * 0.62f, height: 20f);
            float worst = Mathf.Min(Mathf.Min(owned.engine, owned.tires),
                                    Mathf.Min(owned.carHP, owned.paint));
            MenuKit.Label(rt, S.debugMode ? Mathf.RoundToInt(worst) + "%"
                                          : LifeRules.ConditionLabel(worst),
                16, new Vector2(1f, 0.5f), new Vector2(-24f, 9f), TextAnchor.MiddleRight,
                worst > 60f ? MenuKit.Good : worst > 30f ? MenuKit.Accent : MenuKit.Bad,
                140f, height: 22f);
            int known = KnownFaults(owned);
            MenuKit.Label(rt, gone ? CarWhere.ReadyLabel(S, owned)
                    : known > 0 ? known + " known fault" + (known == 1 ? "" : "s")
                    : hint,
                14, new Vector2(1f, 0.5f), new Vector2(-24f, -11f), TextAnchor.MiddleRight,
                gone ? MenuKit.Accent : known > 0 ? MenuKit.Bad : MenuKit.Dim,
                gone ? 320f : 220f, height: 20f);
            y -= rowH + 6f;
        }

        /// <summary>
        /// WHICH CAR — the only question the house asks about a drive.
        ///
        /// Everything that used to be declared here (clocking on, heading for
        /// the meet, picking Charlotte over the town) is asked at the zone line
        /// instead, where the player is in the car and can see the road. What
        /// is left is the one thing the line genuinely cannot ask, because by
        /// then it has already been answered by whatever is parked under them.
        ///
        /// The page draws every owned car, not just the drivable ones: "your
        /// other car is at the paint shop until Thursday" is the answer to
        /// "where is my car", and a list that silently omitted it would not be.
        /// </summary>
        void BuildDrive()
        {
            float y = -14f;
            PageHeader(ref y, "DRIVE");
            float vw = Mathf.Min(ColW, 760f);
            float vx = -vw * 0.5f;

            MenuKit.FitOneLine(MenuKit.Label(body, DriveLine(), 16, new Vector2(0.5f, 1f), new Vector2(vx, y),
                TextAnchor.MiddleLeft, DriveLineInk(), vw, height: 24f, bold: true), vw);
            y -= 26f;
            MenuKit.Label(body,
                "Take one down to the end of the street. The line there asks where you are going.",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(vx, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, vw, height: 22f);
            y -= 28f;

            MenuKit.Rect(body, "Rule", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(vx, y), new Vector2(vw, 2f), MenuKit.Line);
            y -= 8f;

            int here = 0;
            foreach (var c in S.cars) if (CarWhere.Available(S, c)) here++;
            MenuKit.Label(body, "PICK A CAR  ·  " + here + " OF " + S.cars.Count + " AT HOME",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(vx, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, vw, height: 22f);
            y -= 24f;

            foreach (var owned in S.cars)
            {
                var captured = owned;
                bool driving = owned.id == S.activeCar;
                // DRY IS A REFUSAL HERE, not at the line. The line's own rows
                // all want fuel too, so a car let out on fumes would drive
                // ninety seconds to a screen with every door shut on it and no
                // way back but the pause menu.
                bool dry = owned.fuel <= DriveFuelPct;
                // A blown engine is a refusal at the same door and for the same
                // reason the dry tank is one: the line at the end of the street
                // has no answer for a car that cannot get there.
                bool blown = owned.engineBlown;
                bool can = CarWhere.Available(S, owned) && !dry && !blown && !owned.noWheels;
                CarPickRow(ref y, vx, vw, owned, driving,
                    blown ? "ENGINE IS GONE" : owned.noWheels ? "NO WHEELS ON IT"
                    : dry ? "TANK IS DRY" : driving ? "drive it" : "take it and go",
                    can ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        S.activeCar = captured.id;
                        LifeSimManager.Save();
                        StartTown();
                    }) : null);
            }

            if (S.cars.Count == 0)
            {
                MenuKit.Label(body, "No cars. The classifieds are in the paper.", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(vx, y), TextAnchor.MiddleLeft, MenuKit.Dim,
                    vw, height: 24f);
                y -= 28f;
            }
        }

        /// <summary>Title on the left, BACK on the right, for the pages that
        /// hang off MAIN now that they are not tabs. The strip's MAIN cell and
        /// B/Escape both go back too; this is the one a thumb finds.</summary>
        void PageHeader(ref float y, string title)
        {
            MenuKit.Label(body, title, MenuKit.Head, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, ColW - 160f, height: 40f, bold: true);
            y -= 48f;
        }

        // =================== actions ===================
        /// <summary>
        /// The last gate before any scene that puts the player in a car. Every
        /// button that leads here is already greyed when the car is at a shop;
        /// this is for the path nobody greyed — a pad press on a stale page, a
        /// hop from another scene — because what it guards against is the
        /// player driving round town in a car the game says is on a ramp.
        /// </summary>
        bool CarIsHere()
        {
            string refused = LifeRules.DriveRefusal(S, S.ActiveCar);
            if (refused == null) return true;
            Toast(refused);
            return false;
        }

        /// <summary>
        /// The other last gate: is this venue a race this BUILD can run? The
        /// pickers never offer the other edition's venues, so this is for a
        /// path nobody filtered — an old save, a meet roll, a series opened
        /// before the editions. False means nothing was loaded and the player
        /// has been told; a LoadScene on a scene the build lacks is a black
        /// screen with no error.
        /// </summary>
        bool VenueHere(int trackIndex)
        {
            if (TrackCatalog.Offered(trackIndex) &&
                TrackCatalog.SceneShipped(TrackCatalog.SceneIndex(trackIndex)))
                return true;
            string name = trackIndex >= 0 && trackIndex < TrackCatalog.Count
                ? TrackCatalog.At(trackIndex).name : "that venue";
            // ASCII only: the player's font has no em dash (see CityFrontEnd).
            Toast(Clip(name, 22).ToUpperInvariant() + " IS NOT IN THIS EDITION");
            return false;
        }

        /// <param name="hour">The <see cref="TimeOfDay"/> index to race at, or
        /// -1 for the block's own. The pre-race page passes the hour it SHOWED
        /// (a booking's, or the page's pick); a call-out from the RIVALS page
        /// has no page to pick on and takes the block's.</param>
        void StartRace(bool practice = false, BlacklistRival rival = null, int hour = -1, int traffic = -1)
        {
            if (!CarIsHere()) return;
            // THE VENUE MUST BE IN THIS BUILD, asked before anything is spent
            // or stamped: a challenge leg begun and a scene that is not there
            // would be a loss for a race that could never be run.
            if (!VenueHere(rival != null ? Blacklist.SeriesTrack(S)
                                         : Mathf.Clamp(S.trackIndex, 0, TrackCatalog.Count - 1)))
                return;
            // The race is the block. Whatever the drive out to it left owing,
            // ApplyRaceResult is about to charge — see driveUnpaid.
            driveUnpaid = false;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.CarId = S.activeCar;
            RaceHandoff.CarSpecId = S.ActiveCar != null ? S.ActiveCar.specId : "";
            // A challenge runs on the ROAD THE SERIES NAMED, not on whatever
            // the player last picked for themselves: it is their call-out, and
            // three legs at one venue is what makes it a series.
            RaceHandoff.TrackIndex = rival != null ? Blacklist.SeriesTrack(S)
                                   : Mathf.Clamp(S.trackIndex, 0, TrackCatalog.Count - 1);
            RaceHandoff.TimeOfDayIndex = TimeOfDay.InSlot(hour, S.slotIndex) ? hour : RaceHour();
            raceHourPick = -1;
            // The traffic the page showed (-1: the hour's own, which is what a
            // call-out from the RIVALS page races in).
            RaceHandoff.TrafficLevel = TrafficLevels.Valid(traffic) ? traffic : -1;
            raceTrafficPick = -1;
            RaceHandoff.IsPractice = practice;
            // The tank the car is actually carrying. It burns down in real time
            // out there now, and it can be topped up at the forecourt, so this
            // is a starting balance rather than a budget.
            RaceHandoff.StartFuelPct = S.ActiveCar != null ? S.ActiveCar.fuel : 100f;

            // The purse travels WITH the race so the HUD can show what is at
            // stake and the apply-back pays from one number instead of
            // recomputing the tier on return.
            int tier = LifeRules.StreetTier(S.streetRep).idx;
            RaceHandoff.PurseWin = practice ? 0 : LifeRules.WinPrize[tier];

            // Who lines up. A challenge is 1v1 against the named car; anything
            // else is a catalog field picked around what the player is driving.
            // Both can decline — an unresolvable rival car or a catalog too thin
            // at this price leaves the scene's built-in RX-7 field standing,
            // which is a worse race but never a broken one.
            if (rival != null && LifeRules.FillRivalField(rival))
            {
                int stake = Blacklist.StakeRank(S);
                RaceHandoff.RivalRank = stake;
                RaceHandoff.RivalAlias = rival.alias;
                RaceHandoff.RivalSeries = Blacklist.SeriesBanner(S);
                RaceHandoff.PurseWin = Blacklist.Purse(stake);
                // COMMITTED AT THE START LINE. Whatever happens from here —
                // a finish, a quit, the app closing — this leg has been raced,
                // and an unreported one is a loss. Same contract the meet uses
                // for the same reason.
                Blacklist.BeginLeg(S);
            }
            else
            {
                LifeRules.FillOpponentField(S);
            }

            FillCarRequest();

            LifeSimManager.Save();
            SceneGate.Load(TrackCatalog.SceneIndex(RaceHandoff.TrackIndex));
        }

        /// <summary>
        /// A call-out from the car meet: one opponent, THEIR car, the venue
        /// they named, and their money.
        ///
        /// StartRace's sibling rather than a flag on it, because nearly
        /// everything StartRace reads off the save is wrong here: the venue is
        /// the driver's and must not re-point S.trackIndex (the player's own
        /// default), the purse is the driver's, the field is one car, and the
        /// race neither spends a block nor burns the daily cap
        /// (RaceHandoff.MeetRace). What is the same is the half that describes
        /// the player's car, and that is FillCarRequest for both.
        ///
        /// The run is written into the night HERE, at the launch: a driver you
        /// lined up against and lost to has been raced, and so has one you
        /// quit out on.
        /// </summary>
        bool StartMeetRace(MeetRacer racer)
        {
            if (racer == null || racer.spec == null || !CarIsHere()) return false;
            if (!VenueHere(Mathf.Clamp(racer.trackIndex, 0, TrackCatalog.Count - 1))) return false;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.CarId = S.activeCar;
            RaceHandoff.CarSpecId = S.ActiveCar.specId;
            RaceHandoff.TrackIndex = Mathf.Clamp(racer.trackIndex, 0, TrackCatalog.Count - 1);
            RaceHandoff.TimeOfDayIndex = RaceHour();
            RaceHandoff.StartFuelPct = S.ActiveCar.fuel;
            RaceHandoff.MeetRace = true;
            RaceHandoff.MeetAlias = racer.alias;
            RaceHandoff.PurseWin = CarMeets.PurseFor(S, racer);
            RaceHandoff.OpponentSpecIds = racer.spec.id;
            RaceHandoff.OpponentSkills = racer.skill.ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture);
            // The name on the board, found at the meet: the same challenge the
            // RIVALS page launches, so the ladder records it the same way —
            // opening the series on the spot if the player had not called them
            // out yet. When the board says this is not a rank race (they are
            // mid-series with somebody else, say), it is still a race; it just
            // does not count for one.
            if (racer.IsRival && Blacklist.BeginMeetLeg(S, racer.rivalAlias))
            {
                RaceHandoff.RivalRank = Blacklist.StakeRank(S);
                RaceHandoff.RivalAlias = racer.rivalAlias;
                RaceHandoff.RivalSeries = Blacklist.SeriesBanner(S);
            }
            CarMeets.BeginRun(S, racer);
            FillCarRequest();
            LifeSimManager.Save();
            SceneGate.Load(TrackCatalog.SceneIndex(RaceHandoff.TrackIndex));
            return true;
        }

        /// <summary>
        /// The half of the handoff that describes THE CAR — parts, faults, and
        /// getting it off the stands — shared by races and free roam, because
        /// a blown head gasket does not care which of the two you left in.
        /// </summary>
        void FillCarRequest() => FillCarRequestFor(S);

        /// <summary>The same contract, from anywhere. The pizza shop is a
        /// separate scene with no menu in it and it still has to hand over a
        /// car that carries its own parts and its own faults.</summary>
        public static void FillCarRequestFor(LifeState S) => FillCarRequestFor(S, S.ActiveCar);

        /// <summary>
        /// The same contract for a car that is NOT the player's.
        ///
        /// A test drive is the only caller and it is the reason the overload
        /// exists: routed through the one-argument version, a seller's car
        /// would race carrying the PLAYER'S upgrades, the player's tune and
        /// the player's faults — and the last line would drop the player's own
        /// car off its jack stands in a garage they are not standing in. Every
        /// S.ActiveCar in here was that bug waiting to happen.
        /// </summary>
        public static void FillCarRequestFor(LifeState S, OwnedCar car)
        {
            // The colour it is actually wearing. Empty for everything nobody
            // has had resprayed, which is the factory answer and the path this
            // took before the body shop existed.
            RaceHandoff.CarPaintSkin = car != null ? car.paintSkin : null;
            RaceHandoff.CarWheelKey = car != null ? car.wheelKey : null;
            // The debug bench's drive-side pick (empty outside a debug career
            // and on every car that was only ever sold one way).
            RaceHandoff.DriveSidePick = DebugCarOps.SidePick(S, car);
            // ...and its lamp-lens pick (A outside a debug career and on every
            // shell without a lens variant).
            RaceHandoff.LampLensB = DebugCarOps.LensB(S, car);

            // Parts the car is carrying become the advantage it races with.
            var tuned = car;
            if (tuned != null)
            {
                RaceHandoff.UpPower = tuned.upPower;
                RaceHandoff.UpWeight = tuned.upWeight;
                RaceHandoff.UpBrakes = tuned.upBrakes;
                RaceHandoff.UpSuspension = tuned.upSuspension;
                RaceHandoff.UpTires = tuned.upTires;
                RaceHandoff.UpSeat = tuned.upSeat;
                RaceHandoff.Welded = tuned.welded;
                RaceHandoff.Supercharged = tuned.supercharged;
                RaceHandoff.TurboKit = tuned.turbo;
                // The advanced tune, gated HERE rather than in the race scene.
                // This is already the one place that knows which parts this car
                // carries, so it is the one place the unlock rule belongs;
                // everything downstream can then apply a setup without asking
                // whether it was allowed.
                RaceHandoff.Setup = CarSetupGate.Sanitize(tuned, CarCatalog.Get(tuned.specId));
            }

            // Faults the car is carrying become the handicap it races under.
            var agg = FaultCatalog.Aggregate_(car);
            RaceHandoff.AccelMult = agg.accelMult;
            RaceHandoff.GripMult = agg.gripMult;
            RaceHandoff.BrakeMult = agg.brakeMult;
            RaceHandoff.SteerPull = agg.steerPull;
            RaceHandoff.SteerPullDeg = agg.steerPullDeg;   // R0a: alignment, road-wheel degrees
            RaceHandoff.ShiftMult = agg.shiftMult;
            RaceHandoff.FuelMult = agg.fuelMult;
            // The coolant gauge's handicap. engineWearMult is the field the
            // catalog already uses to mark a fault as one that cooks the
            // engine — cooling_fail is 3, a weeping oil pan is 2, everything
            // else is 1 — so the cooling system is what is left after it,
            // floored so no combination of faults can divide by nothing.
            RaceHandoff.CoolMult = Mathf.Clamp(1f / Mathf.Max(1f, agg.engineWearMult), 0.3f, 1f);
            RaceHandoff.HideGauges = agg.hideGauges;
            RaceHandoff.RpmFlutter = agg.rpmFlutter;

            // And the cooling system as HARDWARE, which is the half of the
            // temperature gauge no fault can describe: a fault says the system
            // is failing, and these say which part and how far. Sent separately
            // so EngineTemp can give each one its own signature on the needle —
            // see CoolingModel.
            RaceHandoff.RadiatorCond = car != null ? car.radiator : 100f;
            RaceHandoff.FanCond = car != null ? car.fan : 100f;
            RaceHandoff.HoseCond = car != null ? car.hoses : 100f;
            RaceHandoff.CoolantPct = car != null ? car.coolant : 100f;
            HeatSoak.Prime(S, car);   // R1a part 2: how long it has sat (heat soak)
            RaceHandoff.EngineCond = car != null ? car.engine : 100f;

            // Nobody drives away with the car still up on the stands. The
            // garage would happily draw it hovering over four of them for the
            // rest of the career otherwise, since raising it is a state and not
            // an errand.
            Toolbox.SetRaise(S, car, Toolbox.Raise.Ground);

            // The car's engine family is an on-demand bundle: start it now,
            // while the scene loads, rather than at the countdown.
            if (car != null) EngineVoiceLibrary.PrefetchSpec(car.specId);
        }

        /// <summary>
        /// Out into Charlotte. Same car contract as a race, none of the race:
        /// no purse, no field, no lap count — the exit stamps the session via
        /// CityMode and the apply-back banks metres, fuel and wear.
        /// </summary>
        /// <summary>
        /// Out to the town, which starts on your own driveway.
        ///
        /// Free roam like Charlotte — the exit stamps the session through
        /// CityMode and the apply-back banks metres, fuel and wear — but with
        /// no TrackIndex, because the town is not a venue in the catalog. See
        /// TrackCatalog.TownSceneIndex for why it stayed out of it.
        /// </summary>
        void StartTown()
        {
            // HOME is the town's west end on the merged map (TownLayout): the
            // town scene, whose baked spawn is your own drive.
            int idx = Town.TownLayout.HomeSceneIndex;
            if (idx <= 0 || idx >= SceneManager.sceneCountInBuildSettings)
            {
                Toast("the town is not in this build");
                return;
            }
            if (!CarIsHere()) return;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.FreeRoam = true;
            RaceHandoff.CarId = S.activeCar;
            RaceHandoff.CarSpecId = S.ActiveCar != null ? S.ActiveCar.specId : "";
            RaceHandoff.TimeOfDayIndex = RaceHour();
            RaceHandoff.StartFuelPct = S.ActiveCar != null ? S.ActiveCar.fuel : 100f;
            FillCarRequest();
            LifeSimManager.Save();
            SceneGate.Load(idx);
        }

        /// <summary>
        /// The other end of the same road: your street to the shops.
        ///
        /// Identical to StartTown but for the scene, and it exists as a second
        /// method rather than a parameter because the two are different PLACES
        /// with different reasons to be there — one is where the car lives, the
        /// other is where the errands are.
        /// </summary>
        void StartShops()
        {
            int idx = TrackCatalog.TownSceneIndex;
            if (idx <= 0 || idx >= SceneManager.sceneCountInBuildSettings)
            {
                Toast("the town is not in this build");
                return;
            }
            if (!CarIsHere()) return;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.FreeRoam = true;
            RaceHandoff.CarId = S.activeCar;
            RaceHandoff.CarSpecId = S.ActiveCar != null ? S.ActiveCar.specId : "";
            RaceHandoff.TimeOfDayIndex = RaceHour();
            RaceHandoff.StartFuelPct = S.ActiveCar != null ? S.ActiveCar.fuel : 100f;
            FillCarRequest();
            LifeSimManager.Save();
            SceneGate.Load(idx);
        }

        /// <returns>False when nothing was loaded (the car is not here, or
        /// this edition has no Charlotte): the player has been told, and the
        /// caller must draw a page.</returns>
        bool StartFreeRoam()
        {
            // MAIN ships no Charlotte (see Edition). The line at the end of the
            // street never offers it there; this is for anything that asks
            // anyway — a hop from an older build's state, say.
            if (!TrackCatalog.TryIndexOfShipped("Charlotte", out int roam) ||
                !TrackCatalog.SceneShipped(TrackCatalog.SceneIndex(roam)))
            {
                Toast("CHARLOTTE IS ITS OWN EDITION NOW, NOT THIS ONE");
                return false;
            }
            if (!CarIsHere()) return false;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.FreeRoam = true;
            RaceHandoff.CarId = S.activeCar;
            RaceHandoff.CarSpecId = S.ActiveCar != null ? S.ActiveCar.specId : "";
            RaceHandoff.TrackIndex = roam;
            RaceHandoff.TimeOfDayIndex = RaceHour();
            RaceHandoff.StartFuelPct = S.ActiveCar != null ? S.ActiveCar.fuel : 100f;
            // The first drive ends at a pump, and a full tank is offered no pump.
            if (pendingFirstDrive)
            {
                pendingFirstDrive = false;
                RaceHandoff.FirstDrive = true;
                RaceHandoff.StartFuelPct = Mathf.Min(RaceHandoff.StartFuelPct, 60f);
            }

            FillCarRequest();

            LifeSimManager.Save();
            SceneGate.Load(TrackCatalog.SceneIndex(RaceHandoff.TrackIndex));
            return true;
        }

        /// <summary>
        /// Clock on.
        ///
        /// Every job in the game is a button that adds money — except this one.
        /// FOOD DELIVERY sends the player to the SHOP: they collect an order at
        /// the counter, carry it out to their own car and drive it to the door,
        /// and the tip is paid on arrival rather than here. The activity slot
        /// and the pay are spent and earned over there (PizzaShift, then the
        /// delivery branch of ApplyRaceResult), so nothing is charged twice.
        ///
        /// It falls back to the old instant shift when the player has no car or
        /// no fuel, because a job that becomes impossible the moment the tank
        /// runs dry is a career that cannot recover — and walking to work is a
        /// perfectly ordinary thing to do.
        /// </summary>
        void DoWork()
        {
            // THE SHIFT ON FOOT, and that is all this is now.
            //
            // It used to open with a drive: CLOCK ON in the house loaded your
            // own street with a signpost pointing at Tony's. That button is
            // gone. Clocking on happens at the counter, in the town, and the
            // way to a counter is DRIVE — one door out of the house, one
            // question at the line. A second launcher here would be exactly the
            // redundancy this pass removed, and it would be the worse of the
            // two, because it is the one that decides the errand for you.
            //
            // What is left is the case no car can answer: every car on a ramp,
            // or every tank dry. A job that becomes impossible the moment the
            // player cannot drive is a career that cannot recover, and walking
            // to work is a perfectly ordinary thing to do.
            string msg = LifeRules.WorkOneDay(S);
            // ActWork, not the no-arg BUSY it used to pass. ShiftSkipped reads
            // "employed, shift block, spent on anything but WORK", so a walked
            // shift recorded as BUSY wrote SHIFT SKIPPED across the block the
            // player had just worked.
            // A whole shift: two blocks, or to closing (LifeRules.SpendShift).
            LifeRules.ClockOnShift(S);
            LifeRules.SpendShift(S);
            LifeSimManager.Save();
            Rebuild();
            Toast(msg);
        }

        void DoSleep()
        {
            // Sleeping ends the day, and a car parked outside a body shop is
            // not somewhere you wake up. Whatever errand was open is over.
            Town.TownReturn.Clear();
            bool overnight = LifeRules.SleepIsTheNight(S);
            bool late = LifeRules.LateNightOwed(S);
            LifeRules.Sleep(S);
            LifeSimManager.Save();
            tab = "main";
            Rebuild();
            // NOT the date. The header already carries the date and the band,
            // an arm's length above this, and printing it a second time in a
            // black bar across the foot of the page put a second, louder copy
            // of it on top of the menu - which is what made the menu hard to
            // read. This says what CHANGED instead.
            Toast((late ? "SLEPT IT OFF \u2014 " : overnight ? "SLEPT THE NIGHT \u2014 " : "A NAP \u2014 ") +
                  LifeRules.SlotNames[S.slotIndex]);
        }

        // =================== toast ===================
        Text statusText;
        /// <summary>Unscaled time the toast stops being news.
        ///
        /// It used to have no expiry at all: a toast was destroyed only by the
        /// NEXT toast, so the last thing that happened sat in a black bar over
        /// the foot of the menu for as long as the player stayed on it. After a
        /// sleep that was the date, printed across the log, over the buttons
        /// under it - reported as the menu being hard to read, and correctly.
        /// A toast is a notification; a notification that never leaves is
        /// furniture.</summary>
        float toastExpires;
        const float ToastSeconds = 4.5f;

        void Toast(string msg)
        {
            // The pager rides out on whatever toast follows the rollover that
            // fired it. Every path that can roll the day — sleep, work, an
            // all-nighter, the race apply-back — ends in exactly one Toast, so
            // draining it here catches all of them instead of four call sites
            // each remembering to ask.
            if (!string.IsNullOrEmpty(LifeRules.lastPage))
            {
                msg = "PAGER — " + LifeRules.lastPage + "  ·  " + msg;
                LifeRules.lastPage = null;
            }
            // The enforced week's mail (v23): warnings, lay-offs, call-backs,
            // strikes and drops. There is no mail page; this is where it is read.
            if (!string.IsNullOrEmpty(Duty.lastNotice))
            {
                msg = "MAIL — " + Duty.lastNotice + "  ·  " + msg;
                Duty.lastNotice = null;
            }
            // The same ride for a car that came home from a shop while the
            // clock moved. It is the thing that changed about what the player
            // can DO this block, and it arrives on the toast that announces
            // the block — slept, worked, napped — by the same single funnel.
            if (!string.IsNullOrEmpty(LifeRules.lastCarBack))
            {
                msg = LifeRules.lastCarBack + "  ·  " + msg;
                LifeRules.lastCarBack = null;
            }
            // And a bottom end that went back in. Ahead of the "back from the
            // mechanic" line it rides beside, because a career that has spent a
            // week and four thousand dollars waiting for this sentence should
            // read it first.
            if (!string.IsNullOrEmpty(LifeRules.lastEngineJobDone))
            {
                msg = LifeRules.lastEngineJobDone + "  ·  " + msg;
                LifeRules.lastEngineJobDone = null;
            }
            if (statusText != null) Destroy(statusText.transform.parent.gameObject);
            // THE HOUSE MENU's phone keeps HANG UP and BACK TO THE WEB PAGE at the
            // page's foot (round COMPUTER 2): the toast stands in the header there,
            // clear of every control. And a toast never takes a click, on any page.
            bool toastUp = HomeMenu.On && tab == "phone";
            var box = MenuKit.Rect(canvas.transform, "Toast",
                new Vector2(0.5f, toastUp ? 1f : 0f), new Vector2(0.5f, toastUp ? 1f : 0f),
                new Vector2(0f, toastUp ? -4f : 24f), new Vector2(780f, 52f), new Color(0f, 0f, 0f, toastUp ? 0.92f : 0.78f));
            box.GetComponent<Image>().raycastTarget = false;
            statusText = MenuKit.Label(box, msg, 18, new Vector2(0.5f, 0.5f),
                Vector2.zero, TextAnchor.MiddleCenter, MenuKit.Accent, 760f, bold: true);
            statusText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            // Unscaled, because these menus run with no expectation about
            // Time.timeScale and a paused clock would pin the toast forever -
            // the exact bug being fixed, in a second costume.
            toastExpires = Time.unscaledTime + ToastSeconds;
        }

        /// <summary>Take the toast down once it has been read. Called from
        /// Update BEFORE the wizard/tab guards: the wizard toasts too, and a
        /// message that only expires on the pages that happen to have a tab bar
        /// is a message that does not expire.</summary>
        void TickToast()
        {
            if (statusText == null) return;
            if (Time.unscaledTime < toastExpires) return;
            Destroy(statusText.transform.parent.gameObject);
            statusText = null;
        }
    }
}
