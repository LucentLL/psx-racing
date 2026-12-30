using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Headless check on the LifeSim economy. The rollover pipeline is the piece
    /// RG2 had to fix twice (H237, H551) because day hooks raced a frame loop, so
    /// it is worth asserting rather than eyeballing: run 35 simulated days and
    /// confirm the calendar fires exactly the right number of paydays and bills,
    /// then run races until a fault surfaces and confirm it can actually be
    /// repaired.
    ///
    /// Runs off a LifeState built directly by LifeRules — no PlayerPrefs, no
    /// scene, no UI — so it is safe in batchmode and leaves no save behind.
    /// Menu: PSX Racing/Run LifeSim Self-Test.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static StringBuilder log;
        static int failures;

        [MenuItem("PSX Racing/Run LifeSim Self-Test")]
        public static void Run()
        {
            // Resources first: a killed edition build may have left some of
            // them parked, and every test below reads Resources.
            EditionParking.RecoverIfNeeded();
            log = new StringBuilder();
            failures = 0;
            // THE SELF-TEST IS ALWAYS THE WHOLE GAME, whatever edition the job
            // around it targets (verify.ps1 -Edition MAIN sets PSX_EDITION for
            // its audits): every test below was written against ALL, and the
            // editions are tested as editions by TestEditions, which simulates
            // each and puts this back.
            var editionWas = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            try { RunAll(); }
            finally { Edition.Simulate(editionWas); }
        }

        /// <summary>Only the paint's pins (TestPaintAndFilmGrade), for a
        /// shader-only change: seconds, no scene build needed. Writes
        /// PSXRacing_selftest_paint.txt.</summary>
        public static void RunPaint()
        {
            log = new StringBuilder();
            failures = 0;
            Guard(nameof(TestPaintAndFilmGrade), TestPaintAndFilmGrade);
            Guard(nameof(TestCarDotsShade), TestCarDotsShade);   // cardots: LifeSimSelfTest.CarDots.cs
            Line(failures == 0 ? "PAINT SELF-TEST OK" : "PAINT SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_paint.txt"), log.ToString());
        }

        /// <summary>Only the drive-side pins (TestDriveSideSpec), for the
        /// spec/pick pass: seconds, no scene build. Writes
        /// PSXRacing_selftest_driveside.txt.</summary>
        public static void RunDriveSide()
        {
            log = new StringBuilder();
            failures = 0;
            Guard(nameof(TestDriveSideSpec), TestDriveSideSpec);
            Line(failures == 0 ? "DRIVE SIDE SELF-TEST OK" : "DRIVE SIDE SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_driveside.txt"), log.ToString());
        }

        /// <summary>Only what a change to springs, dampers, faults or the
        /// lean can touch (ROLL-1222), for a shared sandbox: a minute or two,
        /// no scene build. Writes PSXRacing_selftest_roll.txt.</summary>
        public static void RunRoll()
        {
            log = new StringBuilder();
            failures = 0;
            var editionWas = Edition.Simulated;
            bool homeMenuWas = HomeMenu.On;
            Edition.Simulate(EditionKind.All);
            HomeMenu.On = false;
            try
            {
                Guard(nameof(TestFaultGate), TestFaultGate);
                Guard(nameof(TestCarCatalog), TestCarCatalog);
                Guard(nameof(TestRaceCarsBuilt), TestRaceCarsBuilt);
                Guard(nameof(TestUpgrades), TestUpgrades);
                Guard(nameof(TestAdvancedTuning), TestAdvancedTuning);
                Guard(nameof(TestDebugBench), TestDebugBench);
                Guard(nameof(TestDriveSideSpec), TestDriveSideSpec);
                Guard(nameof(TestSenseOfSpeed), TestSenseOfSpeed);
            }
            finally { HomeMenu.On = homeMenuWas; Edition.Simulate(editionWas); }
            Line(failures == 0 ? "ROLL SELF-TEST OK" : "ROLL SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_roll.txt"), log.ToString());
        }

        /// <summary>Only the track boards' tests, for a shared sandbox: seconds, no scene build. Writes
        /// PSXRacing_selftest_records.txt.</summary>
        public static void RunTrackRecords()
        {
            log = new StringBuilder();
            failures = 0;
            var editionWas = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            try { RunTrackRecordTests(); }
            finally { Edition.Simulate(editionWas); }
            Line(failures == 0 ? "RECORDS SELF-TEST OK" : "RECORDS SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_records.txt"), log.ToString());
        }

        /// <summary>Only the cockpit arms' pins (TestCockpitArms): seconds, no
        /// scene build. Writes PSXRacing_selftest_cockpitarms.txt.</summary>
        public static void RunCockpitArms()
        {
            log = new StringBuilder();
            failures = 0;
            Guard(nameof(TestCockpitArms), TestCockpitArms);
            Line(failures == 0 ? "COCKPIT ARMS SELF-TEST OK" : "COCKPIT ARMS SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_cockpitarms.txt"), log.ToString());
        }

        /// <summary>The driver's arms (2026-10-16): the HandsPack arm and its
        /// poses, hand over hand, the unwind, the shift and handbrake reaches,
        /// RHD - CockpitArmsShots.SelfTest, which the arms' shot job runs too.</summary>
        static void TestCockpitArms() => CockpitArmsShots.SelfTest(Check);

        /// <summary>PSX_SELFTEST_FIRST=TestTracks,TestEditions: these groups run before the rest of the suite (a run in a
        /// short slot, cut off, still tells what it was made for). Every group runs once either way; PSX_SELFTEST_REST=0
        /// leaves the rest out, and the log says so.</summary>
        static HashSet<string> firstOnly, ran;
        /// <summary>PSX_SELFTEST_FROM=TestHomeLot, PSX_SELFTEST_TO=TestDayLook: only the groups from the one to the other, both
        /// with them, in the suite's own order (the whole suite in parts, each inside its own time). PSX_SELFTEST_TRACKS=0:12
        /// lets the grid test open only these tracks of the catalog, both with them.</summary>
        static string from, to;
        static bool past;
        static int guardDepth;
        /// <summary>Set by a tool that runs groups on a save key of its own: every group starts on it, whatever the last one left.</summary>
        internal static string scratchEvery;
        static readonly List<string> slow = new List<string>();

        static void RunAll()
        {
            ran = new HashSet<string>();
            slow.Clear();
            from = System.Environment.GetEnvironmentVariable("PSX_SELFTEST_FROM"); if (from == "") from = null;
            to = System.Environment.GetEnvironmentVariable("PSX_SELFTEST_TO"); if (to == "") to = null;
            string part = from == null && to == null ? null : "only the groups from " + (from ?? "the first") + " to " + (to ?? "the last") + ", the others were NOT run";
            past = false;
            string first = System.Environment.GetEnvironmentVariable("PSX_SELFTEST_FIRST");
            if (!string.IsNullOrEmpty(first))
            {
                firstOnly = new HashSet<string>(first.Split(','));
                try { RunGroups(); }
                finally { firstOnly = null; }
                foreach (string g in first.Split(',')) if (!ran.Contains(g)) { failures++; Line("  FAIL PSX_SELFTEST_FIRST names no group of the suite: " + g); }
                Line("--- the groups asked for first are done, " + failures + " failures so far");
            }
            if (System.Environment.GetEnvironmentVariable("PSX_SELFTEST_REST") != "0") RunGroups();
            else Line("    (PSX_SELFTEST_REST=0: the rest of the suite was NOT run)");
            if (from != null) { failures++; Line("  FAIL PSX_SELFTEST_FROM names no group of the suite: " + from); from = null; }
            if (to != null && !past) { failures++; Line("  FAIL PSX_SELFTEST_TO names no group behind the first one: " + to); }
            if (part != null) Line("    (" + part + "; run: " + string.Join(", ", ran) + ")");
            ran = null; to = null; past = false;

            Line("    (the slowest groups: " + string.Join(", ", slow) + ")");
            Line(failures == 0 ? "SELF-TEST OK" : "SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_log.txt"),
                log.ToString());
        }

        static void RunGroups()
        {

            // EACH ONE IN ITS OWN NET.
            //
            // These used to be twenty-nine bare calls, and the log is built in
            // memory and written at the very end — so ONE exception anywhere in
            // the suite threw away the results of everything that had already
            // passed and everything that would have run after it. That happened:
            // a flaky assertion in TestMarket produced "SELF-TEST WROTE NOTHING
            // - it threw", which is indistinguishable from a compile failure and
            // tells you nothing about the twenty-eight tests that were fine.
            //
            // A throw is now a FAILURE, named and counted, and the suite carries
            // on. The whole point of a test run is the report.
            // v32 (round SHOPS): the suite tests the OLD paths (work booked from the
            // house) with the house menu OFF; the house menu's own tests (TestPlaces,
            // TestShops) switch it ON for themselves. Restored before the page renders.
            bool homeMenuWas = HomeMenu.On;
            HomeMenu.On = false;
            Guard(nameof(TestCatalogLoads), TestCatalogLoads);
            Guard(nameof(TestCalendarPipeline), TestCalendarPipeline);
            Guard(nameof(TestRepairEconomy), TestRepairEconomy);
            Guard(nameof(TestFaultGate), TestFaultGate);
            Guard(nameof(TestWearFaultCause), TestWearFaultCause);
            RunCrashR0aTests();   // R0a crash stop-gap: LifeSimSelfTest.CrashR0a.cs
            RunRoomR0cTests();    // R0c room for two, answers 1 and 8: LifeSimSelfTest.RoomR0c.cs
            RunDamageR1aTests();  // R1a located damage + DamageBank: LifeSimSelfTest.DamageR1a.cs
            RunFatesR1cTests();   // R1c-A the car and the driver after a crash: LifeSimSelfTest.FatesR1c.cs
            Guard(nameof(TestEngineTemp), TestEngineTemp);
            Guard(nameof(TestEngineDeath), TestEngineDeath);
            Guard(nameof(TestOldSaveMigrationCooling), TestOldSaveMigrationCooling);
            Guard(nameof(TestCarCatalog), TestCarCatalog);
            RunCarFactsTests();   // round D car facts + race/rally off the market: LifeSimSelfTest.CarFacts.cs
            Guard(nameof(TestRaceCarsBuilt), TestRaceCarsBuilt);
            Guard(nameof(TestEngineVoices), TestEngineVoices);
            Guard(nameof(TestCarModels), TestCarModels);
            Guard(nameof(TestCarsOwnModels), TestCarsOwnModels);   // 12-05 every car on his models: LifeSimSelfTest.Racers.cs
            Guard(nameof(TestTrafficMix), TestTrafficMix);   // 12-24 old traffic bodies stay out: LifeSimSelfTest.Traffic.cs
            Guard(nameof(TestTrafficStance), TestTrafficStance);   // 12-25 four wheels on the road at every distance: LifeSimSelfTest.TrafficStance.cs
            Guard(nameof(TestUpgrades), TestUpgrades);
            Guard(nameof(TestTurboPath), TestTurboPath);
            Guard(nameof(TestAdvancedTuning), TestAdvancedTuning);
            Guard(nameof(TestDebugBench), TestDebugBench);
            Guard(nameof(TestDriveSideSpec), TestDriveSideSpec);
            Guard(nameof(TestCockpitArms), TestCockpitArms);
            Guard(nameof(TestMarket), TestMarket);
            Guard(nameof(TestViewings), TestViewings);
            Guard(nameof(TestCityVisit), TestCityVisit);   // cars for sale in Charlotte: LifeSimSelfTest.CityVisit.cs
            Guard(nameof(TestJunkyard), TestJunkyard);
            Guard(nameof(TestPartsShelf), TestPartsShelf);
            Guard(nameof(TestPartsShelfSave), TestPartsShelfSave);
            Guard(nameof(TestSaveDowngrade), TestSaveDowngrade);
            Guard(nameof(TestSaveVersionLadder), TestSaveVersionLadder);
            Guard(nameof(TestRaceField), TestRaceField);
            Guard(nameof(TestBlacklist), TestBlacklist);
            Guard(nameof(TestTracks), TestTracks);
            Guard(nameof(TestLaneLadder), TestLaneLadder);
            Guard(nameof(TestParkwayLoops), TestParkwayLoops);
            Guard(nameof(TestReplay), TestReplay);
            Guard(nameof(TestSoundMix), TestSoundMix);   // the mixer: LifeSimSelfTest.Sound.cs
            Guard(nameof(TestPackSounds), TestPackSounds);   // doors, tyres, menus: LifeSimSelfTest.Sound.cs
            Guard(nameof(TestWaterB), TestWaterB);   // water part B: LifeSimSelfTest.WaterB.cs
            Guard(nameof(TestTapes), TestTapes);
            Guard(nameof(TestTapeFacing), TestTapeFacing);   // camcorder tapes: LifeSimSelfTest.Tapes.cs
            RunFootageRules();   // 12-25 one way, once: LifeSimSelfTest.Footage.cs
            Guard(nameof(TestPlaces), () => { HomeMenu.On = true; try { TestPlaces(); } finally { HomeMenu.On = false; } });   // the house menu's known places: LifeSimSelfTest.Places.cs
            Guard(nameof(TestShops), () => { HomeMenu.On = true; try { TestShops(); } finally { HomeMenu.On = false; } });   // the shops (v32): LifeSimSelfTest.Shops.cs
            Guard(nameof(TestRelations), () => { HomeMenu.On = true; try { TestRelations(); } finally { HomeMenu.On = false; } });   // round RELATIONS: LifeSimSelfTest.Relations.cs
            Guard(nameof(TestMenuOpen), () => { HomeMenu.On = true; try { TestMenuOpen(); } finally { HomeMenu.On = false; } });   // round MENU-OPEN: LifeSimSelfTest.MenuOpen.cs
            Guard(nameof(TestPhoneTalk), () => { HomeMenu.On = true; try { TestPhoneTalk(); } finally { HomeMenu.On = false; } });   // the phone as conversations (v36): LifeSimSelfTest.PhoneTalk.cs
            Guard(nameof(TestOnePhone), TestOnePhone);   // in its base or in the hand: LifeSimSelfTest.PhoneEvents.cs
            Guard(nameof(TestCarsTold), TestCarsTold);   // two cars of one name, told apart on the phone
            Guard(nameof(TestPhoneMore), () => { HomeMenu.On = true; try { TestPhoneMore(); } finally { HomeMenu.On = false; } });   // the other people on the phone (PC143): LifeSimSelfTest.PhoneMore.cs
            Guard(nameof(TestBodyShop), () => { HomeMenu.On = true; try { TestBodyShop(); } finally { HomeMenu.On = false; } });   // life148: LifeSimSelfTest.BodyShop.cs
            Guard(nameof(TestPcModel), TestPcModel);   // round PCMODEL-1215, the computer on the modelled PC: LifeSimSelfTest.PcModel.cs
            Guard(nameof(TestCamcorder), TestCamcorder);   // the camcorder: LifeSimSelfTest.Camcorder.cs
            Guard(nameof(TestCamcorderHands), TestCamcorderHands);   // replayfx: LifeSimSelfTest.ReplayFx.cs
            Guard(nameof(TestRain2), TestRain2);   // rain 2: LifeSimSelfTest.Rain2.cs
            Guard(nameof(TestRaceMap), TestRaceMap);
            Guard(nameof(TestTimeOfDay), TestTimeOfDay);
            Guard(nameof(TestCameraViews), TestCameraViews);
            Guard(nameof(TestToolbox), TestToolbox);
            Guard(nameof(TestInspection), TestInspection);
            Guard(nameof(TestCarXray), TestCarXray);
            Guard(nameof(TestHousingAndJobs), TestHousingAndJobs);
            Guard(nameof(TestShiftRoster), TestShiftRoster);
            Guard(nameof(TestWorkSchedule), TestWorkSchedule);
            Guard(nameof(TestCarClubs), TestCarClubs);
            Guard(nameof(TestMeetOrders), TestMeetOrders);
            Guard(nameof(TestEnforcedWeekSave), TestEnforcedWeekSave);
            Guard(nameof(TestCalendar), TestCalendar);
            Guard(nameof(TestDiary), TestDiary);
            Guard(nameof(TestRetiredVenues), TestRetiredVenues);
            Guard(nameof(TestDayRecord), TestDayRecord);
            Guard(nameof(TestSixBlocks), TestSixBlocks);
            Guard(nameof(TestCarWhere), TestCarWhere);
            Guard(nameof(TestCarMeets), TestCarMeets);
            Guard(nameof(TestDepartDoors), TestDepartDoors);
            Guard(nameof(TestEditions), TestEditions);
            Guard(nameof(TestEditionPark), TestEditionPark);
            Guard(nameof(TestRuntimeShaders), TestRuntimeShaders);
            Guard(nameof(TestGlyphs), TestGlyphs);
            Guard(nameof(TestCredits), TestCredits);
            Guard(nameof(TestDoorAudit), TestDoorAudit);
            Guard(nameof(TestCityProps), TestCityProps);
            Guard(nameof(TestGridStaging), TestGridStaging);
            Guard(nameof(TestHomeLot), TestHomeLot);
            Guard(nameof(TestMenuNavigation), TestMenuNavigation);
            Guard(nameof(TestSettingsPages), TestSettingsPages);   // every settings and LAB row reachable, nothing scrolls: LifeSimSelfTest.SettingsPages.cs
            Guard(nameof(TestSleepBlocks), TestSleepBlocks);
            Guard(nameof(TestSenseOfSpeed), TestSenseOfSpeed);
            Guard(nameof(TestNightLook), TestNightLook);
            Guard(nameof(TestDayLook), TestDayLook);
            Guard(nameof(TestTexDecode), TestTexDecode);
            Guard(nameof(TestArcade), TestArcade);
            RunInsuranceR1cTests();   // R1c-B insurance: LifeSimSelfTest.InsuranceR1c.cs
            RunEventsTests();   // v29 events: LifeSimSelfTest.Events.cs
            RunSkipAskTests();   // life148: the question before something booked is skipped: LifeSimSelfTest.SkipAsk.cs
            RunEventGapTests();   // life148: the hours between the races of an event: LifeSimSelfTest.EventGap.cs
            RunTrackRecordTests();   // v35 track records: LifeSimSelfTest.TrackRecords.cs
            RunLaunchTests();   // the standing start: LifeSimSelfTest.Launch.cs
            Guard(nameof(TestLaunchDeckStreets), TestLaunchDeckStreets);
            RunFix1Tests();   // fix pass 1 (concussion, the live bench, panel by stage): LifeSimSelfTest.Fix1.cs
            RunDamageViewTests();   // damageview: every view of a career car shows its condition: LifeSimSelfTest.DamageView.cs
            RunDamage2Tests();   // damage round 2: the panes that break, the wheels' curb rash: LifeSimSelfTest.Damage2.cs
            RunDamage3Tests();   // damage round 3: the cockpit through a shattered pane, no wavy lines: LifeSimSelfTest.Damage3.cs
            // R0b stop the leaks (LifeSimSelfTest.LeaksR0b.cs). LAST: its page
            // renders build the home screen in edit mode, and nothing after
            // them should inherit what that leaves behind.
            HomeMenu.On = homeMenuWas;
            RunLeaksR0bTests();
            if (firstOnly == null && (from == null && to == null || System.Environment.GetEnvironmentVariable("PSX_SELFTEST_BENCH") == "1")) RunBenchTests();   // it ends on the career save: last, once (PSX_BENCH_ONLY picks among its parts). HIDDEN-1222: the bench never tells whether a check passed: LifeSimSelfTest.Bench.cs
        }

        /// <summary>Run one test; turn anything it throws into a named failure
        /// rather than into the loss of the entire run.</summary>
        static void Guard(string name, System.Action test)
        {
            bool top = guardDepth == 0 && ran != null;   // a group inside a group goes with it
            if (top && firstOnly == null && (from != null || to != null))
            {
                if (past || from != null && name != from) return;
                from = null;
                past = name == to;
            }
            if (top && (firstOnly != null && !firstOnly.Contains(name) || !ran.Add(name))) return;
            if (top && scratchEvery != null) LifeSim.LifeSimManager.UseScratchSave(scratchEvery);   // (some groups go back to the career's key at their end)
            var clock = System.Diagnostics.Stopwatch.StartNew();
            guardDepth++;
            try { test(); }
            catch (System.Exception e)
            {
                failures++;
                Line("  FAIL " + name + " THREW: " + e.GetType().Name + " — " + e.Message);
                foreach (var l in (e.StackTrace ?? "").Split('\n'))
                    if (l.Contains("LifeSimSelfTest")) Line("         " + l.Trim());
            }
            finally { guardDepth--; }
            if (top && clock.Elapsed.TotalSeconds >= 20) slow.Add(name + " " + clock.Elapsed.TotalSeconds.ToString("0") + " s");
            SoFar(name, clock.Elapsed.TotalSeconds);
        }

        /// <summary>A run that is cut off (the machine is wanted) keeps what it had.</summary>
        static void SoFar(string name, double seconds)
        {
            try
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_sofar.txt"),
                    log + "  (so far: " + failures + " failures; the last part was " + name + ", " + seconds.ToString("0") + " s)\n");
            }
            catch (System.IO.IOException) { }
        }

        static void Line(string s) { log.AppendLine(s); }

        static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            Line((ok ? "  ok   " : "  FAIL ") + what + (got != null ? "  (got " + got + ")" : ""));
        }

        /// <summary>
        /// A promise about how the CARGO behaves on a seat that the seat's
        /// SHAPE decides — how far a crash throws a box, whether a better seat
        /// holds better. Printed, never failed. Owner, 2026-09-25: "physics
        /// should match the models. If I think they need to be adjusted I will
        /// get new models." Since then the seats' own meshes are the colliders,
        /// so these numbers are the models' to set, and a miss is a report for
        /// him (a "SEAT" line), not a regression. Integrity checks — friction,
        /// rest, a pizza never leaving a shut box, lids on their hinges — stay
        /// on Check.
        /// </summary>
        static void SeatCheck(bool ok, string what, object got = null)
        {
            Line((ok ? "  ok   " : "  SEAT ") + what + " [seat model]" + (got != null ? "  (got " + got + ")" : ""));
        }

        // ---------------------------------------------------------------
        //  The arcade (2026-11-03): nothing banked, cars like yours
        // ---------------------------------------------------------------
        /// <summary>
        /// THE ARCADE KEEPS ITS HANDS OFF THE CAREER. While a session is on,
        /// Edition.HasCareer reads false, so the save cannot be written and
        /// LifeSimManager.State is a throwaway - and when it ends, the career
        /// is exactly as it was. Then RACE's field: the count asked for, never
        /// the player's own car, road cars against a road car, every rival
        /// near it on power to weight; a parking deck races three; and a time
        /// trial's best is only ever beaten, never worsened.
        /// </summary>
        static void TestArcade()
        {
            Line("arcade:");
            var was = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            bool sessionWas = ArcadeMode.Active;
            try
            {
                LifeSimManager.DeleteSave();
                LifeSimManager.StartNewGame("ARC", 30, LifeRules.DefaultJobIndex);
                LifeSimManager.State.money = 12345;
                LifeSimManager.Save();

                ArcadeMode.Simulate(true);
                Check(!Edition.HasCareer, "an arcade session reads as no career");
                Check(!LifeSimManager.Persists && !LifeSimManager.HasSave, "and nothing is saved in it");
                var scratch = LifeSimManager.State;
                Check(scratch != null && scratch.playerName != "ARC", "a stray ask gets a throwaway, not the career",
                      scratch != null ? scratch.playerName : "null");
                if (scratch != null) scratch.money = 999999;
                LifeSimManager.Save();
                ArcadeMode.Simulate(false);
                Check(Edition.HasCareer, "the career is back when the session ends");
                Check(LifeSimManager.State.playerName == "ARC" && LifeSimManager.State.money == 12345,
                      "and exactly as it was", LifeSimManager.State.playerName + " $" + LifeSimManager.State.money);

                if (CarCatalog.Ready)
                {
                    var player = CarCatalog.Get(CityFrontEnd.DefaultCarId());
                    RaceHandoff.ClearAll();
                    bool filled = ArcadeMode.FillField(player, RaceField.MaxCars - 1);
                    string[] ids = (RaceHandoff.OpponentSpecIds ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries);
                    Check(filled && ids.Length == RaceField.MaxCars - 1, "RACE draws the rivals asked for", ids.Length);
                    float pace = player.hp / Mathf.Max(600f, player.kg), worst = 1f;
                    bool own = false, classMix = false;
                    foreach (var id in ids)
                    {
                        var c = CarCatalog.Get(id);
                        if (c == null) continue;
                        if (c.id == player.id) own = true;
                        if ((c.IsRaceCar || c.IsRallyCar) != (player.IsRaceCar || player.IsRallyCar)) classMix = true;
                        float r = (c.hp / Mathf.Max(600f, c.kg)) / pace;
                        worst = Mathf.Max(worst, r > 1f ? r : 1f / r);
                    }
                    Check(!own, "never the player's own car");
                    Check(!classMix, "road cars against a road car");
                    Check(worst < 1.6f, "every rival within 1.6x the player's power to weight",
                          worst.ToString("0.00") + "x for " + player.name);
                    RaceHandoff.ClearAll();
                }
                for (int i = 0; i < TrackCatalog.Count; i++)
                {
                    var t = TrackCatalog.At(i);
                    if (!t.IsDeckRun) continue;
                    Check(ArcadeMode.RivalsAt(t) <= RaceField.DragAndDeckCars - 1, "a parking deck races three rivals",
                          ArcadeMode.RivalsAt(t));
                    break;
                }
                const string Probe = "__selftest_course";
                PlayerPrefs.DeleteKey("psx.arcade.best." + Probe);
                Check(ArcadeMode.OfferBest(Probe, 100f, "A"), "a first time is a best");
                Check(!ArcadeMode.OfferBest(Probe, 101f, "B") && Mathf.Approximately(ArcadeMode.Best(Probe), 100f),
                      "a slower one is not", ArcadeMode.Best(Probe));
                Check(ArcadeMode.OfferBest(Probe, 99.5f, "C") && ArcadeMode.BestCar(Probe) == "C",
                      "a faster one is, with its car", ArcadeMode.BestCar(Probe));
                PlayerPrefs.DeleteKey("psx.arcade.best." + Probe);
                PlayerPrefs.DeleteKey("psx.arcade.bestcar." + Probe);
            }
            finally
            {
                ArcadeMode.Simulate(sessionWas);
                LifeSimManager.DeleteSave();
                Edition.Simulate(was);
            }
        }

        // ---------------------------------------------------------------
        //  Housing, delivery job, and the props the world stands up
        // ---------------------------------------------------------------
        static void TestHousingAndJobs()
        {
            Line("housing + jobs:");
            Check(LifeRules.Housing.Length >= 3 && LifeRules.Housing[0].slots == 1,
                  "starting rung is the 1-car-garage house");
            var seeded = LifeRules.SeedNewGame("TEST", 25, 0);
            bool known = false;
            foreach (var h in LifeRules.Housing) if (h.key == seeded.housingType) known = true;
            Check(known, "seeded housingType exists in the ladder", seeded.housingType);
            Check(LifeRules.HousingLabel(seeded.housingType).Contains("1-CAR"),
                  "seed labels as a one-car-garage house",
                  LifeRules.HousingLabel(seeded.housingType));

            bool hasDelivery = false;
            foreach (var j in LifeRules.Jobs) if (j.name == LifeRules.DeliveryJobName) hasDelivery = true;
            Check(hasDelivery, "FOOD DELIVERY is back in the job book");

            var s = LifeRules.SeedNewGame("TEST", 25, LifeRules.Jobs.Length - 1);
            Check(s.playerJob == LifeRules.DeliveryJobName,
                  "last job index seeds the delivery job", s.playerJob);
            s.ateToday = false; s.daysSinceEat = 2;
            LifeRules.WorkOneDay(s);
            Check(s.ateToday && s.daysSinceEat == 0, "a delivery shift feeds the driver");
            Check(s.pendingSalary > 0, "tips accrue into pendingSalary", s.pendingSalary);
        }

        /// <summary>
        /// The 1999 calendar, and the diary written on it.
        ///
        /// The whole date system rests on one coincidence that has to be true
        /// and would be silent if it were not: the game's week has always run
        /// FRI-SAT-SUN-MON..THU from day 1, and 1 January 1999 was a Friday. If
        /// that ever stopped agreeing, every screen would keep rendering
        /// perfectly and every day of the week would be wrong — a bug with no
        /// symptom except a player noticing that payday fell on a Tuesday.
        /// </summary>
        static void TestCalendar()
        {
            Line("calendar:");

            Check(LifeRules.Epoch.Year == 1999 && LifeRules.Epoch.Month == 1 &&
                  LifeRules.Epoch.Day == 1,
                  "a career starts on 1 January 1999", LifeRules.Epoch.ToString("yyyy-MM-dd"));
            Check(LifeRules.Epoch.DayOfWeek == System.DayOfWeek.Friday,
                  "which really was a Friday", LifeRules.Epoch.DayOfWeek);

            // Two years of it, so a leap year and every month length is covered.
            bool dowAgrees = true, roundTrips = true, monthLenOk = true;
            string firstBad = "";
            for (int day = 1; day <= 730; day++)
            {
                var real = LifeRules.DateOf(day);
                // DowNames is FRI-first, so index 0 is Friday and the real
                // DayOfWeek (Sunday-first) has to be shifted by five to compare.
                int realIdx = ((int)real.DayOfWeek - (int)System.DayOfWeek.Friday + 7) % 7;
                if (realIdx != LifeRules.Dow(day) && dowAgrees)
                { dowAgrees = false; firstBad = "day " + day + " " + real.ToString("yyyy-MM-dd"); }
                if (LifeRules.DayNumber(real) != day) roundTrips = false;
                if (LifeRules.DaysInMonth(day) !=
                    System.DateTime.DaysInMonth(real.Year, real.Month)) monthLenOk = false;
            }
            Check(dowAgrees, "the game's own FRI-first week IS the real 1999 week", firstBad);
            Check(roundTrips, "DayNumber and DateOf are inverses");
            Check(monthLenOk, "months are their real length");

            // The flat-30 counter this replaced said February had 30 days, and
            // the BILLS tab counts down to the 1st with that number.
            int feb1 = LifeRules.DayNumber(new System.DateTime(1999, 2, 1));
            Check(LifeRules.DaysInMonth(feb1) == 28, "February 1999 is 28 days",
                  LifeRules.DaysInMonth(feb1));
            Check(LifeRules.DayOfMonth(feb1) == 1 && LifeRules.MonthOf(feb1) == 2,
                  "and starts on its own 1st", LifeRules.DateLabel(feb1));

            // Bills fire on the 1st and nothing else. Counted over a year rather
            // than asserted at one date, because the failure mode of a calendar
            // change is a month that fires twice or not at all.
            int firsts = 0;
            for (int day = 1; day <= 365; day++) if (LifeRules.DayOfMonth(day) == 1) firsts++;
            Check(firsts == 12, "exactly twelve bill days in a year", firsts);

            int paydays = 0;
            for (int day = 1; day <= 364; day++) if (LifeRules.IsPayday(day)) paydays++;
            Check(paydays == 52, "and fifty-two paydays", paydays);

            // (2026-12-13, the owner: "Year should be always be 199X.") The year
            // is PRINTED as 199X; the calendar under it is the real one above.
            Check(LifeRules.DateLabel(1) == "FRI JAN 1 199X",
                  "the header prints the year as 199X", LifeRules.DateLabel(1));
            Check(LifeRules.MonthLabel(1) == "JANUARY 199X",
                  "and the calendar prints its month", LifeRules.MonthLabel(1));
            // Across a year end, and years on: the printed year never moves,
            // the weekday runs on without a break, the month is the real one.
            int dec31 = LifeRules.DayNumber(new System.DateTime(1999, 12, 31));
            Check(LifeRules.DateLabel(dec31) == "FRI DEC 31 199X" && LifeRules.DateLabel(dec31 + 1) == "SAT JAN 1 199X",
                  "a year end: FRI DEC 31 199X is followed by SAT JAN 1 199X",
                  LifeRules.DateLabel(dec31) + " -> " + LifeRules.DateLabel(dec31 + 1));
            bool never = true; string firstYear = "";
            for (int day = 1; day <= 3650; day++)
            {
                string l = LifeRules.DateLabel(day), m = LifeRules.MonthLabel(day), c = Camcorder.DateStamp(day);
                if (l.EndsWith(" 199X") && m.EndsWith(" 199X") && c.EndsWith(" 199X") &&
                    !l.Contains("19 9") && !l.Contains("200") && !m.Contains("200") && !c.Contains("200")) continue;
                never = false; firstYear = "day " + day + ": " + l + " | " + m + " | " + c; break;
            }
            Check(never, "ten years of days: the header, the calendar and the camcorder stamp all say 199X", firstYear);
            Check(LifeRules.MonthOf(dec31 + 1) == 1 && Seasons.Of(dec31 + 1) == Season.Winter &&
                  Seasons.Of(LifeRules.DayNumber(new System.DateTime(2000, 7, 15))) == Season.Summer,
                  "and the second year's seasons still follow its months", Seasons.Of(dec31 + 1));

            // (2026-12-13, the owner: "Start game (simulation mode) on June 1st.")
            Check(LifeRules.MonthOf(LifeRules.NewGameDay) == 6 && LifeRules.DayOfMonth(LifeRules.NewGameDay) == 1 &&
                  LifeRules.DateLabel(LifeRules.NewGameDay) == "TUE JUN 1 199X",
                  "a new simulation career starts on 1 June, a Tuesday", LifeRules.DateLabel(LifeRules.NewGameDay));
            var june = LifeRules.SeedNewGame("JUNE", 25, LifeRules.DefaultJobIndex, LifeRules.NewGameDay);
            Check(june.day == LifeRules.NewGameDay && june.slotIndex == new LifeState().slotIndex &&
                  june.calendarLog.Count > 0 && june.calendarLog[0].StartsWith("JUN 1:"),
                  "the wizard's seed stands on 1 June at the hour a career always started, and its diary says so",
                  "day " + june.day + ", slot " + june.slotIndex + ", " + (june.calendarLog.Count > 0 ? june.calendarLog[0] : "no diary"));
            Check(Seasons.Of(june.day) == Season.Summer, "in summer", Seasons.Of(june.day));
            Check(LifeRules.SeedNewGame("JAN", 25, LifeRules.DefaultJobIndex).day == 1,
                  "the tools' seed (no start day asked) is still day 1");
        }

        /// <summary>
        /// The diary: booking a race on a future day, and what happens to a
        /// booking nobody keeps.
        ///
        /// A booking is the only thing in the save that points FORWARD, so it is
        /// the only thing a rollover can silently lose or silently keep forever.
        /// Both were worth pinning: a booking that survives its own day sits on
        /// the home screen offering a race that was due last week, and one swept
        /// a day early vanishes the morning the player meant to drive it.
        /// </summary>
        static void TestDiary()
        {
            Line("diary:");

            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            int today = s.day;

            Check(!LifeRules.Book(s, today - 1, 0, false), "you cannot book yesterday");
            Check(LifeRules.Book(s, today + 3, 1, false), "you can book three days out");
            Check(!LifeRules.Book(s, today + 3, 2, false), "but only one race a day");
            Check(LifeRules.BookingOn(s, today + 3) != null &&
                  LifeRules.BookingOn(s, today + 3).trackIndex == 1,
                  "and the booking keeps its OWN venue",
                  LifeRules.BookingOn(s, today + 3)?.trackIndex);
            Check(LifeRules.BookingOn(s, today + 2) == null, "neighbouring days stay empty");

            LifeRules.Unbook(s, today + 3);
            Check(LifeRules.BookingOn(s, today + 3) == null, "cancelling clears it");

            // Live on its own day, gone the morning after. Driven through Sleep
            // so it is the real rollover doing the sweeping.
            LifeRules.Book(s, today + 1, 3, true);
            LifeRules.SleepUntilMorning(s);
            Check(LifeRules.BookingOn(s, s.day) != null,
                  "a booking is still there on the day it is for");
            Check(LifeRules.BookingOn(s, s.day).practice, "and remembers it was a practice lap");
            int logBefore = s.calendarLog.Count;
            LifeRules.SleepUntilMorning(s);
            Check(s.bookings.Count == 0, "and is gone the day after", s.bookings.Count);
            Check(s.calendarLog.Count > logBefore, "with a line in the diary saying it was missed");

            // Missing one costs nothing but the slot the player spent elsewhere.
            // Asserted because the absence ladder next door DOES bite, and the
            // two are easy to confuse into one rule.
            var t = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            float repBefore = t.streetRep;
            int moneyBefore = t.money;
            LifeRules.Book(t, t.day + 1, 2, false);
            LifeRules.SleepUntilMorning(t); LifeRules.SleepUntilMorning(t);
            Check(Mathf.Approximately(t.streetRep, repBefore) && t.money == moneyBefore,
                  "a missed booking is not a punishment", t.streetRep + " / " + t.money);

            // An old save has no bookings list in its JSON at all.
            var old = new LifeState();
            Check(old.bookings != null && old.bookings.Count == 0,
                  "a save with no diary reads back as an empty one");

            // ---- blocks (v13) ----
            // A booking is for a BLOCK of a day now, and the calendar offers
            // the RACE button only when the clock is standing in it.
            var b = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            b.slotIndex = LifeRules.NightSlot;
            Check(!LifeRules.CanBookAt(b, b.day, LifeRules.NoonSlot),
                  "a block already behind the clock cannot be booked");
            Check(LifeRules.CanBookAt(b, b.day, LifeRules.NightSlot),
                  "but the block the clock is in can");
            Check(LifeRules.Book(b, b.day + 3, LifeRules.NoonSlot, 1, false),
                  "a race goes into a block");
            Check(LifeRules.BookingAt(b, b.day + 3, LifeRules.NoonSlot) != null &&
                  LifeRules.BookingAt(b, b.day + 3, LifeRules.NightSlot) == null,
                  "and is found in that block and no other");
            Check(!LifeRules.CanBookAt(b, b.day + 3, LifeRules.NightSlot),
                  "one race a day still holds across blocks");
            Check(LifeRules.Book(b, b.day + 5, 2, false) &&
                  LifeRules.BookingOn(b, b.day + 5).slot == LifeRules.NightSlot,
                  "a booking made without a block lands on the night",
                  LifeRules.BookingOn(b, b.day + 5).slot);
            Check(!LifeRules.CanBookAt(b, b.day + LifeRules.BookingHorizonDays + 1, LifeRules.NoonSlot),
                  "and nothing past the horizon");

            // A v12 save's bookings have no block in their JSON, and JsonUtility
            // would hand them back as MORNING. The migration puts them on the
            // night, which is what they meant.
            var v12 = new LifeState { saveVersion = 12 };
            v12.bookings.Add(new RaceBooking { day = 3, slot = 0, trackIndex = TrackCatalog.V21IndexOf("BlueRidge") });
            LifeSimManager.Migrate(v12);
            Check(v12.saveVersion >= 13 && v12.bookings[0].slot == LifeRules.NightSlot,
                  "a v12 booking is migrated onto the night block", v12.bookings[0].slot);
        }

        /// <summary>
        /// THE FICTIONAL CIRCUITS ARE GONE (2026-10-25, save v22). The frozen
        /// v21 list is today's list plus the ten retired ids, in order; a v21
        /// career that remembered them loads with its real-road bookings
        /// re-pointed by id, the retired ones cancelled and said so, a live
        /// series moved to the rival's own road, and the pre-race venue on a
        /// race. Through the JSON, the way a real save comes back.
        /// </summary>
        static void TestRetiredVenues()
        {
            Line("retired venues (v22):");
            string[] retired = { "CityCircuit", "HarborPoint", "RidgePass", "AirfieldSprint", "DragQuarter", "DragEighth",
                                 "CityCircuitRev", "HarborPointRev", "RidgePassRev", "AirfieldSprintRev" };
            foreach (var id in retired)
                Check(TrackCatalog.IsRetired(id) && !TrackCatalog.TryIndexOf(id, out _) && TrackCatalog.V21IndexOf(id) >= 0,
                      id + " is retired: out of the catalog, still read from a v21 save");
            var survivors = new List<string>();
            for (int i = 0; i < TrackCatalog.V21Count; i++)
                if (!TrackCatalog.IsRetired(TrackCatalog.V21IdAt(i))) survivors.Add(TrackCatalog.V21IdAt(i));
            var todayIds = TrackCatalog.All.Select(t => t.id).ToList();
            // v30 appended Lake Lure, its twin and its four sections: the v21 survivors are today's list without them
            string[] v30Added = { "LakeLure", "LakeLureRev", "LakeLureShore", "LakeLureShoreRev", "LakeLureGorge", "LakeLureGorgeRev" };
            // and the Charlotte tracks (CityTracks: hostScene), appended after everything from their own files
            var beforeV30 = TrackCatalog.All.Where(t => System.Array.IndexOf(v30Added, t.id) < 0 && string.IsNullOrEmpty(t.hostScene))
                                            .Select(t => t.id).ToList();
            Check(TrackCatalog.V21Count == 57 && survivors.SequenceEqual(beforeV30) && v30Added.All(id => TrackCatalog.TryIndexOf(id, out _)),
                  "the frozen v21 list less the retired ids is today's list less the v30 additions, in order",
                  TrackCatalog.V21Count + " v21, " + survivors.Count + " kept vs " + beforeV30.Count + " today before v30");
            bool v29Same = true;
            for (int i = 0; i < survivors.Count; i++) if (TrackCatalog.At(TrackCatalog.RemapV29Index(i)).id != survivors[i]) v29Same = false;
            Check(v29Same, "every v29 index (the v22..v29 list) lands on the same venue today (RemapV29Index)");
            Check(TrackCatalog.All.All(t => !TrackCatalog.IsRetired(t.id) && !TrackCatalog.IsRetired(t.reverseOf) &&
                                            !TrackCatalog.IsRetired(t.sprintOf)),
                  "nothing today is, or races on, a retired venue");
            Check(!TrackCatalog.Offered(0) && TrackCatalog.At(0).IsRoam && TrackCatalog.Offered(TrackCatalog.FirstOffered()),
                  "index 0 is free roam now, and the fallback venue is a race", TrackCatalog.At(TrackCatalog.FirstOffered()).id);
            Check(TrackCatalog.Offered(TrackCatalog.CheckVenue) && TrackCatalog.At(TrackCatalog.CheckVenue).id == "GillespieGap",
                  "the editor checks' default venue is a real race road");
            var fresh = LifeRules.SeedNewGame("FRESH", 25, LifeRules.DefaultJobIndex);
            Check(TrackCatalog.Offered(fresh.trackIndex), "a new career's pre-race venue is a race",
                  TrackCatalog.At(fresh.trackIndex).id);
            Check(RaceHandoffDefaultsToARace(), "a cleared race handoff names a race, not free roam");

            // A v21 career that raced the old circuits.
            var s = LifeRules.SeedNewGame("OLDTIMER", 30, LifeRules.DefaultJobIndex);
            s.saveVersion = 21;
            s.trackIndex = TrackCatalog.V21IndexOf("CityCircuit");
            s.bookings.Clear();
            s.bookings.Add(new RaceBooking { day = s.day + 1, slot = LifeRules.NightSlot, trackIndex = TrackCatalog.V21IndexOf("DragQuarter") });
            s.bookings.Add(new RaceBooking { day = s.day + 2, slot = LifeRules.NightSlot, trackIndex = TrackCatalog.V21IndexOf("EmeraldIsle") });
            s.bookings.Add(new RaceBooking { day = s.day + 3, slot = LifeRules.NightSlot, trackIndex = TrackCatalog.V21IndexOf("HarborPointRev") });
            s.bookings.Add(new RaceBooking { day = s.day + 4, slot = LifeRules.NightSlot, trackIndex = TrackCatalog.V21IndexOf("DeckRunUnivThree") });
            Blacklist.SeedBoard(s);
            s.blChallenge = new RankChallenge
            {
                alias = "DEACON", openedDay = s.day, deadlineDay = s.day + 5,
                trackIndex = TrackCatalog.V21IndexOf("HarborPoint"), youLegs = 1,
            };
            int logBefore = s.calendarLog.Count;
            var back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
            LifeSimManager.TakeEditionNote();
            LifeSimManager.Migrate(back);
            string note = LifeSimManager.TakeEditionNote();
            LifeSimManager.EditionSanitize(back);
            Check(back.saveVersion == CurrentSaveVersion, "a v21 save migrates to the current version (v23)", back.saveVersion);
            Check(back.bookings.Count == 2 &&
                  back.bookings.Any(b => b.trackIndex == TrackCatalog.IndexOf("EmeraldIsle")) &&
                  back.bookings.Any(b => b.trackIndex == TrackCatalog.IndexOf("DeckRunUnivThree")),
                  "its Emerald Isle and deck-run bookings stay, on the same roads (new indices)",
                  string.Join(",", back.bookings.Select(b => TrackCatalog.At(b.trackIndex).id)));
            var said = back.calendarLog.Skip(logBefore).ToList();
            Check(said.Any(l => l.Contains("cancelled") && l.Contains("DRAG STRIP")) &&
                  said.Any(l => l.Contains("cancelled") && l.Contains("HARBOR POINT II")),
                  "the strip and Harbor Point II races are cancelled, and the diary names them", string.Join(" | ", said));
            Check(TrackCatalog.Offered(back.trackIndex), "the pre-race venue leaves Sunset City GP for a race",
                  TrackCatalog.At(back.trackIndex).id);
            Check(back.blChallenge.Live && back.blChallenge.youLegs == 1 &&
                  TrackCatalog.Offered(back.blChallenge.trackIndex),
                  "a live series on Harbor Point moves to a real road with its legs kept",
                  TrackCatalog.At(back.blChallenge.trackIndex).id);
            Check(said.Any(l => l.Contains("series moved") && l.Contains("HARBOR POINT")), "and says so");
            Check(note != null && note.Length <= LifeSimManager.NoteMax, "one short toast for the first screen", note);
            int keepCount = back.bookings.Count, keepTrack = back.trackIndex;
            LifeSimManager.Migrate(back);
            Check(back.bookings.Count == keepCount && back.trackIndex == keepTrack && LifeSimManager.TakeEditionNote() == null,
                  "a second load has nothing left to do");
            // A dead series' road is "none", not a retired index; a bare save
            // (pre-race venue 0, Sunset City GP when it was written) lands on
            // a race.
            var dead = new LifeState { saveVersion = 21, blChallenge = new RankChallenge { trackIndex = TrackCatalog.V21IndexOf("RidgePass") } };
            LifeSimManager.Migrate(dead);
            Check(dead.blChallenge.trackIndex == -1 && TrackCatalog.Offered(dead.trackIndex),
                  "a finished series on Ridge Pass forgets the road; a bare save lands on a race", dead.blChallenge.trackIndex);
            LifeSimManager.TakeEditionNote();
        }

        static bool RaceHandoffDefaultsToARace()
        {
            int keep = RaceHandoff.TrackIndex;
            bool keepFrom = RaceHandoff.FromLifeSim;
            RaceHandoff.ClearAll();
            bool ok = TrackCatalog.Offered(RaceHandoff.TrackIndex);
            RaceHandoff.TrackIndex = keep;
            RaceHandoff.FromLifeSim = keepFrom;
            return ok;
        }

        /// <summary>
        /// The day remembers what each block went on, and the calendar reads it
        /// back — today from the live record, yesterday from the log.
        ///
        /// This is the whole of "the time of day is currently highlighted, so
        /// choosing to sleep, race, or work on car would skip a shift" made
        /// checkable: a shift block spent on a race reads SKIPPED, one spent
        /// working does not, and the morning is never a shift at all.
        /// </summary>
        static void TestDayRecord()
        {
            Line("the day's record:");
            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            s.slotIndex = LifeRules.DawnSlot;
            int d = s.day;
            int N = LifeRules.NoonSlot, A = LifeRules.AfternoonSlot, E = LifeRules.EveningSlot,
                Ni = LifeRules.NightSlot, M = LifeRules.MorningSlot;

            LifeRules.Sleep(s);                                   // DAWN: a nap
            LifeRules.SpendActivitySlot(s, LifeRules.ActDrive);   // MORNING
            LifeRules.SpendActivitySlot(s, LifeRules.ActRace);    // NOON
            Check(LifeRules.SlotAct(s, d, LifeRules.DawnSlot) == LifeRules.ActSleep,
                  "a dawn slept through says SLEEP", LifeRules.SlotAct(s, d, 0));
            Check(LifeRules.SlotAct(s, d, N) == LifeRules.ActRace,
                  "a noon block raced says RACE", LifeRules.SlotAct(s, d, N));
            Check(LifeRules.SlotAct(s, d, A) == "", "and the block not reached yet says nothing");
            // THE SCHEDULE (v23): day 1 is a Friday and pizza delivery works
            // MON-THU, so a Friday noon raced away skips nothing.
            Check(!LifeRules.ShiftSkipped(s, d, N), "a Friday has no scheduled shift to skip");
            Check(!LifeRules.ShiftSkipped(s, d, M), "the morning is not a shift");
            Check(!LifeRules.ShiftSkipped(s, d, A), "and a block not yet spent is not skipped yet");

            LifeRules.ClockOnShift(s);
            LifeRules.SpendShift(s);                              // AFTERNOON + EVENING
            Check(s.slotIndex == Ni && LifeRules.SlotAct(s, d, A) == LifeRules.ActWork &&
                  LifeRules.SlotAct(s, d, E) == LifeRules.ActWork,
                  "a shift is two blocks: clocked on in the afternoon, worked through the evening",
                  LifeRules.SlotNames[s.slotIndex]);
            Check(!LifeRules.ShiftSkipped(s, d, N),
                  "and a day with a shift in it skipped nothing (the race at noon was the player's own)");
            LifeRules.ClockOnShift(s);
            LifeRules.SpendShift(s);                              // NIGHT, to closing: rolls the day
            Check(s.day == d + 1 && s.slotIndex == 0, "a shift taken at NIGHT ends at closing and rolls the day", s.day);
            Check(LifeRules.SlotAct(s, s.day, 0) == "", "the new day's record starts empty");
            Check(LifeRules.SlotAct(s, d, Ni) == LifeRules.ActWork,
                  "yesterday's night is read back from the log", LifeRules.SlotAct(s, d, Ni));
            Check(!LifeRules.ShiftSkipped(s, d, Ni), "a worked shift is not skipped");
            Check(s.dayLog.Count == 1 && s.dayLog[0].day == d && s.dayLog[0].acts.Count == 6,
                  "one closed day, one record of six blocks", s.dayLog.Count);
            Check(LifeRules.SlotAct(s, d + 5, 1) == "", "the future has no record");

            // A spend that does not say what it was for still leaves a word,
            // because blank means "not reached yet".
            LifeRules.SpendActivitySlot(s);
            Check(LifeRules.SlotAct(s, s.day, 0) == LifeRules.ActErrand,
                  "an unnamed spend reads as BUSY", LifeRules.SlotAct(s, s.day, 0));
            Check(LifeRules.ActLabel(LifeRules.ActErrand).Length > 0 &&
                  LifeRules.ActLabel("").Length == 0, "every word has a label and blank has none");

            // The log is pruned, oldest first.
            for (int i = 0; i < LifeRules.DayLogKeep + 10; i++) LifeRules.SleepUntilMorning(s);
            // Weeks slept away with scheduled shifts in them: two misses inside
            // the window and the shop lays the driver off (v23).
            Check(s.laidOff && !string.IsNullOrEmpty(s.playerJob),
                  "weeks slept through the schedule end in a lay-off, not a sacking", s.laidOff);
            // Nobody unemployed skips a shift.
            s.playerJob = "";
            Check(!LifeRules.ShiftSkipped(s, s.day - 1, Ni), "no job, no shift to skip");
            s.playerJob = LifeRules.DeliveryJobName;
            Check(s.dayLog.Count == LifeRules.DayLogKeep, "the log keeps six weeks", s.dayLog.Count);
            Check(s.dayLog[s.dayLog.Count - 1].day == s.day - 1,
                  "and its newest entry is yesterday", s.dayLog[s.dayLog.Count - 1].day);
            Check(LifeRules.SlotAct(s, d, 1) == "", "a day older than the log reads blank, not wrong");

            // A v12 save has no record at all in its JSON.
            var old = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            old.slotActs = null;
            old.dayLog = null;
            old.slotIndex = LifeRules.NightSlot;
            LifeRules.Sleep(old);
            Check(old.slotActs != null && old.slotActs.Count == 6 && old.dayLog != null &&
                  old.dayLog.Count == 1, "a save with no record grows one on its first sleep",
                  old.slotActs?.Count);

            // The calendar's week starts on Sunday and converts from the game's
            // own FRI-first day of the week.
            Check(LifeRules.WeekCol(1) == 5, "day 1 (a Friday) is the sixth column", LifeRules.WeekCol(1));
            Check(LifeRules.WeekStart(1) == -4, "so its week starts four days before the career",
                  LifeRules.WeekStart(1));
            bool sundays = true;
            for (int day = 1; day <= 400; day++)
            {
                int ws = LifeRules.WeekStart(day);
                if (LifeRules.WeekCol(ws) != 0 || ws > day || day - ws > 6) sundays = false;
                if (LifeRules.WeekDayNames[LifeRules.WeekCol(day)] !=
                    LifeRules.DowNames[LifeRules.Dow(day)]) sundays = false;
            }
            Check(sundays, "every week starts on the Sunday at or before the day, and the names agree");
        }


        /// <summary>
        /// SIX BLOCKS A DAY (save v21; owner, 2026-10-04: "Calendar should be
        /// opened to 6 slots" - three made a race at night impossible to
        /// plan for, because the night was also the only place the night's
        /// sleep could go). Pins what each rule costs at the finer grain:
        /// the night's sleep is two blocks and can be taken LATE after a
        /// night race; a shift is two blocks or to closing; a race, a nap and
        /// an errand are one; meets stay on Friday and Saturday NIGHT; and an
        /// old three-block career moves onto the six with nothing lost and
        /// nothing double-booked.
        /// </summary>
        static void TestSixBlocks()
        {
            Line("six blocks:");
            int Dw = LifeRules.DawnSlot, M = LifeRules.MorningSlot, N = LifeRules.NoonSlot,
                E = LifeRules.EveningSlot, Ni = LifeRules.NightSlot;

            // ---- a night race, and the late night after it ----
            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            int d = s.day;
            Check(LifeRules.Book(s, d, Ni, 1, false, TimeOfDay.Night),
                  "a race can be written into tonight's NIGHT block");
            Check(LifeRules.BookingHour(LifeRules.BookingAt(s, d, Ni)) == TimeOfDay.Night,
                  "and it runs at NIGHT");
            s.slotIndex = Ni;
            s.health = 80f; s.ateToday = true; s.daysSinceSleep = 0;
            LifeRules.SpendActivitySlot(s, LifeRules.ActRace);    // the night race: rolls the day
            Check(s.day == d + 1 && s.slotIndex == Dw, "racing the NIGHT block rolls the day to DAWN");
            Check(s.daysSinceSleep == 1 && LifeRules.LateNightOwed(s),
                  "the rollover counted the night as missed, for now", s.daysSinceSleep);
            Check(LifeRules.SleepBlocks(s) == 2 && LifeRules.WakeSlot(s) == N,
                  "so SLEEP at DAWN is the night's sleep, late: DAWN + MORNING, up at NOON",
                  LifeRules.SleepCaption(s));
            float hBefore = s.health;
            LifeRules.Sleep(s);
            Check(s.slotIndex == N && s.daysSinceSleep == 0 && s.health > hBefore,
                  "a player who races at night sleeps later and is rested", s.health + " / " + s.daysSinceSleep);
            Check(LifeRules.SlotAct(s, s.day, Dw) == LifeRules.ActSleep &&
                  LifeRules.SlotAct(s, s.day, M) == LifeRules.ActSleep,
                  "and the calendar shows both blocks slept");

            // Up all night AND all morning: the night stays missed.
            var t = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            t.slotIndex = Ni;
            LifeRules.SpendActivitySlot(t, LifeRules.ActRace);
            LifeRules.SpendActivitySlot(t, LifeRules.ActDrive);   // DAWN spent awake
            Check(!LifeRules.LateNightOwed(t) && t.daysSinceSleep == 1 && LifeRules.SleepBlocks(t) == 1,
                  "a dawn spent awake is an all-nighter, and a morning sleep is a nap", t.daysSinceSleep);

            // ---- the ordinary night, and the early one ----
            var u = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            int ud = u.day;
            u.slotIndex = Ni;
            Check(LifeRules.SleepCaption(u).Contains("THE NIGHT") && LifeRules.WakeSlot(u) == M,
                  "SLEEP at NIGHT says THE NIGHT, up at MORNING", LifeRules.SleepCaption(u));
            LifeRules.Sleep(u);
            Check(u.day == ud + 1 && u.slotIndex == M && u.daysSinceSleep == 0,
                  "a night's sleep from NIGHT is NIGHT + DAWN, up at MORNING", LifeRules.SlotNames[u.slotIndex]);
            // An evening with nothing written into its night (no meet, no
            // booked race): the early night. (Day 2, where this used to
            // stand, is a Saturday - a meet night.)
            while (CarMeets.MeetAt(u.day, Ni)) u.day++;
            ud = u.day - 1;
            u.slotIndex = E;
            LifeRules.Sleep(u);
            Check(u.day == ud + 2 && u.slotIndex == Dw, "an early night from EVENING is up at DAWN, for a dawn race");
            u.slotIndex = N;
            LifeRules.Sleep(u);
            Check(u.slotIndex == LifeRules.AfternoonSlot && u.day == ud + 2, "a nap is one block");
            u.slotIndex = M;
            Check(LifeRules.SleepCaption(u).StartsWith("A NAP"), "and says so", LifeRules.SleepCaption(u));
            LifeRules.SleepUntilMorning(u);
            Check(u.day == ud + 3 && u.slotIndex == M, "SleepUntilMorning lands on tomorrow's MORNING",
                  u.day + " " + LifeRules.SlotNames[u.slotIndex]);
            // A NIGHT WITH PLANS (owner, 2026-10-19: sleeping from EVENING
            // skipped the car meet): SLEEP never sleeps through a meet or a
            // booked race - from EVENING it is a nap, up at NIGHT.
            while (!CarMeets.MeetAt(u.day, Ni)) u.day++;
            int md = u.day;
            u.slotIndex = E;
            Check(LifeRules.NightHasPlans(u) && LifeRules.WakeSlot(u) == Ni && LifeRules.SleepCaption(u).StartsWith("A NAP"),
                  "SLEEP at EVENING on a meet night says A NAP, up at NIGHT", LifeRules.SleepCaption(u));
            LifeRules.Sleep(u);
            Check(u.day == md && u.slotIndex == Ni, "and wakes at NIGHT the same day, the meet still ahead",
                  u.day + " " + LifeRules.SlotNames[u.slotIndex]);

            // ---- the shop's hours and the shift ----
            Check(!LifeRules.ShiftSlot(Dw) && !LifeRules.ShiftSlot(M) && LifeRules.ShiftSlot(N) &&
                  LifeRules.ShiftSlot(E) && LifeRules.ShiftSlot(Ni),
                  "Tony's takes drivers NOON to NIGHT (12:00 - 4:00), as it always did");
            var w = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            w.slotIndex = N;
            LifeRules.ClockOnShift(w);
            LifeRules.SpendShift(w);
            Check(w.slotIndex == E, "a shift clocked on at NOON is NOON + AFTERNOON", LifeRules.SlotNames[w.slotIndex]);
            LifeRules.SpendShift(w);
            Check(w.slotIndex == Dw && w.day == 2,
                  "and one at EVENING is EVENING + NIGHT, to closing: two runs is still a full day");
            w.slotIndex = M;
            LifeRules.SpendShift(w);
            Check(w.slotIndex == M, "and the shop takes nobody in the MORNING");

            // ---- one race a day holds across six blocks ----
            var b = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            Check(LifeRules.Book(b, b.day + 1, E, 1, false, TimeOfDay.Dusk) &&
                  !LifeRules.CanBookAt(b, b.day + 1, Ni),
                  "an EVENING race and a NIGHT race on one day is still two races");

            // ---- a v20 career moves onto the six (MigrateToSixBlocks) ----
            var old = new LifeState { saveVersion = 20, day = 10, slotIndex = 1 };   // old DAY block
            old.slotActs = new List<string> { LifeRules.ActSleep, "", "" };
            old.dayLog = new List<DayRecord>
                { new DayRecord { day = 9, morning = LifeRules.ActInspect, afternoon = LifeRules.ActWork,
                                  night = LifeRules.ActRace } };
            // Venues as a v20 save writes them: V21-layout indices of real roads
            // (the fictional ones would be cancelled by v22 - TestRetiredVenues).
            int v21Br = TrackCatalog.V21IndexOf("BlueRidge"), v21Ei = TrackCatalog.V21IndexOf("EmeraldIsle");
            int v21Lb = TrackCatalog.V21IndexOf("LangstonBridge"), v21Ab = TrackCatalog.V21IndexOf("AtlanticBeachBridge");
            old.bookings.Add(new RaceBooking { day = 10, slot = 2, trackIndex = v21Br, hourPick = 0 });                       // tonight, NIGHT
            old.bookings.Add(new RaceBooking { day = 11, slot = 2, trackIndex = v21Ei, hourPick = TimeOfDay.Dusk + 1 });      // tomorrow at DUSK
            old.bookings.Add(new RaceBooking { day = 12, slot = 1, trackIndex = v21Lb, hourPick = TimeOfDay.Sunset + 1 });    // a DAY race at SUNSET
            old.bookings.Add(new RaceBooking { day = 13, slot = 0, trackIndex = v21Ab, hourPick = TimeOfDay.Dawn + 1 });      // a MORNING race at DAWN
            old.pendingParts.Add(new PendingPart { carId = "x", faultId = "y", readyDay = 12, readySlot = 0 });
            old.pendingParts.Add(new PendingPart { carId = "x", faultId = "z", readyDay = 11, readySlot = 1 });
            LifeSimManager.Migrate(old);
            Check(old.saveVersion == CurrentSaveVersion, "a v20 save is migrated through v21 and v22 to v23", old.saveVersion);
            Check(old.slotIndex == N, "the clock in the old DAY block is at NOON, the start of it",
                  LifeRules.SlotNames[old.slotIndex]);
            Check(old.slotActs.Count == 6 && old.slotActs[Dw] == LifeRules.ActSleep &&
                  old.slotActs[M] == LifeRules.ActSleep && old.slotActs[N] == "",
                  "today's slept MORNING is a slept DAWN and MORNING", string.Join(",", old.slotActs));
            var r9 = old.dayLog[0];
            Check(r9.Act(Dw) == LifeRules.ActInspect && r9.Act(N) == LifeRules.ActWork &&
                  r9.Act(LifeRules.AfternoonSlot) == LifeRules.ActWork && r9.Act(Ni) == LifeRules.ActRace,
                  "the day log spreads each old block over its two");
            var b10 = LifeRules.BookingOn(old, 10); var b11 = LifeRules.BookingOn(old, 11);
            var b12 = LifeRules.BookingOn(old, 12); var b13 = LifeRules.BookingOn(old, 13);
            Check(b10 != null && b10.slot == Ni && LifeRules.BookingHour(b10) == TimeOfDay.Night,
                  "an old NIGHT booking is a NIGHT race", b10 != null ? b10.slot : -1);
            Check(b11 != null && b11.slot == E && LifeRules.BookingHour(b11) == TimeOfDay.Dusk,
                  "one at DUSK is an EVENING race at dusk", b11 != null ? b11.slot : -1);
            Check(b12 != null && b12.slot == E && LifeRules.BookingHour(b12) == TimeOfDay.Sunset,
                  "a DAY race at SUNSET is an EVENING race at sunset", b12 != null ? b12.slot : -1);
            Check(b13 != null && b13.slot == Dw && LifeRules.BookingHour(b13) == TimeOfDay.Dawn,
                  "a MORNING race at DAWN is a DAWN race", b13 != null ? b13.slot : -1);
            Check(old.bookings.Count == 4 && b10.trackIndex == TrackCatalog.IndexOf("BlueRidge") &&
                  b13.trackIndex == TrackCatalog.IndexOf("AtlanticBeachBridge"),
                  "nothing lost, venues kept, one race a day");
            Check(old.pendingParts[0].readySlot == M && old.pendingParts[1].readySlot == N,
                  "a job promised for the old MORNING is ready at MORNING, the old DAY at NOON",
                  old.pendingParts[0].readySlot + "," + old.pendingParts[1].readySlot);
            // Through the JSON, the way a real save comes back: the v13 record
            // fields still read, and a fresh save is born at 22.
            var json = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(old));
            Check(json.slotActs.Count == 6 && json.dayLog[0].Act(Ni) == LifeRules.ActRace &&
                  json.bookings[0].slot == Ni, "and the migrated career saves and loads");
            Check(new LifeState().saveVersion == CurrentSaveVersion && new LifeState().slotActs.Count == 6,
                  "a new career is born on six blocks");
            // An old NIGHT clock: the whole of the night is still ahead of it.
            var night = new LifeState { saveVersion = 20, day = 5, slotIndex = 2 };
            night.slotActs = new List<string> { LifeRules.ActWork, LifeRules.ActRace, "" };
            LifeSimManager.Migrate(night);
            Check(night.slotIndex == E && night.slotActs[LifeRules.AfternoonSlot] == LifeRules.ActRace &&
                  night.slotActs[E] == "",
                  "a career standing in the old NIGHT is at EVENING, nothing of the night spent",
                  LifeRules.SlotNames[night.slotIndex]);
        }

        // ---------------------------------------------------------------
        //  The delivery roster
        // ---------------------------------------------------------------
        /// <summary>
        /// WHERE A CAR IS, and whether the player can have it.
        ///
        /// The owner's rule (2026-09-18): every car says where it is — garage,
        /// driveway, yard, mechanic, dealership, paint shop — and one that is
        /// away being worked on is UNAVAILABLE until a stated time, which is on
        /// the calendar. None of it is stored; it is read off the job queue and
        /// the order of the cars. So what is asserted here is the READING: the
        /// three home places fill in order, a shop job moves the car and the
        /// keys, the ready time is the job's own, and the calendar's pick-up
        /// entry is in the block the job is promised for and nowhere else.
        /// </summary>
        static void TestCarWhere()
        {
            Line("where the cars are:");
            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(s);
            if (!CarCatalog.Ready || CarCatalog.All.Count < 20)
            { Check(false, "the catalog is loaded"); return; }
            s.garageSlots = 6;
            s.money = 500000;
            var a = s.ActiveCar;
            var b = CarMarket.MakeOwnedCar(s, CarCatalog.All[3], 80, 1000f, 9000);
            var c = CarMarket.MakeOwnedCar(s, CarCatalog.All[9], 80, 1000f, 9000);
            var d = CarMarket.MakeOwnedCar(s, CarCatalog.All[17], 80, 1000f, 9000);

            Check(CarWhere.PlaceOf(s, a) == CarPlace.Garage, "the car you drive is in the GARAGE",
                  CarWhere.PlaceOf(s, a));
            // No DRIVEWAY bay: on the home street the drive is the garage's
            // only way out (see CarWhere.DrivewayBays).
            Check(CarWhere.PlaceOf(s, b) == CarPlace.Yard && CarWhere.PlaceOf(s, c) == CarPlace.Yard &&
                  CarWhere.PlaceOf(s, d) == CarPlace.Yard,
                  "the rest are in the YARD, the drive left clear", CarWhere.PlaceOf(s, b));
            s.activeCar = c.id;
            Check(CarWhere.PlaceOf(s, c) == CarPlace.Garage && CarWhere.PlaceOf(s, a) == CarPlace.Yard,
                  "taking another car's keys puts THAT one in the garage");
            s.activeCar = a.id;

            // A mechanic's job takes the car, and the keys.
            var f = new CarFault { id = "test_clutch", label = "Slipping clutch", hidden = false,
                                   stat = "engine", cost = 300, days = 2, add = 10 };
            a.faults.Add(f);
            int day0 = s.day;
            string err = LifeRules.OrderRepair(s, a, f, FaultCatalog.Venue.Mechanic);
            Check(err == null, "a mechanic's job is accepted", err);
            Check(CarWhere.PlaceOf(s, a) == CarPlace.Mechanic && !CarWhere.Available(s, a),
                  "the car is AT THE MECHANIC and cannot be driven", CarWhere.PlaceOf(s, a));
            Check(s.activeCar == b.id, "the keys moved to the next car that is at home", s.activeCar);
            Check(CarWhere.PlaceOf(s, b) == CarPlace.Garage,
                  "which is now the one in the garage", CarWhere.PlaceOf(s, b));
            Check(!string.IsNullOrEmpty(LifeRules.lastDropOff) &&
                  LifeRules.lastDropOff.Contains(CarWhere.MechanicName),
                  "and the booking says where the car went", LifeRules.lastDropOff);
            LifeRules.lastDropOff = null;
            Check(CarWhere.ReadyLabel(s, a).Contains("MORNING"),
                  "its ready time names the block", CarWhere.ReadyLabel(s, a));
            Check(!CarWhere.HomeOrder(s).Contains(a), "and it has left the home lot's parking order");

            // A car is in ONE place.
            var g = new CarFault { id = "test_rotors", label = "Warped rotors", hidden = false,
                                   stat = "tires", cost = 200, days = 1, add = 10 };
            a.faults.Add(g);
            Check(LifeRules.OrderRepair(s, a, g, FaultCatalog.Venue.Dealer) != null,
                  "the dealership cannot work on a car that is at the mechanic's");
            Check(LifeRules.OrderRepair(s, a, g, FaultCatalog.Venue.Mechanic) == null,
                  "but the mechanic can be given more to do");
            LifeRules.lastDropOff = null;

            // THE CALENDAR ENTRY: in the block the LAST job is promised for,
            // and in no other.
            var job = CarWhere.AwayJob(s, a);
            Check(job != null && job.readyDay == day0 + 2,
                  "the car comes back when its LAST job is done", job != null ? job.readyDay : -1);
            Check(CarWhere.ReturnsAt(s, day0 + 2, LifeRules.MorningSlot).Count == 1,
                  "the calendar has it coming back that morning");
            Check(CarWhere.ReturnsAt(s, day0 + 1, LifeRules.MorningSlot).Count == 0 &&
                  CarWhere.ReturnsAt(s, day0 + 2, LifeRules.NoonSlot).Count == 0,
                  "and in no other block");

            // It comes HOME when the day comes, says so, and the keys stay put.
            LifeRules.SleepUntilMorning(s);
            Check(CarWhere.Away(s, a), "it is still away the morning after");
            LifeRules.SleepUntilMorning(s);
            Check(!CarWhere.Away(s, a), "and home the morning it was promised for");
            Check(!string.IsNullOrEmpty(LifeRules.lastCarBack), "the morning's toast says it is back",
                  LifeRules.lastCarBack);
            LifeRules.lastCarBack = null;
            Check(s.activeCar == b.id, "and the game did not take the keys back on its own");
            Check(!a.faults.Exists(x => x.id == f.id) && !a.faults.Exists(x => x.id == g.id),
                  "with both jobs done");

            // DIY keeps nothing: the car is on stands in your own garage.
            s.mechSkill = 100f;
            var h = new CarFault { id = "test_plugs", label = "Fouled plugs", hidden = false,
                                   stat = "engine", cost = 40, days = 1, add = 5 };
            b.faults.Add(h);
            Check(LifeRules.OrderRepair(s, b, h, FaultCatalog.Venue.Diy) == null, "a DIY job is accepted");
            Check(CarWhere.Available(s, b) && CarWhere.PlaceOf(s, b) == CarPlace.Garage,
                  "and a car being worked on AT HOME is still at home, and still yours to drive");

            // The one-car household: nothing to hand the keys to, so they stay.
            var solo = LifeRules.SeedNewGame("SOLO", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(solo);
            solo.money = 500000;
            var only = solo.ActiveCar;
            var k = new CarFault { id = "test_belt", label = "Timing belt", hidden = false,
                                   stat = "engine", cost = 300, days = 3, add = 10 };
            only.faults.Add(k);
            LifeRules.OrderRepair(solo, only, k, FaultCatalog.Venue.Mechanic);
            LifeRules.lastDropOff = null;
            Check(solo.activeCar == only.id && !CarWhere.Available(solo, solo.ActiveCar),
                  "with one car, the keys stay on it and it is simply not available");

            // Through a save. readySlot and paintSkin are ADDED fields.
            var round = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(solo));
            Check(round != null && CarWhere.PlaceOf(round, round.ActiveCar) == CarPlace.Mechanic,
                  "and where a car is survives a save/load");
        }

        /// <summary>
        /// CAR MEETS: on the calendar by rule, the same crowd all night, and a
        /// night that costs ONE block however many people are raced.
        ///
        /// Three things here would fail silently in play. The roster is rebuilt
        /// every time the town loads — after every race — so if it moved at all
        /// the player would come back to a different car park. The rival's seat
        /// must not re-deal the lot when they are beaten mid-evening. And a
        /// meet race that spent a block would roll the day at the first result:
        /// the player would return to a lot in morning light with nobody in it.
        /// </summary>
        /// <summary>
        /// EVERY DOOR AT THE ZONE LINE IS ABOVE THE BOTTOM OF A PHONE.
        ///
        /// The panel's budget used to be three rows, hard-coded, and GO RACING
        /// and INSPECT A CAR were hidden while carrying partly to respect it.
        /// It has to hold four now — IN TOWN, CHARLOTTE, GO RACING, INSPECT A
        /// CAR — because the house stopped offering them and the line is where
        /// they went. A fourth row at the old pitch put TURN BACK ten units
        /// under the bottom edge, which is not visible on a desktop and is a
        /// career-ending trap on a handheld: the way out is the row that is
        /// off the screen.
        /// </summary>
        static void TestDepartDoors()
        {
            Line("the doors at the line:");
            const float FirstY = -128f;          // title, status line, see Build
            float phone = MenuKit.DesignHeightHandheld;
            float panel = phone - PSXRacing.Town.DepartScreen.PanelInset;

            // Three still look exactly as they shipped. A budget that quietly
            // re-laid out the case that already worked would be a regression
            // dressed as a fix.
            Check(PSXRacing.Town.DepartScreen.PitchFor(3, FirstY, phone) == 78f,
                  "three doors keep the pitch they have always had");

            // Two (carrying), three (from town), four (from your own street).
            for (int doors = 2; doors <= 4; doors++)
            {
                float pitch = PSXRacing.Town.DepartScreen.PitchFor(doors, FirstY, phone);
                float used = Mathf.Abs(FirstY) + doors * pitch +
                             PSXRacing.Town.DepartScreen.WayOut;
                Check(used <= panel - PSXRacing.Town.DepartScreen.BottomMargin,
                      doors + " doors and the way out fit a 560-unit column with air under it",
                      used.ToString("0.0") + " of " + panel);
                Check(pitch >= 58f, doors + " doors still leave a thumb something to hit",
                      pitch.ToString("0.0"));
            }

            // A desktop has the room for the roomy pitch at every count, so
            // nothing about this is visible there — which is the point.
            Check(PSXRacing.Town.DepartScreen.PitchFor(4, FirstY, MenuKit.DesignHeightDesktop)
                      == 78f,
                  "and a desktop is never squeezed");
        }

        /// <summary>
        /// THE TWO EDITIONS (see Edition). The editor is ALL, so every other
        /// test here is the united game; this one SIMULATES each edition in
        /// turn and holds the build to what the owner asked for — MAIN with
        /// no Charlotte anywhere (not offered, not rolled, not shipped), CITY
        /// with the city and nothing else — and a MAIN load of an old save
        /// that points at Charlotte cancelling rather than crashing. Always
        /// puts the simulation back, because every test after it is ALL.
        /// </summary>
        static void TestEditions()
        {
            Line("the editions (MAIN / CITY / ALL):");
            var was = Edition.Simulated;
            try { EditionChecks(); }
            finally { Edition.Simulate(was); RaceHandoff.ClearAll(); }
        }

        static void EditionChecks()
        {
            Check(Edition.Baked == EditionKind.All,
                  "the editor is ALL (it never reads the edition marker)", Edition.Baked);
            Check(EditionTarget.DefineFor(EditionKind.Main) == "PSX_EDITION_MAIN" &&
                  EditionTarget.DefineFor(EditionKind.City) == "PSX_EDITION_CITY" &&
                  EditionTarget.DefineFor(EditionKind.All) == null,
                  "the build passes one define per edition and none for ALL");

            // ---- the rule: city => CITY, everything else => MAIN ----
            string[] cityIds = { "Charlotte", "UptownLoop", "TryonSprint", "IndependenceSprint", "TryonSprintRev" };
            foreach (var id in cityIds)
                Check(TrackCatalog.TryIndexOf(id, out int ci) &&
                      Edition.Of(TrackCatalog.At(ci)) == EditionKind.City,
                      id + " is CITY's");
            foreach (var id in new[] { "BlueRidge", "BlueRidgeRev", "EmeraldIsle",
                                       "BlowingRockSprint", "SwissNC226AUpper", "GillespieGap" })
                Check(TrackCatalog.TryIndexOf(id, out int mi) &&
                      Edition.Of(TrackCatalog.At(mi)) == EditionKind.Main,
                      id + " is MAIN's");
            foreach (var h in TrackCatalog.HeldBack)
                Check(Edition.Of(h) == EditionKind.Main, "held-back " + h.id + " is MAIN's");
            int twinsOff = 0;
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                var t = TrackCatalog.At(i);
                string baseId = t.Reversed ? t.reverseOf : t.IsSprintVariant ? t.sprintOf : null;
                if (baseId == null) continue;
                if (Edition.Of(t) != Edition.Of(TrackCatalog.At(TrackCatalog.IndexOf(baseId)))) twinsOff++;
            }
            Check(twinsOff == 0, "every twin and sprint is in its road's edition", twinsOff);
            Check(!TrackCatalog.TryIndexOf("NoSuchVenue", out int none) && none == -1 &&
                  TrackCatalog.IndexOf("NoSuchVenue") == TrackCatalog.FirstOffered(),
                  "TryIndexOf says MISSING where IndexOf says the first venue (the bug the pickers had)");

            // ---- the scene lists the players ship ----
            var all = PSXRacingBuilder.SceneOrder(EditionKind.All);
            var main = PSXRacingBuilder.SceneOrder(EditionKind.Main);
            var city = PSXRacingBuilder.SceneOrder(EditionKind.City);
            Check(all.SequenceEqual(PSXRacingBuilder.SceneOrder()),
                  "SceneOrder() is ALL - what the build settings hold");
            Check(main[0] == LifeHomeSceneBuilder.ScenePath && city[0] == LifeHomeSceneBuilder.ScenePath,
                  "LifeHome is scene 0 in both editions (the boot scene)");
            var cityScenes = new HashSet<string>(cityIds.Where(id => !id.EndsWith("Rev"))
                                                        .Select(TrackCatalog.ScenePathOf));
            Check(!main.Any(cityScenes.Contains),
                  "MAIN's player ships no Charlotte scene",
                  string.Join(",", main.Where(cityScenes.Contains).Select(System.IO.Path.GetFileNameWithoutExtension)));
            Check(main.Contains(TrackCatalog.ScenePathOf("EmeraldIsle")) &&
                  main.Contains(TrackCatalog.ScenePathOf("BlueRidge")) &&
                  main.Contains(GarageSceneBuilder.ScenePath) && main.Contains(PSXRacingBuilder.TownScenePath) &&
                  main.Contains(PSXRacingBuilder.NeighborhoodScenePath),
                  "MAIN keeps the coast, the stages and the career's scenes");
            Check(city.Length == 1 + 4 && city.Skip(1).All(cityScenes.Contains),
                  "CITY's player is LifeHome + Charlotte, Uptown, Tryon, Independence and nothing else",
                  string.Join(",", city.Select(System.IO.Path.GetFileNameWithoutExtension)));
            Check(main.Length + city.Length - 1 == all.Length &&
                  new HashSet<string>(main.Concat(city)).SetEquals(all),
                  "and MAIN + CITY is exactly ALL - united again, nothing lost",
                  main.Length + "+" + city.Length + " vs " + all.Length);

            // ---- what each build parks out of Resources ----
            var parkMain = EditionParking.ParkListFor(EditionKind.Main);
            var parkCity = EditionParking.ParkListFor(EditionKind.City);
            // Charlotte's five big files ride in StreamingAssets/charlotte.bundle since 10-24 (4112ee39), so ALL and CITY park
            // exactly those five out of Resources, and nothing else of Charlotte's
            var bundled = new HashSet<string>(PSXRacing.City.CharlotteData.Bundled.Select(b => b + ".bytes"));
            var parkAll = EditionParking.ParkListFor(EditionKind.All);
            Check(bundled.Count == 5 && parkAll.Count == 5 && bundled.SetEquals(parkAll),
                  "ALL parks the five files of charlotte.bundle and nothing else", string.Join(",", parkAll));
            foreach (var want in new[] { "charlotte_city.bytes", "charlotte_bld.bytes", "charlotte_dem.bytes",
                                         "charlotte_routes.json", "charlotte_thumb.png", "CityProps", "RouteMaps" })
                Check(parkMain.Contains(want), "MAIN parks " + want, string.Join(",", parkMain));
            Check(parkMain.All(n => n.StartsWith("charlotte_") || n == "CityProps" || n == "RouteMaps"),
                  "MAIN parks nothing but Charlotte's", string.Join(",", parkMain));
            Check(parkCity.Contains("PizzaCargo") && parkCity.Contains("brp_stage.json") &&
                  parkCity.Contains("chimney_stage.json") && parkCity.Contains("bogue_emerald.json"),
                  "CITY parks the pizza cargo and the stage bakes (held back included)",
                  string.Join(",", parkCity));
            // eleven stage bakes until Lake Lure (11-16), twelve since
            Check(bundled.IsSubsetOf(parkCity) && parkCity.Count == 5 + 1 + 12 && parkCity.Count(n => n.EndsWith("_stage.json") || n.StartsWith("bogue_")) == 12,
                  "CITY parks the bundle's five, the cargo and all twelve stage bakes", parkCity.Count + ": " + string.Join(",", parkCity));
            Check(!parkCity.Any(n => (n.StartsWith("charlotte_") && !bundled.Contains(n)) || n == "CityProps" || n == "RouteMaps" || n == "Engines" ||
                                     n == "CarModels" || n == "Sky" || n == "Sfx" || n.StartsWith("rg2_")),
                  "CITY keeps the rest of Charlotte's data, the engines, the cars, the sky and the catalogs", string.Join(",", parkCity));
            Check(!System.IO.File.Exists(EditionParking.ManifestPath),
                  "nothing is parked right now (no manifest left by a killed build)");

            // ================= MAIN =================
            Edition.Simulate(EditionKind.Main);
            Check(Edition.HasCareer && !Edition.HasCharlotte, "MAIN has the career and no Charlotte");
            Check(PSXRacing.DriveThru.Serves && LifeSimManager.Persists,
                  "MAIN's drive-thrus serve and its career saves");
            int offeredCity = 0, offered = 0;
            for (int i = 0; i < TrackCatalog.Count; i++)
                if (TrackCatalog.Offered(i)) { offered++; if (TrackCatalog.At(i).city) offeredCity++; }
            Check(offeredCity == 0 && offered > 20, "MAIN offers no Charlotte venue", offered + " offered, " + offeredCity + " city");
            Check(TrackCatalog.FirstOffered() == TrackCatalog.IndexOf("BlueRidge"),
                  "MAIN's fallback venue is the Blue Ridge Parkway");
            // The steppers every picker uses, walked all the way round.
            int at = 0, stepsCity = 0;
            for (int k = 0; k < TrackCatalog.Count; k++)
            {
                at = TrackCatalog.StepOffered(at, 1);
                if (TrackCatalog.At(at).city) stepsCity++;
            }
            Check(stepsCity == 0, "the venue steppers (diary, pre-race) never land on Charlotte in MAIN");
            Check(!TrackCatalog.TryIndexOfShipped("Charlotte", out _), "MAIN has no free roam to load");
            var uptown = TrackCatalog.At(TrackCatalog.IndexOf("UptownLoop"));
            Check(uptown.LengthM == 0f && uptown.RaceMeters == 0f,
                  "a Charlotte race in MAIN reads zero, and loads no route data (not shipped)");
            Check(TrackCatalog.Thumbnail(TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"))) == null,
                  "and no charlotte_thumb");
            Check(PSXRacing.Town.DepartScreen.DoorCount(false, false, Edition.HasCharlotte) == 3,
                  "MAIN's line at the end of your street has one door fewer (no FREE ROAM - CHARLOTTE)");

            var ms = LifeRules.SeedNewGame("MAINTEST", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(ms);
            ms.ActiveCar.fuel = 100f;
            int badRoll = 0;
            for (int k = 0; k < 300; k++)
                if (!TrackCatalog.Offered(LifeRules.DeliveryTrackIndex(ms))) badRoll++;
            Check(badRoll == 0, "300 delivery / test-drive rolls in MAIN never name Charlotte", badRoll);
            var cityPool = Blacklist.PoolFor("city");
            Check(cityPool.Count >= 2 && cityPool.All(id => TrackCatalog.TryIndexOfShipped(id, out _)),
                  "a 'city' blacklist rival still has a real series pool in MAIN (the ovals merged in)",
                  string.Join(",", cityPool));
            Check(!Blacklist.PoolFor("drag").Contains("TryonSprint") && Blacklist.PoolFor("oval").Count >= 2,
                  "and the drag and oval pools are untouched");
            int meetBad = 0, meetRacers = 0;
            for (int d = 1; d <= 21; d++)
                foreach (var r in CarMeets.Roster(ms, d))
                {
                    meetRacers++;
                    if (!TrackCatalog.Offered(r.trackIndex)) meetBad++;
                }
            Check(meetRacers > 0 && meetBad == 0,
                  "three weeks of car meets in MAIN: every racer names a MAIN venue", meetBad + " of " + meetRacers);

            // An old save that points at Charlotte, loaded by MAIN.
            int tryon = TrackCatalog.IndexOf("TryonSprint"), circuit = TrackCatalog.IndexOf("GillespieGap");
            ms.bookings.Clear();
            ms.bookings.Add(new RaceBooking { day = ms.day + 2, slot = LifeRules.NightSlot, trackIndex = tryon });
            ms.bookings.Add(new RaceBooking { day = ms.day + 3, slot = LifeRules.NightSlot, trackIndex = circuit });
            ms.trackIndex = TrackCatalog.IndexOf("UptownLoop");
            Blacklist.SeedBoard(ms);
            ms.blChallenge = new RankChallenge
            {
                alias = "DEACON", openedDay = ms.day, deadlineDay = ms.day + 5, trackIndex = tryon, youLegs = 1,
            };
            int logBefore = ms.calendarLog.Count;
            string note = LifeSimManager.EditionSanitize(ms);
            LifeSimManager.TakeEditionNote();
            Check(ms.bookings.Count == 1 && ms.bookings[0].trackIndex == circuit,
                  "MAIN cancels the booked Tryon race and keeps the Gillespie Gap one", ms.bookings.Count);
            Check(ms.calendarLog.Count > logBefore &&
                  ms.calendarLog.Skip(logBefore).Any(l => l.Contains("cancelled") && l.Contains("TRYON")),
                  "and says so in the log");
            Check(TrackCatalog.Offered(ms.trackIndex), "the pre-race default leaves Charlotte",
                  TrackCatalog.At(ms.trackIndex).id);
            Check(ms.blChallenge.Live && TrackCatalog.Offered(ms.blChallenge.trackIndex) &&
                  ms.blChallenge.youLegs == 1,
                  "a live series on Tryon moves to a MAIN road, with its legs kept",
                  TrackCatalog.At(ms.blChallenge.trackIndex).id);
            Check(TrackCatalog.Offered(Blacklist.SeriesTrack(ms)), "SeriesTrack names a road MAIN has");
            Check(note != null && note.Length <= LifeSimManager.NoteMax && note.StartsWith("CHARLOTTE"),
                  "and the first screen gets one short toast about it (clear of the WEEK button on a phone)", note);
            Check(LifeSimManager.EditionSanitize(ms) == null, "a second load has nothing left to do (idempotent)");

            // THE SETTINGS MENU (2026-10-04): one list, four tabs, opened from
            // the pause menu and from both front ends' OPTIONS pages.
            var mainOpts = SettingsCatalog.Items(null);
            Check(mainOpts.Any(o => o.name == "LOOK Y" && o.tab == SettingsTab.Gameplay) &&
                  mainOpts.Any(o => o.name == "PICTURE" && o.tab == SettingsTab.Visuals),
                  "MAIN's OPTIONS keep every row (LOOK Y on GAMEPLAY, PICTURE on VISUALS)");
            var steerRow = mainOpts.FirstOrDefault(o => o.name == "STEERING");
            Check(steerRow != null && steerRow.IsSlider && steerRow.tab == SettingsTab.Gameplay &&
                  steerRow.show(steerRow.min) == "50%" && steerRow.show(steerRow.max) == "150%",
                  "STEERING is a 50%-150% slider on GAMEPLAY",
                  steerRow != null ? steerRow.show(steerRow.min) + ".." + steerRow.show(steerRow.max) : "none");
            int steerWas = SteerPrefs.Percent;
            SteerPrefs.Percent = SteerPrefs.DefaultPercent;
            float s100 = SteerPrefs.Apply(0.4f);
            SteerPrefs.Percent = 50; float s50 = SteerPrefs.Apply(0.4f);
            SteerPrefs.Percent = 150; float s150 = SteerPrefs.Apply(0.4f), sFull = SteerPrefs.Apply(0.9f);
            SteerPrefs.Percent = steerWas;
            Check(SteerPrefs.DefaultPercent == 100 && Mathf.Approximately(s100, 0.4f) &&
                  Mathf.Approximately(s50, 0.2f) && Mathf.Approximately(s150, 0.6f) && Mathf.Approximately(sFull, 1f),
                  "STEERING scales the command (100% = as before) and clamps at full lock",
                  s50 + " / " + s100 + " / " + s150 + " / " + sFull);
            var audioRows = SettingsCatalog.Items(null, SettingsTab.Audio);
            Check(audioRows.Select(o => o.name).SequenceEqual(new[] { "MASTER", "ENGINE", "EFFECTS", "MUSIC", "SOUNDTRACK", "DRUM & BASS", "TRACK" }) &&
                  audioRows.Take(4).All(o => o.IsSlider) && audioRows.Skip(4).All(o => !o.IsSlider),
                  "AUDIO is MASTER, ENGINE, EFFECTS and the soundtrack's four rows: seven, no scrolling",
                  string.Join(",", audioRows.Select(o => o.name)));
            var driveOpts = SettingsCatalog.Items(new SettingsHost { debugInfo = () => false, toggleDebugInfo = () => { },
                                                                     openBench = () => { } }, () => { });
            Check(driveOpts.Any(o => o.name == "CAMERA" && o.tab == SettingsTab.Gameplay) &&
                  driveOpts.Any(o => o.name == "DEBUG BENCH" && o.tab == SettingsTab.System) &&
                  driveOpts.Any(o => o.name == "CREDITS" && o.tab == SettingsTab.System) &&
                  !mainOpts.Any(o => o.name == "CAMERA"),
                  "a drive adds CAMERA, DEBUG INFO, DEBUG BENCH and CREDITS; the front end has no camera row");
            // (how many rows a screen shows, and that all of them come up: TestSettingsPages)

            // ================= CITY =================
            Edition.Simulate(EditionKind.City);
            Check(!Edition.HasCareer && Edition.HasCharlotte, "CITY has Charlotte and no career");
            var cityOffered = new List<string>();
            for (int i = 0; i < TrackCatalog.Count; i++)
                if (TrackCatalog.Offered(i)) cityOffered.Add(TrackCatalog.At(i).id);
            // the four races, the parking decks (10-05) and the tracks of charlotte_tracks.json (11-16): every race of the
            // city, each once, and no venue from anywhere else
            var cityRaces = TrackCatalog.All.Where(d => d.IsCityRace && (string.IsNullOrEmpty(d.hostScene) || CityTracks.Enabled)).Select(d => d.id).ToList();
            Check(cityIds.Skip(1).All(cityOffered.Contains) && cityOffered.Count == cityOffered.Distinct().Count() &&
                  new HashSet<string>(cityRaces).SetEquals(cityOffered) && !cityOffered.Any(id => !TrackCatalog.At(TrackCatalog.IndexOf(id)).city),
                  "CITY offers every Charlotte race - the four, the decks, the tracks - and nothing else",
                  cityOffered.Count + " of " + cityRaces.Count + ": " + string.Join(",", cityOffered));
            var blue = TrackCatalog.At(TrackCatalog.IndexOf("BlueRidge"));
            Check(blue.LengthM == 0f, "a mountain stage in CITY reads zero (its bake is not shipped)");
            Check(DebugCarOps.Available == false || !RaceHandoff.FromLifeSim,
                  "the debug bench (a career thing) is off in CITY");
            int roamIdx = TrackCatalog.IndexOf("Charlotte");
            Check(CityFrontEnd.FillFreeRoam(CityFrontEnd.DefaultCarId(), TimeOfDay.Night, 2, out int roamScene) &&
                  RaceHandoff.FreeRoam && RaceHandoff.FromLifeSim && RaceHandoff.TrackIndex == roamIdx &&
                  roamScene == TrackCatalog.SceneIndex(roamIdx) && RaceHandoff.Picks.ambient == (int)AmbientKind.HeavyRain && RaceHandoff.WeatherOverride < 0 &&
                  RaceHandoff.TimeOfDayIndex == TimeOfDay.Night,
                  "CITY's FREE ROAM hands the scene the picked car, hour and weather", RaceHandoff.CarSpecId);
            Check(!DebugCarOps.Available, "and a CITY drive has no debug bench (no career to bench)");
            foreach (var id in cityOffered)
            {
                int vi = TrackCatalog.IndexOf(id);
                bool ok = CityFrontEnd.FillRace(vi, CityFrontEnd.DefaultCarId(), TimeOfDay.Sunset, 0, out int sc);
                Check(ok && !RaceHandoff.FreeRoam && RaceHandoff.TrackIndex == vi && sc > 0 &&
                      !string.IsNullOrEmpty(RaceHandoff.OpponentSpecIds) &&
                      RaceHandoff.OpponentSpecIds.Split(';').Length >= LifeRules.FieldOpponentsMin && TrackCatalog.At(vi).RaceMeters > 0f,
                      "CITY's race door for " + id + " fills its field (3-7 rivals)", RaceHandoff.OpponentSpecIds);
            }
            Check(!CityFrontEnd.FillRace(TrackCatalog.IndexOf("BlueRidge"), CityFrontEnd.DefaultCarId(), 0, 0, out _),
                  "and refuses a venue CITY does not carry");
            var cityOpts = SettingsCatalog.Items(null);
            Check(!cityOpts.Any(o => o.name == "LOOK Y") && cityOpts.Any(o => o.name == "PICTURE") &&
                  cityOpts.Any(o => o.name == "SPEED"),
                  "CITY's OPTIONS are MAIN's list less the on-foot row");
            Check(PSXRacing.Town.DepartScreen.DoorCount(false, false, true) == 4,
                  "and a build with Charlotte keeps the four doors");

            // NO CAREER COMES BACK THROUGH A RESTAURANT. The Charlotte tiles
            // still place the drive-thrus (CityProps); in CITY their windows
            // do not serve and the HUD does not signpost them, because an
            // order is paid from, and saved to, a career.
            Check(!PSXRacing.DriveThru.Serves, "CITY's drive-thrus take no orders and the HUD points at none");
            Check(!LifeSimManager.Persists && !LifeSimManager.HasSave,
                  "CITY keeps no career on disk (LifeSimManager.Persists)");
            const string saveKey = "psxRacingLifeSave";
            string savedBefore = PlayerPrefs.GetString(saveKey, "<none>");
            var scratch = LifeSimManager.State;
            scratch.money = 424242;
            LifeSimManager.Save();
            Check(PlayerPrefs.GetString(saveKey, "<none>") == savedBefore,
                  "and a leak that asks for the State anyway gets a throwaway that Save() never writes");

            // ================= back to ALL: nothing was cached under a simulation =================
            Edition.Simulate(EditionKind.All);
            Check(PSXRacing.DriveThru.Serves && LifeSimManager.Persists,
                  "back in ALL the windows serve and the career saves");
            Check(LifeSimManager.State != scratch, "and the career is not the CITY throwaway");
            Check(uptown.LengthM > 1000f && blue.LengthM > 1000f,
                  "back in ALL, Uptown and Blue Ridge measure their real length (no token cached)",
                  uptown.LengthM.ToString("0") + " / " + blue.LengthM.ToString("0"));
            Check(TrackCatalog.Offered(TrackCatalog.IndexOf("TryonSprint")) && Edition.Ships(uptown),
                  "and ALL offers everything again");
        }

        /// <summary>
        /// A STUCK PARK IS LOUD AND FINAL (EditionParking). The chain the
        /// review found: a killed MAIN build left a park; a tool's additive
        /// copy re-occupied Resources; the next CITY build parked its own list
        /// OVER the stuck manifest and its restore then deleted the park folder
        /// with MAIN's items in it. Played here with a throwaway folder asset
        /// (zz_selftest_park) and nothing else: a park whose Resources path is
        /// occupied again stays parked with its manifest; Park refuses to start
        /// over it and moves nothing; the parked copy survives; once the path
        /// is free the restore puts it back and clears; and a park folder that
        /// holds something with no manifest blocks a park too. Skipped (and
        /// said so) when a real park is on disk - that is not the self-test's
        /// to touch.
        /// </summary>
        static void TestEditionPark()
        {
            Line("the edition park (a stuck park blocks the next build):");
            string manifest = EditionParking.ManifestPath;
            if (System.IO.File.Exists(manifest) || System.IO.Directory.Exists(EditionParking.ParkRoot))
            {
                Check(false, "a real park is on disk (" + manifest + " or " + EditionParking.ParkRoot +
                             ") - not testing over it");
                return;
            }
            const string dummy = "zz_selftest_park";
            string parent = System.IO.Path.GetDirectoryName(EditionParking.ParkRoot).Replace('\\', '/');
            string parked = EditionParking.ParkRoot + "/" + dummy;
            string inRes = EditionParking.ResourcesRoot + "/" + dummy;
            try
            {
                AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(EditionParking.ParkRoot));
                AssetDatabase.CreateFolder(EditionParking.ParkRoot, dummy);
                AssetDatabase.CreateFolder(EditionParking.ResourcesRoot, dummy);
                System.IO.File.WriteAllText(manifest, "edition MAIN\npid 0\n" + dummy + "\n");

                EditionParking.RecoverIfNeeded();
                Check(System.IO.File.Exists(manifest) && AssetDatabase.IsValidFolder(parked),
                      "a park whose Resources path is occupied again stays parked, manifest kept (STUCK)");
                Check(EditionParking.BlockedReason() != null && EditionParking.BlockedReason().Contains(dummy),
                      "and the reason names the stuck item");

                bool threw = false;
                try { EditionParking.Park(EditionKind.Main); }
                catch (System.Exception) { threw = true; }
                finally { if (!threw) EditionParking.Restore(); }
                Check(threw, "Park refuses to start over a stuck park");
                Check(System.IO.File.Exists(manifest) && System.IO.File.ReadAllText(manifest).Contains(dummy) &&
                      !System.IO.File.ReadAllText(manifest).Contains("charlotte_"),
                      "and leaves the stuck manifest's list as it was (not overwritten)");
                Check(AssetDatabase.IsValidFolder(parked), "and the parked copy is not deleted");
                Check(System.IO.File.Exists(EditionParking.ResourcesRoot + "/charlotte_city.bytes") ||
                      !System.IO.File.Exists(EditionParking.ParkRoot + "/charlotte_city.bytes"),
                      "and nothing of the refused build's own list moved");

                AssetDatabase.DeleteAsset(inRes);
                EditionParking.RecoverIfNeeded();
                Check(!System.IO.File.Exists(manifest) && AssetDatabase.IsValidFolder(inRes) &&
                      !AssetDatabase.IsValidFolder(EditionParking.ParkRoot),
                      "once the path is free the restore puts it back, clears the manifest and the empty park");

                AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(EditionParking.ParkRoot));
                AssetDatabase.CreateFolder(EditionParking.ParkRoot, dummy);
                Check(EditionParking.BlockedReason() != null,
                      "a park folder holding something with no manifest blocks a park too");
            }
            finally
            {
                System.IO.File.Delete(manifest);
                if (AssetDatabase.IsValidFolder(inRes)) AssetDatabase.DeleteAsset(inRes);
                if (AssetDatabase.IsValidFolder(EditionParking.ParkRoot)) AssetDatabase.DeleteAsset(EditionParking.ParkRoot);
                Check(!System.IO.File.Exists(manifest) && !System.IO.Directory.Exists(EditionParking.ParkRoot) &&
                      !System.IO.Directory.Exists(inRes), "the test leaves no park behind");
            }
        }

        /// <summary>
        /// EVERY SHADER THE RUNTIME NAMES IS IN EVERY EDITION'S PLAYER
        /// (RuntimeShaders). CITY went live without PSX/Glow - CarLights makes
        /// its lens materials by Shader.Find and only MAIN's scenes happened
        /// to keep the shader - and the editor, which finds every shader in the
        /// project, never showed it. The WebGL build refuses a gap before it
        /// starts; this runs the same scan in every self-test, and checks the
        /// lexer that decides what is a string and what is a comment.
        /// </summary>
        static void TestRuntimeShaders()
        {
            Line("shaders the runtime names (RuntimeShaders; every edition must carry them):");
            const string Q = "\"";
            string src = "// " + Q + "PSX/Glow" + Q + " in a line comment\n" +
                         "var a = " + Q + "http://x" + Q + "; /* " + Q + "PSX/Lit" + Q + " */\n" +
                         "var b = @" + Q + "q" + Q + Q + "r" + Q + ";\n" +
                         "var c = $" + Q + "n={Shader.Find(" + Q + "UI/Default" + Q + ")}" + Q + ";\n" +
                         "char d = '" + Q + "'; var e = " + Q + "PSX/Beam" + Q + ";\n";
            string code = RuntimeShaders.Lex(src, out var lits);
            var texts = lits.Select(l => l.text).ToList();
            string got = string.Join(" | ", texts);
            Check(!texts.Contains("PSX/Glow") && !texts.Contains("PSX/Lit"), "a shader name inside a comment is not a lookup", got);
            Check(texts.Contains("http://x") && texts.Contains("q" + Q + "r"),
                  "a string is read whole: a // inside one, a verbatim \"\"", got);
            Check(texts.Contains("UI/Default") && code.Contains("Shader.Find(" + Q + "UI/Default" + Q + ")"),
                  "an interpolation hole is code, and the string inside it is a literal", got);
            Check(texts.Contains("PSX/Beam") && lits.First(l => l.text == "PSX/Beam").line == 5,
                  "a '\"' char literal opens no string, and lines are counted through comments", got);
            Check(!RuntimeShaders.IsRuntimePath("PSXRacing/Editor/X.cs") && !RuntimeShaders.IsRuntimePath("A/Editor/B/X.cs") &&
                  RuntimeShaders.IsRuntimePath("PSXRacing/Scripts/EditorLike.cs"), "an Editor folder at any depth is not runtime code");

            var r = RuntimeShaders.Scan();
            Check(r.RuntimeFiles > 100 && r.ShaderFiles >= 17, "the scan reads the runtime code and every .shader",
                  r.RuntimeFiles + " .cs, " + r.ShaderFiles + " .shader");
            Check(r.Needs.Count >= 12, "the runtime names at least twelve shaders", r.Needs.Count);
            var glow = r.Needs.FirstOrDefault(n => n.Name == "PSX/Glow");
            Check(glow != null && glow.Sites.Any(x => x.Contains("/CarLights.cs:")),
                  "PSX/Glow is found through CarLights' helper (a literal handed on to Shader.Find(shaderName))",
                  glow == null ? "not found" : string.Join(" ", glow.Sites));
            Check(r.Indirect.Any(x => x.Contains("CarLights.cs")), "and that indirect Shader.Find is listed as one",
                  string.Join("; ", r.Indirect));
            Check(r.Needs.Any(n => n.Name == "UI/Default" && n.Shader != null &&
                                   !n.AssetPath.StartsWith("Assets/", System.StringComparison.Ordinal)),
                  "an engine shader passed straight to Shader.Find (UI/Default) is counted too");
            foreach (var n in r.Needs)
            {
                Check(n.Shader != null && !ShaderUtil.ShaderHasError(n.Shader), n.Name + " exists and compiles",
                      n.Shader == null ? "no shader has that name: " + string.Join(" ", n.Sites) : null);
                Check(n.AlwaysIncluded, n.Name + " is in GraphicsSettings' always-included shaders", string.Join(" ", n.Sites));
            }
            // THE CITY KIT (Resources): the streamed city, its canopy trees and
            // its lamp posts draw with the kit's materials, so their shaders
            // ship wherever the kit does - listed, and checked in the player
            // by the build report and webgl-contents.mjs.
            Check(r.KitNote == null && r.Kit.Count > 0, "the city kit's shaders are listed (" + RuntimeShaders.KitPath + ")",
                  r.KitNote ?? string.Join(", ", r.Kit.Select(n => n.Name)));
            var kitLit = r.Kit.FirstOrDefault(n => n.Name == "PSX/Lit");
            Check(kitLit != null && kitLit.Sites.Any(s => s.StartsWith("CityKit.trees", System.StringComparison.Ordinal)) &&
                  kitLit.Sites.Any(s => s.StartsWith("CityKit.slots", System.StringComparison.Ordinal)),
                  "the city's roads, buildings and canopy trees draw with PSX/Lit, a kit shader",
                  kitLit == null ? "PSX/Lit is not among the kit's" : string.Join(" ", kitLit.Sites));
            Check(kitLit != null && kitLit.AlwaysIncluded, "and PSX/Lit is always included as well (CityWorld names it for the lamp posts)");
            foreach (var n in r.Kit)
                Check(n.Shader != null && !ShaderUtil.ShaderHasError(n.Shader), "kit shader " + n.Name + " exists and compiles",
                      string.Join(" ", n.Sites));
            Check(r.KitErrors.Count == 0, "no kit material without a shader, no kit shader gone", string.Join("; ", r.KitErrors));
            var kitLines = RuntimeShaders.ReportLines(r, null, new[] { System.IO.Path.GetFileName(RuntimeShaders.KitPath) }, out _);
            Check(kitLines.Any(l => l.StartsWith("kit-shaders none (the city kit was parked", System.StringComparison.Ordinal)) &&
                  !kitLines.Any(l => l.TrimStart().StartsWith("kit-shader ", System.StringComparison.Ordinal)),
                  "a build that parks the kit asks for none of its shaders");

            var gaps = RuntimeShaders.Gaps(r);
            Check(gaps.Count == 0, "the WebGL build's pre-flight finds no runtime shader gap", string.Join("; ", gaps));
        }

        /// <summary>
        /// THE PLAYER'S FONT HAS NO EM DASH (Glyphs). What the game draws goes
        /// through Glyphs.Safe - SafeText for the labels it builds, RaceHUD's
        /// setter for the baked HUD - and comes out in characters the font has.
        /// </summary>
        static void TestGlyphs()
        {
            Line("glyphs the WebGL font can draw:");
            string em = ((char)0x2014).ToString(), ell = ((char)0x2026).ToString();
            Check(Glyphs.Safe("UPTOWN LOOP " + em + " I-277") == "UPTOWN LOOP - I-277",
                  "an em dash becomes a hyphen", Glyphs.Safe("UPTOWN LOOP " + em + " I-277"));
            Check(Glyphs.Safe("WAIT" + ell) == "WAIT..." && Glyphs.Safe("A " + (char)0x2192 + " B") == "A -> B",
                  "an ellipsis three dots, an arrow ->");
            string plain = "FREE ROAM  " + (char)0x00b7 + "  CHARLOTTE  (c) 1999";
            Check(ReferenceEquals(Glyphs.Safe(plain), plain),
                  "ASCII and the middle dot pass through untouched, with no allocation");
            int bad = 0;
            string first = null;
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                var t = TrackCatalog.At(i);
                foreach (var s in new[] { t.name, t.blurb })
                    if (!Glyphs.IsSafe(Glyphs.Safe(s))) { bad++; first = first ?? s; }
            }
            Check(bad == 0, "every venue name and blurb comes out drawable", first);
            var go = new GameObject("SafeTextProbe");
            try
            {
                var label = go.AddComponent<SafeText>();
                label.text = "E " + em + " ORDER AT STACK BURGER";
                Check(label.text == "E - ORDER AT STACK BURGER", "a SafeText label stores the drawable string", label.text);
                Check(label is UnityEngine.UI.Text, "and is still a Text to everything that looks for one");
            }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>
        /// THE DATA CREDITS, PER EDITION. The CITY door once said "Elevation:
        /// NASA SRTM" in a hard-coded string while the city stood on USGS 3DEP.
        /// Every credit now comes from tools/city/SOURCES.md through
        /// tools/city/credits.mjs (which checks the files match the table);
        /// this checks the game LOADS them: each edition's own page and door
        /// line (not the fallback, not ALL's), OpenStreetMap on every one
        /// (ODbL), drawable in the player's font, the CITY door printing
        /// CITY's line, and each edition's page a subset of ALL's.
        /// </summary>
        static void TestCredits()
        {
            Line("data credits per edition (tools/city/SOURCES.md):");
            string allPage = CreditsPanel.Text(EditionKind.All), allLine = CreditsPanel.Line(EditionKind.All);
            foreach (var e in new[] { EditionKind.All, EditionKind.Main, EditionKind.City })
            {
                string n = Edition.Name(e), page = CreditsPanel.Text(e), line = CreditsPanel.Line(e);
                Check(page != CreditsPanel.Fallback && page.Contains("OpenStreetMap"),
                      n + "'s CREDITS page is the generated one and carries the OpenStreetMap line", page);
                Check(line != CreditsPanel.LineFallback && line.Contains("OpenStreetMap"),
                      n + "'s one-line credit is the generated one and carries OpenStreetMap", line);
                Check(Glyphs.IsSafe(page) && Glyphs.IsSafe(line), n + "'s credits are drawable in the player's font");
                if (e == EditionKind.All) continue;
                Check(page != allPage && line != allLine,
                      n + " loads its OWN page and line, not ALL's (psx_credits_" + n.ToLowerInvariant() + ", its row of psx_credits_line)");
                string missing = null;
                foreach (var l in page.Split('\n'))
                    if (l.Trim().Length > 0 && !allPage.Contains(l.Trim())) { missing = l; break; }
                Check(missing == null, n + "'s page is a subset of ALL's (one registry)", missing);
            }
            Check(LifeSim.CityFrontEnd.Credits == CreditsPanel.Line(EditionKind.City),
                  "the CITY front page prints CITY's generated line", LifeSim.CityFrontEnd.Credits);
        }

        /// <summary>
        /// EVERY DOOR AGAINST EACH EDITION'S OWN PLAYER LIST (DoorAudit). The
        /// player resolves scenes through SceneUtility, a branch the editor
        /// cannot run; the audit is the same code the player runs at boot, walked
        /// here through PSXRacingBuilder.SceneOrder(edition) - the exact list
        /// PSXBuildWebGL hands the player - via TrackCatalog's editor override.
        /// And the controls that prove it can fail: MAIN's doors against CITY's
        /// list, an ALL list under MAIN's rules, and one scene path spelled
        /// differently (the failure the review asked about). Then the door
        /// tour's own rules: local players only, and the doors it walks.
        /// </summary>
        static void TestDoorAudit()
        {
            Line("every door against each edition's player scene list (DoorAudit, DoorTour):");
            try
            {
                foreach (var e in new[] { EditionKind.All, EditionKind.Main, EditionKind.City })
                {
                    TrackCatalog.EditorSceneListOverride = PSXRacingBuilder.SceneOrder(e);
                    var r = DoorAudit.Run(e);
                    Check(r.Ok && r.venueOk == r.venueDoors && r.absentOk == r.absentDoors && r.careerOk == r.careerDoors,
                          Edition.Name(e) + ": " + r.venueOk + "/" + r.venueDoors + " venue doors, " + r.absentOk + "/" +
                          r.absentDoors + " absent, " + r.careerOk + "/" + r.careerDoors + " career, " + r.scenes + " scenes",
                          r.Ok ? null : string.Join(" | ", r.problems.Take(4)));
                    if (e == EditionKind.Main)
                        // 27 since the fictional circuits and their twins went
                        // (2026-10-25; 37 before).
                        Check(r.absentDoors > 0 && r.venueDoors > 20, "MAIN has Charlotte's doors ABSENT and 20+ of its own",
                              r.venueDoors);
                    if (e == EditionKind.City)
                        Check(r.venueDoors == TrackCatalog.All.Count(t => t.city) && r.venueDoors >= 4,
                              "CITY's venue doors are exactly Charlotte's", r.venueDoors.ToString());
                }

                var main = PSXRacingBuilder.SceneOrder(EditionKind.Main);
                TrackCatalog.EditorSceneListOverride = PSXRacingBuilder.SceneOrder(EditionKind.City);
                var cross = DoorAudit.Run(EditionKind.Main);
                Check(!cross.Ok && cross.venueOk == 0 && cross.problems.Any(p => p.StartsWith("UptownLoop ")),
                      "control: MAIN's doors against CITY's player FAIL (none reach, Charlotte's resolve)",
                      cross.problems.Count + " problems");
                TrackCatalog.EditorSceneListOverride = PSXRacingBuilder.SceneOrder(EditionKind.All);
                var leak = DoorAudit.Run(EditionKind.Main);
                Check(!leak.Ok && leak.problems.Any(p => p.StartsWith("TryonSprint ")),
                      "control: an ALL player under MAIN's rules FAILS (Charlotte slipped in)");
                var bent = (string[])main.Clone();
                int ci = System.Array.IndexOf(bent, TrackCatalog.ScenePathOf("ChimneyRock"));
                Check(ci > 0, "MAIN ships Chimney Rock's scene");
                if (ci > 0)
                {
                    bent[ci] = bent[ci].Replace("ChimneyRock", "chimneyrock");
                    TrackCatalog.EditorSceneListOverride = bent;
                    var spelt = DoorAudit.Run(EditionKind.Main);
                    Check(!spelt.Ok && spelt.problems.Any(p => p.StartsWith("ChimneyRock ")) &&
                          spelt.problems.Any(p => p.StartsWith("ChimneyRockRev ")) &&
                          spelt.problems.Any(p => p.Contains("is no door's")),
                          "control: one scene path spelled differently in the player fails its road, its twin, and the orphan",
                          string.Join(" | ", spelt.problems.Take(3)));
                }
            }
            finally
            {
                TrackCatalog.EditorSceneListOverride = null;
            }
            Check(TrackCatalog.ScenesInBuild == EditorBuildSettings.scenes.Count(s => s.enabled),
                  "and the override is off again (the editor resolves through its build settings)");

            Check(!DoorTour.RequestedBy("https://lucentll.github.io/psx-racing/?doortour=1") &&
                  !DoorTour.RequestedBy("https://lucentll.github.io/psx-racing/city/?doortour"),
                  "the door tour never wakes on the site, even when asked");
            Check(DoorTour.RequestedBy("http://127.0.0.1:8123/index.html?doortour=1") &&
                  DoorTour.RequestedBy("http://localhost:9000/?x=1&doortour"),
                  "a player served from this machine tours when asked");
            Check(!DoorTour.RequestedBy("http://127.0.0.1:8123/index.html") &&
                  !DoorTour.RequestedBy("http://127.0.0.1/?notdoortour=1") && !DoorTour.RequestedBy(null),
                  "and only when asked");
            Check(!DoorTour.Active, "no tour runs in the editor");

            var mainDoors = DoorTour.MainDoors(EditionKind.Main);
            var labels = mainDoors.Select(d => d.label).ToList();
            foreach (var want in new[] { "race GillespieGap", "race BlueRidge", "race BlueRidgeRev", "race BlowingRockSprint",
                                         "race ChimneyRock", "IN TOWN", "walk-in garage", "seller viewing",
                                         "test drive", "pizza delivery" })
                Check(labels.Contains(want), "MAIN's tour walks '" + want + "'",
                      labels.Contains(want) ? null : string.Join(", ", labels));
            var roamDoor = mainDoors.Find(d => d.label.StartsWith("free roam"));
            Check(roamDoor != null && roamDoor.refuse, "and MAIN's tour expects free roam REFUSED");
            var staleDoor = mainDoors.Find(d => d.label.StartsWith("stale save"));
            Check(staleDoor != null && staleDoor.expectScene == "BlueRidge",
                  "and a stale save's Charlotte race to START the Blue Ridge Parkway");
            Check(mainDoors.Where(d => d.label.StartsWith("race ")).All(d =>
                      TrackCatalog.TryIndexOf(d.label.Substring(5), out int v) && Edition.ShipsIn(TrackCatalog.At(v), EditionKind.Main)),
                  "every race MAIN's tour starts is MAIN's");
            var cityDoors = DoorTour.CityDoors();
            int cityRaces = 0;
            for (int i = 0; i < TrackCatalog.Count; i++)
                if (TrackCatalog.At(i).IsCityRace) cityRaces++;
            Check(cityDoors.Count == 1 + cityRaces && cityDoors[0].press == "Btn_roam" &&
                  cityDoors.Skip(1).All(d => d.press.StartsWith("Btn_race_") && !d.refuse),
                  "CITY's tour walks FREE ROAM and every city race's own button",
                  string.Join(", ", cityDoors.Select(d => d.label)));
        }

        static void TestCarMeets()
        {
            Line("car meets:");
            Check(CarMeets.MeetOn(1) && CarMeets.MeetOn(2) && !CarMeets.MeetOn(3),
                  "Friday and Saturday, and day 1 of a career is a Friday");
            int meets = 0;
            for (int d = 1; d <= 28; d++) if (CarMeets.MeetOn(d)) meets++;
            Check(meets == 8, "two a week, every week", meets + " in four weeks");
            Check(CarMeets.MeetAt(1, LifeRules.NightSlot) && !CarMeets.MeetAt(1, LifeRules.NoonSlot) &&
                  !CarMeets.MeetAt(1, LifeRules.EveningSlot),
                  "at NIGHT, and only at night");

            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(s);
            if (!CarCatalog.Ready) { Check(false, "the catalog is loaded"); return; }
            s.slotIndex = LifeRules.NightSlot;
            Check(CarMeets.OnNow(s), "the first night of a career has a meet on it");

            // THE SIGNPOST IS NOT AN INTENT ANY MORE. It used to be a bool the
            // home screen's CAR MEET TONIGHT button armed; that button is gone
            // with the rest of the launchers, so the arrow asks the calendar —
            // the same question FillMeet asks — and only stands down once the
            // player is actually in the lot. A DAY rather than a bool, so it
            // re-arms itself: a bool would need somebody to set it each
            // evening, and the somebody was the button.
            CarMeets.ArrivedDay = 0;
            Check(!CarMeets.ArrivedTonight(s), "nobody has reached the lot yet tonight");
            CarMeets.MarkArrived(s);
            Check(CarMeets.ArrivedTonight(s), "pulling in stands the signpost down");
            s.day += 7;
            Check(!CarMeets.ArrivedTonight(s), "and next week it is pointing again");
            s.day -= 7;
            CarMeets.ArrivedDay = 0;

            var one = CarMeets.Roster(s, s.day);
            var two = CarMeets.Roster(s, s.day);
            Check(one.Count >= 8 && one.Count <= CarMeets.RosterSize,
                  "a lot full of cars, and no more than it has stalls for", one.Count);
            bool same = one.Count == two.Count;
            for (int i = 0; same && i < one.Count; i++)
                same = one[i].Key == two[i].Key && one[i].seat == two[i].seat &&
                       one[i].alias == two[i].alias && one[i].trackIndex == two[i].trackIndex;
            Check(same, "the SAME crowd every time the lot is rebuilt tonight");
            var other = CarMeets.Roster(s, s.day + 1);
            bool differs = other.Count != one.Count;
            for (int i = 0; !differs && i < one.Count; i++) differs = one[i].Key != other[i].Key;
            Check(differs, "and a different one tomorrow");

            var keys = new HashSet<string>();
            var seats = new HashSet<int>();
            int badVenue = 0, badSeat = 0;
            foreach (var r in one)
            {
                keys.Add(r.Key);
                seats.Add(r.seat);
                if (r.seat < 0 || r.seat >= CarMeets.RosterSize) badSeat++;
                if (r.trackIndex < 0 || r.trackIndex >= TrackCatalog.Count ||
                    TrackCatalog.At(r.trackIndex).IsRoam) badVenue++;
            }
            Check(keys.Count == one.Count, "every car in the lot is a different model");
            Check(seats.Count == one.Count && badSeat == 0, "every driver has a stall of their own");
            Check(badVenue == 0, "and names a venue a race can actually finish at", badVenue + " do not");

            // THE RIVAL takes seat 0 and moves nobody.
            var before = CarMeets.Roster(s, s.day);
            s.streetRacesWon = 99; s.streetRep = 99f;
            Blacklist.CheckInvite(s);   // the rival only parks once the player is on the list
            var withRival = CarMeets.Roster(s, s.day);
            var rival = withRival.Find(r => r.IsRival);
            Check(rival != null && rival.seat == 0, "the open blacklist rival parks in seat 0",
                  rival != null ? rival.seat : -1);
            int moved = 0;
            foreach (var r in before)
            {
                var again = withRival.Find(x => x.Key == r.Key && !x.IsRival);
                // A regular who brought the rival's model stays home; anybody
                // else is exactly where they were.
                if (again != null && again.seat != r.seat) moved++;
            }
            Check(moved == 0, "and nobody else changes stall because of it", moved + " moved");
            if (rival != null)
                Check(CarMeets.PurseFor(s, rival) == Blacklist.Purse(rival.rivalRank),
                      "a rival found at the meet races for the ladder's own purse");
            s.streetRacesWon = 0; s.streetRep = 0f;

            // A RUN: launched, banked, and the clock has not moved.
            var pick = CarMeets.Roster(s, s.day).Find(r => !r.IsRival);
            s.ActiveCar.fuel = 100f;
            Check(CarMeets.Refusal(s, pick) == null, "a driver can be called out", CarMeets.Refusal(s, pick));
            CarMeets.BeginRun(s, pick);
            Check(CarMeets.AlreadyRaced(s, pick) && CarMeets.RunsTonight(s) == 1,
                  "the run is written into the night when it is launched");
            Check(CarMeets.Refusal(s, pick) != null, "and that driver does not line up twice");

            int day = s.day, slot = s.slotIndex, money = s.money, lastRace = s.lastRaceDay;
            int purse = CarMeets.PurseFor(s, pick);
            RaceHandoff.ClearAll();
            RaceHandoff.MeetRace = true;
            RaceHandoff.MeetAlias = pick.alias;
            RaceHandoff.PurseWin = purse;
            RaceHandoff.ResultReady = true;
            RaceHandoff.CarId = s.activeCar;
            RaceHandoff.MetersDriven = 402f;
            RaceHandoff.FinishPos = 1;
            RaceHandoff.FieldSize = 2;
            string summary = LifeRules.ApplyRaceResult(s);
            Check(s.day == day && s.slotIndex == slot,
                  "a race at the meet does NOT spend a block — the night is one block",
                  LifeRules.SlotNames[s.slotIndex]);
            Check(purse > 0 && s.money == money + purse,
                  "winning it pays the driver's purse", (s.money - money) + " of " + purse);
            Check(s.lastRaceDay == lastRace, "and it does not burn the one-purse-race-a-day cap");
            Check(summary != null && summary.Contains(pick.alias), "the result names who was beaten", summary);

            // Losing one pays nothing: two cars, one pot.
            var second = CarMeets.Roster(s, s.day).Find(r => !r.IsRival && r.Key != pick.Key);
            CarMeets.BeginRun(s, second);
            money = s.money;
            RaceHandoff.ClearAll();
            RaceHandoff.MeetRace = true;
            RaceHandoff.MeetAlias = second.alias;
            RaceHandoff.PurseWin = CarMeets.PurseFor(s, second);
            RaceHandoff.ResultReady = true;
            RaceHandoff.CarId = s.activeCar;
            RaceHandoff.MetersDriven = 402f;
            RaceHandoff.FinishPos = 2;
            RaceHandoff.FieldSize = 2;
            LifeRules.ApplyRaceResult(s);
            Check(s.money == money, "second place in a call-out is last place, and pays nothing",
                  s.money - money);

            // Three runs is a night.
            var third = CarMeets.Roster(s, s.day).Find(r => !r.IsRival && !CarMeets.AlreadyRaced(s, r));
            CarMeets.BeginRun(s, third);
            var fourth = CarMeets.Roster(s, s.day).Find(r => !r.IsRival && !CarMeets.AlreadyRaced(s, r));
            Check(fourth != null && CarMeets.Refusal(s, fourth) != null,
                  "after " + CarMeets.MaxRunsPerMeet + " runs the lot is done for the night");

            // THE DRIVE HOME pays for the night, and the day remembers it as
            // the meet rather than as a drive.
            RaceHandoff.ClearAll();
            RaceHandoff.FreeRoam = true;
            RaceHandoff.ResultReady = true;
            RaceHandoff.CarId = s.activeCar;
            RaceHandoff.MetersDriven = 900f;
            LifeRules.ApplyRaceResult(s);
            Check(s.day == day + 1 && s.slotIndex == LifeRules.DawnSlot,
                  "driving home is what spends the night");
            Check(LifeRules.SlotAct(s, day, LifeRules.NightSlot) == LifeRules.ActMeet,
                  "and the calendar has that night down as AT THE MEET",
                  LifeRules.SlotAct(s, day, LifeRules.NightSlot));
            Check(CarMeets.RunsTonight(s) == 0, "tomorrow's meet starts with nobody raced");
            RaceHandoff.ClearAll();
        }

        /// <summary>
        /// The job book is ONE job, and its hours are afternoons and nights,
        /// seven days a week.
        ///
        /// Pinned rather than assumed because every one of these rules is a
        /// number or a boolean that reads fine at the call site and is invisible
        /// on screen until a player loses a day to it. The weekday rule shipped
        /// and printed "WEEKEND — NO WORK" over a pizza shop's two busiest
        /// nights; nothing in the game said otherwise until somebody played it.
        /// </summary>
        static void TestShiftRoster()
        {
            Line("shift roster:");

            Check(LifeRules.Jobs.Length == 1 && LifeRules.Jobs[0].name == LifeRules.DeliveryJobName,
                  "the job book is delivery and nothing else",
                  LifeRules.Jobs.Length + " job(s)");

            var s = LifeRules.SeedNewGame("TEST", 25, LifeRules.DefaultJobIndex);

            // Every slot of a weekday and of a weekend day. Day 2 is a Saturday
            // and day 3 a Sunday (day 1 is Friday), so this covers the exact
            // days the old rule refused.
            // Six blocks (v21): DAWN and MORNING shut, NOON .. NIGHT open.
            bool morningShut = true, afternoonOpen = true, nightOpen = true;
            for (int day = 1; day <= 7; day++)
            {
                s.day = day;
                s.slotIndex = LifeRules.DawnSlot; if (LifeRules.ShopOpen(s)) morningShut = false;
                s.slotIndex = LifeRules.MorningSlot; if (LifeRules.ShopOpen(s)) morningShut = false;
                s.slotIndex = LifeRules.NoonSlot; if (!LifeRules.ShopOpen(s)) afternoonOpen = false;
                s.slotIndex = LifeRules.AfternoonSlot; if (!LifeRules.ShopOpen(s)) afternoonOpen = false;
                s.slotIndex = LifeRules.EveningSlot; if (!LifeRules.ShopOpen(s)) nightOpen = false;
                s.slotIndex = LifeRules.NightSlot; if (!LifeRules.ShopOpen(s)) nightOpen = false;
            }
            Check(morningShut, "the shop is shut every morning");
            Check(afternoonOpen, "and open every afternoon, weekends included");
            Check(nightOpen, "and open every night, weekends included");
            Check(LifeRules.IsWeekend(2) && LifeRules.IsWeekend(3),
                  "day 2 and day 3 really are the weekend this proves");

            // The hours the screens print have to be the hours the rule keeps.
            Check(LifeRules.ShiftHours.Contains("DAY") &&
                  LifeRules.ShiftHours.Contains("NIGHT") &&
                  LifeRules.ShiftHours.ToUpper().Contains("SEVEN"),
                  "the printed roster names both shifts and seven days",
                  LifeRules.ShiftHours);

            // The short form the half-width columns print has to keep saying
            // the same thing. Two strings for one rule is two strings that can
            // drift, and the one nobody looks at is the one that drifts.
            Check(LifeRules.ShiftHoursShort.ToUpper().Contains("DAY") &&
                  LifeRules.ShiftHoursShort.ToUpper().Contains("NIGHT") &&
                  LifeRules.ShiftHoursShort.ToUpper().Contains("SEVEN"),
                  "and so does the short form the narrow columns use",
                  LifeRules.ShiftHoursShort);
            Check(LifeRules.ShiftHoursShort.Length < LifeRules.ShiftHours.Length,
                  "which is actually shorter than the long one",
                  LifeRules.ShiftHoursShort.Length);

            // Slot 1 and slot 2 have to LOOK like afternoon and night as well,
            // or the button is open at an hour the sky disagrees with.
            Check(TimeOfDay.At(TimeOfDay.ForSlot(1, 1)).name != "NIGHT",
                  "slot 1 reads as daylight", TimeOfDay.At(TimeOfDay.ForSlot(1, 1)).name);
            Check(TimeOfDay.At(TimeOfDay.ForSlot(LifeRules.NightSlot, 1)).lightsOn,
                  "the NIGHT block is dark enough for headlights");

            // ---- the absence ladder: RETIRED BY THE SCHEDULE (v23) ----
            // The owner, 2026-11-11: "laid off from work, called back when
            // there is opening". Days that are not shifts cost nothing at all
            // (the old dock read every day off as an absence); a missed
            // SCHEDULED shift is a strike instead - see TestWorkSchedule.
            var t = LifeRules.SeedNewGame("TEST", 25, LifeRules.DefaultJobIndex);
            LifeRules.WorkOneDay(t);
            int pending = t.pendingSalary;
            // Days 1-3 are FRI, SAT, SUN: no shifts, nothing docked, no strike.
            LifeRules.SleepUntilMorning(t); LifeRules.SleepUntilMorning(t); LifeRules.SleepUntilMorning(t);
            // (Friday's payday pays the pending tips out on the first rollover.)
            Check(!t.calendarLog.Exists(l => l.Contains("missed a shift")) &&
                  WorkSchedule.MissesInWindow(t, t.day) == 0 && t.money >= 0,
                  "a weekend off (no shifts on it) docks nothing and strikes nothing",
                  pending);
            Check(t.consecutiveAbsences == 0, "and the old absence counter stays out of it",
                  t.consecutiveAbsences);
            // AND NOBODY IS FIRED: weeks without turning up end in a LAY-OFF,
            // the job title kept for the call-back.
            for (int i = 0; i < 20; i++) LifeRules.SleepUntilMorning(t);
            Check(!string.IsNullOrEmpty(t.playerJob) && !t.fired && t.laidOff,
                  "a driver who never turns up is laid off, not fired - the job waits for the call-back",
                  t.playerJob + " laidOff=" + t.laidOff);
            Check(t.pendingSalary >= 0, "and pay never goes negative", t.pendingSalary);

            // ---- the save migration ----
            // An old career is holding a job title the table no longer has. It
            // has to come across, keep its standing, and be paid on the tip
            // roll rather than on a tanker driver's salary.
            var old = LifeRules.SeedNewGame("TEST", 25, LifeRules.DefaultJobIndex);
            old.saveVersion = 7;
            old.playerJob = "FUEL TANKER";
            old.basePay = 231;
            old.workRep = 61f;
            old.consecutiveAbsences = 2;
            LifeSimManager.Migrate(old);
            Check(old.playerJob == LifeRules.DeliveryJobName,
                  "an old career is moved onto the delivery job", old.playerJob);
            Check(old.basePay == LifeRules.DeliveryBasePay,
                  "and paid on the tip roll, not the old salary", old.basePay);
            Check(Mathf.Approximately(old.workRep, 61f),
                  "and keeps the standing it earned", old.workRep);
            Check(old.consecutiveAbsences == 0,
                  "and is not fired by the rule change on its first rollover",
                  old.consecutiveAbsences);
        }

        static void TestCityProps()
        {
            Line("city props:");
            int missing = 0;
            foreach (var kv in PSXRacing.City.CityProps.Defs)
            {
                string path = "Assets/PSXRacing/Resources/" + kv.Value.res + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) { missing++; Line("       missing " + path); continue; }
                if (kv.Key == PSXRacing.City.CityProps.Burger ||
                    kv.Key == PSXRacing.City.CityProps.Pizzeria)
                {
                    Check(prefab.GetComponentInChildren<DriveThru>(true) != null,
                          kv.Value.res + " carries its order bay");
                    bool trigger = false;
                    foreach (var c in prefab.GetComponentsInChildren<BoxCollider>(true))
                        if (c.isTrigger) trigger = true;
                    Check(trigger, kv.Value.res + " order bay is a trigger");
                }
                else
                {
                    Check(prefab.GetComponentInChildren<Collider>(true) != null,
                          kv.Value.res + " is solid to a car");
                }

                // The declared footprint IS the placement maths — the corridor
                // test, the occupancy grid and the seating all measure with it.
                // A def that disagrees with the model it names puts buildings
                // through each other and through roads, silently. Measured off
                // the model only: the apron and the foundation skirt are ours,
                // and deliberately bigger than the building.
                var inst = (GameObject)Object.Instantiate(prefab);
                var b = new Bounds();
                bool any = false;
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string n = r.gameObject.name;
                    if (n == "Apron" || n == "Skirt" || n == "Solid" || n == "OrderBay") continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                Object.DestroyImmediate(inst);
                if (any)
                {
                    float wide = Mathf.Max(b.size.x, b.size.z);
                    float deep = Mathf.Min(b.size.x, b.size.z);
                    float declW = Mathf.Max(kv.Value.w, kv.Value.d);
                    float declD = Mathf.Min(kv.Value.w, kv.Value.d);
                    bool fits = Mathf.Abs(wide - declW) < declW * 0.18f + 0.5f &&
                                Mathf.Abs(deep - declD) < declD * 0.18f + 0.5f;
                    Check(fits, kv.Value.res + " is the size its Def claims",
                          wide.ToString("0.0") + " x " + deep.ToString("0.0") +
                          " vs " + declW.ToString("0.0") + " x " + declD.ToString("0.0"));
                }
            }
            Check(missing == 0, "every CityProps row baked a prefab", missing + " missing");

            // The streamed city's cheap copies (WP-07): baked, as cheap as
            // they claim, and the restaurants still places - bay, room, doors.
            foreach (var kv in PSXRacing.City.CityProps.Defs)
            {
                if (!PSXRacing.City.CityProps.HasCityVariant(kv.Key)) continue;
                string name = System.IO.Path.GetFileName(kv.Value.res);
                var v = AssetDatabase.LoadAssetAtPath<GameObject>(CityPropBaker.OutDir + "/" + name + ".prefab");
                Check(v != null, "the city variant of " + name + " is baked");
                if (v == null) continue;
                int draws = CityPropBaker.DrawsOf(v);
                if (PSXRacing.City.CityProps.IsFood(kv.Key))
                {
                    Check(v.GetComponentInChildren<DriveThru>(true) != null, name + " (city) keeps its order bay");
                    var room = v.GetComponent<PSXRacing.City.CityPropInterior>();
                    Check(room != null && room.interior != null && room.interior.Length > 50,
                          name + " (city) keeps its room behind the switch", room != null && room.interior != null ? room.interior.Length + " renderers" : "none");
                    // the switch draws the room only from inside its hull, so
                    // a hull left unbaked (zero size) would hide it for good
                    Check(room != null && room.hull.size.x > 3f && room.hull.size.z > 3f && room.hull.size.y > 1.5f,
                          name + " (city) has its room's hull baked (the switch's inside test)",
                          room != null ? room.hull.size.ToString("0.0") : "none");
                    Check(v.GetComponentsInChildren<SwingDoor>(true).Length > 0, name + " (city) keeps its doors on hinges");
                    Check(draws <= 40, name + " (city) costs a few dozen draws at most from the street", draws);
                }
                else
                {
                    Check(v.GetComponentInChildren<Collider>(true) != null, name + " (city) is solid to a car");
                    Check(draws <= 2, name + " (city) is one or two draws", draws);
                }
            }

            // The restaurants are the only props the player goes LOOKING for,
            // and the placement gates (four lanes, 1.2-9.5 km from uptown,
            // 1.5 km apart, off a ramp, out of the water) are strict enough
            // that a small change to any of them could quietly leave the city
            // with nowhere to eat. The HUD's signpost would then point at
            // nothing at all.
            var map = PSXRacing.City.CityMap.Get();
            if (map != null)
            {
                var placed = PSXRacing.City.CityBuildings.Precompute(map);
                int burgers = 0, pizzas = 0;
                foreach (var kv in placed)
                    foreach (var b in kv.Value)
                    {
                        if (b.kind == PSXRacing.City.CityProps.Burger) burgers++;
                        else if (b.kind == PSXRacing.City.CityProps.Pizzeria) pizzas++;
                    }
                Check(burgers >= 3, "Charlotte has drive-thrus", burgers);
                Check(pizzas >= 3, "Charlotte has pizzerias", pizzas);
            }

        }

        // ---------------------------------------------------------------
        //  Grid staging, read off the BUILT scenes
        // ---------------------------------------------------------------
        /// <summary>
        /// Every car the builder baked, and the spot the 1v1 restage would put
        /// the player, must be ON THE ROAD of its own venue. This opens the
        /// built scenes — straight after a mirror with no scene build it fails
        /// the same way the build-settings checks do, and means the same thing.
        /// </summary>
        static void TestGridStaging()
        {
            Line("grid staging (built scenes):");
            var scenes = EditorBuildSettings.scenes;
            int t0 = 0, t1 = TrackCatalog.Count - 1;
            string some = System.Environment.GetEnvironmentVariable("PSX_SELFTEST_TRACKS");
            if (!string.IsNullOrEmpty(some))
            {
                var ab = some.Split(':');
                t0 = System.Math.Max(t0, int.Parse(ab[0]));
                t1 = System.Math.Min(t1, int.Parse(ab[1]));
                Line("    (only the tracks " + t0 + " to " + t1 + " of 0 to " + (TrackCatalog.Count - 1) + ": the others were NOT opened)");
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int t = t0; t <= t1; t++)
            {
                var def = TrackCatalog.At(t);
                if (def.city) continue;
                SoFar("grid staging, before " + def.id + " (track " + t + ")", clock.Elapsed.TotalSeconds);
                int sceneIdx = TrackCatalog.SceneIndex(t);
                if (sceneIdx < 0 || sceneIdx >= scenes.Length || !System.IO.File.Exists(scenes[sceneIdx].path))
                {
                    Check(false, def.id + ": scene not built yet");
                    continue;
                }
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenes[sceneIdx].path);
                var path = Object.FindFirstObjectByType<TrackPath>();
                var applier = Object.FindFirstObjectByType<RaceHandoffApplier>();
                if (path == null || applier == null || applier.playerCar == null)
                {
                    Check(false, def.id + ": scene missing path/applier/player");
                    continue;
                }

                bool allOn = OnRoad(path, applier.playerCar.transform.position);
                foreach (var ai in applier.aiCars)
                    if (ai != null) allOn &= OnRoad(path, ai.transform.position);
                Check(allOn, def.id + ": baked grid is on the road");
                // EVERY car is interpolated, and this is a BAKED value, so the
                // scene is the only place it can be checked. Physics is pinned
                // at 60 Hz (PSXBootstrap) and a browser draws at the display's
                // refresh: on a 120 Hz phone a body at None repeats its last
                // pose every other frame, standing still and then jumping two
                // steps. The builder baked it on the player alone until
                // 2026-09-10, which is what "the AI are jittery, like they load
                // into each spot" was. See PSXRacingBuilder.BuildOneCar.
                int stepped = 0;
                var drawn = new List<CarController>(applier.aiCars) { applier.playerCar };
                foreach (var c in drawn)
                {
                    if (c == null) continue;
                    var rb = c.GetComponent<Rigidbody>();
                    if (rb != null && rb.interpolation == RigidbodyInterpolation.None) stepped++;
                }
                Check(stepped == 0, def.id + ": every car on the grid is interpolated",
                      stepped + " drawn at the physics rate");

                if (applier.aiCars.Count > 0 && applier.aiCars[0] != null)
                {
                    var rival = applier.aiCars[0].transform;
                    bool ok;
                    if (path.drag || path.roadWidth < RaceHandoffApplier.RivalGridGapM * 2f)
                    {
                        // The drag strip's centre lanes, or a real-width two-lane
                        // road's two lanes - as the applier restages them.
                        int idx = path.NearestIndex(rival.position);
                        Vector3 centre = path.GetPoint(idx);
                        Vector3 right = path.GetRotation(idx) * Vector3.right;
                        float lane = path.drag ? Mathf.Min(path.roadWidth / 6f, 2.75f) : path.roadWidth * 0.25f;
                        ok = OnRoad(path, centre - right * lane) &&
                             OnRoad(path, centre + right * lane);
                    }
                    else
                    {
                        ok = OnRoad(path, rival.position + rival.right * 5.2f);
                    }
                    Check(ok, def.id + ": 1v1 restage stays on the road");
                }
                TestLaunchRowsIn(path, applier, def);   // last: it turns the road round for a venue driven the other way
            }
        }

        /// <summary>
        /// The home lot, in the three ways it has actually been wrong: a house
        /// too big for the person walking round it, a parking bay under its own
        /// garage floor, and a ground plane too coarse to stop the PSX vertex
        /// snap swimming underfoot. All three were reported by eye and none of
        /// them throws, so all three are asserted here.
        /// </summary>
        static void TestHomeLot()
        {
            Line("home lot:");
            if (!System.IO.File.Exists(GarageSceneBuilder.ScenePath))
            {
                Check(false, "garage scene is built");
                return;
            }
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GarageSceneBuilder.ScenePath);

            var house = GameObject.Find("House");
            Check(house != null, "the house is in the scene");
            if (house == null) return;

            // A person is 1.62 m to the eye, so the house has to be a house.
            var doors = new List<float>();
            float garageBaseY = float.MaxValue;
            foreach (var r in house.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.name;
                if (n.StartsWith("Garage_Door"))
                    garageBaseY = Mathf.Min(garageBaseY, r.bounds.min.y);
                else if (n == "Door" || (n.StartsWith("Door_0") && !n.Contains("frame")))
                    doors.Add(r.bounds.size.y);
            }
            doors.Sort();
            float med = doors.Count > 0 ? doors[doors.Count / 2] : 0f;
            Check(doors.Count > 0 && Mathf.Abs(med - 2.03f) < 0.25f,
                  "interior doors are door-sized (2.03 m +/- 0.25)", med.ToString("0.00"));

            // The garage floor is the datum the whole lot sits on: at y=0 the
            // lot's own ground slab IS the garage floor, which matters because
            // the collider mesh has no garage floor in it.
            Check(garageBaseY < float.MaxValue && Mathf.Abs(garageBaseY) < 0.12f,
                  "garage floor sits at y=0", garageBaseY.ToString("0.000"));

            var bay0 = GameObject.Find("Bay0");
            Check(bay0 != null && Mathf.Abs(bay0.transform.position.y - garageBaseY) < 0.12f,
                  "bay 0 is ON the garage floor, not under it",
                  bay0 != null ? bay0.transform.position.y.ToString("0.000") : "missing");

            // Eye height above the ground the player is standing on.
            // The player's OWN camera. FindFirstObjectByType returns whichever
            // camera the scene happens to list first, and this scene also holds
            // the PSX output camera parked at the origin — which is how this
            // assertion once reported a 20 cm eye height for a rig that was
            // fine.
            var player = GameObject.Find("Player");
            var cam = player != null ? player.GetComponentInChildren<Camera>() : null;
            if (player != null && cam != null)
            {
                float eye = cam.transform.position.y - player.transform.position.y;
                // SIX FEET, not just "human". The owner asked for a six-foot
                // player and the old range would have passed a five-foot-four
                // one just as happily, which is how it sat at 1.62 unnoticed.
                Check(eye > 1.64f && eye < 1.76f,
                      "the eye is at six-foot eye height (1.70)", eye.ToString("0.00"));
            }
            else Check(false, "player rig is in the scene");

            // Ground panels are subdivided: the PSX snap on a two-triangle lawn
            // is the "ground warps as I walk" report.
            var yard = GameObject.Find("Yard");
            var mf = yard != null ? yard.GetComponent<MeshFilter>() : null;
            int verts = mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : 0;
            Check(verts >= 400, "the yard is subdivided, not one big quad", verts + " verts");

            // SOMEWHERE TO SLEEP, and it is measured off the model like every
            // other datum on this lot — which is exactly why it needs asserting
            // here. The bed is geometry inside house_hero.fbx, found by the node
            // names bed_01..bed_03, so a pack update that renames or moves them
            // restores "the bed offers nothing" with nothing else failing. The
            // builder only logs a warning, and a warning in an editor console is
            // not a test.
            var world = Object.FindFirstObjectByType<PSXRacing.OnFoot.GarageWorld>();
            int beds = world != null && world.beds != null ? world.beds.Length : 0;
            Check(beds > 0, "there is a bed to sleep in", beds);
            for (int i = 0; i < beds; i++)
            {
                var b = world.beds[i];
                if (b == null) { Check(false, "bed anchor " + i + " survived the build"); continue; }
                // UPSTAIRS AND IN THE AIR. The aim point has to clear the
                // mattress's own MeshCollider — which arrives on
                // house_hero_colliders.fbx, under a different root, so
                // FootTarget's sight test does not forgive it — and it has to
                // be on the storey the bedrooms are on rather than at the height
                // of a rug.
                Check(b.position.y > garageBaseY + 2.5f,
                      "bed " + i + " is upstairs, where the bedrooms are",
                      b.position.y.ToString("0.00") + " m");
            }

            // AND IT HAS TO ANSWER. An anchor that exists is not a prompt.
            // FootInteractor's sight test blocks on the ROOM, and this project
            // has lost a prompt more than once to an aim point a hand's width
            // inside the furniture it named — the bed's mattress carries its own
            // MeshCollider, on house_hero_colliders.fbx, under a root the target
            // does not forgive. So ask the SAME code the game asks, from head
            // height beside each bed, the way FootSightProbe does.
            if (world != null && beds > 0) TestBedOffersSleep(world);
        }

        /// <summary>Stand beside every bed in turn and check the game would
        /// offer SLEEP. Eight positions a stride out, because which side of a
        /// bed is the open side of its room is not something the builder knows
        /// and not something worth teaching it: ONE of them has to work.
        /// </summary>
        static void TestBedOffersSleep(PSXRacing.OnFoot.GarageWorld world)
        {
            GameObject rig = null;
            try
            {
                // The hooks are spawned from the save at runtime, so the scene
                // as saved holds none of them. PreviewBuild is public for
                // exactly this — the screenshot pass calls it for the same
                // reason — and it is idempotent.
                world.PreviewBuild();

                var targets = new List<PSXRacing.OnFoot.FootTarget>();
                foreach (var go in UnityEngine.SceneManagement.SceneManager
                                   .GetActiveScene().GetRootGameObjects())
                    targets.AddRange(go.GetComponentsInChildren<PSXRacing.OnFoot.FootTarget>(true));

                rig = new GameObject("SightRig");
                var interactor = rig.AddComponent<PSXRacing.OnFoot.FootInteractor>();

                for (int i = 0; i < world.beds.Length; i++)
                {
                    var bed = world.beds[i];
                    if (bed == null) continue;
                    string best = null;
                    for (int a = 0; a < 8 && best == null; a++)
                    {
                        float rad = a * Mathf.PI * 0.25f;
                        Vector3 eye = bed.position +
                            new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * 1.3f;
                        var hit = interactor.PickFrom(targets, eye,
                                                      (bed.position - eye).normalized);
                        // BOTH words: the sentence the interactor gates on AND
                        // the word on the thumb button, which FootScreen prints
                        // once as "[SLEEP]" precisely because they agree.
                        if (hit != null && hit.action == "SLEEP" && hit.verb == "SLEEP")
                            best = "from " + (a * 45) + " deg";
                    }
                    Check(best != null, "standing by bed " + i + " offers SLEEP, and its button says so",
                          best ?? "no approach to it is offered the prompt");

                    // AND NOT FROM THE ROOM UNDERNEATH. The bedrooms are over
                    // the garage — FootInteractor's own header is about a jack
                    // you could work from bed — and 2.6 m is inside the hook's
                    // 3.4 m reach, so the only thing standing between a player
                    // under a car and an offer to sleep is the floor. It holds
                    // because the pack's floor planes face DOWN and the project
                    // does not query backfaces; both of those are settings
                    // somebody could change without ever thinking about a bed.
                    Vector3 below = bed.position + Vector3.down * 2.6f;
                    var through = interactor.PickFrom(targets, below, Vector3.up);
                    Check(through == null || through.action != "SLEEP",
                          "and bed " + i + " cannot be slept in through the floor",
                          through != null ? through.title : "nothing offered");
                }
            }
            catch (System.Exception e)
            {
                Check(false, "the bed sight check runs", e.Message);
            }
            finally
            {
                if (rig != null) Object.DestroyImmediate(rig);
            }
        }

        static bool OnRoad(TrackPath path, Vector3 pos)
        {
            int idx = path.NearestIndex(pos);
            Vector3 wp = path.waypoints[idx];
            Vector3 right = Vector3.Cross(Vector3.up, path.GetTangent(idx)).normalized;
            float lateral = Vector3.Dot(pos - wp, right);
            return Mathf.Abs(lateral) <= path.roadWidth * 0.5f - 0.8f;
        }

        // ---------------------------------------------------------------

        static void TestCatalogLoads()
        {
            Line("catalog:");
            Check(FaultCatalog.Ready, "rg2_faults.json loads with pool entries");
            var e = FaultCatalog.Effect("tire_wear");
            Check(Mathf.Abs(e.gripMult - 0.78f) < 0.001f, "tire_wear grip is 0.78", e.gripMult);
            Check(FaultCatalog.MileageTier(50000f) == "new", "50k mi is 'new'");
            Check(FaultCatalog.MileageTier(90000f) == "mid", "90k mi is 'mid'");
            Check(FaultCatalog.MileageTier(200000f) == "high", "200k mi is 'high'");
            // An unknown id must degrade to identity, not to a null deref: the
            // pools contain at least one fault (timing_chain) with no effect row.
            var unknown = FaultCatalog.Effect("no_such_fault_id");
            Check(unknown.accelMult == 1f && !unknown.hideGauges, "unknown fault id is identity");
        }

        // ---------------------------------------------------------------
        //  Circuits
        // ---------------------------------------------------------------
        /// <summary>
        /// Geometry checks on every circuit, because a bad layout is not a
        /// crash: a corner tighter than a car can turn, or two parts of the loop
        /// close enough that their barriers interpenetrate, both build fine and
        /// both only show up when somebody drives into them.
        ///
        /// The thresholds are the ones the layouts were designed against —
        /// 18 m is a tight hairpin, and two stretches of circuit need road plus
        /// both wall lines between them or the barriers cross.
        /// </summary>
        /// <summary>
        /// The heaviest fuel bill this track can hand out: the thirstiest car
        /// in the catalog, built to stage 4, driven at a racing pace for the
        /// whole race. Fully built rather than stock because that is the car a
        /// player who has been at this a while is actually sitting in.
        /// </summary>
        static float WorstRaceTankPct(TrackCatalog.TrackDef t)
        {
            var maxed = new CarTune.Stages { power = CarTune.MaxStage, weight = CarTune.MaxStage };
            float worst = 0f;
            foreach (var spec in CarCatalog.All)
            {
                float pct = FuelProfile.For(spec, maxed)
                                       .Burn(t.RaceMeters, FuelModel.RacePaceLoad);
                if (pct > worst) worst = pct;
            }
            return worst;
        }

        /// <summary>
        /// THE LANES ON A CIRCUIT OR STAGE RIBBON ARE EVEN. 2026-09-28, the
        /// owner: "one side of the road looks wider than the other". The
        /// painter kept a 12 ft lane on roads too narrow for two of them and
        /// put the double yellow 3.658 m in from the left edge of every
        /// real-width stage (6.1-6.7 m) - a 3.60 m lane beside a 2.68 m one on
        /// the Parkway loops. Scene-free: the lane ladder for every venue's
        /// width puts its lanes edge to edge with the centre line at the
        /// middle, and the PNG the painter wrote (when this project holds one)
        /// has its centre line at u = 0.5 and mirrored edge lines. The built
        /// ribbons themselves are LaneAudit's (tools\verify.ps1).
        /// </summary>
        static void TestLaneLadder()
        {
            Line("lane ladder (circuit + stage road paint):");
            var venues = new List<TrackCatalog.TrackDef>(TrackCatalog.Scened);
            venues.AddRange(TrackCatalog.HeldBack);
            int bad = 0, painted = 0, missing = 0, off = 0;
            string first = null, firstPaint = null;
            var seen = new HashSet<string>();
            foreach (var t in venues)
            {
                if (t.city) continue;               // the city paints by road class
                bool oneWay = t.drag || t.oneWay;
                string key = t.roadWidth.ToString("0.00") + (oneWay ? " ow" : "");
                if (!seen.Add(key)) continue;
                PSXRacingBuilder.TrackLaneLadder(t.roadWidth, oneWay, out int perSide, out float shoulder, out float lane);
                int count = oneWay ? perSide : perSide * 2;
                float filled = 2f * shoulder + count * lane;
                float centre = shoulder + perSide * lane;
                bool ok = shoulder >= 0f && lane <= PSXRacing.City.RoadProfiles.LaneM + 1e-4f &&
                          Mathf.Abs(filled - t.roadWidth) < 1e-3f &&
                          (oneWay || Mathf.Abs(centre - t.roadWidth * 0.5f) < 1e-3f);
                if (!ok)
                {
                    bad++;
                    if (first == null)
                        first = t.id + " " + t.roadWidth.ToString("0.00") + " m: " + count + " lanes of " + lane.ToString("0.000") +
                                " + shoulders " + shoulder.ToString("0.000") + ", centre at " + centre.ToString("0.000");
                }
                for (int s = 0; s < PSXRacing.City.CityMeshes.SurfaceCount; s++)
                {
                    string png = PSXRacingBuilder.TrackRoadTexPath(t.roadWidth, oneWay, (PSXRacing.City.CityMeshes.Surface)s);
                    var lines = LaneAudit.ReadLinesAt(png);
                    if (lines == null) { missing++; continue; }
                    painted++;
                    string why = LaneAudit.PaintProblem(lines);
                    if (why != null) { off++; if (firstPaint == null) firstPaint = System.IO.Path.GetFileName(png) + ": " + why; }
                }
            }
            Check(bad == 0, "every venue's lanes fill its road edge to edge, the centre line at the middle, no lane over 12 ft",
                  bad == 0 ? seen.Count + " widths" : bad + " do not, first " + first);
            if (painted == 0) Skip("no track road PNG in this project to read (" + missing + " not drawn here)");
            else
                Check(off == 0, "every track road PNG paints its centre line at u = 0.5 with mirrored edge lines",
                      off == 0 ? painted + " read" + (missing > 0 ? ", " + missing + " not drawn here" : "") : off + " do not, first " + firstPaint);
        }

        static void TestTracks()
        {
            Line("tracks:");
            Check(TrackCatalog.Count >= 2, "catalog has more than one circuit", TrackCatalog.Count);

            var ids = new HashSet<string>();
            foreach (var t in TrackCatalog.All)
            {
                Check(ids.Add(t.id), "unique id " + t.id);
                // THE SPEED LIMIT: a road's, or none. A synthetic strip stands
                // (0 — the tree is the start) and every road rolls, at
                // something between a car park and a motorway. A twin is the
                // same road the other way and carries the same limit;
                // ReverseTwin is an explicit field list, and a field left out
                // of it gives every twin the 45 default with no error anywhere.
                // A DECK RUN IS NO ROAD (10-05): a car park's 10 mph, all of
                // them, and nothing else may be that slow.
                if (t.IsDeckRun)
                    Check(t.speedLimitKmh == 16f, t.id + " speed limit is a parking deck's (10 mph)", t.speedLimitKmh);
                else
                Check(t.speedLimitKmh == 0f || (t.speedLimitKmh >= 30f && t.speedLimitKmh <= 110f),
                      t.id + " speed limit is a road's or none", t.speedLimitKmh);
                Check(t.drag ? t.speedLimitKmh == 0f : t.speedLimitKmh > 0f,
                      t.id + (t.drag ? " stands: a strip has no limit" : " rolls: a road has a limit"),
                      t.speedLimitKmh);
                if (t.Reversed)
                    Check(Mathf.Approximately(t.speedLimitKmh,
                              TrackCatalog.At(TrackCatalog.IndexOf(t.reverseOf)).speedLimitKmh),
                          t.id + " keeps its forward twin's speed limit", t.speedLimitKmh);
                // A reverse twin has no scene of its own — it races in its
                // forward venue s. What it owes instead is that the venue it
                // names still exists and still has one, which is the assertion
                // that would actually catch a rename.
                // A loop is a STAGE shape (a ring of baked map data raced by
                // laps); a one-way road is never offered backwards — "UPTOWN
                // LOOP II" would be the 277 belt against traffic, every ramp
                // the wrong way up.
                Check(!t.loop || t.stage || t.IsCityRace, t.id + " loop is a stage or a city route");
                Check(!t.oneWay || t.noReverse, t.id + " one-way road is not offered backwards");
                if (t.IsSprintVariant)
                {
                    // A sprint on a loop's road has no scene of its own: it
                    // races in the loop's, with the whole track standing.
                    var baseDef = TrackCatalog.At(TrackCatalog.IndexOf(t.sprintOf));
                    // A loop (started and finished part-way round) or a stage
                    // with ends (a section of it) - never another variant.
                    Check(baseDef.id == t.sprintOf && baseDef.stage && !baseDef.IsSprintVariant &&
                          !baseDef.Reversed && t.RaceMeters > 400f && t.RaceMeters < baseDef.RaceMeters + 1f,
                          t.id + " is raced on a real road, and is part of it", t.sprintOf);
                    Check(TrackCatalog.SceneIndex(TrackCatalog.IndexOf(t.id)) ==
                          TrackCatalog.SceneIndex(TrackCatalog.IndexOf(t.sprintOf)),
                          t.id + " races in " + t.sprintOf + " s scene");
                    continue;
                }
                if (t.Reversed)
                {
                    var fwd = TrackCatalog.At(TrackCatalog.IndexOf(t.reverseOf));
                    Check(fwd.id == t.reverseOf, t.id + " points at a real venue", t.reverseOf);
                    // ReverseTwin is an explicit field list; a shape flag left
                    // out of it makes the twin a different kind of venue.
                    Check(t.loop == fwd.loop && t.oneWay == fwd.oneWay,
                          t.id + " keeps its forward twin's shape flags");
                    Check(TrackCatalog.SceneIndex(TrackCatalog.IndexOf(t.id)) ==
                          TrackCatalog.SceneIndex(TrackCatalog.IndexOf(t.reverseOf)),
                          t.id + " races in " + t.reverseOf + " s scene");
                    continue;
                }
                if (!string.IsNullOrEmpty(t.hostScene))
                {
                    // a Charlotte track of charlotte_tracks.json races in its host's scene (CityTracksRegistrar)
                    Check(System.IO.File.Exists("Assets/PSXRacing/Scenes/" + t.hostScene + ".unity"), t.id + " races in " + t.hostScene + " s scene");
                    continue;
                }
                // a deck run has no scene of its own: it races in DeckScene's (TrackCatalog.SceneIdOf)
                string ownScene = t.IsDeckRun ? TrackCatalog.DeckScene : t.id;
                Check(System.IO.File.Exists("Assets/PSXRacing/Scenes/" + ownScene + ".unity"),
                      t.id + (t.IsDeckRun ? " races in " + ownScene + " s scene, which exists" : " scene exists"));

                if (t.city)
                {
                    // The city has no centreline, no theme and no lap: its
                    // invariants are graph-shaped and live in CityAudit. What
                    // the CATALOG owes it is a scene (checked above), a map
                    // chip, and the scene-index contract below.
                    var cityThumb = TrackCatalog.Thumbnail(t, 96);
                    Check(cityThumb != null && OpaquePixels(cityThumb) > 200,
                          t.id + " draws a map", cityThumb != null ? OpaquePixels(cityThumb) : 0);
                    if (t.IsCityRace && !t.IsDeckRun)
                    {
                        // A city race is a route through the graph: the menu
                        // quotes it off charlotte_routes.json and the scene
                        // builds it off charlotte_city.bytes, and both have to
                        // hold the same road.
                        TrackCatalog.EnsureRoute(t);
                        Check(t.routeLengthM > 3000f, t.id + " route has a real length", t.routeLengthM.ToString("0") + " m");
                        Check(t.RaceMeters > 3000f && t.RaceMeters <= t.routeLengthM * t.laps + 1f,
                              t.id + " races a sane distance", t.RaceMeters.ToString("0") + " m");
                        Check(!string.IsNullOrEmpty(t.dragLabel), t.id + " is named for the HUD");
                        Check(!string.IsNullOrEmpty(t.stageAttribution), t.id + " carries its map attribution");
                        var cityMap = PSXRacing.City.CityMap.Get();
                        CityTracks.Register(cityMap);   // the races of charlotte_tracks.json, as every city scene does
                        var route = cityMap != null ? cityMap.RouteById(t.cityRoute) : null;
                        Check(route != null, t.id + " route exists in the city graph", t.cityRoute);
                        if (route != null)
                        {
                            Check(Mathf.Abs(route.lengthM - t.routeLengthM) < 2f,
                                  t.id + " menu and graph agree on the length",
                                  route.lengthM.ToString("0") + " vs " + t.routeLengthM.ToString("0"));
                            Check(route.loop == t.loop, t.id + " loop flag matches the bake");
                            var go = new GameObject("~routeProbe");
                            var tp = go.AddComponent<TrackPath>();
                            PSXRacing.City.CityMode.BuildPath(cityMap, route, tp);
                            Check(tp.Count > 500, t.id + " builds a race path", tp.Count);
                            if (t.loop)
                            {
                                float seam = Vector3.Distance(tp.waypoints[tp.Count - 1], tp.waypoints[0]);
                                Check(seam <= TrackCatalog.Spacing * 1.5f, t.id + " path closes into a ring", seam.ToString("0.00") + " m");
                                Check(tp.finishIndex == -1, t.id + " has no finish line");
                            }
                            else
                            {
                                Check(tp.finishIndex > 20 && tp.finishIndex < tp.Count - 20,
                                      t.id + " has a finish with shutdown beyond it", tp.finishIndex + " of " + tp.Count);
                                Check(t.FinishIndex == tp.finishIndex, t.id + " catalog and path agree on the finish");
                            }
                            float worst = 0f;
                            for (int i = 1; i < tp.Count; i++)
                                worst = Mathf.Max(worst, Mathf.Abs(tp.waypoints[i].y - tp.waypoints[i - 1].y) / TrackCatalog.Spacing);
                            Check(worst < 0.16f, t.id + " path grade stays drivable", (worst * 100f).ToString("0.0") + "%");
                            Object.DestroyImmediate(go);
                        }
                    }
                    continue;
                }
                Check(PSXRacingBuilder.HasTheme(t.id), t.id + " has a builder theme");
                // THE KERB POLICY, pinned by name so a new venue cannot slip
                // back to the red/white: "there should not be racing
                // red/white strips on city streets. it should be concrete
                // textured curbs." Racing was only ever the airfield and the
                // two flat strips, and they left the game on 2026-10-25; every
                // stage is its own verge; every other real road is a street curb.
                var wantKerb = t.stage ? PSXRacingBuilder.KerbStyle.Verge
                        : PSXRacingBuilder.KerbStyle.Street;
                Check(PSXRacingBuilder.KerbStyleFor(t) == wantKerb,
                      t.id + " kerb style is " + wantKerb, PSXRacingBuilder.KerbStyleFor(t));

                var pts = TrackCatalog.Sample(t, TrackCatalog.Spacing);

                // STAGE FIRST. These two are no longer mutually exclusive: the
                // Bogue Banks bridges are drag events on baked map data, and
                // testing one as a synthetic strip would demand a corner radius
                // over 1000 m from a route whose shutdown area turns off the
                // bridge onto a causeway.
                if (t.stage)
                {
                    // A stage is a real road: it shares the strip's finish-line
                    // contract and the circuit's corner floor, and is exempt
                    // from the 3.3 km economy band — a 7 km mountain run
                    // paying and burning like 7 km is the honest answer.
                    //
                    // The floor is a STUB test, not a length test: a missing
                    // bake becomes a 2-point token road, and the Bogue Banks
                    // bridges are legitimately 400-odd waypoints long.
                    Check(pts.Count > 100, t.id + " bakes to a real stage", pts.Count);
                    Check(!string.IsNullOrEmpty(t.dragLabel), t.id + " is named for the HUD");
                    // Map data is ODbL: the bake writes its attribution and
                    // the HUD shows it for its first seconds, so an empty
                    // string here is a licence gap, not a cosmetic one.
                    Check(!string.IsNullOrEmpty(t.stageAttribution),
                          t.id + " carries its map attribution");
                    // The bake was cut for a width. The lane ladder and the
                    // barrier line are both derived from the CATALOG's number,
                    // so a row that disagrees with its bake is a road half the
                    // width of the map it was cut from. Older bakes do not say.
                    // NOT WIDER than it, since 2026-09-27: the owner asked for
                    // real lane widths, and the Parkway loops were cut for a
                    // 9.5-10 m corridor that now carries 6.4 m of road. A road
                    // inside its cut is graded land either side (the roadside
                    // audits judge that edge); a road WIDER than its cut would
                    // hang its shoulders off the graded corridor.
                    Check(t.stageRoadWidthM <= 0f || t.roadWidth <= t.stageRoadWidthM + 0.01f,
                          t.id + " catalog width fits its bake",
                          t.roadWidth + " vs bake " + t.stageRoadWidthM);
                    // The Charlotte bakes register into the city's frame (that
                    // is how the street front finds uptown); a bake that says
                    // it is in the city must put its origin inside the city.
                    // No stage is in Charlotte any more: the three city
                    // venues race on the streamed city itself.
                    Check(!t.stageInCity, t.id + " is not in Charlotte");
                    if (t.stageInCity)
                        Check(t.stageCityOrigin.magnitude < 20000f,
                              t.id + " origin is inside the city", t.stageCityOrigin);
                    if (t.loop)
                    {
                        // A LOOP stage: waypoint 0 is the line, there is no
                        // finish, and the ring must actually close — the
                        // builder wraps the last segment as road, so a gap
                        // there is a chord drawn across the map.
                        float seam = Vector3.Distance(pts[pts.Count - 1], pts[0]);
                        Check(seam <= TrackCatalog.Spacing * 1.5f,
                              t.id + " closes into a ring", seam.ToString("0.00") + " m");
                        Check(t.FinishIndex == -1, t.id + " has no finish line", t.FinishIndex);
                        Check(t.stageStartLineM == 0f, t.id + " starts at waypoint 0", t.stageStartLineM);
                        Check(t.laps >= 1, t.id + " races at least one lap", t.laps);
                        Check(!t.dragEvent, t.id + " is a lap, not a drag event");
                    }
                    else
                    {
                        Check(t.FinishIndex > 20 && t.FinishIndex < pts.Count - 20,
                              t.id + " has a finish with shutdown beyond it",
                              t.FinishIndex + " of " + pts.Count);
                        Check(t.stageStartLineM > 20f,
                              t.id + " has a lead-in for the grid", t.stageStartLineM);
                    }
                    // A REAL ROAD IS ALLOWED TO BE TIGHTER THAN A DESIGNED ONE.
                    //
                    // The circuits' floor is 18 m because their shapes are
                    // generated and a corner tighter than that is a generator
                    // fault. A stage's shape is a survey: NC 128 climbs Mount
                    // Mitchell on switchbacks, one of them turning through 193
                    // degrees, and 15.7 m is what that measures. Flattening it
                    // would be flattening the reason the road is in the game.
                    //
                    // 12 m is still a floor and it is the CAR's: at 22 degrees
                    // of lock on a 2.5 m wheelbase the front axle describes
                    // about 6.7 m, so a 12 m centreline with a 9 m road around
                    // it is a hairpin you take slowly, not one you cannot take.
                    float stageMinR = MinCornerRadius(pts);
                    // A venue may carry its own floor (Chimney Rock's switchbacks
                    // are 6 m), but never under the road's own fold: half its
                    // width plus 1.5 m, where the inner kerb would close.
                    float floorR = t.minCornerR > 0f ? t.minCornerR : 12f;
                    Check(floorR >= t.roadWidth * 0.5f + 1.5f - 1e-3f,
                          t.id + " corner floor is not under the road's own fold", floorR);
                    Check(stageMinR >= floorR - 0.05f, t.id + " tightest corner is drivable",
                          stageMinR.ToString("0.0") + " m (floor " + floorR.ToString("0.0") + ")");
                    // Asked of the builder rather than restated: the stage
                    // barrier line follows the road's width now, and a literal
                    // here would go on testing the parkway's number against
                    // every other stage — which is the bug this pass fixed.
                    float stageNeed = t.roadWidth + 2f * PSXRacingBuilder.WallOffsetFor(t);
                    float stageGap = MinSelfClearance(pts);
                    Check(stageGap >= stageNeed, t.id + " never runs into its own barriers",
                          stageGap.ToString("0.0") + " m vs " + stageNeed.ToString("0.0"));
                    // A drag event has to be RACEABLE from a standing start on
                    // the line: the traps sit past the grid, not behind it.
                    if (t.dragEvent)
                        Check(t.FinishIndex * TrackCatalog.Spacing > t.stageStartLineM + 100f,
                              t.id + " traps sit well past the start line",
                              (t.FinishIndex * TrackCatalog.Spacing).ToString("0") + " m vs line at "
                                  + t.stageStartLineM.ToString("0") + " m");
                }
                else if (t.drag)
                {
                    // A strip is judged on different things entirely: it has no
                    // corners to be too tight and no second stretch to run into.
                    // What it must have is a finish line INSIDE the waypoint
                    // list with shutdown beyond it — a traps index at or past
                    // the end is a race that can never be won.
                    Check(t.FinishIndex > 0 && t.FinishIndex < pts.Count - 20,
                          t.id + " has traps with shutdown beyond them",
                          t.FinishIndex + " of " + pts.Count);
                    Check(Mathf.Abs(t.FinishIndex * TrackCatalog.Spacing - t.dragMeters)
                              < TrackCatalog.Spacing,
                          t.id + " traps land within a waypoint of the real distance",
                          (t.FinishIndex * TrackCatalog.Spacing).ToString("0.0") + " vs " + t.dragMeters);
                    Check(!string.IsNullOrEmpty(t.dragLabel), t.id + " is named for the HUD");
                    // Straight means straight: any curvature at all would have
                    // the AI lifting for a corner that is not there.
                    Check(MinCornerRadius(pts) > 1000f, t.id + " is actually straight",
                          MinCornerRadius(pts).ToString("0"));
                }
                else
                {
                    Check(pts.Count > 120, t.id + " resamples to a real circuit", pts.Count);
                    // Every race should cover roughly the same ground, which is
                    // what keeps one fuel and wear economy honest across four
                    // circuits. A strip is exempt — that is the point of it.
                    float km = t.RaceMeters / 1000f;
                    Check(km > 2.5f && km < 4.5f, t.id + " race is 2.5-4.5 km", km.ToString("0.00"));

                    float minR = MinCornerRadius(pts);
                    Check(minR >= 18f, t.id + " tightest corner is drivable",
                          minR.ToString("0.0") + " m");

                    float need = t.roadWidth + 2f * 10f;
                    float gap = MinSelfClearance(pts);
                    Check(gap >= need, t.id + " never runs into its own barriers",
                          gap.ToString("0.0") + " m vs " + need.ToString("0.0"));
                }

                CheckElevation(t, pts);

                // The tank has to be able to DO the race. A single flat
                // per-metre burn once put every tank in the game at 6.2 km,
                // which quietly made the 7 km parkway stage unfinishable by
                // anything in the catalog — and a race nobody can finish shows
                // up only as a button that will not light.
                float worstPct = WorstRaceTankPct(t);
                Check(worstPct < 85f, t.id + " fits inside a full tank for every car",
                      worstPct.ToString("0") + "% of the thirstiest tank in the game");

                var thumb = TrackCatalog.Thumbnail(t, 96);
                Check(thumb != null && OpaquePixels(thumb) > 200, t.id + " draws a map",
                      thumb != null ? OpaquePixels(thumb) : 0);
            }

            // THE SAVE THAT REMEMBERED A TWIN. Version-10 saves were written
            // against thirteen authored venues with the twins from index 13;
            // appending the Charlotte venues moved the twins, so a v10 index
            // has to be re-read through RemapV10Index, which lands it on the
            // V21 layout (v22 then reads it across by id). Pinned on the twins'
            // ids rather than on numbers: the old first twin was Sunset City's
            // (retired at v22), the old last (index 19) was Beech Gap's, and
            // everything authored stays exactly where it was.
            {
                int cityRev = TrackCatalog.V21IndexOf("CityCircuitRev");
                int beechRev = TrackCatalog.IndexOf("BeechGapRev");
                Check(TrackCatalog.V10AuthoredCount == 13, "the v10 layout is thirteen authored venues");
                Check(TrackCatalog.RemapV10Index(0) == 0, "a v10 authored index stays put (0)");
                Check(TrackCatalog.RemapV10Index(12) == 12, "a v10 authored index stays put (12)");
                Check(TrackCatalog.RemapV10Index(13) == cityRev &&
                      TrackCatalog.RemapV21Index(cityRev) == TrackCatalog.RetiredIndex,
                      "the old first twin is still Sunset City II - and that is retired now",
                      TrackCatalog.V21IdAt(TrackCatalog.RemapV10Index(13)));
                Check(TrackCatalog.RemapV21Index(TrackCatalog.RemapV10Index(19)) == beechRev,
                      "the old last twin is still Beech Gap II",
                      TrackCatalog.V21IdAt(TrackCatalog.RemapV10Index(19)));
                Check(TrackCatalog.RemapV10Index(-3) == 0 && TrackCatalog.RemapV10Index(999) == TrackCatalog.V21Count - 1,
                      "and a nonsense index clamps like At() does");
                // A whole seeded career, not a bare LifeState: Migrate walks
                // the cars and the mail on the way through, and a state with
                // null lists would die in a step this test is not about.
                var v10 = LifeRules.SeedNewGame("TEST", 25, LifeRules.DefaultJobIndex);
                v10.saveVersion = 10;
                v10.trackIndex = 18;   // the v10 list's sixth twin: MOUNT MITCHELL II
                v10.bookings = new System.Collections.Generic.List<RaceBooking> {
                    new RaceBooking { day = 3, trackIndex = 19 }, new RaceBooking { day = 4, trackIndex = 7 } };
                LifeSimManager.Migrate(v10);
                Check(v10.saveVersion >= 11 && v10.trackIndex == TrackCatalog.IndexOf("MtMitchellRev"),
                      "migrating a v10 save keeps its remembered twin (MOUNT MITCHELL II)", TrackCatalog.At(v10.trackIndex).id);
                Check(v10.bookings.Count == 2 && v10.bookings[0].trackIndex == beechRev &&
                      v10.bookings[1].trackIndex == TrackCatalog.IndexOf("BlueRidge"),
                      "and re-points its bookings the same way", v10.bookings.Count > 0 ? v10.bookings[0].trackIndex : -1);
            }

            // EVERY VENUE RESOLVES TO ITS OWN SCENE, BY PATH. Since the editions
            // (2026-09-28) a scene is found by path in the build that is running
            // — a player of one edition carries fewer scenes, so a position is
            // no longer a property of a scene. So: the build index SceneIndex
            // answers must be the entry whose PATH is the venue's scene (its
            // twin's for a reverse, its loop's for a sprint). Walking Count
            // rather than SceneCount is what caught the reverses being appended
            // in the wrong place.
            var scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                var t = TrackCatalog.At(i);
                // a Charlotte track (and its twin) races in its host's scene (CityTracks, TrackDef.hostScene)
                string wantId = !string.IsNullOrEmpty(t.hostScene) ? t.hostScene
                              : t.Reversed ? t.reverseOf : t.IsSprintVariant ? t.sprintOf
                              : t.IsDeckRun ? TrackCatalog.DeckScene : t.id;   // (10-05: the decks stand in TryonSprint's scene)
                int got = TrackCatalog.SceneIndex(i);
                Check(got > 0 && got < scenes.Length &&
                      scenes[got].path == TrackCatalog.ScenePathOf(wantId),
                      "scene index " + i + " (" + t.id + ") is the scene " + wantId + ".unity",
                      got > 0 && got < scenes.Length ? scenes[got].path : got.ToString());
            }
            // Build settings hold every scene the game has — ALL, whatever
            // edition a tool is working for: the play checks, the audits and
            // this test all read them, and they are a superset of both.
            Check(scenes.Length == TrackCatalog.SceneCount + 6,
                  "build settings hold home + every built circuit + garage + pizzeria + town + "
                  + "seller lot + neighbourhood", scenes.Length);
            Check(scenes.Length > 0 && scenes[0].path == LifeHomeSceneBuilder.ScenePath,
                  "build index 0 is LifeHome, the boot scene", scenes.Length > 0 ? scenes[0].path : "none");
            for (int i = 0; i < TrackCatalog.SceneCount && i + 1 < scenes.Length; i++)
                Check(scenes[i + 1].path.EndsWith("/" + TrackCatalog.Scened[i].id + ".unity"),
                      "build index " + (i + 1) + " is " + TrackCatalog.Scened[i].id, scenes[i + 1].path);
            // The walk-in scenes are found BY PATH as well now, and a wrong
            // index is a black screen with no error: check each resolves to
            // its own file.
            Check(TrackCatalog.GarageSceneIndex > 0 &&
                  TrackCatalog.GarageSceneIndex == TrackCatalog.BuildIndexOfScene("Garage"),
                  "the garage is found by its path",
                  TrackCatalog.GarageSceneIndex);
            Check(TrackCatalog.GarageSceneIndex < scenes.Length &&
                  scenes[TrackCatalog.GarageSceneIndex].path.EndsWith("/Garage.unity"),
                  "build index " + TrackCatalog.GarageSceneIndex + " is the garage",
                  TrackCatalog.GarageSceneIndex < scenes.Length
                      ? scenes[TrackCatalog.GarageSceneIndex].path : "missing");

            // The pizza shop, on the end. Same formula, same failure mode: it
            // is addressed by position, and DoWork sends the player there by
            // that number alone — a wrong one drops them onto a race track
            // holding nothing, with no way to tell what went wrong.
            Check(TrackCatalog.PizzeriaSceneIndex > 0,
                  "the pizzeria is found by its path", TrackCatalog.PizzeriaSceneIndex);
            Check(TrackCatalog.PizzeriaSceneIndex < scenes.Length &&
                  scenes[TrackCatalog.PizzeriaSceneIndex].path.EndsWith("/Pizzeria.unity"),
                  "build index " + TrackCatalog.PizzeriaSceneIndex + " is the pizzeria",
                  TrackCatalog.PizzeriaSceneIndex < scenes.Length
                      ? scenes[TrackCatalog.PizzeriaSceneIndex].path : "missing");

            // The town and the seller's street, on the end after it. Same
            // formula, same failure mode — and the town's is the worse of the
            // two, because it is what the walk-in garage's GET IN AND DRIVE
            // loads and a wrong index there is a black screen with no error.
            Check(TrackCatalog.TownSceneIndex > 0,
                  "the town is found by its path", TrackCatalog.TownSceneIndex);
            Check(TrackCatalog.TownSceneIndex < scenes.Length &&
                  scenes[TrackCatalog.TownSceneIndex].path.EndsWith("/Town.unity"),
                  "build index " + TrackCatalog.TownSceneIndex + " is the town",
                  TrackCatalog.TownSceneIndex < scenes.Length
                      ? scenes[TrackCatalog.TownSceneIndex].path : "missing");
            Check(TrackCatalog.SellerLotSceneIndex > 0,
                  "the seller's street is found by its path", TrackCatalog.SellerLotSceneIndex);
            Check(TrackCatalog.SellerLotSceneIndex < scenes.Length &&
                  scenes[TrackCatalog.SellerLotSceneIndex].path.EndsWith("/SellerLot.unity"),
                  "build index " + TrackCatalog.SellerLotSceneIndex + " is the seller's street",
                  TrackCatalog.SellerLotSceneIndex < scenes.Length
                      ? scenes[TrackCatalog.SellerLotSceneIndex].path : "missing");
            Check(TrackCatalog.NeighborhoodSceneIndex > 0,
                  "your street is found by its path",
                  TrackCatalog.NeighborhoodSceneIndex);
            Check(TrackCatalog.NeighborhoodSceneIndex < scenes.Length &&
                  scenes[TrackCatalog.NeighborhoodSceneIndex].path.EndsWith("/Neighborhood.unity"),
                  "build index " + TrackCatalog.NeighborhoodSceneIndex + " is your street",
                  TrackCatalog.NeighborhoodSceneIndex < scenes.Length
                      ? scenes[TrackCatalog.NeighborhoodSceneIndex].path : "missing");

            // THE PLAYER'S list, not the editor's.
            //
            // Everything above reads EditorBuildSettings, and every assertion
            // passed while the shipped WebGL player was missing the pizza shop
            // entirely — PSXBuildWebGL kept a SECOND hand-written scene list and
            // it had never been told about the new scene. LoadScene(13) on a
            // 13-scene build does nothing at all: no exception, no log the
            // player can see, just a button that appears dead. This is the
            // assertion that would have caught it.
            var shipped = PSXRacingBuilder.SceneOrder();
            Check(shipped.Length == scenes.Length,
                  "the WebGL scene list is the same LENGTH as the build settings",
                  shipped.Length + " vs " + scenes.Length);
            bool sameOrder = shipped.Length == scenes.Length;
            for (int i = 0; sameOrder && i < shipped.Length; i++)
                if (shipped[i] != scenes[i].path) sameOrder = false;
            Check(sameOrder, "...and the same scenes in the same ORDER");

            TestDeliveryJob();
            TestDeliverySlotCost();
            TestPizzaCargo();
            TestParkedCarHolds();
            TestStaticGrip();
            TestVertexSnapOff();
            TestRoadsideRules();
            TestKerbBuild();
            TestWalkInScenesRender();
            TestTownScene();
            TestNeighborhoodScene();
            TestReverseGrid();
            TestSeasons();
            TestTreesAreXsWithTrunks();
            TestTreesStopCars();
            TestForestIsThickAndHasBrush();
            TestPaintAndFilmGrade();
            Guard(nameof(TestCarDotsShade), TestCarDotsShade);   // cardots: LifeSimSelfTest.CarDots.cs
            Guard(nameof(TestLab), () => { bool home = HomeMenu.On; HomeMenu.On = true; try { TestLab(); } finally { HomeMenu.On = home; } });   // the game's own default: this run switches the house menu off, and LAB names every changed row. LifeSimSelfTest.Lab.cs
            Guard(nameof(TestCarParts), TestCarParts);   // carparts: LifeSimSelfTest.CarParts.cs
            Guard(nameof(TestCarPartsConverter), TestCarPartsConverter);   // carparts stage 2
            Guard(nameof(TestCarPartsRules), TestCarPartsRules);   // carparts stage 3
            Guard(nameof(TestCarPartsEngine), TestCarPartsEngine);   // carparts stage 4
            Guard(nameof(TestInspectPicture), TestInspectPicture);   // pc149: LifeSimSelfTest.InspectPicture.cs
            TestLampControlMaps();
            TestOneToneCurve();
            TestReversedStageDistance();
            TestDeliverySprint();
            TestNoDeletedMeshes();
            TestPizzaCounter();
            TestPaintShop();
            TestPaintMix();   // paint-1224: LifeSimSelfTest.PaintMix.cs
            TestPaintPreview();
            TestTailLampImage();
            TestYardWrecks();
            TestDisclosedProblems();
        }

        /// <summary>
        /// A wrecked shell is a car with several parts on it, and you have to
        /// look before the yard tells you what they are.
        ///
        /// It used to hand over ONE part on sight, which is what "looking at
        /// the car only gave me one part to pull, it didn't require an
        /// inspection — this defeats the fun of searching junkyards" was. Four
        /// properties make the replacement a yard rather than a vending
        /// machine, and every one of them is silent when it breaks:
        ///
        ///   * MORE THAN ONE THING on a car.
        ///   * NOTHING NAMED before the walk-round.
        ///   * SOME OF IT ALREADY GONE, so shells differ.
        ///   * THE SAME SHELL TWICE. A wreck whose contents re-rolled between
        ///     two looks would read as the yard lying, and nothing on screen
        ///     would say so.
        /// </summary>
        static void TestYardWrecks()
        {
            Line("walking the wrecks:");
            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar;
            if (car == null) { Check(false, "a career with a car to fit parts to"); return; }
            var spec = CarCatalog.Get(car.specId);

            Check(Junkyard.WreckSlots >= 3,
                  "a shell carries several part slots, not one", Junkyard.WreckSlots);

            var first = Junkyard.WreckContents(s, 0);
            Check(first.Count == Junkyard.WreckSlots,
                  "and the compound reports all of them", first.Count);

            // Nothing is knowable before the look. The gate is the whole
            // difference between searching a yard and shopping in one.
            Check(!Junkyard.WreckLookedOver(s, 0),
                  "a shell nobody has been over is not looked over yet");
            Junkyard.LookOverWreck(s, 0);
            Check(Junkyard.WreckLookedOver(s, 0), "and looking it over says so");

            // Held still. Same week, same wreck, same contents.
            var again = Junkyard.WreckContents(s, 0);
            bool stable = again.Count == first.Count;
            for (int i = 0; stable && i < first.Count; i++)
                stable = again[i].part.label == first[i].part.label &&
                         again[i].part.grade == first[i].part.grade &&
                         again[i].stripped == first[i].stripped;
            Check(stable, "and reading it twice describes the same car");

            // Shells differ, and some slots are already empty. Counted across
            // the whole compound rather than one car, because one shell being
            // whole is luck and eight being whole is a broken roll.
            int stripped = 0, present = 0;
            var labels = new HashSet<string>();
            for (int w = 0; w < 8; w++)
                foreach (var row in Junkyard.WreckContents(s, w))
                {
                    if (row.stripped) stripped++; else present++;
                    labels.Add(row.part.label);
                }
            Check(stripped > 0, "somebody got to some of it first", stripped + " gone");
            Check(present > 0, "and there is still something worth pulling", present + " left");
            Check(labels.Count > 3, "the compound is not eight copies of one part",
                  labels.Count + " different parts");

            // Pulling one takes THAT slot and leaves the rest of the car alone.
            s.money = 500000;
            s.mechSkill = 100f;
            int slot = -1;
            for (int i = 0; i < first.Count; i++)
                if (Junkyard.GetPull(s, car, spec, 0, i).can) { slot = i; break; }
            if (slot < 0) { Check(false, "at least one slot is pullable with money and skill"); return; }

            int leftBefore = Junkyard.WreckPartsLeft(s, 0);
            string err = Junkyard.PullFromWreck(s, car, spec, 0, slot);
            Check(err == null, "a pull goes through", err);
            Check(Junkyard.SlotPulled(s, 0, slot), "and that slot is spent");
            Check(Junkyard.WreckPartsLeft(s, 0) == leftBefore - 1,
                  "exactly one part comes off the car",
                  leftBefore + " -> " + Junkyard.WreckPartsLeft(s, 0));
            Check(Junkyard.GetPull(s, car, spec, 0, slot).pulled,
                  "and pulling it again is refused");
            Check(s.pendingParts.Exists(p => p.carId == car.id),
                  "the part is queued onto the car, not applied on the spot");

            // The yard's whole reason to exist: cheaper than the counter.
            var pulled = Junkyard.GetPull(s, car, spec, 1, 0);
            if (pulled.quote.available)
                Check(pulled.price < pulled.quote.price + Junkyard.ToolRentalFee,
                      "pulling it yourself undercuts the racked price",
                      MenuKit.Money(pulled.price) + " vs " + MenuKit.Money(pulled.quote.price));
        }

        /// <summary>
        /// A car advertised with a fault cannot also be advertised as mint.
        ///
        /// The paper printed "10,694 mi · cond 100 · Worn brakes" and "100 mi ·
        /// cond 99 · Engine knock", because condition was rolled off the
        /// odometer and the problem was rolled beside it with no conversation
        /// between them. The problem string is a REAL fault — SeedHidden puts
        /// it on the car the moment it is bought — so the number was the only
        /// part of the advert that was lying.
        /// </summary>
        static void TestDisclosedProblems()
        {
            Line("the paper does not advertise a mint car with a knock:");
            Check(CarMarket.CondWithProblem(100, false) == 100,
                  "a clean car keeps its condition");
            Check(CarMarket.CondWithProblem(100, true) <= CarMarket.ProblemCondCeiling,
                  "a nearly-new car with a disclosed fault is capped",
                  CarMarket.CondWithProblem(100, true));
            Check(CarMarket.CondWithProblem(50, true) < 50,
                  "and a rough one still takes the hit",
                  CarMarket.CondWithProblem(50, true));
            Check(CarMarket.CondWithProblem(14, true) >= 1,
                  "without going through the floor",
                  CarMarket.CondWithProblem(14, true));

            // And through the roll itself, which is what the player reads.
            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            int worst = 100, checked_ = 0;
            for (int day = 1; day <= 90 && checked_ < 40; day++)
            {
                s.day = day;
                s.newspaper.Clear();
                CarMarket.RefreshListings(s);
                foreach (var l in s.newspaper)
                {
                    if (string.IsNullOrEmpty(l.problem)) continue;
                    checked_++;
                    if (l.cond < worst) worst = l.cond;
                    if (l.cond > CarMarket.ProblemCondCeiling)
                    {
                        Check(false, "a listing with " + l.problem + " advertises cond " + l.cond);
                        return;
                    }
                }
            }
            Check(checked_ > 0, "the classifieds do disclose problems", checked_ + " seen");
            Check(true, "and none of them advertises above the ceiling",
                  "worst seen " + worst + ", ceiling " + CarMarket.ProblemCondCeiling);
        }

        /// <summary>
        /// There is a pizza on the counter, and it is within walking distance
        /// of where the shift starts.
        ///
        /// Reported as "I selected go to work, drove to work, but was unable
        /// to find a pizza inside to deliver", and every part of that failure
        /// is silent. PizzeriaSceneBuilder finds the order by walking the pack
        /// for meshes called Pizza_box; if the pack renames one the search
        /// returns nothing, the builder logs a warning nobody reads, and the
        /// COUNTER HOOK falls back onto the shop root — a 603-renderer city
        /// block whose transform origin is out in the street. The scene still
        /// loads, still renders, and has no order in it.
        ///
        /// So: the boxes exist, the hooks exist, and the counter is a WALK
        /// from the spawn rather than a hike. 12 m is the far corner of the
        /// modelled front-of-house; anything past that is the hook having
        /// landed somewhere nobody stands.
        /// </summary>
        static void TestPizzaCounter()
        {
            Line("the order on the counter:");
            string path = PizzeriaSceneBuilder.ScenePath;
            if (!System.IO.File.Exists(path))
            {
                Check(false, "the pizzeria scene exists (run the scene build)");
                return;
            }
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                path, UnityEditor.SceneManagement.OpenSceneMode.Additive);

            PSXRacing.OnFoot.PizzaShift shift = null;
            PSXRacing.OnFoot.FirstPersonWalk walker = null;
            foreach (var go in scene.GetRootGameObjects())
            {
                shift = shift ?? go.GetComponentInChildren<PSXRacing.OnFoot.PizzaShift>(true);
                walker = walker ?? go.GetComponentInChildren<PSXRacing.OnFoot.FirstPersonWalk>(true);
            }

            Check(shift != null, "the shop has a PizzaShift on it");
            if (shift == null)
            {
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
                return;
            }
            Check(shift.counterStack != null && shift.counterStack.Length > 0,
                  "and a stack of the pack's own boxes on the counter",
                  shift.counterStack != null ? shift.counterStack.Length : 0);
            Check(shift.counterStack == null ||
                  shift.counterStack.Length >= PSXRacing.LifeSim.LifeRules.MaxOrderBoxes,
                  "at least as tall as the biggest order the shop hands out — a three-box "
                  + "run off a two-box counter is a box the player is paid for and never sees",
                  (shift.counterStack != null ? shift.counterStack.Length : 0) + " of " +
                  PSXRacing.LifeSim.LifeRules.MaxOrderBoxes);
            Check(shift.counterHook != null && shift.doorHook != null,
                  "the counter and the door both have hooks on them");
            int carried = 0;
            if (shift.carriedBoxes != null)
                foreach (var b in shift.carriedBoxes) if (b != null) carried++;
            Check(carried >= PSXRacing.LifeSim.LifeRules.MaxOrderBoxes,
                  "and the carried stack is built to full height", carried);

            if (walker != null && shift.counterHook != null)
            {
                float d = Vector3.Distance(walker.transform.position,
                                           shift.counterHook.FocusPoint);
                Check(d < 12f,
                      "the counter is a walk from where the shift starts — a hook that "
                      + "fell back onto the shop root lands out in the street",
                      d.ToString("0.0") + " m");
                Check(d > shift.counterHook.range,
                      "...but not so close that the order is in the player's hands on "
                      + "arrival: collecting it should be something you walk over and do",
                      d.ToString("0.0") + " m vs " + shift.counterHook.range + " m reach");
            }

            UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
        }

        /// <summary>
        /// Going to look at somebody else's car.
        ///
        /// Three things here are silent when they break, and all three would
        /// make the whole private-sale loop decorative rather than broken:
        /// a phantom that leaks into the garage, a purchase that re-rolls the
        /// faults the player spent an afternoon finding, and a walk-round that
        /// gives away the things only a drive is supposed to reveal.
        /// </summary>
        static void TestViewings()
        {
            Line("viewings:");
            if (!CarCatalog.Ready) { Check(false, "catalog loaded for the viewing sweep"); return; }

            var s = LifeRules.SeedNewGame("VIEWER", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(s);
            s.garageSlots = 4;
            s.money = 500000;
            int ownedBefore = s.cars.Count;

            // A tired, cheap car, so the fault roll has something to say.
            var spec = CarCatalog.All[0];
            var listing = new CarListing
            {
                specId = spec.id, displayName = spec.name, price = 6000,
                cond = 45, odoMiles = 140000f, expiresDay = s.day + 4, problem = "",
            };
            s.newspaper.Add(listing);

            var v = Viewings.Open(s, listing, "paper");
            Check(v != null && v.car != null, "turning up gives you a car to look at");
            Check(s.cars.Count == ownedBefore,
                  "and it is NOT in your garage — a phantom that leaks into LifeState.cars "
                  + "is a car you own the moment you walk up to it", s.cars.Count);
            Check(v.car.id.StartsWith("view#"),
                  "and its id says so, so nothing downstream can mistake it for yours",
                  v.car.id);
            Check(Viewings.Open(s, listing, "paper") == v,
                  "coming back finds the SAME visit — a second roll would give the car "
                  + "different problems every time you looked at it");

            int total = v.car.faults.Count;
            Check(total > 0, "a 140k-mile car at 45% has something wrong with it", total);
            int hiddenAtStart = 0;
            foreach (var f in v.car.faults) if (f.hidden) hiddenAtStart++;
            Check(hiddenAtStart == total,
                  "and every one of them is hidden until somebody looks", hiddenAtStart);

            // The walk-round finds stationary faults and NEVER a drive-only one.
            // That split is the entire reason a test drive is worth asking for.
            Viewings.LookOver(s, v);
            int driveOnlyGivenAway = 0;
            foreach (var f in v.car.faults)
                if (!f.hidden && FaultCatalog.IsTestDriveOnly(f.id)) driveOnlyGivenAway++;
            Check(driveOnlyGivenAway == 0,
                  "the walk-round never gives away a fault only a DRIVE can find",
                  driveOnlyGivenAway);
            Check(v.lookedOver && Viewings.LookOver(s, v) == 0,
                  "and it is once per visit");

            // The price only ever answers to what is OUT IN THE OPEN. A problem
            // nobody has found is a problem you are paying full price for, and
            // that asymmetry is what the whole visit is about.
            v.offerPrice = v.askPrice;
            foreach (var f in v.car.faults) { f.hidden = true; f.diagnosed = false; }
            Check(Viewings.Reprice(v) == v.askPrice,
                  "an undiscovered fault costs the seller nothing", Viewings.Reprice(v));
            v.car.faults[0].hidden = false;
            Check(Viewings.Reprice(v) < v.askPrice,
                  "and a discovered one does", Viewings.Reprice(v));

            // Buying MOVES the car. Everything found and everything missed comes
            // home with it — CarMarket.Buy used to build a fresh one and re-roll
            // the lot at the till.
            var kept = new List<string>();
            foreach (var f in v.car.faults) kept.Add(f.id);
            string phantomId = v.car.id;
            var opts = Viewings.FinanceFor(s, v);
            string err = CarMarket.Buy(s, listing, opts[0]);
            Check(err == null, "you can buy the car you went to see", err);
            Check(s.cars.Count == ownedBefore + 1, "and it lands in the garage once",
                  s.cars.Count);
            var bought = s.cars[s.cars.Count - 1];
            Check(bought.id != phantomId && !bought.id.StartsWith("view#"),
                  "with a real instance id, because every loan and repair keys off it",
                  bought.id);
            Check(bought.faults.Count == kept.Count,
                  "and the SAME problems it had on the driveway — not a fresh roll",
                  bought.faults.Count + " vs " + kept.Count);
            bool same = bought.faults.Count == kept.Count;
            for (int i = 0; same && i < kept.Count; i++)
                if (bought.faults[i].id != kept[i]) same = false;
            Check(same, "...the same ones, in the same order");
            Check(bought.inspectDay < 0 && bought.proInspectDay < 0,
                  "and its inspection latches are cleared, or the garage would say "
                  + "today's inspection was already open on a car just bought");
            Check(Viewings.ByKey(s, v.key) == null && !s.newspaper.Contains(listing),
                  "the visit and the advert are both gone");

            // The dealership is a second market, not a second page onto the paper.
            CarMarket.RefreshLot(s);
            Check(s.dealerLot.Count == CarMarket.LotSlots,
                  "the lot stands full", s.dealerLot.Count);
            int disclosed = 0, race = 0;
            foreach (var l in s.dealerLot)
            {
                if (!string.IsNullOrEmpty(l.problem)) disclosed++;
                var sp = CarCatalog.Get(l.specId);
                if (sp != null && sp.IsRaceCar) race++;
            }
            Check(disclosed == 0, "and discloses nothing — a dealer's silence is the point",
                  disclosed);
            Check(race == 0, "and does not have a Group C car out front", race);
        }

        /// <summary>
        /// The town has to be DRIVABLE, and every way it can fail to be is
        /// silent.
        ///
        /// A missing CityMode is a session DriveSession reports as dead, so the
        /// stuck watchdog never acts and the respawn key does nothing. Tarmac
        /// left on layer 0 is tarmac the car drives on with off-road grip for
        /// the whole session. A venue with no trigger is a shop with no door.
        /// None of the three throws, logs, or looks wrong in a screenshot.
        /// </summary>
        /// <summary>
        /// YOUR STREET, as a scene.
        ///
        /// Its own map since the house came out of the town, and it needs the
        /// same eight-piece drivable stack the town does — every one of which
        /// fails silently. What is checked here that is NOT checked there is
        /// the pair of venues that MOVED: a neighbourhood without a Home venue
        /// is a house you cannot go into, and one without a Depart venue is a
        /// map with no way out of it but the pause menu.
        /// </summary>
        /// <summary>
        /// NOTHING IN ANY SCENE RENDERS A DELETED MESH.
        ///
        /// WorldKit.SaveMesh writes one mesh ASSET per name and deletes the
        /// existing one first — which is exactly right for rebuilding, and a
        /// landmine inside a loop. A builder that hands it the same name twice
        /// leaves one live mesh and a trail of MeshFilters pointing at assets
        /// that no longer exist. They do not throw, they do not warn, and they
        /// do not draw.
        ///
        /// It shipped: the neighbourhood's fourteen lawns, fourteen driveways
        /// and twenty-three centre-line dashes were built in three loops that
        /// each reused one name, so 48 of them rendered nothing and the street
        /// went out bare. A picture could not catch it either — a missing lawn
        /// looks like grass, because grass is what is underneath it.
        ///
        /// Cheap enough to run over every scene in the build: a null
        /// sharedMesh on a MeshFilter is one dereference.
        /// </summary>
        static void TestNoDeletedMeshes()
        {
            Line("meshes:");
            int worstCount = 0;
            string worstScene = null, worstName = null;
            int scenesChecked = 0;
            foreach (var path in PSXRacingBuilder.SceneOrder())
            {
                if (!System.IO.File.Exists(path)) continue;
                scenesChecked++;
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                    path, UnityEditor.SceneManagement.OpenSceneMode.Additive);
                int missing = 0;
                string firstName = null;
                foreach (var go in scene.GetRootGameObjects())
                    foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                        if (mf.sharedMesh == null)
                        {
                            missing++;
                            if (firstName == null) firstName = mf.gameObject.name;
                        }
                if (missing > worstCount)
                {
                    worstCount = missing;
                    worstScene = System.IO.Path.GetFileNameWithoutExtension(path);
                    worstName = firstName;
                }
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
            Check(scenesChecked > 0, "there are built scenes to check", scenesChecked);
            Check(worstCount == 0,
                  worstCount == 0
                      ? "no scene renders a mesh that was deleted out from under it"
                      : worstScene + " has " + worstCount + " MeshFilters with no mesh (first: " +
                        worstName + ") — a SaveMesh name collision",
                  worstCount);
        }

        /// <summary>
        /// A REVERSED STAGE IS THE SAME LENGTH AS THE STAGE.
        ///
        /// The reverse twin inherits its distance from the forward venue -- it
        /// is a shallow copy -- so TrackCatalog quotes the forward metres and
        /// the pre-race fuel gate spends them. A stage has no pumps, and
        /// LifeRules.RequiredFuelPct carries NO margin over that figure, so any
        /// distance the reversed race adds is distance the player was never
        /// given fuel for: the failure is running dry within sight of the
        /// finish, on a mountain, with no way to refuel.
        ///
        /// Cheap enough to run for every stage: no scene is opened, just the
        /// sampled centreline and a bare TrackPath, which is all the arithmetic
        /// under test actually reads.
        /// </summary>
        static void TestReversedStageDistance()
        {
            Line("reversed stages:");
            int checkedStages = 0;
            foreach (var t in TrackCatalog.All)
            {
                // A loop stage has no ends to flip — its twin, if it had one,
                // would rotate about waypoint 0 like a circuit's and race the
                // same lap. (None does today: both loop-capable venues are
                // one-way freeways and say noReverse.)
                if (!t.stage || !t.CanReverse || t.loop) continue;

                var pts = TrackCatalog.Sample(t, TrackCatalog.Spacing);
                if (pts == null || pts.Count < 8) continue;

                var go = new GameObject("RevProbe");
                var tp = go.AddComponent<PSXRacing.TrackPath>();
                tp.waypoints = pts.ToArray();
                tp.spacing = TrackCatalog.Spacing;
                tp.pointToPoint = true;
                tp.finishIndex = t.FinishIndex;

                int startLine = Mathf.RoundToInt(t.stageStartLineM / TrackCatalog.Spacing);
                float forwardM = (tp.finishIndex - startLine) * tp.spacing;

                // THROUGH THE REAL CALL SITE, not a copy of its recipe. The
                // order of the four steps in ApplyReversal is the load-bearing
                // part — the datum has to be read before the finish is
                // remapped — and a test that repeated those steps itself would
                // still pass if someone swapped two lines in the game.
                //
                // AND WITH THE ARGUMENT THE GAME ACTUALLY PASSES: the TWIN.
                // RaceHandoffApplier.Apply resolves TrackCatalog.At(TrackIndex)
                // and only calls this when venue.Reversed, so it always hands
                // over the reverse def — whose [NonSerialized] stage fields
                // ReverseTwin cannot copy. Handing the forward def instead
                // tested a warm object the game never uses, which is why the
                // cold-twin case below had no coverage at all.
                var applier = go.AddComponent<PSXRacing.RaceHandoffApplier>();
                int datum = applier.ApplyReversal(tp, TwinOf(t) ?? t);
                float reversedM = (tp.finishIndex - datum) * tp.spacing;

                Check(Mathf.Abs(reversedM - forwardM) <= tp.spacing * 2f,
                      t.name + " II races the same distance as " + t.name,
                      reversedM.ToString("0") + " m vs " + forwardM.ToString("0") + " m");
                // And the field must not start beyond its own finish, which
                // would end the race on the first frame.
                Check(datum < tp.finishIndex,
                      "and its grid is behind its finish line",
                      "start " + datum + ", finish " + tp.finishIndex);

                Object.DestroyImmediate(go);
                checkedStages++;
            }
            Check(checkedStages > 0, "there are reversible stages to check", checkedStages);
        }

        /// <summary>
        /// A DELIVERY IS A SPRINT THAT STARTS ROLLING, and both halves are
        /// arithmetic that never needs a scene.
        ///
        /// The finish: for every circuit and every fraction the counter can
        /// roll — and the two it cannot, 0 and 1 — the door has to land inside
        /// the lap and clear of the lap-crossing window at both ends, or a
        /// frame could be a lap and a finish at once. Checked on the list
        /// turned round as well, which is how a twin races: the count does
        /// not change, so a twin's sprint needs no remap — asserted rather
        /// than assumed.
        ///
        /// The gear: a car put down at 45 or 72 km/h in "first, idle", which
        /// is what ResetTo hands out, is 5,500 or 8,800 rpm on the first tick,
        /// the second over the limiter. GearForSpeed has to pick a gear whose
        /// RPM sits under the upshift point on the built-in RX-7 AND on
        /// catalog cars, whose ratios are solved from their own top speed.
        /// </summary>
        static void TestDeliverySprint()
        {
            Line("delivery sprint:");

            // Control-point CIRCUITS only. There are none since the fictional
            // circuits left (2026-10-25); the loop stands for the next one.
            int circuits = 0;
            foreach (var t in TrackCatalog.All)
            {
                if (t.drag || t.stage || t.city || t.Reversed) continue;
                var pts = TrackCatalog.Sample(t, TrackCatalog.Spacing);
                int n = pts.Count;
                foreach (float f in new[] { 0f, LifeRules.DeliveryDropMin, LifeRules.DeliveryDropMax, 1f })
                {
                    int idx = RaceManager.SprintFinishIndexFor(n, f);
                    Check(idx >= RaceManager.SprintFinishMinIndex &&
                          idx <= n - RaceManager.SprintFinishEndMargin,
                          t.id + " sprint at " + f.ToString("0.00") + " finishes inside the lap",
                          idx + " of " + n);
                }
                // The rolled band lands where it says: a 0.7 drop finishes at
                // 70% of the lap to within a station, so the par quoted off
                // DeliveryMeters is the distance actually driven.
                int mid = RaceManager.SprintFinishIndexFor(n, 0.7f);
                float midM = mid * TrackCatalog.Spacing, quotedM = LifeRules.DeliveryMeters(t, 0.7f);
                Check(Mathf.Abs(midM - quotedM) <= TrackCatalog.Spacing,
                      t.id + " sprint finish is where the par was measured to",
                      midM.ToString("0") + " m vs " + quotedM.ToString("0") + " m");

                // The twin. Through TrackPath.ReverseInPlace, the real call, so
                // a reversal that ever dropped or doubled a waypoint would show
                // up here as a finish that moved.
                var go = new GameObject("SprintProbe");
                var tp = go.AddComponent<PSXRacing.TrackPath>();
                tp.waypoints = pts.ToArray();
                tp.spacing = TrackCatalog.Spacing;
                tp.ReverseInPlace();
                Check(tp.Count == n, t.id + " II has the same station count", tp.Count + " vs " + n);
                int revIdx = RaceManager.SprintFinishIndexFor(tp.Count, LifeRules.DeliveryDropMax);
                Check(revIdx >= RaceManager.SprintFinishMinIndex &&
                      revIdx <= tp.Count - RaceManager.SprintFinishEndMargin,
                      t.id + " II sprint finishes inside its lap", revIdx + " of " + tp.Count);
                Object.DestroyImmediate(go);
                circuits++;
            }
            if (circuits == 0) Line("  (no control-point circuit in the catalog: nothing to sprint on)");
            // A loop too short to hold both margins is no sprint at all: laps.
            Check(RaceManager.SprintFinishIndexFor(12, 0.7f) == -1,
                  "a token road cannot host a sprint", RaceManager.SprintFinishIndexFor(12, 0.7f));

            // ---- the gear ------------------------------------------------
            CheckRollingGear(null, "built-in RX-7");
            // Two catalog cars with their own ratios: the first entry and the
            // last, which is how the tuning test picks its probes too.
            if (CarCatalog.All.Count > 1)
            {
                CheckRollingGear(CarCatalog.All[0], CarCatalog.All[0].name);
                CheckRollingGear(CarCatalog.All[CarCatalog.All.Count - 1],
                                 CarCatalog.All[CarCatalog.All.Count - 1].name);
            }

            // ---- the kickdown --------------------------------------------
            CheckKickdown(null, "built-in RX-7");
            foreach (var s in CarCatalog.All)
                if (s == CarCatalog.All[0] || s == CarCatalog.All[CarCatalog.All.Count - 1] ||
                    s.name.Contains("CIVIC SiR-II (EG) `95"))
                    CheckKickdown(s, s.name);
            CheckKickdownCatalog();
        }

        /// <summary>
        /// THE KICKDOWN for one car (CarController.KickdownGear), the owner's
        /// "stays in high gear and bogs while trying to accelerate again".
        /// Over every gear and every rev from the coast floor to the upshift
        /// point: a lift or a light pedal never moves the box, a deeper pedal
        /// never picks a taller gear than a lighter one, and a kickdown never
        /// lands where it would change straight back up - over the
        /// rolling-start ceiling, or with the gear above pulling as hard.
        /// </summary>
        static void CheckKickdown(CarSpec spec, string who)
        {
            var car = TuneBenchCar(spec ?? CarCatalog.All[0]);
            if (spec != null) car.ApplySpec(spec);
            else car.wheelRadius = 0.31f;     // as CheckRollingGear

            if (spec == null)
            {
                // Fifth at 3,500 rpm (124 km/h), just over the 3,400 coast
                // floor. Floored, the ceiling is 6,480: fourth would be 4,342
                // rpm x 1.000 (312 Nm), third 6,040 x 1.391 (311 Nm), so third.
                // Half pedal, the ceiling is 4,800: fourth.
                float at = 3500f / car.KinematicRPM(1f, 5);
                int full = car.KickdownGear(at, 1f, 5), half = car.KickdownGear(at, 0.5f, 5),
                    light = car.KickdownGear(at, 0.2f, 5);
                Check(full == 3, who + ": floored at 3,500 rpm in fifth, the box kicks down to third", full);
                Check(half == 4, who + ": half pedal there, fourth", half);
                Check(light == 5, who + ": a light pedal holds fifth", light);
            }

            float ceiling = car.upshiftRPM * CarController.RollingGearHeadroom;
            string bad = null;
            for (int g = 2; g <= car.gearRatios.Length && bad == null; g++)
                for (float rpm = car.downshiftRPM; rpm <= car.upshiftRPM && bad == null; rpm += 200f)
                {
                    float mps = rpm / car.KinematicRPM(1f, g);
                    int lift = car.KickdownGear(mps, 0f, g);
                    int light = car.KickdownGear(mps, CarController.KickdownPedalStart, g);
                    int half = car.KickdownGear(mps, 0.5f, g);
                    int full = car.KickdownGear(mps, 1f, g);
                    string at = "gear " + g + " at " + rpm.ToString("0") + " rpm: ";
                    if (lift != g || light != g)
                        bad = at + "a lift or a light pedal took gear " + Mathf.Min(lift, light);
                    else if (half > g || full > half)
                        bad = at + "half pedal " + half + ", full " + full;
                    else if (full < g && car.KinematicRPM(mps, full) > ceiling)
                        bad = at + "kicked to " + full + " at " + car.KinematicRPM(mps, full).ToString("0") +
                              " rpm, over the " + ceiling.ToString("0") + " ceiling";
                    else if (full < g && GearPull(car, mps, full + 1) >= GearPull(car, mps, full))
                        bad = at + "kicked to " + full + " and gear " + (full + 1) + " pulls as hard";
                }
            Check(bad == null, who + ": every kickdown deepens with the pedal, stays under the ceiling " +
                               "and pulls harder than the gear above", bad);
            TuneDrop(car);
        }

        /// <summary>
        /// The owner's case on every car in the catalog: top gear a tenth over
        /// its own coast floor - where a lift or a climb leaves it - and the
        /// pedal floored. The box has to come down.
        /// </summary>
        static void CheckKickdownCatalog()
        {
            var car = TuneBenchCar(CarCatalog.All[0]);
            int stuck = 0;
            string names = "";
            foreach (var s in CarCatalog.All)
            {
                car.ApplySpec(s);
                int top = car.gearRatios.Length;
                float mps = car.downshiftRPM * 1.1f / car.KinematicRPM(1f, top);
                if (car.KickdownGear(mps, 1f, top) < top) continue;
                stuck++;
                if (stuck <= 5) names += (names.Length > 0 ? ", " : "") + s.name;
            }
            Check(stuck == 0, "kickdown: every catalog car floored in top gear just over its coast floor " +
                              "comes down (" + CarCatalog.All.Count + " cars)",
                  stuck == 0 ? null : stuck + " stuck: " + names);
            TuneDrop(car);
        }

        static float GearPull(CarController car, float mps, int gear) =>
            car.GetTorqueAtRPM(Mathf.Max(car.idleRPM, car.KinematicRPM(mps, gear))) *
            Mathf.Abs(car.gearRatios[gear - 1]);

        /// <summary>
        /// The rolling-start gear picks for one car, built-in or catalog. Stood
        /// up headlessly the way the tuning bench does it; edit mode runs no
        /// Awake, so the bench invokes it.
        /// </summary>
        static void CheckRollingGear(CarSpec spec, string who)
        {
            var car = TuneBenchCar(spec ?? CarCatalog.All[0]);
            if (spec != null) car.ApplySpec(spec);
            // The built-in case is the controller's OWN numbers: the bench
            // writes a model's wheel radius over them, and the expected gears
            // below were worked out from the 0.31 m the class ships with.
            else car.wheelRadius = 0.31f;

            int g45 = car.GearForSpeed(45f / 3.6f);
            int g72 = car.GearForSpeed(72f / 3.6f);
            int g0 = car.GearForSpeed(0f);
            if (spec == null)
            {
                Check(g45 == 1, who + ": 45 km/h rolls off in first", g45);
                Check(g72 == 2, who + ": 72 km/h rolls off in second", g72);
            }
            Check(g0 == 1, who + ": a standing car is in first", g0);
            foreach (var kmh in new[] { 45f, 56f, 72f, 89f })
            {
                float mps = kmh / 3.6f;
                int g = car.GearForSpeed(mps);
                float rpm = car.KinematicRPM(mps, g);
                // Under the upshift point — or top gear, for a car so slow
                // that nothing holds the speed, where the rule has no better
                // answer and the box will sort it out.
                Check(g >= 1 && g <= car.gearRatios.Length &&
                      (rpm <= car.upshiftRPM || g == car.gearRatios.Length),
                      who + ": " + kmh + " km/h in gear " + g + " sits under the upshift point",
                      rpm.ToString("0") + " rpm vs " + car.upshiftRPM.ToString("0"));
                // And not lugging: the gear below would be over the headroom
                // ceiling, or this IS first. Otherwise the pick is a taller
                // gear than the speed needs.
                Check(g == 1 || car.KinematicRPM(mps, g - 1) >
                                car.upshiftRPM * CarController.RollingGearHeadroom,
                      who + ": and the gear below " + g + " would be over", g);
            }
            TuneDrop(car);
        }

        /// <summary>
        /// A REVERSE VENUE'S GRID FACES THE WAY THE RACE ACTUALLY GOES.
        ///
        /// This is the assertion that was missing when four cars shipped facing
        /// backwards. Nothing caught it because nothing could: a reverse venue
        /// has no scene of its own, so there is no artefact on disk to inspect
        /// and no build-time check that could ever have looked at one. The
        /// wrongness only exists for the few milliseconds between
        /// TrackPath.ReverseInPlace turning the list round and the first
        /// FixedUpdate, and the only way to see it is to do what the game does
        /// and then measure the result.
        ///
        /// Measured as a DOT PRODUCT against the path's own tangent rather than
        /// against a remembered heading: the question is not "did the cars
        /// move", it is "does each car agree with the road under it", which is
        /// exactly what AIDriver's wrong-way test asks a moment later. 0.9 is
        /// about 25 degrees — loose enough for a car sitting on the outside of
        /// a bend at the back of a staggered grid, tight enough that a 180 can
        /// never pass.
        /// </summary>
        /// <summary>The reverse twin of a forward venue, or null. The game
        /// always hands ApplyReversal the twin (RaceHandoffApplier.Apply guards
        /// on venue.Reversed), so a test that passes the forward def is testing
        /// a different object with different [NonSerialized] state.</summary>
        static TrackCatalog.TrackDef TwinOf(TrackCatalog.TrackDef fwd)
        {
            if (fwd == null) return null;
            foreach (var d in TrackCatalog.All)
                if (d.Reversed && d.reverseOf == fwd.id) return d;
            return null;
        }

        /// <summary>
        /// The calendar's hold on the world: the season arithmetic, the
        /// weather roll, and — on the built scenes — that every forest stage
        /// actually carries the five-way wardrobe the builder is meant to
        /// bake. "Moved the calendar forward to May and all the trees were
        /// still orange": the first two blocks say what May IS; the third
        /// says the scene has a May to show.
        /// </summary>
        static void TestSeasons()
        {
            Line("seasons:");
            Check(Seasons.OfMonth(1) == Season.Winter && Seasons.OfMonth(5) == Season.Spring &&
                  Seasons.OfMonth(7) == Season.Summer && Seasons.OfMonth(10) == Season.Fall,
                  "January is winter, May is spring, July is summer, October is fall");
            Check(Seasons.OfMonth(11) == Season.Fall && Seasons.OfMonth(12) == Season.Winter,
                  "colour holds through November and the ridges are bare from December");
            Check(Seasons.Of(0) == Season.Fall && Seasons.WeatherFor(0) == Weather.Clear,
                  "day 0 — no LifeSim, the editor pressing Play — is the fall every scene was baked as, and clear");
            Check(Seasons.DressIndex(Season.Winter, Weather.Snow) == Seasons.DressSnow &&
                  Seasons.DressIndex(Season.Summer, Weather.Rain) == (int)Season.Summer,
                  "snow picks the snow dress; rain keeps the season's own");

            // THE CLIMATE AND ITS LAYERS (2026-10-25) - LifeSimSelfTest.Weather.cs.
            TestClimate();
            Check(Seasons.FogMul(Weather.Fog) < Seasons.FogMul(Weather.Rain) && Seasons.FogMul(Weather.Clear) == 1f,
                  "fog closes the fog band in further than rain does");

            // The built scenes: a forest stage has a forest for every season.
            var scenes = EditorBuildSettings.scenes;
            foreach (string id in new[] { "BlueRidge", "MtMitchell", "BeechGap" })
            {
                int t = TrackCatalog.IndexOf(id);
                if (t < 0) { Check(false, id + " is in the catalog"); continue; }
                int sceneIdx = TrackCatalog.SceneIndex(t);
                if (sceneIdx >= scenes.Length || !System.IO.File.Exists(scenes[sceneIdx].path))
                {
                    Check(false, id + ": scene not built yet");
                    continue;
                }
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenes[sceneIdx].path);
                var dress = Object.FindFirstObjectByType<SeasonDress>();
                if (dress == null || dress.entries == null) { Check(false, id + ": scene has a season dress"); continue; }
                bool forest = false, ground = false, far = false, textured = true;
                foreach (var e in dress.entries)
                {
                    if (e == null || e.baseMat == null || e.variants == null || e.variants.Length != Seasons.DressCount)
                    { textured = false; continue; }
                    if (e.role == "forest")
                    {
                        forest = true;
                        var fall = e.variants[(int)Season.Fall].mainTexture;
                        for (int d = 0; d < Seasons.DressCount; d++)
                        {
                            var v = e.variants[d];
                            if (v == null || v.mainTexture == null) { textured = false; continue; }
                            if (d != (int)Season.Fall && v.mainTexture == fall) textured = false;
                        }
                    }
                    else if (e.role == "ground") ground = true;
                    else if (e.role == "far") far = true;
                }
                Check(forest && ground && far,
                      id + ": the forest, the near ground and the far slopes all have a wardrobe",
                      (forest ? "forest " : "") + (ground ? "ground " : "") + (far ? "far" : ""));
                Check(textured, id + ": every forest dress is its own atlas, none of them missing");
            }
        }

        static void TestReverseGrid()
        {
            Line("reverse grid:");

            // A plain circuit, not a stage: the point is the loop's
            // walk-backwards-from-waypoint-0 layout, and stage scenes are eight
            // megabytes to open for an answer this one already gives.
            // Since the fictional circuits went (2026-10-25) there is no plain
            // circuit, so the fixture is a LOOP STAGE (Blowing Rock): the same
            // walk-backwards-from-waypoint-0 layout, and a loop's baked
            // finishIndex is -1 like a circuit's.
            TrackCatalog.TrackDef fwd = null;
            foreach (var d in TrackCatalog.All)
                if (d.CanReverse && !d.stage && !d.drag && !d.dragEvent && !d.city) { fwd = d; break; }
            if (fwd == null)
                foreach (var d in TrackCatalog.All)
                    if (d.CanReverse && d.stage && d.loop && !d.city) { fwd = d; break; }
            if (fwd == null) { Check(false, "there is a reversible circuit to test"); return; }

            string scenePath = "Assets/PSXRacing/Scenes/" + fwd.id + ".unity";
            if (!System.IO.File.Exists(scenePath))
            {
                Check(false, "the " + fwd.id + " scene exists (run the scene build)");
                return;
            }

            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                scenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);

            PSXRacing.TrackPath tp = null;
            PSXRacing.RaceHandoffApplier applier = null;
            foreach (var go in scene.GetRootGameObjects())
            {
                if (tp == null) tp = go.GetComponentInChildren<PSXRacing.TrackPath>(true);
                if (applier == null)
                    applier = go.GetComponentInChildren<PSXRacing.RaceHandoffApplier>(true);
            }

            if (tp == null || applier == null)
            {
                Check(false, "the " + fwd.id + " scene carries a TrackPath and a handoff applier",
                      (tp == null ? "no path" : "path") + ", " +
                      (applier == null ? "no applier" : "applier"));
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
                return;
            }

            var field = new List<PSXRacing.CarController>(applier.aiCars);
            if (applier.playerCar != null) field.Add(applier.playerCar);
            Check(field.Count >= 2, "the baked grid has a field to turn round", field.Count);

            // BEFORE: the baked grid agrees with the FORWARD path. If this ever
            // fails the builder is broken and the reverse test below would be
            // measuring against a grid that was never right in the first place.
            int agreeFwd = 0;
            foreach (var c in field)
            {
                if (c == null) continue;
                int i = tp.NearestIndex(c.transform.position);
                if (Vector3.Dot(c.transform.forward, tp.GetTangent(i)) > 0.9f) agreeFwd++;
            }
            Check(agreeFwd == field.Count, "the baked grid faces the forward path",
                  agreeFwd + "/" + field.Count);

            // THE REAL CALL SITE, not a copy of its recipe — see ApplyReversal.
            // The def only matters to the finish remap, which no-ops here: this
            // fixture is a CIRCUIT and a circuit's baked finishIndex is -1. The
            // twin is passed anyway so the two reverse tests call this the same
            // way, and neither can drift back to the forward def by accident.
            applier.ApplyReversal(tp, TwinOf(fwd) ?? fwd);

            int agreeRev = 0, staggered = 0;
            float worst = 1f, worstLat = 0f;
            for (int row = 0; row < field.Count; row++)
            {
                var c = field[row];
                if (c == null) continue;
                int i = tp.NearestIndex(c.transform.position);
                float dot = Vector3.Dot(c.transform.forward, tp.GetTangent(i));
                if (dot > 0.9f) agreeRev++;
                worst = Mathf.Min(worst, dot);

                // THE LATERAL OFFSET, resolved against the path's own right
                // vector rather than measured as a plain distance.
                //
                // This began as Distance(car, centreline) <= halfWidth, which
                // is seven metres on a circuit whose offset is 2.6 -- loose
                // enough to pass a grid stacked on the centreline, and it mixed
                // in the longitudinal error to the nearest waypoint as well.
                // Projecting separates the two and asks the question meant.
                //
                // MAGNITUDE, NOT SIGN, deliberately. The stagger alternates
                // symmetrically, so flipping the right vector mirrors the whole
                // grid about the centreline and yields the SAME SET of
                // positions -- same rows, same spacing, same headings, every
                // car on the tarmac. Asserting the side would fail a change
                // that breaks nothing, which is how a test starts costing more
                // than it catches.
                Vector3 tan = tp.GetTangent(i); tan.y = 0f;
                tan = tan.sqrMagnitude > 1e-6f ? tan.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, tan);
                float lat = Mathf.Abs(
                    Vector3.Dot(c.transform.position - tp.GetPoint(i), right));
                worstLat = Mathf.Max(worstLat, Mathf.Abs(lat - 2.6f));
                if (Mathf.Abs(lat - 2.6f) <= 1.2f) staggered++;
            }

            Check(agreeRev == field.Count,
                  "and every car faces the REVERSED path after staging",
                  agreeRev + "/" + field.Count + ", worst dot " + worst.ToString("0.00"));
            Check(staggered == field.Count,
                  "and each row is staggered off the centreline",
                  staggered + "/" + field.Count + ", worst offset error " +
                  worstLat.ToString("0.00") + " m");

            // Never saved: this scene is build output and the reversal is a
            // runtime-only edit. Writing it back would bake a backwards circuit
            // into the forward venue.
            UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
        }

        static void TestNeighborhoodScene()
        {
            Line("your street:");
            string path = PSXRacingBuilder.NeighborhoodScenePath;
            if (!System.IO.File.Exists(path))
            {
                Check(false, "the neighbourhood scene exists (run the scene build)");
                return;
            }
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                path, UnityEditor.SceneManagement.OpenSceneMode.Additive);

            PSXRacing.CarController player = null;
            PSXRacing.City.CityMode mode = null;
            PSXRacing.PauseMenu pause = null;
            PSXRacing.PSXCameraOutput output = null;
            PSXRacing.OnFoot.ForecourtMode forecourt = null;
            PSXRacing.Town.TownWorld world = null;
            var venues = new List<PSXRacing.Town.TownVenue>();
            var edges = new List<PSXRacing.Town.TownEdge>();
            int roadCols = 0;
            foreach (var go in scene.GetRootGameObjects())
            {
                player = player ?? go.GetComponentInChildren<PSXRacing.CarController>(true);
                mode = mode ?? go.GetComponentInChildren<PSXRacing.City.CityMode>(true);
                pause = pause ?? go.GetComponentInChildren<PSXRacing.PauseMenu>(true);
                output = output ?? go.GetComponentInChildren<PSXRacing.PSXCameraOutput>(true);
                forecourt = forecourt ?? go.GetComponentInChildren<PSXRacing.OnFoot.ForecourtMode>(true);
                world = world ?? go.GetComponentInChildren<PSXRacing.Town.TownWorld>(true);
                venues.AddRange(go.GetComponentsInChildren<PSXRacing.Town.TownVenue>(true));
                edges.AddRange(go.GetComponentsInChildren<PSXRacing.Town.TownEdge>(true));
                foreach (var c in go.GetComponentsInChildren<Collider>(true))
                    if (c.gameObject.layer == PSXRacing.EditorTools.WorldKit.RoadLayer) roadCols++;
            }

            Check(player != null, "there is a car on your drive");
            Check(output != null && output.display != null,
                  "and it blits its picture back to the screen");
            Check(pause != null, "and a pause menu");
            Check(mode != null && mode.player != null,
                  "a CityMode owns the session, so DriveSession is live");
            Check(mode != null && mode.respawnPoints != null && mode.respawnPoints.Length > 0,
                  "and it has somewhere to put a stuck car back",
                  mode != null ? mode.respawnPoints.Length : 0);
            Check(forecourt != null && forecourt.anywhereInTown,
                  "you can get out anywhere on your own street");
            // The garage door used to be a walk-up that LOADED a separate
            // copy of the house. The rooms are here now (see the checks at the
            // end); the door is just a door you walk through.
            Check(world != null, "and the street's world is running");

            // HOME moved out of the town with the house. DEPART did not come
            // with it: the junction VOLUME — stop inside forty metres, then
            // press — is gone (2026-09-07). The end of the street is a LINE
            // now (the TownEdge checked below) and crossing it opens the same
            // menu; a second stop-and-press menu on the same spot was the
            // stale "TAP ACTION — STOP AT THE JUNCTION" banner over every
            // moving car on the last forty metres of the street.
            bool home = false, depart = false;
            foreach (var v in venues)
            {
                if (v.kind == PSXRacing.Town.TownVenue.Kind.Home) home = true;
                if (v.kind == PSXRacing.Town.TownVenue.Kind.Depart) depart = true;
            }
            Check(home, "your house is somewhere you can pull up and go in");
            Check(!depart, "and there is no junction volume to stop and press at — the line is the junction");

            // Tarmac on the ROAD LAYER. CarController decides onRoad by layer
            // number, so a street left on layer 0 is a whole session of
            // off-road grip with nothing on screen to say so.
            Check(roadCols > 0, "the street is on the road layer", roadCols);

            // A VENUE HAS TO STAND ON THE GROUND UNDER IT, and until this line
            // existed nothing asked. The DEPART trigger shipped 10.9 m above
            // its own junction — its Y was a literal from when the street was
            // flat — and every assertion above passed, because they only ask
            // whether it EXISTS. The player drove to the end of the road, got
            // no prompt, and was stopped by the boundary wall.
            //
            // RAYCAST rather than re-running the builder's arithmetic. A second
            // copy of the maths agrees with the first while both are wrong, and
            // it would have to pick its datum by hand — the road profile under
            // the junction, the graded ground under a plot. The scene already
            // holds the answer: drop a ray onto the road colliders and ask
            // whether a car standing there would be inside the box.
            foreach (var v in venues)
            {
                if (v == null) continue;
                var col = v.GetComponent<Collider>();
                if (col == null) { Check(false, v.kind + " has a trigger volume"); continue; }
                Check(col.isTrigger, v.kind + " is a trigger, not a wall");

                Vector3 at = v.transform.position;
                // This scene's ground, and not the car parked over it — see
                // RaycastInScene.
                bool found = RaycastInScene(scene, at + Vector3.up * 40f, 120f, out var hit);
                if (!found) { Check(false, v.kind + " has ground under it"); continue; }
                // Where the middle of a car's body sits when it is parked here.
                Check(col.bounds.Contains(hit.point + Vector3.up * 0.7f),
                      v.kind + " sits on the ground the car drives on",
                      "surface " + hit.point.y.ToString("0.00") +
                      " m, trigger " + col.bounds.min.y.ToString("0.00") +
                      ".." + col.bounds.max.y.ToString("0.00"));

                // (The "long enough to stop in" rule that stood here was
                // DEPART's — 24 m, after a 14 m junction nobody could stop
                // inside — and DEPART is gone. The LINE below is the thing
                // that has to be deep enough now, and it is measured there.)
            }

            // AND A LINE FOR THE PLAYER WHO DOES NOT STOP.
            //
            // Every assertion above is about a volume you have to STOP in and
            // PRESS at, and all of them passed while the reported bug was live:
            // a car that runs the street out at speed never satisfies either
            // gate, and what it meets instead is the boundary wall — which the
            // stuck watchdog then reads as stuck, prints over the junction's own
            // banner, and finally teleports the car away from. So the invariant
            // is not "there is a menu somewhere near the end", it is NOTHING
            // SOLID STANDS BETWEEN THE STREET AND THE LINE.
            PSXRacing.Town.TownEdge line = null;
            foreach (var e in edges)
                if (e != null && e.mode == PSXRacing.Town.TownEdge.Mode.AskWhereTo) line = e;
            Check(line != null, "the end of the road is a line you cannot drive past");
            var lc = line != null ? line.GetComponent<Collider>() : null;
            Check(lc != null && lc.isTrigger, "and it is a trigger, not a wall");
            if (lc != null)
            {
                // At a 0.02 s fixed step even a 200 km/h car moves 1.1 m a tick,
                // so eighteen metres is sixteen ticks inside the volume — no
                // car this game can build steps over it.
                Check(lc.bounds.size.z >= 18f,
                      "and long enough that a fast car cannot step over it",
                      lc.bounds.size.z.ToString("0.0") + " m");
                // As wide as the wall behind it, or the verge is a way round.
                Check(lc.bounds.size.x >= 100f,
                      "and as wide as the map, so the grass is not a way round it",
                      lc.bounds.size.x.ToString("0.0") + " m");

                // BARRIERS ONLY, and only the ones you cannot drive round: a
                // solid that spans the carriageway from side to side is a thing
                // the player MEETS, and it has to be behind the line or ahead of
                // it, never in the twenty-two metres the line occupies. Houses,
                // kerbs and the two side walls are all narrow across the crown
                // and are the reason this cannot simply sweep every collider.
                float crown = lc.bounds.center.x;
                foreach (var go in scene.GetRootGameObjects())
                    foreach (var c in go.GetComponentsInChildren<Collider>(true))
                    {
                        if (c.isTrigger) continue;
                        if (c.gameObject.layer != PSXRacing.EditorTools.WorldKit.SolidLayer) continue;
                        if (c.bounds.min.x > crown - 6f || c.bounds.max.x < crown + 6f) continue;
                        // North of the line is the street you drive down it.
                        if (c.bounds.min.z > lc.bounds.max.z) continue;
                        Check(c.bounds.max.z < lc.bounds.min.z,
                              "nothing solid stands across the road in front of the depart line",
                              c.name + " reaches z " + c.bounds.max.z.ToString("0.0") +
                              ", the line starts " + lc.bounds.min.z.ToString("0.0"));
                    }
            }

            // AND THE LINE HAS TO BE SEEN — see CheckZoneLine.
            CheckZoneLine(scene, line, 9f, "the end of your street");

            TestDrivesReachTheirGarages(scene);

            // ---- the road's edge ----
            CheckMountableKerbs(scene, "NbKerb", "your street");
            CheckRespawnsOnRoad(scene, mode, "your street");
            CheckThroatsClosed(scene);
            CheckDriveSidesWarrantNoBarrier(scene);
            // A GARDEN FOOTING IS SOLID ONLY WHERE THE FALL IS. Each is drawn
            // whole; its colliders are the separate "...Solid<n>" boxes over the
            // runs of its face where the finished ground drops a critical fall
            // (RoadsideRules.IsCriticalFall). A collider on the drawn box stood
            // 15-43 cm of concrete lip beside a drive over lawn that was not a
            // fall at all.
            //
            // Solid runs are still EXPECTED after the drives' side grades
            // (2026-09-14): they stand on the backs and far sides of benches,
            // round gardens no drive grades — ten on the replica, as before —
            // and the one about drives is CheckDriveSidesWarrantNoBarrier above.
            int solidRuns = 0, drawnSolid = 0;
            foreach (var go in scene.GetRootGameObjects())
                foreach (var tr in go.GetComponentsInChildren<Transform>(true))
                {
                    if (!tr.name.StartsWith("NbFooting")) continue;
                    int cols = tr.GetComponents<Collider>().Length;
                    if (tr.name.Contains("Solid")) solidRuns += cols;
                    else drawnSolid += cols;
                }
            Check(drawnSolid == 0,
                  "a garden footing is drawn whole and solid only along a critical fall",
                  solidRuns + " solid run(s), " + drawnSolid + " collider(s) on drawn footings");

            // THE HOUSE YOU WALK ROUND IS THIS ONE (owner, 2026-09-26: the
            // walk-in "shouldn't take me to a different house and map than when
            // choosing Drive"). The walk-in rooms stand round this copy of the
            // house, run beside the real car, and a walk-in arrives here.
            PSXRacing.OnFoot.GarageWorld nbHome = null;
            PSXRacing.OnFoot.HomeArrival arrival = null;
            foreach (var go in scene.GetRootGameObjects())
            {
                nbHome = nbHome ?? go.GetComponentInChildren<PSXRacing.OnFoot.GarageWorld>(true);
                arrival = arrival ?? go.GetComponentInChildren<PSXRacing.OnFoot.HomeArrival>(true);
            }
            Check(nbHome != null && nbHome.embedded && nbHome.liveCar == player,
                  "the walk-in rooms run on your street, beside the car on the drive");
            Check(arrival != null && arrival.car == player && arrival.garageBay != null &&
                  arrival.walkerStart != null && arrival.forecourt == forecourt,
                  "a walk-in arrives on foot, with the car put in the garage");
            Check(world != null && world.homeDoor == null,
                  "no door out of the street into a separate garage");
            if (nbHome != null)
            {
                int beds = nbHome.beds != null ? nbHome.beds.Length : 0;
                Check(beds > 0, "there is a bed to sleep in on your street", beds);
                Check(nbHome.bays != null && nbHome.bays.Length >= 8 && nbHome.partsRack != null &&
                      nbHome.toolBoard != null && nbHome.workbench != null && nbHome.fridge != null &&
                      nbHome.exitDoor != null, "and the bays, rack, board, bench, fridge and front door");
                // Nothing parked on the tarmac or in the lounge: the yard bays
                // clear the turning head's kerb and the house's walls.
                Physics.SyncTransforms();
                var badBay = new List<string>();
                for (int i = 2; nbHome.bays != null && i < nbHome.bays.Length; i++)
                {
                    var b = nbHome.bays[i];
                    if (b == null) continue;
                    bool inHouse = Physics.CheckBox(b.position + Vector3.up * 0.9f, new Vector3(1f, 0.6f, 2.3f),
                        b.rotation, 1 << PSXRacing.EditorTools.WorldKit.SolidLayer, QueryTriggerInteraction.Ignore);
                    bool onRoad = Physics.Raycast(b.position + Vector3.up * 3f, Vector3.down, out var hit, 6f,
                        ~(1 << 2), QueryTriggerInteraction.Ignore) &&
                        hit.collider.gameObject.layer == PSXRacing.EditorTools.WorldKit.RoadLayer;
                    if (inHouse || onRoad) badBay.Add(i + (inHouse ? "(in the house)" : "(on the road)"));
                }
                Check(badBay.Count == 0, "every yard bay is on the lawn",
                      badBay.Count == 0 ? null : string.Join(" ", badBay));

                // AND THE WEATHER STAYS OUTSIDE. The roof has no collider for
                // WeatherFx to find overhead, so the house carries a shelter
                // box: every bed and the garage bay inside it, the drive's
                // far end and the lawn bays out in the weather.
                PSXRacing.WeatherShelter shelter = null;
                foreach (var go in scene.GetRootGameObjects())
                    shelter = shelter ?? go.GetComponentInChildren<PSXRacing.WeatherShelter>(true);
                bool In(Vector3 p)
                {
                    if (shelter == null) return false;
                    Vector3 dd = p - shelter.center, h = shelter.size * 0.5f;
                    return Mathf.Abs(dd.x) <= h.x && Mathf.Abs(dd.y) <= h.y && Mathf.Abs(dd.z) <= h.z;
                }
                int roofed = 0;
                for (int i = 0; i < beds; i++)
                    if (nbHome.beds[i] != null && In(nbHome.beds[i].position)) roofed++;
                bool bay0In = nbHome.bays != null && nbHome.bays[0] != null && In(nbHome.bays[0].position + Vector3.up * 1.6f);
                int lawnIn = 0;
                for (int i = 2; nbHome.bays != null && i < nbHome.bays.Length; i++)
                    if (nbHome.bays[i] != null && In(nbHome.bays[i].position + Vector3.up * 1.6f)) lawnIn++;
                Check(shelter != null && beds > 0 && roofed == beds && bay0In && lawnIn == 0,
                      "the house keeps the weather off every bed and the garage, and not off the lawn",
                      shelter == null ? "no shelter" : roofed + "/" + beds + " beds, garage " + bay0In + ", " + lawnIn + " lawn bays under it");
            }

            UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
        }

        /// <summary>
        /// A RAISED KERB A CAR CAN MOUNT. The town's kerbs were 280 m
        /// BoxColliders standing 14 cm over the road and 22 cm over the lawn,
        /// unbroken past every entrance — a snag for a stock car from the grass
        /// and a wall for a lowered one. WorldKit.Kerb draws the stone and
        /// collides as a ramp; this holds every kerb in the scene to that: no
        /// box, and no collider triangle a car would meet as a wall.
        /// </summary>
        static void CheckMountableKerbs(UnityEngine.SceneManagement.Scene scene, string prefix, string who)
        {
            int kerbs = 0, boxes = 0, ramps = 0, tris = 0, walls = 0;
            foreach (var go in scene.GetRootGameObjects())
                foreach (var tr in go.GetComponentsInChildren<Transform>(true))
                {
                    // The run objects and their "...Ramp" children; not the
                    // "TownKerbs"/"NbKerbs" folder that holds them.
                    if (!tr.name.StartsWith(prefix) || tr.name == prefix + "s") continue;
                    kerbs++;
                    boxes += tr.GetComponents<BoxCollider>().Length;
                    foreach (var mc in tr.GetComponents<MeshCollider>())
                    {
                        ramps++;
                        CountWallTriangles(mc.sharedMesh, mc.transform, ref tris, ref walls);
                    }
                }
            Check(kerbs > 0 && boxes == 0, who + " kerbs are never a solid box a car stops dead against",
                  kerbs + " kerb objects, " + boxes + " boxes");
            Check(ramps > 0 && walls == 0, who + " kerb colliders are ramps a car mounts, with no vertical face",
                  walls + " of " + tris + " triangles steeper than a landing, on " + ramps + " ramps");
        }

        /// <summary>
        /// THE TURNING HEAD MEETS THE STREET WITH NO HOLE. The street ends at
        /// the throat, where the TRUE circle is exactly the carriageway wide;
        /// the head was a 31-gon whose chord there sagged inside that circle, so
        /// between the street's end row, the chord and the kerb's foot a
        /// triangle of neither surface was left — 11 cm by 5.6 cm on the east
        /// side, with the lawn 8.8 cm down (measured off the built meshes), and
        /// nothing asked because every check here is about an edge, not about
        /// the tarmac inside one. The head's rim has a point at each throat now
        /// (PSXRacingBuilder.NbHeadPsis).
        ///
        /// Asked of the colliders, not of the builder's arithmetic: every 5 mm
        /// over the quarter-metre inside each carriageway line, from 10 cm
        /// short of the street's end to 40 cm into the head, has to stand over
        /// a ROAD-layer collider of this scene. The west notch was 1.9 cm by
        /// 1.2, which a centimetre grid can step over.
        /// </summary>
        static void CheckThroatsClosed(UnityEngine.SceneManagement.Scene scene)
        {
            Collider street = null, head = null;
            foreach (var go in scene.GetRootGameObjects())
                foreach (var c in go.GetComponentsInChildren<Collider>(true))
                {
                    if (c.name == "NbStreet") street = c;
                    else if (c.name == "NbBulb") head = c;
                }
            if (street == null || head == null)
            {
                Check(false, "your street has a street and a turning head to join",
                      (street == null ? "no NbStreet collider " : "") + (head == null ? "no NbBulb collider" : ""));
                return;
            }
            var sb = street.bounds;
            int samples = 0, holes = 0;
            string first = null;
            for (int side = -1; side <= 1; side += 2)
            {
                float line = side < 0 ? sb.min.x : sb.max.x;
                for (int i = 1; i <= 50; i++)
                    for (int j = -20; j < 80; j++)
                    {
                        // Half a pitch off the street's end row, so no sample
                        // lands exactly on the seam two colliders share and
                        // reads a float crack as a hole.
                        var at = new Vector3(line - side * i * 0.005f, sb.max.y + 2f,
                                             sb.max.z + (j + 0.5f) * 0.005f);
                        samples++;
                        if (RaycastInScene(scene, at, 6f, out var hit) &&
                            hit.collider.gameObject.layer == PSXRacing.EditorTools.WorldKit.RoadLayer)
                            continue;
                        holes++;
                        if (first == null)
                            first = "(" + at.x.ToString("0.000") + ", " + at.z.ToString("0.000") + ") over " +
                                    (hit.collider != null ? hit.collider.name : "nothing");
                    }
            }
            Check(holes == 0, "your street's turning head meets the street with no hole at either throat",
                  holes + " of " + samples + " points off the tarmac" + (first != null ? ", first " + first : ""));
        }

        /// <summary>
        /// NO DRIVE ON YOUR STREET NEEDS A BARRIER BESIDE IT.
        ///
        /// "Roads sitting cm above the ground do not need rails/walls, they
        /// should meet the ground properly by DOT standards." Plot 0's west
        /// drive stood over a garden 1.5-1.73 m down 4.5-5 m out, steeper than
        /// 1V:3H — critical under RoadsideRules, so by the owner's own rule
        /// either a wall or a regrade — and the only instrument that saw it was
        /// TownProbe, whose warrant lines verify.ps1 prints and does not gate
        /// on. PSXRacingBuilder.NbGroundY now grades every drive's sides to
        /// 1V:4H falling; this holds the built scene to it.
        ///
        /// TownProbe's warrant walk, restricted to the drives' two long sides
        /// and asked of THIS scene's colliders only (see
        /// <see cref="RaycastInScene"/>): every metre along each side, the
        /// drive's own height on its edge, then the highest ground or road
        /// collider every 5 cm out to RoadsideRules.WarrantReachM, stopping at
        /// the first solid face across the walk, put to
        /// RoadsideRules.WorstCriticalFall. A station under a roof or inside a
        /// wall — a drive's last metre inside its garage — is not an edge a car
        /// leaves by and is not asked, exactly as the probe does not.
        /// </summary>
        static void CheckDriveSidesWarrantNoBarrier(UnityEngine.SceneManagement.Scene scene)
        {
            const float Pitch = 0.05f;
            int roadMask = 1 << PSXRacing.EditorTools.WorldKit.RoadLayer;
            int groundMask = (1 << 0) | roadMask;
            int solidMask = 1 << PSXRacing.EditorTools.WorldKit.SolidLayer;
            Collider street = null;
            var drives = new List<Collider>();
            foreach (var go in scene.GetRootGameObjects())
                foreach (var c in go.GetComponentsInChildren<Collider>(true))
                {
                    if (c.isTrigger) continue;
                    if (c.name == "NbStreet") street = c;
                    else if (c.name.StartsWith("NbDrive") && !c.name.EndsWith("Edge") &&
                             c.gameObject.layer == PSXRacing.EditorTools.WorldKit.RoadLayer)
                        drives.Add(c);
                }
            if (street == null || drives.Count == 0)
            {
                Check(false, "your street's drives can be walked for a barrier warrant",
                      (street == null ? "no NbStreet collider " : "") + drives.Count + " drives");
                return;
            }

            Physics.SyncTransforms();
            float crown = street.bounds.center.x;
            int samples = Mathf.CeilToInt(RoadsideRules.WarrantReachM / Pitch) + 1;
            var y = new float[samples];
            int stations = 0, critical = 0;
            float worst = 0f;
            string first = null;
            bool backfaces = Physics.queriesHitBackfaces;
            try
            {
                foreach (var d in drives)
                {
                    // The surface's own footprint, not a padded collider box.
                    var r = d.GetComponent<Renderer>();
                    Bounds b = r != null ? r.bounds : d.bounds;
                    bool east = b.center.x > crown;
                    float kerbX = east ? b.min.x : b.max.x;
                    for (int e = -1; e <= 1; e += 2)
                    {
                        float edgeZ = e < 0 ? b.min.z : b.max.z;
                        var outward = new Vector3(0f, 0f, e);
                        for (float a = 0.5f; a < b.size.x; a += 1f)
                        {
                            float x = kerbX + (east ? a : -a);
                            // The drive's height on its edge: a centimetre inside it,
                            // because a ray dropped exactly on a boundary can miss.
                            if (!CastInScene(scene, new Vector3(x, b.max.y + 1f, edgeZ - e * 0.01f), Vector3.down,
                                             b.size.y + 2f, roadMask, out var onDrive) || onDrive.collider != d)
                                continue;
                            var p = new Vector3(x, onDrive.point.y, edgeZ);
                            Physics.queriesHitBackfaces = true;
                            bool roofed = CastInScene(scene, p + Vector3.up * 0.1f, Vector3.up, 12f, solidMask, out _);
                            Physics.queriesHitBackfaces = backfaces;
                            bool walled = false;
                            foreach (var o in Physics.OverlapSphere(p + Vector3.up * 0.5f, 0.25f, solidMask,
                                                                    QueryTriggerInteraction.Ignore))
                                if (o.gameObject.scene == scene) { walled = true; break; }
                            if (roofed || walled) continue;
                            stations++;

                            float reach = RoadsideRules.WarrantReachM;
                            if (CastInScene(scene, p + Vector3.up * 0.35f, outward, reach, solidMask, out var guard))
                                reach = guard.distance - Pitch;
                            int n = Mathf.Clamp(Mathf.FloorToInt(reach / Pitch + 1e-3f) + 1, 1, samples);
                            y[0] = p.y;
                            for (int w = 1; w < n; w++)
                            {
                                Vector3 q = p + outward * (w * Pitch);
                                y[w] = CastInScene(scene, new Vector3(q.x, p.y + RoadsideRules.WarrantReachM, q.z),
                                                   Vector3.down, RoadsideRules.WarrantReachM + 5f, groundMask, out var gh)
                                       ? gh.point.y : float.NaN;
                            }
                            float fall = RoadsideRules.WorstCriticalFall(y, 0, n - 1, Pitch, 0f, out int foot);
                            if (foot < 0) continue;
                            critical++;
                            if (fall > worst || first == null)
                            {
                                worst = Mathf.Max(worst, fall);
                                first = d.name + " at (" + x.ToString("0.0") + ", " + edgeZ.ToString("0.0") + ") " +
                                        (float.IsPositiveInfinity(fall) ? "over a void" : fall.ToString("0.00") + " m") +
                                        " to " + (foot * Pitch).ToString("0.00") + " m out";
                            }
                        }
                    }
                }
            }
            finally { Physics.queriesHitBackfaces = backfaces; }
            Check(stations > 0 && critical == 0,
                  "no drive on your street has a fall beside it that warrants a barrier",
                  critical + " critical of " + stations + " stations on " + drives.Count + " drives" +
                  (first != null ? ", worst " + first : ""));
        }

        /// <summary>The nearest non-trigger collider of <paramref name="scene"/>
        /// on <paramref name="mask"/> along a ray, never a car's — the
        /// any-direction, any-layer form of <see cref="RaycastInScene"/>. It
        /// does not sync transforms: the caller casts tens of thousands of
        /// these at a scene that is not moving, and syncs once.</summary>
        static bool CastInScene(UnityEngine.SceneManagement.Scene scene, Vector3 from, Vector3 dir,
                                float distance, int mask, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            foreach (var h in Physics.RaycastAll(from, dir, distance, mask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.gameObject.scene != scene) continue;
                if (h.collider.GetComponentInParent<PSXRacing.CarController>() != null) continue;
                if (!found || h.distance < nearest.distance) { nearest = h; found = true; }
            }
            return found;
        }

        /// <summary>Every place a stuck car is put back stands over a road
        /// collider. The town's RespawnHome stood on the lawn 30 m north of the
        /// road, left over from when the home street branched off there, so a
        /// car stuck in that corner of the map was put back on grass facing a
        /// kerb.
        ///
        /// THE SCENE'S OWN COLLIDERS, and only those. The scene under test is
        /// opened ADDITIVELY, and a raycast answers out of every scene loaded:
        /// TestParkedCarHolds runs first and leaves ParkedCarSim's hill — a
        /// 60 x 400 m box tilted 15% about the origin — in the runner's active
        /// scene, and the town's Respawn3 stands at x 0. Its ray met that hill
        /// 42 cm up, 40 cm over the town's tarmac, and the check reported
        /// "7 of 8 (first off it: Respawn3)" about a respawn standing in the
        /// middle of the eastbound lane. A collider that is not in the scene is
        /// not something the car can be put back onto, so it is not asked (see
        /// <see cref="RaycastInScene"/>); and a miss names what the ray DID
        /// meet, so the next one is not a hunt. Inside the scene only the
        /// player's own car goes unasked — it is on Ignore Raycast, and it is
        /// the car being put back.</summary>
        static void CheckRespawnsOnRoad(UnityEngine.SceneManagement.Scene scene,
                                        PSXRacing.City.CityMode mode, string who)
        {
            if (mode == null || mode.respawnPoints == null || mode.respawnPoints.Length == 0) return;
            int total = 0, onRoad = 0;
            string miss = null;
            foreach (var rp in mode.respawnPoints)
            {
                if (rp == null) continue;
                total++;
                bool found = RaycastInScene(scene, rp.position + Vector3.up * 2f, 6f, out var hit);
                if (found && hit.collider.gameObject.layer == PSXRacing.EditorTools.WorldKit.RoadLayer)
                    onRoad++;
                else if (miss == null)
                    miss = rp.name + " over " + (found
                        ? hit.collider.name + " (layer " + hit.collider.gameObject.layer + ")" : "nothing");
            }
            Check(onRoad == total, "every respawn on " + who + " stands over a road collider",
                  onRoad + " of " + total + (miss != null ? " (first off it: " + miss + ")" : ""));
        }

        /// <summary>
        /// The nearest solid collider straight down from <paramref name="from"/>
        /// that belongs to <paramref name="scene"/>.
        ///
        /// The town and the street are opened ADDITIVELY, into a runner whose
        /// active scene holds whatever the tests before them left there — and
        /// Physics.Raycast answers out of all of it. ParkedCarSim's 15% hill
        /// stands about the origin in that scene for the rest of the run, and
        /// it is what failed the town's middle respawn. Every downward "what is
        /// under this" in the town and street checks asks through here, so an
        /// answer is always about the map being checked.
        ///
        /// Default layers, so the player's car (Ignore Raycast) is never the
        /// answer either. The street's HOME check asked with every layer and
        /// read "surface 1.57 m" for a drive that is level with the lot: the
        /// roof of the car parked on it, which happened to leave a body's
        /// middle inside the trigger and passed for the wrong reason.
        /// </summary>
        static bool RaycastInScene(UnityEngine.SceneManagement.Scene scene, Vector3 from,
                                   float distance, out RaycastHit nearest)
        {
            Physics.SyncTransforms();
            nearest = default;
            bool found = false;
            foreach (var h in Physics.RaycastAll(from, Vector3.down, distance,
                                                 Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.gameObject.scene != scene) continue;
                if (!found || h.distance < nearest.distance) { nearest = h; found = true; }
            }
            return found;
        }

        /// <summary>
        /// THE LINE HAS TO BE SEEN, and a builder cannot tell.
        ///
        /// Every assertion about an edge is about the TRIGGER — that it
        /// exists, that it is wide and deep enough, that nothing solid stands
        /// before it — and all of it held while the owner reported "I still
        /// don't see a barrier line", because the marker was nine three-pixel
        /// specks on an additive shader. What CAN be asserted without a
        /// picture: the row exists; its curtain wears the alpha-blended
        /// shader (additive cannot darken a sky); it spans the carriageway; it
        /// is tall enough to read from 100 m; it stands ON the tarmac rather
        /// than floating or buried (a raycast, for the reason the venue check
        /// gives); it sits on the face of the trigger the car crosses first;
        /// and nothing in it has a collider. Whether it READS is ZoneLineShot's
        /// job, which counts pixels from the chase rig.
        /// </summary>
        /// <param name="roadWidth">The carriageway the curtain must span — the
        /// builder's TownRoadW (11) or HomeRoadW (9), which are private to it.
        /// A literal here is a second copy on purpose: a road that silently
        /// narrowed should fail this, not move it.</param>
        static void CheckZoneLine(UnityEngine.SceneManagement.Scene scene,
                                  PSXRacing.Town.TownEdge edge, float roadWidth, string who)
        {
            if (edge == null) return;   // the caller has already reported the missing edge

            // The town hangs the row under its trigger; the neighbourhood's
            // sits beside the volume under the map root. Walk THIS scene's
            // roots, never GameObject.Find, which answers out of whichever
            // scene the runner happens to have loaded.
            Transform row = edge.transform.Find("ZoneLine");
            if (row == null)
                foreach (var go in scene.GetRootGameObjects())
                {
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                        if (t.name == "ZoneLine") { row = t; break; }
                    if (row != null) break;
                }
            Check(row != null, who + " is marked by a zone line");
            if (row == null) return;

            // THE DOTS. The owner's choice over a curtain, and the reason the
            // first row failed is what is pinned here: each knot must be big
            // enough to be a dot at 40 m on a 240-line frame (~0.5 m), opaque
            // and self-lit rather than additive glow (which washed out over a
            // daylight sky), and the row must span the carriageway.
            var knots = new System.Collections.Generic.List<MeshRenderer>();
            foreach (var t in row.GetComponentsInChildren<Transform>(true))
                if (t.name == "Knot" && t.GetComponent<MeshRenderer>() is MeshRenderer k) knots.Add(k);
            Check(knots.Count >= Mathf.RoundToInt(roadWidth) - 1,
                  "and the line is a row of dots, one a metre", knots.Count);
            if (knots.Count == 0) return;
            var mr = knots[0];
            string shader = mr.sharedMaterial != null && mr.sharedMaterial.shader != null
                ? mr.sharedMaterial.shader.name : "none";
            Check(shader == "PSX/Lit" && mr.sharedMaterial.GetFloat("_Emission") >= 0.99f,
                  "and each dot is opaque and self-lit, not an additive glow", shader);
            float smallest = float.MaxValue;
            var b = knots[0].bounds;
            foreach (var k in knots) { b.Encapsulate(k.bounds); smallest = Mathf.Min(smallest, k.bounds.size.y); }
            Check(smallest >= 0.6f, "and each dot is big enough to be a dot at 40 m",
                  smallest.ToString("0.00") + " m");
            Vector3 inward = edge.inward.normalized;
            Vector3 across = Vector3.Cross(Vector3.up, inward);
            // Axis-aligned at both call sites, so the world AABB's extent
            // along `across` is the row's width.
            float wide = Mathf.Abs(across.x) * b.size.x + Mathf.Abs(across.z) * b.size.z;
            Check(wide >= roadWidth - 0.01f, "and the row spans the whole carriageway",
                  wide.ToString("0.0") + " m of " + roadWidth + " m");

            // SEATED. A literal Y is a bug waiting for the ground to move —
            // this street already moved once under the junction volume.
            bool found = RaycastInScene(scene, b.center + Vector3.up * 20f, 60f, out var hit);
            Check(found && Mathf.Abs(b.min.y - hit.point.y) <= 0.25f,
                  "and its foot is on the tarmac, neither floating nor buried",
                  found ? "foot " + b.min.y.ToString("0.00") + " m, road " +
                          hit.point.y.ToString("0.00") + " m"
                        : "nothing under it");

            // ON THE FACE THE CAR CROSSES FIRST on the way out — the one on
            // the zone's side of the volume — so what the player sees is where
            // the menu opens, not eleven metres before it.
            var col = edge.GetComponent<Collider>();
            if (col != null)
            {
                float face = Vector3.Dot(col.bounds.center, inward) +
                             Mathf.Abs(Vector3.Dot(col.bounds.extents, inward));
                float at = Vector3.Dot(b.center, inward);
                Check(Mathf.Abs(at - face) <= 0.5f,
                      "and it stands on the trigger face the car crosses first",
                      "curtain " + at.ToString("0.0") + ", face " + face.ToString("0.0"));
            }

            Check(row.GetComponentsInChildren<Collider>(true).Length == 0,
                  "and nothing in it can be hit — a line you can see is not a wall");
        }

        /// <summary>
        /// DOES EACH DRIVE ACTUALLY GO TO A GARAGE, AND IS IT MADE OF ANYTHING?
        ///
        /// Two assertions the street went its whole life without, and two bugs
        /// that shipped because of it. Every check above asks whether a thing
        /// EXISTS; a driveway laid across the garden beside its house exists
        /// perfectly, has a collider, is on the right layer, and renders. The
        /// owner found both by looking: "driveways go to the wrong side of
        /// house. they should go to the garage" and "driveways do not have any
        /// depth/thickness. they should be a few inches thick."
        ///
        /// MEASURED OFF THE SCENE, not off the builder's arithmetic — the same
        /// argument the venue raycast above makes. NbDriveZ is exactly the
        /// expression that was wrong; a test that called it would have agreed
        /// with it and passed.
        /// </summary>
        static void TestDrivesReachTheirGarages(UnityEngine.SceneManagement.Scene scene)
        {
            var drives = new List<Renderer>();
            var houses = new List<GameObject>();
            foreach (var go in scene.GetRootGameObjects())
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith("NbDrive") && !t.name.EndsWith("Edge"))
                    {
                        var r = t.GetComponent<Renderer>();
                        if (r != null) drives.Add(r);
                    }
                    else if (t.name.StartsWith("NbHouse")) houses.Add(t.gameObject);
                }

            Check(drives.Count > 0, "the street has driveways on it", drives.Count);
            if (drives.Count == 0) return;

            // The wide garage door of every house, in world space. BY
            // MATERIAL — house_simple is one mesh called "House" and its door
            // is a material slot, so the transform-name search the town uses
            // finds nothing at all on it and this test would pass on a street
            // with no garages whatever. See WorldKit.GarageDoorOf, which also
            // discards the 2.17 m shed door round the back: it carries the same
            // material, and a drive aimed at THAT would otherwise pass.
            var doors = new List<Bounds>();
            foreach (var h in houses)
                if (PSXRacing.EditorTools.WorldKit.GarageDoorOf(h, out var b)) doors.Add(b);
            Check(doors.Count > 0, "and the houses on it have garage doors", doors.Count);

            int missed = 0, thin = 0;
            float worstGap = 0f;
            foreach (var d in drives)
            {
                // Nearest door to this drive, in PLAN. Height is no help — the
                // door is three metres up a wall and the drive is on the floor.
                var db = d.bounds;
                float best = float.MaxValue;
                foreach (var b in doors)
                {
                    Vector3 p = b.center; p.y = db.center.y;
                    // Distance from the door to the drive's own footprint,
                    // which is zero when the door stands on it. A centre-to-
                    // centre distance would fail every drive on the street for
                    // being longer than it is wide.
                    Vector3 q = db.ClosestPoint(p);
                    best = Mathf.Min(best, Vector3.Distance(new Vector3(p.x, 0f, p.z),
                                                            new Vector3(q.x, 0f, q.z)));
                }
                if (best > 1.5f) { missed++; worstGap = Mathf.Max(worstGap, best); }

                // AND IT IS A SLAB. A GridSlab with no skirt is a single sheet
                // of triangles with no downward-facing face anywhere in it, so
                // this is a fact about the mesh rather than a tolerance: either
                // there is an underside or there is not.
                var mf = d.GetComponent<MeshFilter>();
                bool hasSide = false;
                var skirt = d.transform.Find(d.name + "Edge");
                if (skirt != null)
                {
                    var sf = skirt.GetComponent<MeshFilter>();
                    hasSide = sf != null && sf.sharedMesh != null &&
                              sf.sharedMesh.vertexCount > 0;
                    // And NOT solid: a colliding lip along the edge of a drive
                    // is a wall a car stops dead against — its box sits about
                    // 9 cm above the surface it is driving on.
                    Check(skirt.GetComponent<Collider>() == null,
                          "the drive's edge is scenery, not a kerb the car hits");
                }
                if (!hasSide || mf == null) thin++;
            }

            Check(missed == 0, "every drive runs up to its own garage door",
                  missed == 0 ? drives.Count + " drives"
                              : missed + " miss, worst by " + worstGap.ToString("0.0") + " m");
            Check(thin == 0, "and every one of them is a slab with a side to it",
                  thin == 0 ? drives.Count + " drives" : thin + " are paper");
        }

        /// <summary>Where the town's main street ends in the west, and the road
        /// to the merged map's home end begins (PSXRacingBuilder.TownRoadHalf).</summary>
        const float TownWestRoadEndX = 158f;

        static void TestTownScene()
        {
            Line("town:");
            string path = PSXRacingBuilder.TownScenePath;
            if (!System.IO.File.Exists(path))
            {
                Check(false, "the town scene exists (run the scene build)");
                return;
            }
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                path, UnityEditor.SceneManagement.OpenSceneMode.Additive);

            PSXRacing.CarController player = null;
            PSXRacing.City.CityMode mode = null;
            PSXRacing.PauseMenu pause = null;
            PSXRacing.PSXCameraOutput output = null;
            PSXRacing.PSXGlobals globals = null;
            PSXRacing.OnFoot.ForecourtMode forecourt = null;
            PSXRacing.Town.TownWorld world = null;
            var venues = new List<PSXRacing.Town.TownVenue>();
            var pumps = new List<PSXRacing.GasPump>();
            var roadCols = new List<Collider>();
            var doors = new List<PSXRacing.SwingDoor>();
            foreach (var go in scene.GetRootGameObjects())
            {
                doors.AddRange(go.GetComponentsInChildren<PSXRacing.SwingDoor>(true));
                player = player ?? go.GetComponentInChildren<PSXRacing.CarController>(true);
                mode = mode ?? go.GetComponentInChildren<PSXRacing.City.CityMode>(true);
                pause = pause ?? go.GetComponentInChildren<PSXRacing.PauseMenu>(true);
                output = output ?? go.GetComponentInChildren<PSXRacing.PSXCameraOutput>(true);
                globals = globals ?? go.GetComponentInChildren<PSXRacing.PSXGlobals>(true);
                forecourt = forecourt ?? go.GetComponentInChildren<PSXRacing.OnFoot.ForecourtMode>(true);
                world = world ?? go.GetComponentInChildren<PSXRacing.Town.TownWorld>(true);
                venues.AddRange(go.GetComponentsInChildren<PSXRacing.Town.TownVenue>(true));
                pumps.AddRange(go.GetComponentsInChildren<PSXRacing.GasPump>(true));
                foreach (var c in go.GetComponentsInChildren<Collider>(true))
                    if (c.gameObject.layer == 8) roadCols.Add(c);
            }

            Check(player != null && player.GetComponent<PlayerCarInput>() != null,
                  "the town has a car the player can drive");
            Check(output != null && output.display != null,
                  "and it blits its picture back to the screen");
            Check(globals != null && globals.sun != null,
                  "and PSX/Lit has the globals it reads instead of Unity's lights");
            Check(pause != null, "and a pause menu, which is the only way out mid-drive");

            // The session. DriveSession resolves to RaceManager OR CityMode and
            // nothing else; with neither, StuckRecovery never fires and the
            // respawn key is dead, with no error anywhere.
            Check(mode != null && mode.player != null,
                  "a CityMode owns the session, so DriveSession is live");
            Check(mode == null || mode.world == null,
                  "and it has no street graph — the town is baked, not streamed");
            Check(mode != null && mode.respawnPoints != null && mode.respawnPoints.Length > 0,
                  "and it has somewhere to put a stuck car back",
                  mode != null ? mode.respawnPoints.Length : 0);

            // Every venue the owner asked for, each with a way in.
            //
            // HOME and DEPART are not among them any more: the house and the
            // junction at the end of its street are their own map now, so
            // asserting them here would be asserting that the split did not
            // happen. They are checked in the neighbourhood block below, which
            // is where a missing one would actually strand the player.
            foreach (PSXRacing.Town.TownVenue.Kind k in
                     System.Enum.GetValues(typeof(PSXRacing.Town.TownVenue.Kind)))
            {
                if (k == PSXRacing.Town.TownVenue.Kind.Home ||
                    k == PSXRacing.Town.TownVenue.Kind.Depart) continue;
                bool found = false;
                foreach (var v in venues) if (v.kind == k) { found = true; break; }
                Check(found, "the town has a " + k + " you can stop at");
            }
            foreach (var v in venues)
            {
                var col = v.GetComponent<Collider>();
                Check(col != null && col.isTrigger,
                      v.kind + " claims a car with a TRIGGER volume", v.name);
            }
            Check(pumps.Count > 0, "the forecourt has pumps", pumps.Count);
            Check(forecourt != null,
                  "and a ForecourtMode, so the player can get out and fill it");
            Check(world != null && world.dealerSpots.Length > 0 && world.yardSpots.Length > 0,
                  "the lot has bays and the yard has wrecks",
                  world != null ? world.dealerSpots.Length + " bays / " +
                                  world.yardSpots.Length + " wrecks" : "no TownWorld");

            // THE EASTSIDE LOT. One stall per seat of a meet's roster, every
            // one of them on tarmac a car can drive on, inside the map, and WEST
            // of the east zone line's trigger — which spans the whole map, so a
            // car parked inside it would be asked WHERE TO? every time its
            // driver got back in.
            Check(world != null && world.meetSpots != null &&
                  world.meetSpots.Length == CarMeets.RosterSize,
                  "the meet lot has a stall for every seat of the roster",
                  world != null && world.meetSpots != null ? world.meetSpots.Length : -1);
            Check(world != null && world.meetSign != null, "and a sign at its mouth");
            if (world != null && world.meetSpots != null)
            {
                float edgeX = float.MaxValue;
                foreach (var go in scene.GetRootGameObjects())
                    foreach (var e in go.GetComponentsInChildren<PSXRacing.Town.TownEdge>(true))
                    {
                        var ec = e.GetComponent<Collider>();
                        if (ec != null && e.transform.position.x > 0f)
                            edgeX = Mathf.Min(edgeX, ec.bounds.min.x);
                    }
                int offRoad = 0, pastLine = 0;
                var seen = new HashSet<Vector3>();
                foreach (var spot in world.meetSpots)
                {
                    if (spot == null) { offRoad++; continue; }
                    seen.Add(spot.position);
                    if (spot.position.x + 3f > edgeX) pastLine++;
                    bool onRoad = Physics.Raycast(spot.position + Vector3.up * 2f, Vector3.down,
                                                  out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)
                                  && hit.collider.gameObject.layer == 8;
                    if (!onRoad) offRoad++;
                }
                Check(offRoad == 0, "every meet stall stands on road-layer tarmac", offRoad + " do not");
                Check(pastLine == 0, "and none reaches the east zone line's trigger",
                      pastLine + " do (line at x " + edgeX.ToString("0.0") + ")");
                Check(seen.Count == world.meetSpots.Length, "and no two seats share a stall",
                      seen.Count + " distinct");
            }

            // Layer 8 or off-road grip, everywhere, for ever.
            Check(roadCols.Count > 0,
                  "the driving surfaces are on the ROAD layer — CarController.onRoad "
                  + "compares layer numbers, and layer-0 tarmac is off-road tarmac",
                  roadCols.Count + " road colliders");

            // ---- doors ----
            // The pizzeria's leaves and the forecourt shop's. They were DELETED
            // before this pass ("the doors are missing to Pizzeria and
            // Convenience store"), and a deleted door leaves a hole that looks
            // exactly like a working doorway in a screenshot — so the assertion
            // is that a SwingDoor exists at all, and that each one knows which
            // way it hangs. A zero hingeToFree is a leaf that opens by rotating
            // about its own middle, i.e. a door that sweeps the doorway rather
            // than clearing it.
            Check(doors.Count > 0, "the town's shop fronts have doors on hinges",
                  doors.Count + " leaves");
            int flat = 0;
            foreach (var d in doors)
                // Loose, because both are stored in the BUILDING's frame and a
                // pack model can carry a scale — a real 1.2 m leaf under a
                // scaled parent is a small number, not a missing one.
                if (d.hingeToFree.sqrMagnitude < 1e-10f ||
                    d.throughNormal.sqrMagnitude < 1e-10f) flat++;
            Check(flat == 0, "and every one of them knows which way it swings", flat + " bad");

            // ---- the walk-up hooks ----
            // TownWorld builds these at runtime out of anchors the builder
            // wires, and a null anchor is a door that simply never appears —
            // silently, because the code that makes the hook is inside an
            // "if (anchor != null)".
            int shopHooks = 0;
            if (world != null && world.pizzaHooks != null)
                foreach (var h in world.pizzaHooks) if (h != null) shopHooks++;
            Check(shopHooks >= 3,
                  "Tony's offers a shift from the frontage, the doorway AND inside — its "
                  + "only door is round the east end while the apron is to the north, so "
                  + "one hook is a shop you can walk all the way into and be told nothing",
                  shopHooks + " hooks");
            Check(world != null && world.mechanicDoor != null,
                  "the mechanic has a door to walk up to");
            Check(world != null && world.paintDoor != null,
                  "and so does the body shop");

            // ---- the shop's words ----
            // The offer on the three hooks is a pure rule so it can be asked
            // HERE, in edit mode, without a save that has a job and a shop
            // that happens to be open. The button word rides beside the
            // sentence: PICK UP is the owner's ask ("picking up pizza for
            // delivery should say Pick Up, not Use"), BUY is the counter on
            // whichever button it lands on, and a player carrying an order is
            // offered nothing — an empty action AND an empty verb, because the
            // verb is only ever the word on a button the action decided on.
            PSXRacing.Town.TownWorld.PizzaOffer(false, true,
                out string offerAction, out string offerVerb,
                out string offerAction2, out string offerVerb2);
            Check(offerAction == "CLOCK ON — TAKE A RUN" && offerVerb == "PICK UP",
                  "clocking on at Tony's says PICK UP over CLOCK ON — TAKE A RUN",
                  "[" + offerVerb + "] " + offerAction);
            Check(offerAction2 == "BUY AT THE COUNTER" && offerVerb2 == "BUY",
                  "and its second button says BUY, not the first two words BUY AT",
                  "[" + offerVerb2 + "] " + offerAction2);
            PSXRacing.Town.TownWorld.PizzaOffer(false, false,
                out offerAction, out offerVerb, out offerAction2, out offerVerb2);
            Check(offerAction == "BUY AT THE COUNTER" && offerVerb == "BUY" &&
                  offerAction2 == "" && offerVerb2 == "",
                  "a shut shop offers only the counter, on the first button, saying BUY",
                  "[" + offerVerb + "] " + offerAction + " / [" + offerVerb2 + "] " + offerAction2);
            PSXRacing.Town.TownWorld.PizzaOffer(true, true,
                out offerAction, out offerVerb, out offerAction2, out offerVerb2);
            Check(offerAction == "" && offerVerb == "" && offerAction2 == "" && offerVerb2 == "",
                  "and a player carrying an order is offered nothing on either button",
                  "[" + offerVerb + "] " + offerAction + " / [" + offerVerb2 + "] " + offerAction2);

            // ---- the way out with a pizza ----
            // The run used to start from a MENU at the junction, which is
            // inside the town: "it tells me to deliver it inside of the little
            // town map. I should drive to the end of the road." Both ends of the
            // main street are gates now, because the shop is in the middle of it
            // and either way out is out.
            var edges = new List<PSXRacing.Town.TownEdge>();
            var appliers = new List<RaceHandoffApplier>();
            foreach (var go in scene.GetRootGameObjects())
            {
                edges.AddRange(go.GetComponentsInChildren<PSXRacing.Town.TownEdge>(true));
                appliers.AddRange(go.GetComponentsInChildren<RaceHandoffApplier>(true));
            }
            // THE MERGED MAP (owner 2026-11-14) has your street at its west
            // end, so only the east end is a line: the road west goes home.
            bool homeEnd = world != null && world.dropDoors != null && world.dropDoors.Length > 0;
            if (homeEnd)
                Check(edges.Count == 1 && edges[0].transform.position.x > 0f,
                      "the town's one zone line is its east end; the west end is the road to your street",
                      edges.Count + " gates");
            else
                Check(edges.Count == 2, "both ends of the road launch a delivery",
                      edges.Count + " gates");
            if (homeEnd)
            {
                // ---- the home end ----
                int doorsOk = 0, markersOff = 0;
                foreach (var d in world.dropDoors) if (d != null && d.position.x < -TownWestRoadEndX) doorsOk++;
                foreach (var mk in world.dropMarkers) if (mk != null && !mk.activeSelf) markersOff++;
                Check(doorsOk == world.dropDoors.Length && doorsOk >= 8 &&
                      world.dropNames != null && world.dropNames.Length == doorsOk,
                      "the neighbours' front doors are drop points, west of the main street, each with an address",
                      doorsOk + " doors");
                Check(world.dropMarkers != null && world.dropMarkers.Length == doorsOk && markersOff == doorsOk,
                      "and each has a marker, built switched off", markersOff + " of " + world.dropDoors.Length);
                Check(world.roadPoints != null && world.roadPoints.Length >= 4 && world.roadRuns != null &&
                      world.roadRuns.Sum() == world.roadPoints.Length,
                      "the map's roads are handed to the HUD's map", world.roadPoints != null ? world.roadPoints.Length + " points" : "none");
                PSXRacing.OnFoot.GarageWorld home = null;
                PSXRacing.OnFoot.HomeArrival arrival = null;
                Transform spawn = null;
                foreach (var go in scene.GetRootGameObjects())
                {
                    home = home ?? go.GetComponentInChildren<PSXRacing.OnFoot.GarageWorld>(true);
                    arrival = arrival ?? go.GetComponentInChildren<PSXRacing.OnFoot.HomeArrival>(true);
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                        if (t.name == "HomeSpawn") spawn = t;
                }
                Check(home != null && home.embedded && home.liveCar == player && arrival != null && arrival.walkerStart != null,
                      "your house's rooms and the walk-in arrival stand at the home end, beside the real car");
                Check(spawn != null && player != null &&
                      Vector3.Distance(spawn.position, player.transform.position) < 0.5f,
                      "the car is parked on your own drive at the home end",
                      spawn != null && player != null ? spawn.position.ToString("0.0") : "no HomeSpawn");
                Physics.SyncTransforms();
                // ALL the hits: the car itself is standing on this spot.
                bool onTarmac = spawn != null &&
                                Physics.RaycastAll(spawn.position + Vector3.up, Vector3.down, 4f, ~0,
                                                   QueryTriggerInteraction.Ignore)
                                       .Any(h => h.collider.gameObject.layer == 8);
                Check(onTarmac, "and the drive under it is road-layer tarmac");
                // The road in: tarmac all the way along the main street's line
                // from the end of the town's street to the end of yours.
                int gaps = 0;
                for (float x = -TownWestRoadEndX - 1f; x > -TownWestRoadEndX - 112f; x -= 4f)
                {
                    bool hit = Physics.Raycast(new Vector3(x, 3f, 0f), Vector3.down, out var h, 6f, ~0, QueryTriggerInteraction.Ignore);
                    if (!hit || h.collider.gameObject.layer != 8 || Mathf.Abs(h.point.y - 0.02f) > 0.05f) gaps++;
                }
                Check(gaps == 0, "the road from the town to your street is level tarmac all the way", gaps + " bad samples");
            }
            foreach (var e in edges)
            {
                var col = e.GetComponent<Collider>();
                Check(col != null && col.isTrigger,
                      "a road end is a trigger you drive through, not a wall", e.name);
                // THE WHOLE MAP ACROSS, like the neighbourhood's line. It was
                // the road plus 4 m either side, 19 m of a 140 m map, so a car
                // on the lawn drove round the end of it into the boundary wall.
                if (col != null)
                    Check(col.bounds.size.z >= 140f,
                          e.name + " spans the whole map, so the lawn is not a way round it",
                          col.bounds.size.z.ToString("0") + " m");
                // And the line the player actually sees, on the main street's
                // 11 m carriageway.
                CheckZoneLine(scene, e, 11f, e.name);
            }

            // ---- the road's edge ----
            CheckMountableKerbs(scene, "TownKerb", "the town");
            CheckRespawnsOnRoad(scene, mode, "the town");

            // ---- the car you actually own ----
            // The town had no RaceHandoffApplier at all, so every drive into it
            // was in the scene's baked RX-7 whatever the save said. Buying a
            // Charger and painting it green changed nothing out here.
            Check(appliers.Count > 0 && appliers[0].playerCar != null,
                  "the town applies the LifeSim's car, not the one it was baked with");

            UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
        }

        /// <summary>
        /// The body shop actually changes what colour the car is.
        ///
        /// Three things have to hold and each one is silent on its own: the
        /// override has to SURVIVE A SAVE (it is a string on OwnedCar, so a
        /// JsonUtility round trip is the test), the resolver has to prefer it
        /// over the catalog colour, and a name that no longer exists in the
        /// pack has to fall back rather than throw or paint the car black.
        ///
        /// The last one is the reason the save holds a NAME rather than an
        /// index: CarModelBaker rebuilds skinMaterials from the pack, so a
        /// stored index would quietly become a different colour the day a
        /// livery is added to a shell.
        /// </summary>
        static void TestPaintShop()
        {
            Line("paint shop:");
            // SeedNewGame leaves the garage empty — the wizard picks the first
            // car — so seed the fallback FD, which is also the car most
            // careers actually start in and the one whose specId is EMPTY.
            // That last part matters here: an unlisted car still has a shell
            // and can still be painted.
            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar;
            if (car == null) { Check(false, "a new career has a car to paint"); return; }
            Check(true, "the starter car is seeded", car.displayName);
            var spec = CarCatalog.Get(car.specId);
            var def = Paint.DefFor(spec);
            Check(def != null, "the starter car has a shell");
            if (def == null) return;
            Check(def.SkinCount > 1, "and the shell has more than one livery on it",
                  def.SkinCount);
            if (def.SkinCount < 2) return;

            int factory = Paint.FactorySkin(spec, def);
            Check(Paint.SkinFor(car, spec, def) == factory,
                  "an unpainted car wears the factory colour", Paint.LabelOf(def, factory));

            int want = (factory + 1) % def.SkinCount;
            s.money = 500000;
            car.paint = 40f;
            car.dirt = 0.9f;
            car.faults.Clear();
            foreach (var id in new[] { "panel_rust", "paint_fade" }) car.faults.Add(new CarFault { id = id, label = id, hidden = false, diagnosed = true });
            int had = s.money, price = Clubs.PaintPrice(s, car, Paint.Cost(car));
            string err = Paint.Respray(s, car, want);
            int paid = had - s.money;
            Check(err == null, "a respray goes through when the money is there", err);
            // IT TAKES THE CAR. The colour is on the JOB, not on the car, until
            // the booth is done with it.
            Check(CarWhere.PlaceOf(s, car) == CarPlace.PaintShop,
                  "the car is AT THE PAINT SHOP", CarWhere.PlaceOf(s, car));
            Check(Paint.SkinFor(car, spec, def) == factory,
                  "and still the colour it went in, while it is in the booth");
            Check(Paint.Respray(s, car, want) != null,
                  "a second respray on a car already in the booth is refused");
            LifeRules.SleepUntilMorning(s);
            Check(!CarWhere.Away(s, car), "it is back the next morning");
            Check(Paint.SkinFor(car, spec, def) == want,
                  "and the car is wearing the colour that was picked",
                  Paint.LabelOf(def, Paint.SkinFor(car, spec, def)));
            Check(car.paint >= 99.9f,
                  "a respray is a refinish — the panels come back at 100", car.paint);
            Check(car.dirt == 0f && paid == price && price > 0, "it comes back washed, at the price on the button", $"dirt {car.dirt}, paid ${paid} of ${price}");
            Check(car.faults.Exists(f => f.id == "panel_rust") && !car.faults.Exists(f => f.id == "paint_fade"), "rust stays under the new paint, a faded finish does not");

            // Through a save. A string field survives JsonUtility; an int with a
            // -1 sentinel would not, which is the trap this avoids.
            var round = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
            var reloaded = round != null ? round.FindCar(car.id) : null;
            Check(reloaded != null && reloaded.paintSkin == car.paintSkin,
                  "and the colour survives a save/load",
                  reloaded != null ? reloaded.paintSkin : "car lost");

            // A livery the pack no longer has.
            car.paintSkin = "a_colour_that_was_never_baked";
            Check(Paint.SkinFor(car, spec, def) == factory,
                  "a livery the pack dropped falls back to the factory colour rather "
                  + "than to index zero or an exception");

            // And it costs money.
            car.paintSkin = "";
            s.money = 1;
            Check(Paint.Respray(s, car, want) != null,
                  "a respray you cannot afford is refused");
            Check(string.IsNullOrEmpty(car.paintSkin),
                  "and a refused respray does not change the colour anyway");
        }

        /// <summary>
        /// Every walk-in scene must actually DRAW.
        ///
        /// PSXCameraOutput takes the camera off the screen and renders into a
        /// RenderTexture; something then has to blit that texture back. Add the
        /// component and nothing else and the scene renders no world at all —
        /// and because WebGL does not clear the framebuffer between frames, what
        /// the player sees is the PREVIOUS scene's pixels with the new scene's
        /// overlay UI on top. The pizza shop shipped exactly that way and was
        /// reported as "GO TO WORK does not work, it just puts the walk button
        /// over the menu": the scene had loaded perfectly and was invisible.
        ///
        /// Nothing throws, nothing logs, and a screenshot of the scene taken by
        /// a preview camera looks perfect — the preview makes its own camera and
        /// never goes through this chain. So it is asserted here.
        /// </summary>
        static void TestWalkInScenesRender()
        {
            Line("walk-in scenes render:");
            foreach (var path in new[] { GarageSceneBuilder.ScenePath,
                                         PizzeriaSceneBuilder.ScenePath,
                                         SellerLotSceneBuilder.ScenePath })
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (!System.IO.File.Exists(path))
                {
                    Check(false, name + " scene exists (run the scene build)");
                    continue;
                }
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                    path, UnityEditor.SceneManagement.OpenSceneMode.Additive);

                PSXRacing.PSXCameraOutput output = null;
                foreach (var go in scene.GetRootGameObjects())
                {
                    var f = go.GetComponentInChildren<PSXRacing.PSXCameraOutput>(true);
                    if (f != null) { output = f; break; }
                }
                Check(output != null, name + " has a PSXCameraOutput");
                Check(output != null && output.display != null,
                      name + " blits it back to the screen (display wired)");
                Check(output == null || output.height > 0,
                      name + " renders at a real height",
                      output != null ? output.height : 0);

                // PSX/Lit reads GLOBAL uniforms, not Unity's lights, and
                // PSXGlobals is the only thing that pushes them. A scene with a
                // Light and no PSXGlobals leaves ambient, sun and fog colour all
                // at ZERO — which is not a dark room, it is a working room
                // rendered entirely in black, with the interaction prompts
                // readable over a void. The pizza shop shipped exactly that.
                PSXRacing.PSXGlobals globals = null;
                PSXRacing.OnFoot.FirstPersonWalk walker = null;
                PSXRacing.OnFoot.FootScreen foot = null;
                foreach (var go in scene.GetRootGameObjects())
                {
                    globals = globals ?? go.GetComponentInChildren<PSXRacing.PSXGlobals>(true);
                    walker = walker ?? go.GetComponentInChildren<PSXRacing.OnFoot.FirstPersonWalk>(true);
                    foot = foot ?? go.GetComponentInChildren<PSXRacing.OnFoot.FootScreen>(true);
                }
                Check(globals != null, name + " has PSXGlobals (or it renders black)");
                Check(globals != null && globals.sun != null,
                      name + " PSXGlobals has a sun");
                Check(globals != null &&
                      (globals.ambient.r + globals.ambient.g + globals.ambient.b) > 0.05f,
                      name + " has non-black ambient",
                      globals != null ? globals.ambient.ToString() : "none");
                Check(globals != null && globals.fogFar > globals.fogNear && globals.fogFar > 0f,
                      name + " fog band is the right way round",
                      globals != null ? globals.fogNear + ".." + globals.fogFar : "none");
                Check(walker != null, name + " has a player who can walk");
                Check(foot != null, name + " has a FootScreen");

                // ---- every button names itself ----
                // The hooks are spawned from the save at runtime (the garage,
                // the seller's street) or baked with no words at all (the
                // pizzeria), so the scene as saved has nothing to read; each
                // world's PreviewBuild / RefreshLabels is public for exactly
                // this. Then: a target with an action and no verb is a thumb
                // button that ships saying USE — "picking up pizza for
                // delivery should say Pick Up, not Use" was one of those. FAIL
                // rather than warn: the USE fallback exists for the frame
                // before a Refresh, not for a registrar that forgot.
                try
                {
                    foreach (var go in scene.GetRootGameObjects())
                    {
                        var g = go.GetComponentInChildren<PSXRacing.OnFoot.GarageWorld>(true);
                        if (g != null) g.PreviewBuild();
                        var l = go.GetComponentInChildren<PSXRacing.OnFoot.SellerLotWorld>(true);
                        if (l != null) l.PreviewBuild();
                        var p = go.GetComponentInChildren<PSXRacing.OnFoot.PizzaShift>(true);
                        if (p != null) p.RefreshLabels();
                    }
                }
                catch (System.Exception e)
                {
                    Check(false, name + " builds its prompts for the button sweep", e.Message);
                }
                int prompts = 0, unnamed = 0;
                string firstUnnamed = null;
                foreach (var go in scene.GetRootGameObjects())
                    foreach (var t in go.GetComponentsInChildren<PSXRacing.OnFoot.FootTarget>(true))
                    {
                        if (string.IsNullOrEmpty(t.action)) continue;
                        prompts++;
                        if (t.HasVerb) continue;
                        unnamed++;
                        firstUnnamed = firstUnnamed ?? (t.name + " '" + t.title + "' — " + t.action);
                    }
                Check(prompts > 0, name + " has prompts to read", prompts);
                Check(unnamed == 0, name + ": every prompt names its button (verb beside action)",
                      unnamed == 0 ? prompts + " named" : unnamed + " unnamed, e.g. " + firstUnnamed);

                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// The delivery shift: the job the player actually drives.
        ///
        /// Everything here is silent when it breaks. A delivery that routes to
        /// Charlotte finds no finish line and never pays; a pay roll that can
        /// return zero makes the whole job look like a bug; and the default job
        /// is the one thing a new career cannot change its mind about after the
        /// fact.
        /// </summary>
        static void TestDeliveryJob()
        {
            Line("delivery job:");

            int di = LifeRules.DefaultJobIndex;
            Check(LifeRules.Jobs[di].name == LifeRules.DeliveryJobName,
                  "a new career starts on pizza delivery", LifeRules.Jobs[di].name);

            var s = LifeRules.SeedNewGame("TESTER", 25, di);
            Check(s.playerJob == LifeRules.DeliveryJobName,
                  "and the seeded save says so", s.playerJob);

            // The route. Charlotte has no finish line — it is an open city with
            // no lap and no line to cross — so a delivery sent there would drive
            // forever and never get paid.
            bool everCity = false, everStrip = false;
            for (int day = 1; day <= 40; day++)
                for (int slot = 0; slot < 3; slot++)
                {
                    s.day = day; s.slotIndex = slot;
                    int t = LifeRules.DeliveryTrackIndex(s);
                    if (t < 0 || t >= TrackCatalog.Count) { everCity = true; break; }
                    if (TrackCatalog.At(t).IsRoam) everCity = true;
                    if (TrackCatalog.At(t).drag) everStrip = true;
                }
            Check(!everCity, "no delivery is ever routed to the open city");
            // Nor to a synthetic strip: a delivery is a road with a house at
            // the end of it, and a quarter mile with a Christmas tree is not
            // one. The Bogue bridges are drag EVENTS on real road and stay.
            Check(!everStrip, "and none to a synthetic strip");

            // The tank. A random venue is only an improvement if it is a venue
            // the car can finish: the parkway stage is 6.9 km with no forecourt
            // on it, and a driver dispatched there on a quarter tank stops on a
            // mountain with no pumps and no way to end the run. Rotating by day
            // made that a rare unlucky Tuesday; rolling at random would make it
            // one shift in eight.
            LifeRules.SeedFallbackCar(s);
            if (s.ActiveCar != null)
            {
                bool everDry = false; string sentTo = "";
                foreach (float tank in new[] { 100f, 45f, 18f, 8f })
                {
                    s.ActiveCar.fuel = tank;
                    for (int i = 0; i < 60; i++)
                    {
                        int t = LifeRules.DeliveryTrackIndex(s);
                        var def = TrackCatalog.At(t);
                        float need = LifeRules.RequiredFuelPct(def, s.ActiveCar);
                        // The last band is deliberately below anything in the
                        // catalog — there the fallback is allowed to send them
                        // to the SHORTEST run, and all that is asserted is that
                        // it picks the cheapest one rather than a random one.
                        if (tank >= 18f && need > tank)
                        { everDry = true; sentTo = def.name + " needs " + need.ToString("0") + "% on " + tank + "%"; }
                    }
                }
                Check(!everDry, "no delivery is routed past the tank", sentTo);

                // The fallback, which only runs when NOTHING in the catalog
                // fits. A DRY tank, not a low one: this first read 4%, and at 4%
                // the bridge sprints and the strips all still qualify, so the
                // first loop answered and the fallback was never reached — the
                // assertion was testing a path it could not enter and failed on
                // a perfectly correct answer.
                s.ActiveCar.fuel = 0f;
                float cheapest = float.MaxValue;
                // The same pool the roll draws from: the strips are out of it,
                // so the cheapest run the fallback may pick is the cheapest
                // ROAD — and the eighth mile, which is cheaper than any of
                // them, must not be what a dry tank always gets.
                for (int i = 0; i < TrackCatalog.Count; i++)
                    // (a noDelivery road is out of that pool too: the 402 m CltD1 is cheaper than any road in it)
                    if (!TrackCatalog.At(i).IsRoam && !TrackCatalog.At(i).drag && !TrackCatalog.At(i).noDelivery)
                        cheapest = Mathf.Min(cheapest,
                                   LifeRules.RequiredFuelPct(TrackCatalog.At(i), s.ActiveCar));
                Check(cheapest > 0f, "an empty tank really does fit nowhere",
                      cheapest.ToString("0.000") + "% needed for the cheapest run");
                var starved = TrackCatalog.At(LifeRules.DeliveryTrackIndex(s));
                Check(Mathf.Approximately(
                          LifeRules.RequiredFuelPct(starved, s.ActiveCar), cheapest),
                      "and gets the shortest run there is", starved.name);
                Check(!starved.drag, "which is still not a strip", starved.name);
                s.ActiveCar.fuel = 100f;
            }

            // The tip. Never zero, never negative, and it moves.
            s.day = 5; s.slotIndex = 0; s.daysSinceSleep = 0;
            int lo = int.MaxValue, hi = 0;
            for (int i = 0; i < 400; i++)
            {
                int p = LifeRules.RollDeliveryPay(s);
                lo = Mathf.Min(lo, p); hi = Mathf.Max(hi, p);
            }
            Check(lo > 0, "a drop always pays something", lo);
            Check(hi > lo, "and the tip varies", lo + ".." + hi);

            // Tiredness costs money, same as it does at every other job.
            s.daysSinceSleep = 0; int rested = 0;
            s.daysSinceSleep = 4; int wrecked = 0;
            for (int i = 0; i < 400; i++)
            {
                s.daysSinceSleep = 0; rested += LifeRules.RollDeliveryPay(s);
                s.daysSinceSleep = 4; wrecked += LifeRules.RollDeliveryPay(s);
            }
            Check(wrecked < rested, "a driver who has not slept earns less",
                  wrecked + " vs " + rested);

            // ---- the drop is GRADED now: clock, then box ------------------
            //
            // Every one of these is a rule the player is told about at the
            // counter and watches on the HUD, so every one of them is a rule
            // that can silently inverse itself in a refactor and still compile.

            // A par at every venue the roll can actually produce, and a
            // believable one: nothing is a five-second drop and nothing is an
            // afternoon.
            float parLo = float.MaxValue, parHi = 0f;
            string worst = "";
            for (int t = 0; t < TrackCatalog.Count; t++)
            {
                if (TrackCatalog.At(t).IsRoam) continue;
                float par = LifeRules.DeliveryParSeconds(t);
                if (par < parLo) { parLo = par; worst = TrackCatalog.At(t).name; }
                parHi = Mathf.Max(parHi, par);
            }
            // Ten seconds, not fifteen. The eighth mile is 201 m and pars at
            // 11.7 s, which LOOKS like a broken number and is the correct one: a
            // real eighth-mile ET is 9-10 s in a quick car and 13 in a slow one,
            // so the clock still separates a good drop from a bad one there. It
            // stays in the pool because the owner asked for a random race track
            // and the player does not get to pick — a twelve-second shift is a
            // lucky Tuesday, not a strategy.
            Check(parLo >= 10f, "the shortest drop is still a drive",
                  worst + " " + parLo.ToString("0") + "s");
            Check(parHi <= 900f, "and the longest is not an afternoon",
                  parHi.ToString("0") + "s");

            // THE SPRINT. A drop on a circuit is a fraction of a lap, quoted
            // and raced as such: shorter than the full race the venue used to
            // be, never under the ten-second floor above, and never a whole
            // lap — the door must not coincide with the line. A route with
            // ENDS is its baked run whatever the roll says.
            for (int t = 0; t < TrackCatalog.Count; t++)
            {
                var def = TrackCatalog.At(t);
                if (def.IsRoam || def.drag) continue;
                // A LOOP stage is a lap and takes the circuit's sprint rules
                // below; only a stage with ENDS is its whole baked run. A
                // city route with ends is the same shape.
                if ((def.stage || def.IsCityRace) && !def.loop)
                {
                    Check(Mathf.Approximately(LifeRules.DeliveryMeters(def, LifeRules.DeliveryDropMin),
                                              def.RaceMeters),
                          def.id + " drop is the whole stage whatever the roll",
                          LifeRules.DeliveryMeters(def, LifeRules.DeliveryDropMin).ToString("0") + " m");
                    continue;
                }
                float sprintPar = LifeRules.DeliveryParSeconds(t, LifeRules.DeliveryDropMin);
                float racePar = LifeRules.DeliveryParSeconds(t);
                Check(sprintPar >= 10f, def.id + " shortest sprint is still a drive",
                      sprintPar.ToString("0") + "s");
                Check(sprintPar < racePar, def.id + " shortest sprint is quicker than a full lap",
                      sprintPar.ToString("0") + "s vs " + racePar.ToString("0") + "s");
                // And a lap is what a fraction of 1 means — not the old
                // multi-lap race, which no delivery is any more.
                Check(Mathf.Abs(racePar - (LifeRules.DeliveryLaunchAllowance +
                                           def.LengthM / LifeRules.DeliveryParSpeed)) < 0.01f,
                      def.id + " full-fraction par is one lap", racePar.ToString("0.0") + "s");
                Check(LifeRules.DeliveryMeters(def, LifeRules.DeliveryDropMax) < def.LengthM,
                      def.id + " drop never crosses the line twice",
                      LifeRules.DeliveryMeters(def, LifeRules.DeliveryDropMax).ToString("0") +
                      " m of " + def.LengthM.ToString("0"));
                // A ticket with no fraction on it (an old roll, a debug launch)
                // grades as a full lap, not as a zero-metre drop.
                Check(Mathf.Approximately(LifeRules.DeliveryMeters(def, 0f), def.LengthM * LifeRules.DeliveryDropMin) &&
                      Mathf.Approximately(LifeRules.DeliveryMeters(def, 1f), def.LengthM),
                      def.id + " clamps a bad fraction into the band");
            }
            // The roll stays in its band.
            bool inBandDrop = true; float worstDrop = 0f;
            for (int i = 0; i < 200; i++)
            {
                float f = LifeRules.RollDropFraction();
                if (f < LifeRules.DeliveryDropMin || f > LifeRules.DeliveryDropMax)
                { inBandDrop = false; worstDrop = f; }
            }
            Check(inBandDrop, "every rolled drop is between half a lap and a whole one", worstDrop);

            // The clock. Same box, same venue, three times: under par pays more
            // than par, and par pays more than crawling in.
            int venue = 0;
            for (int t = 0; t < TrackCatalog.Count; t++)
                if (!TrackCatalog.At(t).city) { venue = t; break; }
            float parV = LifeRules.DeliveryParSeconds(venue);
            var fast = LifeRules.ScoreDelivery(100, venue, parV * 0.7f, 0f, 0);
            var onPar = LifeRules.ScoreDelivery(100, venue, parV, 0f, 0);
            var late = LifeRules.ScoreDelivery(100, venue, parV * 2.4f, 0f, 0);
            Check(fast.tip > onPar.tip && onPar.tip > late.tip,
                  "a quicker drop tips better",
                  fast.tip + " > " + onPar.tip + " > " + late.tip);
            Check(late.tip > 0, "and a late one still pays something", late.tip);

            // The box. Same clock, worse driving.
            var clean = LifeRules.ScoreDelivery(100, venue, parV, 0f, 0);
            var scuffed = LifeRules.ScoreDelivery(100, venue, parV, 14f, 0);
            var crashed = LifeRules.ScoreDelivery(100, venue, parV, 26f, 1);
            Check(clean.tip > scuffed.tip && scuffed.tip > crashed.tip,
                  "hitting things costs the tip",
                  clean.tip + " > " + scuffed.tip + " > " + crashed.tip);
            Check(!clean.refused && Mathf.Approximately(clean.conditionMult, 1f),
                  "a clean run loses nothing to the box", clean.conditionMult);

            // A kerb is not a crash. The free allowance exists so the job is
            // graded on driving rather than on luck.
            var kerbed = LifeRules.ScoreDelivery(100, venue, parV, LifeRules.PizzaFreeDamage, 0);
            Check(kerbed.tip == clean.tip, "a scrape inside the allowance costs nothing",
                  kerbed.tip + " vs " + clean.tip);

            // The cliff. A genuine wreck is refused outright, and refused means
            // no money at all rather than a small one.
            var wreck = LifeRules.ScoreDelivery(100, venue, parV, 70f, 3);
            Check(wreck.refused, "a wrecked car gets the delivery denied",
                  wreck.condition.ToString("0.00"));
            Check(wreck.tip == 0, "and a refused drop pays nothing", wreck.tip);

            // Nothing on any path can hand out more than the quote plus the
            // speed bonus, or less than nothing.
            bool inBand = true; string bad = "";
            for (int i = 0; i < 600; i++)
            {
                var o = LifeRules.ScoreDelivery(100, venue,
                            Random.Range(1f, parV * 4f), Random.Range(0f, 90f),
                            Random.Range(0, 5));
                if (o.tip < 0 || o.tip > 100 * LifeRules.DeliveryFastMult + 1)
                { inBand = false; bad = o.tip.ToString(); break; }
            }
            Check(inBand, "no roll pays outside the quoted band", bad);

            // ---- the ticket crosses the scene load ----------------------
            //
            // Through the real fill rather than by hand: the two fields the
            // sprint and the rolling start ride on are statics, and a static
            // nobody wrote is a static nobody notices until the next race
            // starts part-way round its first lap — or the one after a
            // delivery starts rolling.
            var plumb = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(plumb);
            if (plumb.ActiveCar != null)
            {
                int ticketVenue = LifeRules.DeliveryTrackIndex(plumb);
                PizzaRun.StartRun(new[] { 0 }, 0, 30, ticketVenue,
                                  LifeRules.DeliveryParSeconds(ticketVenue, 0.7f), 0, 0.7f);
                Check(PizzaRun.FillDeliveryHandoff(plumb), "a carried order fills the handoff");
                Check(RaceHandoff.Delivery && RaceHandoff.Solo && RaceHandoff.IsPractice,
                      "and it is a solo delivery");
                Check(Mathf.Approximately(RaceHandoff.DeliveryDropFraction, 0.7f),
                      "the door's fraction crosses with it", RaceHandoff.DeliveryDropFraction);
                Check(Mathf.Approximately(RaceHandoff.RollingStartKmh,
                                          TrackCatalog.All[ticketVenue].speedLimitKmh),
                      "and the venue's speed limit is the rolling start", RaceHandoff.RollingStartKmh);
                // Above zero because only the synthetic strips carry 0 and
                // they are out of the pool. (A bridge carries its road's
                // limit here and still stands: RaceManager gates on the baked
                // path.drag, which is the drag PRESENTATION, not this field.)
                Check(RaceHandoff.RollingStartKmh > 0f,
                      "which is a road's limit — no delivery is sent to a strip",
                      RaceHandoff.RollingStartKmh);
                // The par the HUD and the wallet will both quote is the SPRINT's.
                var quoted = LifeRules.ScoreDelivery(30, ticketVenue, 10f, 0f, 0,
                                                     dropFraction: RaceHandoff.DeliveryDropFraction);
                Check(Mathf.Approximately(quoted.parSeconds, PizzaRun.ParSeconds) ||
                      // ClearRun has not run on this path, so the ticket still holds
                      // the counter's number; the two must be the same number.
                      Mathf.Approximately(quoted.parSeconds,
                                          LifeRules.DeliveryParSeconds(ticketVenue, 0.7f)),
                      "the run is graded against the par the counter quoted",
                      quoted.parSeconds.ToString("0.0") + "s");
                RaceHandoff.ClearAll();
                Check(RaceHandoff.RollingStartKmh == 0f && RaceHandoff.DeliveryDropFraction == 1f,
                      "and ClearAll puts both back — one field is one thing to clear");
                PizzaRun.ClearAll();
                Check(PizzaRun.DropFraction == 1f, "the ticket clears its fraction too",
                      PizzaRun.DropFraction);
            }
        }

        /// <summary>
        /// What a delivery COSTS: exactly one slot, and never an absence on the
        /// day it was worked.
        ///
        /// Both halves shipped wrong and neither was visible. The slot was spent
        /// twice — once when the player drove off and again when the result was
        /// banked — so one drop consumed two thirds of the day, and there is
        /// nothing on any screen that counts slots for a player to notice. And
        /// the attendance latch was set AFTER the spend, so a shift taken in the
        /// last slot rolled the day first, read "did not work today", and booked
        /// an absence for the night the player had just driven.
        ///
        /// A player would have felt both as "this job fires me for no reason"
        /// several in-game weeks later, which is the sort of thing that gets
        /// reported as a balance complaint and is not one.
        ///
        /// Driven through the real handoff rather than the pieces: the bug lived
        /// in the ORDER two correct-looking functions were called in.
        /// </summary>
        static void TestDeliverySlotCost()
        {
            Line("delivery slot cost:");

            // An afternoon run, start to finish. PizzaShift's half is inlined
            // (it is a MonoBehaviour in a scene) but in the same order.
            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(s);
            s.slotIndex = LifeRules.FirstShiftSlot;
            int dayBefore = s.day;

            LifeRules.ClockOnShift(s);
            LifeRules.SpendActivitySlot(s);
            Check(s.workedToday, "clocking on counts as having worked today");
            Check(s.slotIndex == LifeRules.FirstShiftSlot + 1,
                  "driving off costs exactly one slot", s.slotIndex);

            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.Delivery = true;
            RaceHandoff.Solo = true;
            RaceHandoff.IsPractice = true;
            RaceHandoff.ResultReady = true;
            RaceHandoff.DeliveryPay = 40;
            RaceHandoff.TrackIndex = LifeRules.DeliveryTrackIndex(s);
            RaceHandoff.MetersDriven = 1200f;
            RaceHandoff.RaceTimeSeconds = LifeRules.DeliveryParSeconds(RaceHandoff.TrackIndex);
            LifeRules.ApplyRaceResult(s);

            Check(s.day == dayBefore, "arriving does not roll the day as well", s.day);
            Check(s.slotIndex == LifeRules.FirstShiftSlot + 1,
                  "and does not spend a second slot", s.slotIndex);
            Check(s.workDaysPresent == 1 && s.workDaysTotal == 1,
                  "one run is one day of attendance",
                  s.workDaysPresent + "/" + s.workDaysTotal);
            RaceHandoff.ClearAll();

            // The NIGHT shift, which is the case the ordering bug was invisible
            // in: spending the last slot rolls the day inside the shift itself,
            // so everything the rollover reads has to already be true.
            var n = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(n);
            n.slotIndex = LifeRules.NightSlot;
            int nightDay = n.day;
            float repBefore = n.workRep;

            LifeRules.ClockOnShift(n);
            LifeRules.SpendActivitySlot(n);

            Check(n.day == nightDay + 1, "a night shift rolls into the next day", n.day);
            Check(n.consecutiveAbsences == 0,
                  "and is NOT recorded as a night the driver skipped", n.consecutiveAbsences);
            Check(n.workRep >= repBefore, "so it costs no work rep", n.workRep);
            Check(n.workDaysPresent == 1, "and is banked as a day worked", n.workDaysPresent);

            // Two runs in one day is still one day of attendance — the shop
            // counts days, and both open slots are workable on purpose.
            var d = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            d.slotIndex = LifeRules.FirstShiftSlot;
            LifeRules.ClockOnShift(d); LifeRules.SpendActivitySlot(d);
            LifeRules.ClockOnShift(d); LifeRules.SpendActivitySlot(d);
            Check(d.workDaysPresent == 1 && d.workDaysTotal == 1,
                  "two runs in a day is one day worked",
                  d.workDaysPresent + "/" + d.workDaysTotal);
        }

        /// <summary>
        /// SLEEP is eight hours, not a day.
        ///
        /// The button used to skip to tomorrow morning from wherever it was
        /// pressed, which meant a morning the player did not want to spend cost
        /// them the afternoon and the night with it. Now it walks the clock one
        /// band at a time and only the NIGHT sleep turns the calendar over -
        /// and that distinction is the whole rule, so it is asserted rather
        /// than eyeballed on a screenshot.
        /// </summary>
        static void TestSleepBlocks()
        {
            Line("sleep by the block:");

            // Six blocks (v21): a nap is one block, a night's sleep is two.
            var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            // a day whose night holds no meet: its evening sleep is the early night
            while (CarMeets.MeetAt(s.day, LifeRules.NightSlot)) s.day++;
            s.slotIndex = LifeRules.MorningSlot;
            int day = s.day;

            LifeRules.Sleep(s);
            Check(s.day == day && s.slotIndex == LifeRules.NoonSlot,
                  "sleeping the morning off lands at noon, same day",
                  LifeRules.SlotNames[s.slotIndex] + " day " + s.day);

            LifeRules.Sleep(s); LifeRules.Sleep(s);
            Check(s.day == day && s.slotIndex == LifeRules.EveningSlot,
                  "and naps on through the afternoon land in the evening, still the same day",
                  LifeRules.SlotNames[s.slotIndex] + " day " + s.day);

            LifeRules.Sleep(s);
            Check(s.day == day + 1 && s.slotIndex == LifeRules.DawnSlot,
                  "only a night's sleep rolls into tomorrow: an early night is up at DAWN",
                  LifeRules.SlotNames[s.slotIndex] + " day " + s.day);

            // A nap is rest, not an errand: it must not read as a slot the
            // player spent DOING something, or the health model would count a
            // lie-in as a day at work.
            var n = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            n.slotIndex = LifeRules.MorningSlot;
            int active = n.slotsActiveToday;
            float napHealth = n.health;
            LifeRules.Sleep(n);
            Check(n.slotsActiveToday == active,
                  "a nap does not count as an active slot", n.slotsActiveToday);
            // ...and it heals NOTHING, which is the half that is easy to get
            // wrong generously. Two free points a day against a hunger ladder
            // that takes twelve is enough to make starving survivable, which is
            // exactly what a token nap bonus did the first time round.
            Check(Mathf.Approximately(n.health, napHealth),
                  "and does not hand back health the food ladder is counting on",
                  n.health);

            // Three sleeps from the morning is one day, whichever way you get
            // there - which is what every caller that means "a day passes" is
            // relying on.
            var w = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            w.slotIndex = LifeRules.MorningSlot;
            int wday = w.day;
            LifeRules.SleepUntilMorning(w);
            Check(w.day == wday + 1 && w.slotIndex == LifeRules.MorningSlot,
                  "SleepUntilMorning from the morning costs exactly one day",
                  "day " + w.day + " " + LifeRules.SlotNames[w.slotIndex]);

            // ...and from the night it is still one day, not two.
            w.slotIndex = LifeRules.NightSlot;
            wday = w.day;
            LifeRules.SleepUntilMorning(w);
            Check(w.day == wday + 1 && w.slotIndex == LifeRules.MorningSlot,
                  "and from the night it is still one day", "day " + w.day);

            // The health ladder's rested/all-nighter split has to survive the
            // change: napping through a whole day and never sleeping at night
            // is an all-nighter, because it is.
            var a = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            a.slotIndex = LifeRules.MorningSlot;
            a.daysSinceSleep = 0;
            LifeRules.Sleep(a); LifeRules.Sleep(a);   // morning + noon naps
            LifeRules.SpendActivitySlot(a);           // afternoon
            LifeRules.SpendActivitySlot(a);           // evening
            LifeRules.SpendActivitySlot(a);           // worked the night away
            Check(a.daysSinceSleep == 1,
                  "napping through the day is still an all-nighter", a.daysSinceSleep);

            // Sleeping at night clears it, which is the other half of the pair.
            var r = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
            r.slotIndex = LifeRules.NightSlot;
            r.daysSinceSleep = 2;
            LifeRules.Sleep(r);
            Check(r.daysSinceSleep == 0, "a night in bed clears it", r.daysSinceSleep);
        }

        /// <summary>
        /// The cargo: baked parts, the order that fills them, and the grade.
        ///
        /// Everything asserted here fails SILENTLY and looks like something
        /// else. A box baked on its edge still instantiates and still pays a
        /// tip — it is just carried like a briefcase, which is the bug this
        /// whole pass came from. A pizza wider than its box sits proud of it and
        /// reads as a missing lid. An order rolled longer than the carried stack
        /// is boxes the player is charged for and never sees.
        /// </summary>
        /// <summary>
        /// A PARKED CAR STAYS WHERE IT WAS PARKED.
        ///
        /// "When I park my car it tends to roll away. It should park in gear
        /// and/or with e-brake." Nothing in this file could see that: the whole
        /// CarController block is algebra over torque curves and gear ratios
        /// and never steps the solver, so a handbrake that did literally
        /// nothing below 0.3 m/s passed every test in it.
        ///
        /// <see cref="ParkedCarSim"/> puts the car on the 15% slope its own
        /// driveways are built at and drives the physics by hand. This owns the
        /// thresholds, the same way <see cref="TestPizzaCargo"/> owns
        /// PizzaCargoSim's — a harness that grades itself is a harness whose
        /// failure mode is a quiet edit to a number.
        ///
        /// THE CONTROL IS THE IMPORTANT ASSERTION. "It did not move" passes on
        /// a level slope, a car in the air and a solver that was never stepped;
        /// only "and this one DID" rules those out.
        /// </summary>
        static void TestParkedCarHolds()
        {
            Line("parked car:");
            ParkedCarSim.Reading[] r;
            try { r = ParkedCarSim.Run(); }
            catch (System.Exception e)
            {
                Check(false, "the parked-car sim runs", e.GetType().Name + ": " + e.Message);
                return;
            }
            foreach (var x in r)
            {
                bool control = x.name.StartsWith("nothing");
                Check(x.grounded, "\"" + x.name + "\" is standing on the slope");
                Check(control ? x.driftM > 1.0f : x.driftM < 0.10f,
                      control ? "...and with nothing on it, it rolls away (the control)"
                              : "...and \"" + x.name + "\" holds it still",
                      x.driftM.ToString("0.000") + " m in 6 s");
                // AND THE HOLD IS WHY. "It did not move" and "the parking hold
                // was engaged" are the same displacement and different bugs —
                // a car wedged on scenery, or one the solver never reached,
                // reports the first without the second. The control has to
                // fail this one too, or the flag means nothing.
                Check(x.parked != control,
                      control ? "...and the solver correctly did NOT think it was parked"
                              : "...because the parking hold is engaged, not by luck");
            }
        }

        /// <summary>
        /// EVERY TREE IS AN X FROM EVERY SIDE AND STANDS ON A TRUNK.
        ///
        /// "All trees need the x-pattern to simulate 3D. Some trees are still
        /// 2 dimensions and flat. Trees should also occupy space with their
        /// trunks, stopping a car if it drives into it." The builders had
        /// always planted crossed quads, drawn one side only — an X from a
        /// quarter of the compass, a flat card from half of it, nothing from
        /// the rest — and no tree in the game had a trunk; the pack trees on
        /// every forecourt had a collider across the whole crown instead.
        ///
        /// One scene of each kind of tree: a circuit's roadside trees and its
        /// station's pack trees, a stage's merged forest and its trunk table,
        /// the town's forecourt, and the pizzeria's street. The full sweep of
        /// every scene is PSX Racing/Audit Foliage.
        /// </summary>
        static void TestTreesAreXsWithTrunks()
        {
            Line("trees:");
            var log = new StringBuilder();
            var paths = new List<string>
            {
                "Assets/PSXRacing/Scenes/BlueRidge.unity",
                PSXRacingBuilder.TownScenePath,
                PizzeriaSceneBuilder.ScenePath,
            };
            int problems;
            try { problems = FoliageAudit.AuditScenes(paths, log) + FoliageAudit.AuditAtlases(log); }
            catch (System.Exception e)
            {
                Check(false, "the foliage audit runs", e.GetType().Name + ": " + e.Message);
                return;
            }
            foreach (var l in log.ToString().Split('\n'))
                if (l.Contains("FAIL") || l.Contains("MISSING") || l.Contains(FoliageAudit.KindsMark)) Line("    " + l.TrimEnd());
            Check(problems == 0,
                  "every tree is a model clear of the road and of walls, or two crossing cards drawn from both sides; on a trunk, with no collider across its crown",
                  problems + " problem row(s)");
        }

        /// <summary>
        /// A CAR THAT DRIVES INTO A TREE IS STOPPED BY IT.
        ///
        /// A collider in a scene file proves a collider exists, not that 100
        /// km/h of car is stopped by 30 cm of it — and a stage's trunks are
        /// not in the scene file at all: <see cref="TreeTrunks"/> stands them
        /// up round the cars at runtime. <see cref="TreeCrashSim"/> steps the
        /// solver into both kinds. The control — the same run with no tree —
        /// is the assertion that proves the others measured anything.
        /// </summary>
        static void TestTreesStopCars()
        {
            Line("trees stop cars:");
            TreeCrashSim.Reading[] r;
            try { r = TreeCrashSim.Run(); }
            catch (System.Exception e)
            {
                Check(false, "the tree crash sim runs", e.GetType().Name + ": " + e.Message);
                return;
            }
            foreach (var x in r)
            {
                bool control = x.name.Contains("control");
                Check(TreeCrashSim.Passed(x),
                      control ? "with no tree there the same car sails on past (the control)"
                              : "\"" + x.name + "\": the car does not pass through the trunk",
                      "reached z " + x.maxZ.ToString("0.0") + " of a trunk at " + x.trunkZ.ToString("0") +
                      ", " + x.endSpeed.ToString("0.0") + " m/s after" +
                      (x.droveThrough ? ", DROVE THROUGH" : ""));
                if (!control && x.name.StartsWith("stage"))
                    Check(x.liveTrunks > 0, "...and the stage's trunk was stood up in time, from two cells away");
            }
        }

        /// <summary>
        /// THE FOREST IS A FOREST, and its leaves are not air.
        ///
        /// "Trees in this game are too sparse" — a 13 m grid a driver looked
        /// straight through. The roadside band is a 7.5 m grid now, so a
        /// stage carries about twice the trees per kilometre it did (1,365);
        /// this pins the count from BELOW, so the next size scare cannot
        /// quietly thin it again without the test saying what was given up.
        /// And the table has to know which trees carry leaves down to the
        /// bumper, season by season: a maple in October does, the same cell in
        /// January is bare sticks and does not.
        /// </summary>
        static void TestForestIsThickAndHasBrush()
        {
            Line("the forest:");
            const string scene = "Assets/PSXRacing/Scenes/BlueRidge.unity";
            if (!System.IO.File.Exists(scene)) { Check(false, "BlueRidge is built"); return; }
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scene);
            // TWO TABLES since the PC forest (11-02): the stage's own ("Forest") and the fill that closes the band behind
            // it ("ForestFill"). Whichever Unity handed over first was all this looked at: 4,871 a km one month, 1,861 the next.
            var tables = Object.FindObjectsByType<TreeTrunks>(FindObjectsSortMode.None).Where(t => t.Count > 0).ToArray();
            var path = Object.FindFirstObjectByType<TrackPath>();
            Check(tables.Length > 0 && path != null, "the stage has a trunk table and a path");
            if (tables.Length == 0 || path == null) return;

            float km = Mathf.Max(path.TotalLength / 1000f, 0.1f);
            int all = tables.Sum(t => t.Count);
            bool filled = tables.Any(t => t.name == "ForestFill");
            // (12-24: 6,547 a km with the fill, 1,861 of them the stage's own)
            int floor = filled ? 5500 : 1700;
            Check(all / km >= floor, "at least " + floor.ToString("N0") + " trees per kilometre of road" + (filled ? ", the PC fill counted" : "") + " (it was 1,365)",
                  (all / km).ToString("0") + " per km, " + string.Join(" + ", tables.Select(t => t.name + " " + t.Count)) + " trees on " + km.ToString("0.0") + " km");

            int fall = 0, winter = 0, thin = 0, fat = 0;
            foreach (var table in tables)
            for (int i = 0; i < table.Count; i++)
            {
                if (table.BrushOf(i, (int)Season.Fall) > 0f) fall++;
                if (table.BrushOf(i, (int)Season.Winter) > 0f) winter++;
                float r = table.RadiusOf(i);
                if (r < TreeTrunks.MinRadius - 1e-4f) thin++;
                if (r > TreeTrunks.MaxRadius + 1e-4f) fat++;
            }
            Check(fall > all / 20, "in the fall dress some trees carry leaves down to the bumper",
                  fall + " of " + all);
            Check(winter < fall, "and fewer do in winter, when the hardwoods are bare", winter + " against " + fall);
            Check(thin == 0 && fat == 0, "every trunk is between a fence post and an old oak",
                  thin + " under " + TreeTrunks.MinRadius + " m, " + fat + " over " + TreeTrunks.MaxRadius + " m");

            int wide = 0, chunks = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.name.Contains("StageForest")) continue;
                chunks++;
                if (mf.sharedMesh.indexFormat != UnityEngine.Rendering.IndexFormat.UInt16) wide++;
            }
            Check(chunks > 0 && wide == 0, "forest chunks index in sixteen bits (half the index bytes of twice the trees)",
                  wide + " of " + chunks + " in thirty-two");
        }

        /// <summary>
        /// The paint does not glow, and the film grade is a switch.
        ///
        /// The pixels are tools/paint-glow-check.ps1's to judge (it needs a
        /// graphics device and this pass has none). What can be held here is
        /// the three decisions that made a white saloon a lamp — so that
        /// nobody "improves" the highlight back into a floodlight — and that
        /// the grade ships ON, comes OFF, and leaves a scene opened in the
        /// editor ungraded.
        /// </summary>
        /// <summary>The owner's authored tail lamps (2026-10-15): every lamp
        /// control map is named, imported and painted to his convention, lights
        /// only its model's tail lamps, and a car without one is untouched
        /// (CarLampMapCheck).</summary>
        static void TestLampControlMaps()
        {
            Line("lamp control maps:");
            CarLampMapCheck.Run(Check);
        }

        static void TestPaintAndFilmGrade()
        {
            Line("paint and film grade:");
            const string paintPath = "Assets/PSXRacing/Shaders/PSXCarPaint.shader";
            string paint = System.IO.File.Exists(paintPath) ? System.IO.File.ReadAllText(paintPath) : "";
            float Define(string name)
            {
                var m = System.Text.RegularExpressions.Regex.Match(paint, @"#define\s+" + name + @"\s+([0-9.]+)");
                return m.Success ? float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : float.NaN;
            }
            Check(Define("SUN_GLINT_POW") >= 100f,
                  "the sun in the paint is a glint, not a floodlight over every up-facing panel", Define("SUN_GLINT_POW"));
            Check(Define("PAINT_MAX") < 0.95f && Define("PAINT_TOE") < Define("PAINT_MAX"),
                  "the paint rolls off under 1.0, so a white car keeps its shape", Define("PAINT_MAX"));
            Check(Define("LAND_TOP") > 0.05f && Define("LAND_REFLECT") < 0.6f,
                  "a flank's grazing reflection is dark land, not a rim of sky", Define("LAND_TOP"));
            Check(Define("COAT_FMAX") <= 0.6f && Define("COAT_F0") <= 0.08f,
                  "lacquer reflects a few percent face-on", Define("COAT_F0"));
            // THE GT4 RETUNE (2026-10-15): the red Viper read gold because the
            // world went into the paint at 0.10 face-on / 0.62 at the edge,
            // ground colours and all. The paint keeps its livery; the glass is
            // the mirror.
            Check(Define("ENV_COAT_F0") <= 0.06f && Define("ENV_COAT_FMAX") <= 0.4f,
                  "with the world in it the paint keeps its livery: a few percent face-on, under 0.4 at the edge",
                  Define("ENV_COAT_F0") + " / " + Define("ENV_COAT_FMAX"));
            Check(Define("PAINT_LOW_KEEP") < 0.5f && Define("PAINT_UP_HI") > 0f,
                  "below the horizon the paint reflects dark grey ground, never the verge's colour", Define("PAINT_LOW_KEEP"));
            Check(Define("ENV_GLASS_F0") >= 3f * Define("ENV_COAT_F0") && Define("GLASS_CONTRAST") > 1f,
                  "the glass is the strong, high-contrast mirror", Define("ENV_GLASS_F0") + " / " + Define("GLASS_CONTRAST"));
            Check(Define("SILL_SKY") < 1f && Define("SILL_HI") > Define("SILL_LO"),
                  "the sills see less sky than the roof", Define("SILL_SKY"));
            Check(CarReflections.FaceResDesktop >= 256 && CarReflections.FaceResMobile <= 64,
                  "reflection faces 256 on desktop, 64 on phones", CarReflections.FaceResDesktop + " / " + CarReflections.FaceResMobile);
            foreach (var sh in new[] { "PSX/CarPaint", "PSX/Blit" })
            {
                var shader = Shader.Find(sh);
                Check(shader != null && !ShaderUtil.ShaderHasError(shader), sh + " compiles");
            }

            var blit = Shader.Find("PSX/Blit");
            Check(blit != null && blit.FindPropertyIndex("_Grade") >= 0, "PSX/Blit carries the grade");
            int graded = 0, mats = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/PSXRacing/Materials" }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || m.shader != blit) continue;
                mats++;
                if (m.HasProperty("_Grade") && m.GetFloat("_Grade") > 0.001f) graded++;
            }
            Check(mats > 0 && graded == 0,
                  "the saved display material is ungraded: the grade is the PLAYER'S switch, set at runtime",
                  graded + " of " + mats + " saved graded");

            // The owner's own PlayerPrefs live under this editor: put it back.
            bool was = FilmGradePrefs.Enabled;
            int stamp = FilmGradePrefs.Changed;
            FilmGradePrefs.Toggle();
            Check(FilmGradePrefs.Enabled != was && FilmGradePrefs.Changed == stamp + 1,
                  "FILM GRADE toggles, and says so to the display");
            Check(Mathf.Approximately(FilmGradePrefs.Amount, FilmGradePrefs.Enabled ? 1f : 0f), "OFF is the picture as it was");
            FilmGradePrefs.Enabled = was;
            Check(FilmGradePrefs.Enabled == was, "and the switch is left where it was found");
        }

        /// <summary>
        /// THE COLOUR PASS (C2-C4, 2026-09-29): one exposure and one tone
        /// curve, and the glow keyed on light sources. The pixels are
        /// tools\colour\colour-shots.ps1's to judge; what is held here is the
        /// arithmetic and the switches that make an interior bit-identical and
        /// the HUD no light source.
        /// </summary>
        static void TestOneToneCurve()
        {
            Line("one tone curve (colour pass):");
            // The exposure: only the hours the old shoulder compressed.
            float noon = TimeOfDay.ExposureFor(TimeOfDay.Noon, Weather.Clear);
            float snow = TimeOfDay.ExposureFor(TimeOfDay.Noon, Weather.Snow);
            Check(noon > 0.55f && noon < 1f, "a clear noon is exposed down (the old shoulder's own gain on a sunlit road)", noon.ToString("0.000"));
            Check(snow > noon && snow < 1f, "a snowy noon less so", snow.ToString("0.000"));
            foreach (int h in new[] { TimeOfDay.Dusk, TimeOfDay.Night })
                Check(Mathf.Approximately(TimeOfDay.ExposureFor(h, Weather.Clear), 1f) && TimeOfDay.DayFillFor(h, Weather.Clear) == 1f,
                      TimeOfDay.At(h).name + " is exposed at exactly 1, its sky fill whole", TimeOfDay.ExposureFor(h, Weather.Clear));
            // THE LOW SUN (2026-10-02, "Dawn and Sunset still struggle with that
            // very strong white, washed out filter lighting"): the fill cut,
            // NOT re-anchored - still exposed at exactly 1, so nothing at
            // either hour gets lighter.
            foreach (int h in new[] { TimeOfDay.Dawn, TimeOfDay.Sunset })
            {
                Check(Mathf.Approximately(TimeOfDay.ExposureFor(h, Weather.Clear), 1f)
                      && Mathf.Abs(TimeOfDay.DayFillFor(h, Weather.Clear) - TimeOfDay.LowSunFill) < 1e-5f
                      && TimeOfDay.DayFillFor(h, Weather.Rain) > 0.9f,
                      TimeOfDay.At(h).name + " is exposed at exactly 1 with the low sun's fill cut (rain keeps nearly all of it)",
                      TimeOfDay.DayFillFor(h, Weather.Clear).ToString("0.00") + " / rain " + TimeOfDay.DayFillFor(h, Weather.Rain).ToString("0.00"));
                var lsLit = TimeOfDay.Lit(h, Weather.Clear, 0f, out _, out _);
                Color lsNow = TimeOfDay.SkyAmbientFor(lsLit), lsOld = TimeOfDay.SkyAmbientFor(TimeOfDay.At(h));
                Check(lsNow.r < lsOld.r && lsNow.g < lsOld.g && lsNow.b < lsOld.b && lsLit.sunIntensity <= TimeOfDay.At(h).sunIntensity,
                      TimeOfDay.At(h).name + ": the shade darker, the sun no stronger (nothing lighter)",
                      lsNow.g.ToString("0.000") + " vs " + lsOld.g.ToString("0.000"));
            }
            // The real path, a city's skyglow included (the review's gate caught
            // a first cut that anchored before it: city nights 8 codes dark).
            foreach (int h in new[] { TimeOfDay.Dusk, TimeOfDay.Night })
                foreach (float urban in new[] { 0f, 0.6f, 1f })
                    Check(Mathf.Abs(TimeOfDay.ExposureFor(h, Weather.Clear, urban) - 1f) < 1e-5f,
                          TimeOfDay.At(h).name + " in a city (urban " + urban + ") is exposed at exactly 1",
                          TimeOfDay.ExposureFor(h, Weather.Clear, urban));
            float rain = TimeOfDay.ExposureFor(TimeOfDay.Noon, Weather.Rain);
            Check(rain > snow && rain <= 1.1f, "a rainy noon, under cloud, is exposed least of the three", rain.ToString("0.000"));
            // HARSH SUN (review): the sky's fill cut under a high hard sun,
            // the exposure re-anchored so the sunlit road keeps its light.
            foreach (int h in new[] { TimeOfDay.Morning, TimeOfDay.Noon, TimeOfDay.Afternoon })
                foreach (var w in new[] { Weather.Clear, Weather.Snow, Weather.Rain })
                {
                    TimeOfDay.HarshSunCheck(h, w, out float sunNow, out float sunOld, out float shNow, out float shOld);
                    Check(sunNow <= sunOld * 1.01f && sunNow >= sunOld * 0.97f,
                          TimeOfDay.At(h).name + " " + w + ": a sunlit road keeps its light (the owner's colours: never lighter, at most 3% darker)",
                          sunNow.ToString("0.000") + " vs " + sunOld.ToString("0.000"));
                    Check(shNow <= shOld + 1e-4f, TimeOfDay.At(h).name + " " + w + ": the shade is never lighter",
                          shNow.ToString("0.000") + " vs " + shOld.ToString("0.000"));
                }
            TimeOfDay.HarshSunCheck(TimeOfDay.Noon, Weather.Clear, out float nSun, out _, out float nSh, out float nShOld);
            Check(nSh < 0.8f * nShOld, "a clear noon's shade is darker than it was (harsh sun)", nSh.ToString("0.000") + " vs " + nShOld.ToString("0.000"));
            Check(nSun / Mathf.Max(nSh, 1e-4f) >= 5f, "a clear noon's raw sun:shade on a road is at least 5 (the plan's harsh sun)",
                  (nSun / Mathf.Max(nSh, 1e-4f)).ToString("0.00"));
            // C13: a snowy day's road is slush, not a mirror.
            Check(TimeOfDay.WetnessFor(TimeOfDay.Noon, Weather.Snow) <= 0.15f + 1e-5f
                  && TimeOfDay.WetnessFor(TimeOfDay.Night, Weather.Snow) >= 0.35f - 1e-5f,
                  "a snowy noon's road is damp (0.15), a snowy night's wet (0.35) (C13)",
                  TimeOfDay.WetnessFor(TimeOfDay.Noon, Weather.Snow) + " / " + TimeOfDay.WetnessFor(TimeOfDay.Night, Weather.Snow));
            // Every shader that ends in the curve has it, and compiles.
            foreach (var sh in new[] { "PSX/Lit", "PSX/LitTransparent", "PSX/CarPaint", "PSX/Water", "PSX/Sky", "PSX/Decal",
                                       "PSX/Glow", "PSX/Halo", "PSX/Beam", "PSX/Rain", "PSX/Splash", "PSX/Blit", "PSX/Lens", "PSX/Shadow", "PSX/ZoneLine" })
            {
                var s = Shader.Find(sh);
                Check(s != null && !ShaderUtil.ShaderHasError(s), sh + " compiles with the colour pass");
            }
            string tone = System.IO.File.Exists("Assets/PSXRacing/Shaders/PSXTone.cginc")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Shaders/PSXTone.cginc") : "";
            Check(tone.Contains("if (_PSXToneOn < 0.5) return c;"), "the curve is an exact no-op with the tone off (every interior)");
            // The HUD writes no emitter mask.
            var hud = HudOnTop.Material;
            Check(hud != null && hud.HasProperty("_ColorMask") && hud.GetInt("_ColorMask") == 14,
                  "the HUD draws RGB only (a glyph is not a light source)", hud != null ? hud.GetInt("_ColorMask") : -1);
            // An interior (no hour applied) keeps the old picture: the switches
            // are never serialized, so no scene can carry them on.
            foreach (var f in new[] { "tone", "exposure", "adapt", "emitKey", "gradeSun", "dayFill" })
            {
                var fi = typeof(PSXGlobals).GetField(f);
                Check(fi != null && fi.IsNotSerialized, "PSXGlobals." + f + " is never serialized (TimeOfDay.Apply's alone)");
            }
            TestColourPassLightsAndEye();
        }

        /// <summary>
        /// THE COLOUR PASS, STEP 4 (C5-C12): the low beam, the tail lamps, the
        /// lit particles, the HUD's edge, the eye's adaptation and the owner's
        /// two open choices. The pictures are tools\colour\colour-shots.ps1's
        /// (-Sets beam,fx,look) and colour_stats.py's (beam, fx, hud); what is
        /// held here is the arithmetic and the switches.
        /// </summary>
        static void TestColourPassLightsAndEye()
        {
            Line("colour pass - lights, particles, HUD edge, eye:");
            // C5/C6: a beam dimmer than the old 2.0 raw push, glints kept, a
            // 5 W tail lamp under a street lamp's pool and the brake above it.
            Check(CarLights.BeamIntensity > 0.1f && CarLights.BeamIntensity <= 1.0f,
                  "the low beam's plateau is measured, not the old 2.0 (C5; 0.90 at night since the dark-night retune)", CarLights.BeamIntensity);
            // The night beam and its albedo floor are NIGHT only: every hour
            // that runs headlights with the sun still up (sunset, dawn) keeps
            // the reviewed day beam exactly, and the floor's gate is 0 there.
            for (int h = 0; h < TimeOfDay.Count; h++)
            {
                if (h == TimeOfDay.Dusk || h == TimeOfDay.Night) continue;
                float nf = TimeOfDay.NightFor(h);
                Check(Mathf.Approximately(CarLights.BeamIntensityFor(nf), CarLights.BeamIntensityDay) && CarLights.BeamNight(nf) == 0f,
                      "a sun-up hour (" + TimeOfDay.At(h).name + ") keeps the day beam and no albedo floor",
                      CarLights.BeamIntensityFor(nf) + " / " + CarLights.BeamNight(nf));
            }
            Check(Mathf.Approximately(CarLights.BeamIntensityFor(TimeOfDay.NightFor(TimeOfDay.Night)), CarLights.BeamIntensity)
                  && CarLights.BeamNight(TimeOfDay.NightFor(TimeOfDay.Night)) == 1f,
                  "the night hour takes the whole night beam and the whole albedo floor");
            Check(CarLights.GlintIntensity > CarLights.BeamIntensity, "the lamps' glints stay a light source's brightness");
            Check(CarLights.TailLampDim < CarLights.TailLampBrake && CarLights.TailLampBrake <= 0.6f,
                  "5 W tail lamps: dim under brake, brake at most 0.6 (C6)",
                  CarLights.TailLampDim + " / " + CarLights.TailLampBrake);
            string head = System.IO.File.Exists("Assets/PSXRacing/Shaders/PSXHeadlights.cginc")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Shaders/PSXHeadlights.cginc") : "";
            Check(head.Contains("#define BEAM_NEAR_TO") && head.Contains("#define BEAM_SPILL") && !head.Contains("t * sqrt(t);"),
                  "the headlight include is the flat plateau with a spill lobe, not t*sqrt(t)");
            string litBeam = System.IO.File.Exists("Assets/PSXRacing/Shaders/PSXLit.shader")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Shaders/PSXLit.shader") : "";
            Check(head.Contains("_PSXHeadNight;") && head.Contains("float PSXBeamAlbedoGain(")
                  && head.Contains("up * _PSXHeadNight;")
                  && litBeam.Contains("float beamGain = PSXBeamAlbedoGain(tex.rgb, N);")
                  && litBeam.Contains("float3 light = (sunAmb + (headD * beamGain + "),
                  "PSX/Lit's beam reads a dark road at the night albedo floor, gated by _PSXHeadNight");
            string lights = System.IO.File.Exists("Assets/PSXRacing/Scripts/CarLights.cs")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Scripts/CarLights.cs") : "";
            Check(lights.Contains("Halogen.linear * bi"), "the beams are pushed as LINEAR light, as the street lamps are");
            // C7: the smoke and the snow are lit; the marks are not.
            var decal = Shader.Find("PSX/Decal");
            Check(decal != null && decal.FindPropertyIndex("_Lit") >= 0, "PSX/Decal has the lit-particle switch");
            var smoke = AssetDatabase.LoadAssetAtPath<Material>("Assets/PSXRacing/Materials/TireSmoke.mat");
            var marks = AssetDatabase.LoadAssetAtPath<Material>("Assets/PSXRacing/Materials/SkidMark.mat");
            if (smoke != null) Check(smoke.GetFloat("_Lit") > 0.5f, "the tyre smoke is lit by the scene (C7)");
            if (marks != null) Check(marks.GetFloat("_Lit") < 0.5f, "the tyre marks are not (a dark mark stays dark)");
            // C9: a HUD label's one-sided Shadow becomes the all-round edge.
            var go = new GameObject("SelfTestHudText", typeof(RectTransform));
            try
            {
                go.AddComponent<UnityEngine.UI.Text>();
                go.AddComponent<UnityEngine.UI.Shadow>();
                HudOnTop.OutlineText(go);
                var sh = go.GetComponent<UnityEngine.UI.Shadow>();
                Check(sh is HudTextEdge, "a HUD label's drop shadow becomes the all-round edge (C9)", sh != null ? sh.GetType().Name : "none");
                // The edge must not allocate per rebuild (the race clock is
                // rebuilt every frame): one warm-up, then zero bytes.
                if (sh is HudTextEdge edge)
                {
                    var t = go.GetComponent<UnityEngine.UI.Text>();
                    t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    t.text = "1'23\"456";
                    var vh = new UnityEngine.UI.VertexHelper();
                    for (int k = 0; k < 24; k++) { vh.AddVert(new Vector3(k, 0f, 0f), Color.white, Vector2.zero); }
                    for (int k = 0; k + 2 < 24; k += 3) vh.AddTriangle(k, k + 1, k + 2);
                    var probe = new UnityEngine.UI.VertexHelper();
                    edge.ModifyMesh(vh);
                    void Rebuild()
                    {
                        probe.Clear();
                        for (int v = 0; v < 24; v++) probe.AddVert(new Vector3(v, 0f, 0f), Color.white, Vector2.zero);
                        for (int v = 0; v + 2 < 24; v += 3) probe.AddTriangle(v, v + 1, v + 2);
                        edge.ModifyMesh(probe);
                    }
                    Rebuild();   // the probe's own lists warm up too
                    try
                    {
                        long before = System.GC.GetAllocatedBytesForCurrentThread();
                        for (int k = 0; k < 20; k++) Rebuild();
                        long grew = System.GC.GetAllocatedBytesForCurrentThread() - before;
                        // The old edge threw away a 600-vertex list a rebuild:
                        // about 60 KB each, 1.2 MB over these twenty.
                        Check(grew < 65536, "the HUD edge allocates nothing per rebuild once warm (the race clock rebuilds every frame)",
                              grew + " bytes over 20 rebuilds");
                    }
                    catch (System.Exception e) { Line("  (allocation probe unavailable: " + e.GetType().Name + ")"); }
                    vh.Dispose(); probe.Dispose();
                }
            }
            finally { Object.DestroyImmediate(go); }
            // Review (2026-09-29): the always-visible MENU button is a smoked
            // box with the HUD's edge (it lives on its own overlay canvas that
            // HudOnTop never sees), and every WebGL build brings the snow
            // grounds to the snow turf (a -SkipScenes publish ships C8 too).
            string pause = System.IO.File.Exists("Assets/PSXRacing/Scripts/PauseMenu.cs")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Scripts/PauseMenu.cs") : "";
            Check(pause.Contains("DarkenMenuButton(menuBtn)") && pause.Contains("HudOnTop.AddOutline"),
                  "the MENU button is a dark box with the HUD's text edge (legible at noon)");
            string build = System.IO.File.Exists("Assets/PSXRacing/Editor/PSXBuildWebGL.cs")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Editor/PSXBuildWebGL.cs") : "";
            Check(build.Contains("PSXRacingBuilder.RedressSnowGrounds()"), "every WebGL build redresses the snow grounds (C8 ships on any publish)");
            var snowTint = PSXRacingBuilder.SnowGroundTint;
            Check(snowTint.r > 0.75f && snowTint.r < 0.95f && snowTint.b >= snowTint.r,
                  "the snow turf is worn a little under white, a breath of blue (its texture off the tone curve's shoulder)", snowTint.ToString());
            string lens = System.IO.File.Exists("Assets/PSXRacing/Shaders/PSXLens.shader")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Shaders/PSXLens.shader") : "";
            string litSrc = System.IO.File.Exists("Assets/PSXRacing/Shaders/PSXLit.shader")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Shaders/PSXLit.shader") : "";
            Check(lens.Contains("#define DIRT_SRC_MIN      0.25") && litSrc.Contains("#define WIN_EMIT           0.25"),
                  "lit windows stay under the lens dirt's emitter band (no grime rings over a lit tower)");
            // C10: the eye.
            Check(Mathf.Approximately(ExposureAdapt.TargetFor(1f, 1f), 1f), "an open sky by day: the eye at 1");
            Check(Mathf.Approximately(ExposureAdapt.TargetFor(0f, 0f), 1f), "a roof at night: the eye at 1 (a tunnel at night is its lamps)");
            float roofed = ExposureAdapt.TargetFor(0f, 1f);
            Check(roofed > 2f && roofed <= ExposureAdapt.MaxGain + 1e-4f, "a roof by day opens the eye, at most +1.26 stops", roofed);
            float fillNoon = TimeOfDay.DayFillFor(TimeOfDay.Noon, Weather.Clear);
            float roofedCut = ExposureAdapt.TargetFor(0f, 1f, fillNoon), openCut = ExposureAdapt.TargetFor(1f, 1f, fillNoon);
            Check(Mathf.Abs(roofedCut * fillNoon - roofed) < 1e-3f && Mathf.Approximately(openCut, 1f)
                  && Mathf.Approximately(ExposureAdapt.TargetFor(0f, 1f, 1f), roofed),
                  "under a roof the eye also opens by the harsh sun's fill (a tunnel keeps its light), in the open it does not",
                  roofedCut.ToString("0.00") + " at fill " + fillNoon.ToString("0.00"));
            float in2 = ExposureAdapt.Step(1f, roofed, 2f), out1 = ExposureAdapt.Step(roofed, 1f, 1f);
            Check(in2 > 2f, "two seconds into a tunnel the eye has opened (readable)", in2.ToString("0.00"));
            Check(out1 < 1.1f, "a second after the exit it has closed again (the bloom settles)", out1.ToString("0.00"));
            // C11 shipped ON (owner, 2026-10-01: "D", a night-sized daylight
            // cut); C12 still waits for his yes.
            Check(LookChoices.SunLiftDefault && !LookChoices.CoolNightDefault,
                  "G1 ships ON (the owner's D) and cool darks ship OFF until he says yes");
            // the skyline pass's sky A/B (2026-10-29): a global look change, OFF until he picks it
            Check(!LookChoices.ClearDayDefault, "the clear-day sky A/B ships OFF until the owner says yes");
            Check(System.Text.RegularExpressions.Regex.IsMatch(
                      System.IO.File.Exists("Assets/PSXRacing/Shaders/PSXBlit.shader") ? System.IO.File.ReadAllText("Assets/PSXRacing/Shaders/PSXBlit.shader") : "",
                      @"#define GRADE_SUN_LIFT_CUT\s+0\.80"),
                  "a clear sunlit hour cuts the matte lift by the night's share (0.80), not G1's original half");
            Check(TimeOfDay.GradeSunFor(TimeOfDay.Noon, Weather.Clear) == 1f && TimeOfDay.GradeSunFor(TimeOfDay.Noon, Weather.Snow) == 1f
                  && TimeOfDay.GradeSunFor(TimeOfDay.Noon, Weather.Rain) == 0f && TimeOfDay.GradeSunFor(TimeOfDay.Noon, Weather.Fog) == 0f
                  && TimeOfDay.GradeSunFor(TimeOfDay.Dusk, Weather.Clear) == 0f,
                  "G1's lift fade is keyed on a clear or snowy sunlit hour only");
            // The low sun (2026-10-02): dawn and sunset topped up to the same
            // 80% the day and the night take (night end + sun end = 1).
            foreach (int h in new[] { TimeOfDay.Dawn, TimeOfDay.Sunset })
                Check(Mathf.Abs(TimeOfDay.GradeSunFor(h, Weather.Clear) + TimeOfDay.GradeNightFor(h) - 1f) < 1e-5f
                      && TimeOfDay.GradeSunFor(h, Weather.Rain) == 0f,
                      TimeOfDay.At(h).name + " clear: the matte floor cut 80% like noon and night (rain keeps its veil)",
                      TimeOfDay.GradeSunFor(h, Weather.Clear));
            string blit = System.IO.File.Exists("Assets/PSXRacing/Shaders/PSXBlit.shader")
                ? System.IO.File.ReadAllText("Assets/PSXRacing/Shaders/PSXBlit.shader") : "";
            Check(blit.Contains("if (_PSXGradeSun > 0.0)"), "and at 0 it is a branch not taken: the signed-off grade bit for bit");
        }

        static void TestPizzaCargo()
        {
            Line("pizza cargo:");
            const string dir = "Assets/PSXRacing/Resources/PizzaCargo/";

            var box = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "pizza_box.prefab");
            Check(box != null, "the box is baked (run the scene build)");
            if (box == null) return;

            Vector3 bs = PrefabSize(box);
            Check(bs.y <= bs.x && bs.y <= bs.z,
                  "the box is FLAT, not on its edge", bs.ToString("0.000"));
            float w = Mathf.Max(bs.x, bs.z);
            Check(Mathf.Abs(w - PizzaCargoBaker.BoxWidthM) < 0.02f,
                  "and it is a pizza box rather than a coffee table",
                  w.ToString("0.000") + " m");
            Check(bs.y > 0.01f && bs.y < 0.12f, "with a box's thickness", bs.y.ToString("0.000"));

            // NOTHING THE RUNTIME LOADS IS PINK. The shipped pizzas were drawn
            // with Unity's error shader: the sandbox's scene build re-baked
            // these prefabs against materials whose GUIDs it had just minted,
            // and a later additive copy put the source's months-old prefabs
            // back over them, pointing at GUIDs that no longer existed. A
            // missing material loads as a NULL slot, which is what this counts.
            foreach (var resDir in new[] { dir, "Assets/PSXRacing/Resources/CityProps/" })
            {
                int slots = 0, broken = 0; string firstBroken = "";
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { resDir.TrimEnd('/') }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) continue;
                    foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials)
                        {
                            slots++;
                            if (m != null && m.shader != null && m.shader.name != "Hidden/InternalErrorShader") continue;
                            broken++;
                            if (firstBroken.Length == 0) firstBroken = System.IO.Path.GetFileNameWithoutExtension(path) + "/" + r.name;
                        }
                }
                Check(slots > 0 && broken == 0, "every material slot in " + resDir + " resolves to a real shader",
                      broken + " broken of " + slots + (broken > 0 ? ", first " + firstBroken : ""));
            }

            // Every topping the order can roll has to exist, or a delivery
            // hands the player an empty box and nothing says why.
            int missing = 0; string firstMissing = "";
            for (int i = 0; i < PSXRacing.PizzaCargoBakerNames.ToppingCount; i++)
            {
                var t = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "pizza_top_" + i + ".prefab");
                if (t == null) { missing++; if (firstMissing.Length == 0) firstMissing = "pizza_top_" + i; }
            }
            Check(missing == 0, "every topping an order can roll is baked",
                  missing == 0 ? PSXRacing.PizzaCargoBakerNames.ToppingCount + " toppings" : firstMissing);

            var pizza = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "pizza_top_0.prefab");
            if (pizza != null)
            {
                Vector3 ps = PrefabSize(pizza);
                Check(ps.y <= ps.x && ps.y <= ps.z, "the pizza is flat too", ps.ToString("0.000"));
                Check(Mathf.Max(ps.x, ps.z) < w,
                      "and it FITS IN THE BOX",
                      Mathf.Max(ps.x, ps.z).ToString("0.000") + " in " + w.ToString("0.000"));
            }

            // The order. Never empty, never longer than the stack the pizzeria
            // scene actually builds, and never naming a topping that was not
            // baked.
            int lo = int.MaxValue, hi = 0; bool badIndex = false;
            for (int i = 0; i < 400; i++)
            {
                var o = LifeRules.RollOrderToppings(LifeRules.MaxOrderBoxes);
                lo = Mathf.Min(lo, o.Length); hi = Mathf.Max(hi, o.Length);
                foreach (int t in o)
                    if (t < 0 || t >= PSXRacing.PizzaCargoBakerNames.ToppingCount) badIndex = true;
            }
            Check(lo >= 1, "an order is never empty", lo);
            Check(hi <= LifeRules.MaxOrderBoxes, "and never taller than the carried stack", hi);
            Check(hi > lo, "and the size varies", lo + ".." + hi);
            Check(!badIndex, "every box names a topping that exists");

            // The grade runs off the SIMULATION when there is one, and the
            // override has to actually override — the damage tally passed in
            // here says "spotless" while the cargo says "ruined", and the cargo
            // is the one that must win.
            int venue = 0;
            for (int t = 0; t < TrackCatalog.Count; t++)
                if (!TrackCatalog.At(t).city) { venue = t; break; }
            float par = LifeRules.DeliveryParSeconds(venue);
            var byDamage = LifeRules.ScoreDelivery(100, venue, par, 0f, 0);
            var bySim = LifeRules.ScoreDelivery(100, venue, par, 0f, 0, cargoCondition: 0.1f);
            Check(byDamage.tip > 0 && bySim.refused,
                  "a ruined cargo overrides a clean damage score",
                  byDamage.tip + " vs refused=" + bySim.refused);
            var simFine = LifeRules.ScoreDelivery(100, venue, par, 90f, 4, cargoCondition: 1f);
            Check(!simFine.refused && simFine.tip == byDamage.tip,
                  "and an intact cargo survives a wrecked car", simFine.tip);

            // ---- the bottles are right side out --------------------------
            //
            // "These bottles look hollow like they're missing a side." They
            // were inside out: the pack places them with a negative scale, the
            // exporter baked that mirror into the vertices without turning the
            // triangles back round, and a renderer that culls back faces drew
            // the inside of the far wall. The baker refuses one now
            // (PizzaCargoBaker.InsideOut); this holds the refusal itself to
            // account — a guard that cannot tell a cube from a cube turned
            // inside out would pass every bottle it was ever shown — and then
            // asks it of the four meshes that actually ship.
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var good = probe.GetComponent<MeshFilter>().sharedMesh;
                var bad = Object.Instantiate(good);
                var tris = bad.triangles;
                for (int i = 0; i + 2 < tris.Length; i += 3)
                { int swap = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = swap; }
                bad.triangles = tris;
                Check(!PizzaCargoBaker.InsideOut(good) && PizzaCargoBaker.InsideOut(bad),
                      "the inside-out test passes a cube and fails the same cube with its faces reversed");
                Object.DestroyImmediate(bad);
                Object.DestroyImmediate(probe);

                int bottles = 0, hollow = 0;
                for (int v = 0; v < PSXRacing.PizzaCargoBakerNames.BottleVariants; v++)
                {
                    var prefab = Resources.Load<GameObject>(PSXRacing.PizzaCargoBakerNames.BottleVariant(v));
                    if (prefab == null) continue;
                    foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue;
                        bottles++;
                        if (PizzaCargoBaker.InsideOut(mf.sharedMesh)) hollow++;
                    }
                }
                Check(bottles == PSXRacing.PizzaCargoBakerNames.BottleVariants && hollow == 0,
                      "every baked 2 litre bottle is a closed shape facing OUT, not a shell seen from inside",
                      bottles + " bottle meshes, " + hollow + " inside out");
            }

            // ---- the simulation itself, driven ---------------------------
            //
            // Three questions in order: does it sit still, does it survive a
            // corner, does a crash actually hurt it. All three fail silently and
            // catastrophically — a stack that explodes at rest refuses every
            // delivery in the game and nothing in the log says why.
            var sim = PizzaCargoSim.Run(shoot: false);
            Check(sim.built && sim.boxes == 3, "a three-box cargo stands up", sim.boxes);
            if (!sim.built) return;
            Check(sim.atRest > 0.995f,
                  "a parked car does not damage its own cargo", sim.atRest.ToString("0.000"));
            // THE PIZZA FITS IN ITS BOX. Its collider was 0.517 m across in a
            // 0.41 m box and four millimetres into the floor — sized in the
            // box's local units and used as metres — and because a shut box's
            // pizza has that collider switched OFF, every check in this suite
            // passed over it. It only ever showed as what happened next: a box
            // opens, the solver finds a body overlapping four walls and a
            // floor, and the pizza leaves by the roof. Read here while it is
            // still disabled, which is the state it hid in.
            Check(sim.pizzaWidthOverBox > 0.5f && sim.pizzaWidthOverBox < 0.9f,
                  "every pizza's collider is narrower than the box it is in",
                  sim.pizzaWidthOverBox.ToString("0.00") + " of the box");
            Check(sim.pizzaFloorClearM > -0.0005f && sim.pizzaFloorClearM < 0.006f,
                  "and stands on the box's floor, not in it",
                  (sim.pizzaFloorClearM * 1000f).ToString("0.0") + " mm");
            // A hard corner on a STOCK seat is allowed to cost a little now —
            // the box slides into the door card, and a lid held shut does not
            // spill — but it must not cost the order. The old assertion that it
            // cost NOTHING was true because friction was 0.95 and nothing short
            // of a crash moved a box, which is the bug the owner reported.
            // RE-PINNED 2026-09-07 with honest friction (PatchFrictionScale):
            // this reading carries the spin before it, and a spin plus a
            // corner on a bench now costs 0.11-0.17 — measured 0.89, 0.83,
            // 0.83, 0.83 across four builds of the model — which is exactly
            // SlamWear's own arithmetic for a box arriving at the bolster at
            // a metre a second. It was 0.90 when the solver was quietly
            // doubling the cloth's grip. A quarter is the margin; the order
            // is lost at 0.25.
            Check(sim.afterCorner > 0.75f,
                  "one hard corner on a stock seat costs at most a little",
                  sim.afterCorner.ToString("0.000"));
            // The case that was actually reported: "the top pizza fell off on the
            // first turn even though I didn't wreck". The smooth corner above
            // passed the whole time — the difference is the SIGNAL, so this one
            // is the same corner with a real road's noise on it. A clean lap must
            // arrive with a clean load.
            // (Re-pinned with afterCorner: the rough road costs nothing beyond
            // the corner — 0.89, 0.82, 0.82, 0.82 — because a shut box only
            // wears by slamming and a load already pinned against the
            // bolster by the corner has nowhere to gather speed.)
            Check(sim.afterRough > 0.75f,
                  "and a hard corner on a ROUGH road still does not lose it",
                  sim.afterRough.ToString("0.000"));
            // BRAKING, IN TWO HALVES. The pan is tilted, so forward and sideways
            // come apart: a FIRM stop (0.7 g, the most that ordinary driving
            // asks) has to be free on every seat or the job is a game about not
            // braking; a PANIC stop (1.0 g for a second and a half) is allowed
            // to cost something on a flat stock seat — a pizza on a real seat
            // does go on the floor in one — and must not lose the order.
            // As a DELTA. The absolute number carries the corners before it,
            // and a stop that cost nothing was failing on a corner's wear.
            Check(sim.firmStopCost < 0.01f,
                  "a firm stop costs nothing", "cost " + sim.firmStopCost.ToString("0.000"));
            // A SEAT promise since the owner's real-size stock seat: its 0.39 m
            // cushion is shorter than a 0.41 m box and has no bolsters, so
            // whether a 1 g stop puts the stack on the floor depends on where
            // the corners before it left the stack — 0.39 to 0.87 across four
            // builds of unchanged cargo code. Refusal still needs a HIT.
            SeatCheck(sim.afterBraking > 0.55f,
                  "a panic stop on a stock seat does not lose the order",
                  sim.afterBraking.ToString("0.000"));
            // As a delta, like the firm stop: the absolute number carried the
            // rough corner's wear and failed a knock that cost four percent.
            // RE-PINNED 2026-09-07: with honest friction a 3 m/s knock — an
            // eleven km/h bump — slides the stack a quarter of a metre into
            // the bottles and puts the TOP box's nose over the front edge,
            // and that costs 0.16-0.22 (four builds: 0.16, 0.22, 0.21, 0.22).
            // Twice the old 0.12 was measured against doubled grip. A third
            // is the ceiling: still well short of the crash's half, still
            // an order that arrives.
            SeatCheck(sim.knockCost < 0.35f,
                  "and a 3 m/s knock jostles it rather than losing it",
                  "cost " + sim.knockCost.ToString("0.000"));
            Check(sim.afterCrash < sim.afterRough - 0.05f,
                  "but hitting a wall does", sim.afterCrash.ToString("0.000") +
                  " after " + sim.afterRough.ToString("0.000"));

            // ---- a whole run, and nothing hit ----------------------------
            //
            // "My pizza was refused even though I didn't wreck. I also beat the
            // delivery time by 2:15. Zero tip should be reserved for a late
            // delivery or damaged delivery."
            //
            // Every assertion above stops after one event, and the note on the
            // first of them did the arithmetic without drawing the conclusion:
            // a corner on a stock bench costs 0.15, "the order is lost at
            // 0.25". Wear was a plain sum, so corner six lost it — every box
            // shut, upright and on the seat — and a head-on scored better than
            // a clean run up a mountain. Two checks, because the rule lives in
            // two places. The first is the relation between the constants,
            // which is what would silently break if either were retuned. The
            // second drives it: forty rough corners, firm stops, no impact.
            Check(PizzaCargo.WorstUncrashedCondition >= LifeRules.PizzaRuinedCondition + 0.30f,
                  "a box still shut on the seat can never be near the refusal line, however it was driven",
                  PizzaCargo.WorstUncrashedCondition.ToString("0.00") + " vs refused at " +
                  LifeRules.PizzaRuinedCondition.ToString("0.00"));
            // AND THE RULE ITSELF, which is the part that cannot be left to a
            // physics rig: the forty-corner run ended with every box on the
            // seat in one build and two in the footwell in the next. Whatever
            // the cargo says, an order is refused only if something was HIT.
            var untouched = LifeRules.ScoreDelivery(100, venue, par * 0.6f, 0f, 0,
                                                    cargoCondition: 0f, hitSomething: false);
            Check(!untouched.refused && untouched.tip > 0,
                  "a driver who hit nothing is never refused, whatever state the boxes are in",
                  "tip " + untouched.tip + " of 100, refused=" + untouched.refused);
            var crashed = LifeRules.ScoreDelivery(100, venue, par * 0.6f, 0f, 0,
                                                  cargoCondition: 0f, hitSomething: true);
            Check(crashed.refused && crashed.tip == 0,
                  "and one who crashed it into that state still is",
                  "tip " + crashed.tip + ", refused=" + crashed.refused);
            var lateClean = LifeRules.ScoreDelivery(100, venue, par * 3f, 0f, 0,
                                                    cargoCondition: 1f, hitSomething: false);
            Check(!lateClean.refused && lateClean.tip > 0 && lateClean.tip < 50,
                  "a late box in perfect condition is tipped small, not refused", lateClean.tip);
            // THE EDIBLE SHARE (owner, 2026-10-02: "tip should be proportional
            // to how much of the order is still consumable", over a $0 RUINED
            // tip with the order's one pizza in its box on the seat).
            var inBox = LifeRules.ScoreDelivery(100, venue, par, 0f, 0, cargoCondition: 0.05f,
                                                hitSomething: true, consumable: 1f);
            var whole = LifeRules.ScoreDelivery(100, venue, par, 0f, 0, cargoCondition: 1f,
                                                hitSomething: true, consumable: 1f);
            Check(!inBox.refused && inBox.tip >= Mathf.RoundToInt(whole.tip * LifeRules.EdibleWorstMult) - 1,
                  "a pizza still in its box is never refused and keeps at least half its share, however knocked about",
                  "tip " + inBox.tip + " vs " + whole.tip + " intact");
            Check(LifeRules.OrderLabel(inBox, 1) != "RUINED",
                  "and the HUD does not call a pizza in its box RUINED", LifeRules.OrderLabel(inBox, 1));
            var twoOfThree = LifeRules.ScoreDelivery(100, venue, par, 0f, 0, cargoCondition: 1f,
                                                     hitSomething: true, consumable: 2f / 3f);
            Check(!twoOfThree.refused && Mathf.Abs(twoOfThree.tip - whole.tip * 2f / 3f) <= 1f &&
                  LifeRules.OrderLabel(twoOfThree, 3) == "1 PIZZA LOST",
                  "two pizzas of three still in their boxes are paid two thirds, and one is named lost",
                  twoOfThree.tip + " of " + whole.tip + ", '" + LifeRules.OrderLabel(twoOfThree, 3) + "'");
            var noneHit = LifeRules.ScoreDelivery(100, venue, par, 0f, 0, cargoCondition: 0f,
                                                  hitSomething: true, consumable: 0f);
            var noneUnhit = LifeRules.ScoreDelivery(100, venue, par, 0f, 0, cargoCondition: 0f,
                                                    hitSomething: false, consumable: 0f);
            Check(noneHit.refused && noneHit.tip == 0 && !noneUnhit.refused && noneUnhit.tip > 0,
                  "nothing edible after a hit is refused; with nothing hit it is still paid the quarter",
                  "hit " + noneHit.tip + ", unhit " + noneUnhit.tip);
            var lostInTown = LifeRules.ScoreDelivery(100, venue, par, 0f, 0, cargoCondition: 1f,
                                                     hitSomething: true, consumable: 1f, carryConsumable: 0.5f);
            Check(Mathf.Abs(lostInTown.consumable - 0.5f) < 0.001f,
                  "a pizza lost on the drive across town counts against the run", lostInTown.consumable);
            if (sim.extended)
            {
                Check(sim.runImpacts == 0, "the forty-corner run hits nothing", sim.runImpacts);
                Check(sim.runWorstKeptBox >= PizzaCargo.WorstUncrashedCondition - 0.001f,
                      "forty hard corners: no box that kept its lid and its seat is below SHAKEN",
                      sim.runWorstKeptBox.ToString("0.000") + " (" + sim.runBoxesDisturbed +
                      " of the three did not keep both; order " + sim.afterRun.ToString("0.000") + ")");
                var early = LifeRules.ScoreDelivery(100, venue, par * 0.6f, 0f, 0,
                                                    cargoCondition: sim.afterRun,
                                                    hitSomething: sim.runImpacts > 0);
                Check(!early.refused && early.tip >= 25,
                      "so that run, early and uncrashed, is tipped and not refused",
                      "tip " + early.tip + " of 100, refused=" + early.refused);
            }

            // ---- the handbrake 180 ---------------------------------------
            //
            // "I pull the ebrake for a 180 turn at 80mph and the boxes barely
            // move." They did not, because the seat's own motion in a spin —
            // flung outward at omega-squared-r — was not modelled, and the
            // centre of mass alone reads a spin as a gentle sweep of the same
            // 0.8 g the tyres are scrubbing. Asserted on DISPLACEMENT, because
            // that is the complaint: the bottom box has to visibly go.
            //
            // Asserted on the LADDER'S stock run, not the main run's. The main
            // cargo carries two bottles, and the scrub at the start of a spin
            // is braking, which topples the standing one — onto the stack,
            // where two kilos of cola on a 1.2 kg box triples its friction and
            // pins it. The notes on BuildBottle warned about exactly that
            // interaction; a spin is simply a case that did not exist when
            // they were written. The per-tier run has no bottles and starts
            // centred, so its number is the manoeuvre and nothing else.
            // ON ONE BOX, on the stock seat: "especially when just one pizza
            // box is in the seat". A single box has nothing on it to pin it,
            // so it is the load that moves first and furthest, and the one the
            // complaint was about. (In a three-box stack the bottom box is
            // pinned under the other two and the harness reading it as "0.00 m"
            // was measuring the wrong box.)
            bool haveSingle = sim.singleSlide != null &&
                              sim.singleSlide.Length == PizzaCargo.Seats.Length;
            //
            // Four centimetres is a tenth of the box's own width — plainly
            // visible on the Pizza Cam — and the RATIO below is the claim that
            // matters: the bench has to throw it several times as far as the
            // bucket, or the seat is not an upgrade.
            float stockOneBox = haveSingle ? sim.singleSlide[0] : 0f;
            float topOneBox = haveSingle ? sim.singleSlide[sim.singleSlide.Length - 1] : 1f;
            Check(stockOneBox > 0.04f,
                  "a handbrake 180 visibly throws a lone box across a stock seat",
                  stockOneBox.ToString("0.000") + " m (three-box stack, most-moved box: " +
                  (sim.tierSlideSpin != null ? sim.tierSlideSpin[0].ToString("0.00") : "?") + " m)");
            SeatCheck(stockOneBox > topOneBox * 3f,
                  "and at least three times as far as the race seat lets it go",
                  stockOneBox.ToString("0.000") + " m vs " + topOneBox.ToString("0.000") + " m");

            // ---- the seat ladder ------------------------------------------
            //
            // Five seats, sold on the promise that each holds the load better
            // than the last. Judged on the ONE-BOX spin, because that is the
            // clean signal: a stack buries the differences between seats under
            // its own internal friction, and its bottom box does not move on
            // any seat. Monotone rung by rung with a hair of tolerance for the
            // solver, and the top rung has to DELIVER — hold the box still,
            // and cost less than the bench — or the promise is that the
            // dearest seat is merely no worse.
            if (haveSingle)
            {
                int n = sim.singleSlide.Length;
                bool monotone = true;
                for (int t = 1; t < n; t++)
                    if (sim.singleSpin[t] < sim.singleSpin[t - 1] - 0.03f) monotone = false;
                SeatCheck(monotone,
                      "every seat holds a lone box through a spin at least as well as the one below it");
                // NOT "still" any more. The owner, with his buckets in: "the
                // pizza boxes should fit comfortably between the bolsters, but
                // still have enough room to move side to side". So the top
                // seat's promise is that the box goes no further than its
                // bolsters let it — the room the ladder gives it, and a
                // centimetre for the solver — while the ratio above keeps it
                // a third of the bench's slide.
                var top = PizzaCargo.SeatAt(n - 1);
                float room = top.bolsterHalf - PizzaCargo.BolsterSlabHalf - 0.205f;
                SeatCheck(sim.singleSlide[n - 1] < room + 0.01f,
                      "and the race seat stops it at its bolsters",
                      sim.singleSlide[n - 1].ToString("0.000") + " m in " + room.ToString("0.000") +
                      " m of room, vs " + sim.singleSlide[0].ToString("0.00") + " m on the stock seat");
                Check(sim.singleSpin[n - 1] >= sim.singleSpin[0],
                      "and it costs no more than the stock seat did",
                      sim.singleSpin[n - 1].ToString("0.000") + " vs " +
                      sim.singleSpin[0].ToString("0.000"));
                for (int t = 0; t < n; t++)
                    Line("  .. one box, seat " + t + " " + PizzaCargo.Seats[t].name +
                         ": spin " + sim.singleSpin[t].ToString("0.00") +
                         " (slid " + sim.singleSlide[t].ToString("0.00") + " m)");
            }
            else Check(false, "the one-box seat ladder was simulated");

            // The three-box stack per seat, for the record and for the panic
            // stop, which the one-box case does not run.
            if (sim.tierSpin != null && sim.tierSpin.Length == PizzaCargo.Seats.Length)
            {
                int n = sim.tierSpin.Length;
                SeatCheck(sim.tierBraking[n - 1] > 0.95f,
                      "and the race seat holds a three-box order through a panic stop",
                      sim.tierBraking[n - 1].ToString("0.000"));
                for (int t = 0; t < n; t++)
                    Line("  .. three boxes, seat " + t + " " + PizzaCargo.Seats[t].name +
                         ": corner " + sim.tierCorner[t].ToString("0.00") +
                         "  spin " + sim.tierSpin[t].ToString("0.00") +
                         " (" + sim.tierSlideSpin[t].ToString("0.00") + " m)" +
                         "  panic stop " + sim.tierBraking[t].ToString("0.00"));
            }
            else Check(false, "the seat ladder was simulated");


            // ---- and it has to MOVE ----------------------------------------
            //
            // Every check above is a condition number, and a condition number
            // cannot see the thing that was actually reported: "I drove into a
            // wall full speed and the bottom pizza barely moved, even side to
            // side. I had to flip the car over to get it out of the seat."
            //
            // It was true, and every test here passed while it was true. The
            // bolsters stood 3.5 cm off a box's own edges, so the bottom box was
            // in a jig — perfectly safe, perfectly still, and reading 1.00
            // through everything. A cargo simulation whose whole purpose is
            // being watched has to be asserted on DISPLACEMENT as well as on
            // damage, or "nothing happens" is indistinguishable from "nothing
            // went wrong".
            Check(sim.bottomSlideRough > 0.05f,
                  "a hard corner on a real road visibly slides the bottom box",
                  sim.bottomSlideRough.ToString("0.00") + " m");

            Check(sim.bottomSlideCrash > 0.15f,
                  "and a wall at 80 km/h throws it, not just the top one",
                  sim.bottomSlideCrash.ToString("0.00") + " m");

            // ---- AND THE SAME THING SIDEWAYS (2026-09-08) -----------------
            //
            // The check above is fed a pure FORWARD jolt, and forward the seat
            // is open by design, so 0.15 m passes easily. Sideways the seat is
            // walled at 36 cm and a box is 41 cm wide, so 0.15 m is close to
            // the whole envelope — and NOTHING in this suite had ever read a
            // displacement after a lateral jolt at all. That is exactly the
            // gap the next report fell through: "I slammed full speed into a
            // wall with the passenger side of the car and the pizza boxes
            // barely moved. I'm not sure the bottom box moved at all."
            //
            // Two separate claims, so two assertions. The MINIMUM says every
            // box felt it — the stock bolster used to stand at the bottom
            // box's own mid-height and catch that one alone while the two
            // above rode over it. The MAXIMUM says the load crossed the seat.
            // Floors are provisional on this pass and are set well under the
            // geometric ceiling (0.155 m to the door card), to be re-pinned
            // from the harness the way the block below describes.
            Check(sim.sideSlideMin > 0.04f,
                  "a wall at 80 km/h on the PASSENGER SIDE moves every box, the bottom one included",
                  sim.sideSlideMin.ToString("0.000") + " m");
            Check(sim.sideSlideMax > 0.09f,
                  "and throws the load across the seat, not a centimetre of it",
                  sim.sideSlideMax.ToString("0.000") + " m");

            // ---- the shut box, the head-on, the tumble (2026-09-07) --------
            //
            // Two reports, one screenshot: "the pizza clips through the box,
            // eventually breaking through and sitting on top of the box" and
            // "I crashed head first into a wall and the pizza flew off but
            // the box still sat there". Both were true and every check above
            // passed while they were, because nothing here ever read a shut
            // box's pizza against its home, no case ever ran ONE box into a
            // wall, and the escape test could not see UP. A shut box's pizza
            // is a child of the box now — not a body — and only Open() makes
            // it one; these are the assertions that keep it so, and the ones
            // that say a wall moves the box.
            //
            // PINNED 2026-09-07 from the harness. The harness is DETERMINISTIC
            // for a given build of the model (three runs of the same code
            // agreed on every line) and CHAOTIC across builds (a change to
            // the tray's rotation path in the last float bit moved the crash
            // from 0.39 to 0.09), so each floor is about half the smallest
            // reading over the four builds of this pass and each ceiling is
            // comfortably above the largest. Never loosen to pass.
            //
            // ShutHomeErrorMaxM: how far a SHUT box's pizza may be from where
            // it was packed. Composed in the box's own frame, it is zero to
            // float precision by construction (measured 0.0000 in every run);
            // a millimetre catches a pizza that has become a body again
            // without catching solver noise.
            const float ShutHomeErrorMaxM = 0.001f;
            // HeadOnThrowMinM: how far forward a lone box must go on a stock
            // seat when the car loses 15 m/s. Measured 0.34, 1.05, 0.54, 1.11
            // bare and 0.57-0.69 with the bottle, every one FLOOR; the
            // LeftSeat check beside it is the one that says "off the front",
            // this one says it went.
            const float HeadOnThrowMinM = 0.15f;
            // SixGStopMinM: the acceleration channel alone — a 6 g stop the
            // responder never classified — must still move a lone box.
            // Measured 1.99, 1.93, 1.97 (all the way down the footwell to the
            // bulkhead) and 0.41 (propped on the front edge); FLOOR every
            // time.
            const float SixGStopMinM = 0.20f;
            // (TumblePizzaOutMinM is gone. It was a 6 mm floor on how far the
            // pizza slides inside a box turned onto its lid, pinned from ONE
            // reading of 13 mm — against the file's own rule, which asks for
            // half the smallest over several builds. Three builds of this pass
            // measured 13 mm, 2 mm and -1 mm: a box that ends up lying flat has
            // its mouth on the cushion and 18 mm of interior to rattle in, so
            // where the pizza settles in there is solver noise and no positive
            // floor is honest. What IS the same every time is whether the lid
            // coming off made the pizza a body at all — PizzaCargo.PizzaLoose,
            // asserted below. Not loosened to pass: replaced with the invariant
            // the case was reaching for.)
            // HoldLeanSlideMaxM / SlipLeanSlideMinM: the friction calibration
            // itself. A lone box on the stock bench rolled to 30 degrees
            // must not move (measured 0.000, every run) and rolled to 40 must
            // slide to the bolster (0.110, 0.110, 0.109 — the 11 cm of travel
            // the bolster allows, so this one is bounded by geometry, not
            // chaos). The cloth's 0.7 lets go at 35; the solver was holding
            // it to 50 until PizzaCargo.PatchFrictionScale.
            const float HoldLeanSlideMaxM = 0.08f /* measured 0.000, 0.030 and (2026-09-28, after a full reimport) 0.052 across builds - deterministic per build, chaotic across; the 40-degree case slides 0.109-0.110, so 0.08 still separates hold from slip with room either side */;
            const float SlipLeanSlideMinM = 0.05f;
            // RollBackYMinM: after a roll to 70 and back, the box's y offset
            // from where it was placed. It is -0.010 to -0.012 at rest on the
            // pan and -0.14 for a box the pan has been swept through (the
            // whip that PizzaCargo.MaxTiltRateDeg exists for).
            const float RollBackYMinM = -0.04f;

            Check(sim.extended, "the shut-box, head-on and tumble cases ran");
            if (sim.extended)
            {
                // S7. Integrity: read after a side jolt, a 4.5 g push, a kerb,
                // a crest, the rough road and a wall, on one box and on three.
                Check(sim.shutViolations == 0,
                      "a shut box never lets its pizza out — side jolt, 4.5 g push, kerb, crest, rough road, wall",
                      sim.shutViolations);
                Check(sim.shutMaxHomeError < ShutHomeErrorMaxM,
                      "and the pizza stays exactly where it was packed",
                      sim.shutMaxHomeError.ToString("0.0000") + " m");

                // S8. The owner's configuration: one box, stock seat, a wall.
                SeatCheck(sim.oneBoxCrashZ > HeadOnThrowMinM,
                      "a head-on that costs the car 15 m/s throws a lone box off the front of a stock seat",
                      sim.oneBoxCrashZ.ToString("0.00") + " m");
                SeatCheck(sim.oneBoxCrashLeftSeat, "into the footwell",
                      sim.oneBoxCrashOpened ? "opened" : "still shut");
                SeatCheck(sim.oneBoxCrashBottleZ > HeadOnThrowMinM,
                      "and a bottle parked in front of it does not save it",
                      sim.oneBoxCrashBottleZ.ToString("0.00") + " m");
                SeatCheck(sim.oneBoxCrashBottleLeftSeat, "into the footwell, bottle and all",
                      sim.oneBoxCrashBottleOpened ? "opened" : "still shut");
                Check(sim.oneBoxSixGZ > SixGStopMinM,
                      "a 6 g stop the responder never sees still moves a lone box",
                      sim.oneBoxSixGZ.ToString("0.00") + " m" +
                      (sim.oneBoxSixGLeftSeat ? " (floor)" : " (seat)"));

                // S9. The lid opens on tilt past LidOpenTiltDeg and only then
                // is there a pizza the solver can move. The box is turned BY
                // HAND (PizzaCargo.TurnBoxOver): no roll of the seat tumbles
                // a box on a bench — the ridge is a stop above a floor-level
                // centre of mass and the door card rolls with the seat — and
                // the roll case that used to say "tumbled" was measuring the
                // harness whipping the pan through the box.
                Check(!sim.tumbleControlOpened,
                      "a box turned to ten degrees short of the lid angle and read once is still shut");
                Check(sim.tumbleOpened, "a box turned onto its lid opens");
                // NOTE: this is nearly implied by the line above — Open()
                // always calls Release() — and it is deliberately all that is
                // left. It replaced a 6 mm floor on how far the pizza slides
                // inside an inverted box, and that floor was pinned from ONE
                // reading of 13 mm against the file's own rule of half the
                // smallest over several builds; three builds of this pass read
                // 13 mm, 2 mm and -1 mm. A box lying flat has its mouth on the
                // cushion and 18 mm of interior to rattle in, so no positive
                // floor there is honest. The case proves the lid comes off and
                // the pizza becomes a body; it does not prove a distance, and
                // it no longer claims to.
                Check(sim.tumbleEscaped || sim.tumblePizzaLoose,
                      "and its pizza is loose in the solver, not still packed",
                      (sim.tumbleEscaped ? "escaped, " : "") +
                      sim.tumbleOffFloor.ToString("0.000") + " m off the floor, " +
                      sim.tumbleHomeError.ToString("0.000") + " m from home");
                // The seat's roll, as the controls it always was. To 70 and
                // back over fifteen frames — a car down off two wheels — the
                // box slides to the ridge, lies flat, rides the pan home: shut,
                // ON the pan, packed. Held at 45: shut and packed.
                Check(!sim.rollOpened, "a roll to 70 degrees and back does not open a box on the bench");
                Check(!sim.rollGrounded && sim.rollY > RollBackYMinM,
                      "and brings it home ON the pan, not under it",
                      "y " + sim.rollY.ToString("0.000") + " m" + (sim.rollGrounded ? ", FLOOR" : ""));
                Check(sim.rollHomeError < ShutHomeErrorMaxM,
                      "with the pizza where it was packed",
                      sim.rollHomeError.ToString("0.0000") + " m");
                Check(!sim.leanOpened, "and a 45 degree lean does not open it");
                Check(sim.leanHomeError < ShutHomeErrorMaxM,
                      "or move the pizza inside it",
                      sim.leanHomeError.ToString("0.0000") + " m");
                // S9a. The friction, as the two leans either side of 35.
                Check(sim.holdLeanSlideM < HoldLeanSlideMaxM,
                      "a lone box on the stock bench holds a 30 degree lean",
                      "slid " + sim.holdLeanSlideM.ToString("0.000") + " m");
                Check(sim.slipLeanSlideM > SlipLeanSlideMinM,
                      "and slides at 40 — the cloth's 0.7 lets go at 35, not 50",
                      "slid " + sim.slipLeanSlideM.ToString("0.000") + " m");

                // S9b. THE LID IS HINGED. "Pizza box lids just pop off. They
                // should be hinged on like a real pizza box, never falling off.
                // They can flip open or fold backwards, but not just pop off
                // like a container lid." It popped off because Open() cut it
                // loose on purpose: re-parented, given a body, shoved. Now it
                // hangs from a pivot on the box's rear edge from the frame the
                // box is built, and opening a box only unlatches it.
                //
                // The first check is the rule, tallied at every reading in the
                // suite. The rest are case 11 — a lone box at rest, its lid
                // thrown up by hand — which is the one corner of this harness
                // that is NOT chaotic across builds: one degree of freedom on
                // a box that is not moving. So it is pinned on angles.
                Check(sim.lidsOff == 0,
                      "a lid is never found off its box, anywhere in the suite", sim.lidsOff);
                Check(sim.lidFlapPeakDeg > 15f && sim.lidFlapPeakDeg < 85f,
                      "a gently popped lid flaps UP on its hinge, short of upright",
                      sim.lidFlapPeakDeg.ToString("0.0") + " deg");
                Check(sim.lidFlapEndDeg < 2f,
                      "and falls shut again", sim.lidFlapEndDeg.ToString("0.0") + " deg");
                Check(sim.lidFlapWasLoose && sim.lidFlapRepacked,
                      "its pizza is a body while the lid is up and packed again once it is down",
                      (sim.lidFlapWasLoose ? "" : "never released; ") +
                      (sim.lidFlapRepacked ? "" : "still a body at the end"));
                Check(sim.lidThrownEndDeg > 85f,
                      "a hard pop with room behind the box carries the lid over and it STAYS open",
                      sim.lidThrownEndDeg.ToString("0.0") + " deg");
                Check(sim.oneBoxCrashLidPeakDeg > 20f,
                      "and a box thrown off the seat by a wall has its lid swing open on the way",
                      sim.oneBoxCrashLidPeakDeg.ToString("0.0") + " deg");

                // S10. The screenshot, asserted impossible everywhere.
                Check(sim.pizzaOnShutBox == 0,
                      "a pizza is never found on top of a shut box, anywhere in the suite",
                      sim.pizzaOnShutBox);

                // And never INSIDE the seat. The owner's screenshot of a box
                // drawn through the professional bucket's cushion: an
                // integrity check, not a seat-shape one — no model makes it
                // right for cardboard to occupy upholstery. A centimetre and a
                // half: the screenshot was 5-7 cm; a box that has slid off the
                // stack and leans on the stock seat's rounded edge under two
                // more boxes rests 8 mm in, which is contact, not clipping.
                Check(sim.seatSinkM < 0.015f,
                      "no box or bottle is ever sunk into a seat, on any seat",
                      sim.seatSinkM.ToString("0.000") + " m" +
                      (sim.seatSinkM > 0f ? " (worst on " + PizzaCargo.Seats[sim.seatSinkStage].name + ")" : ""));
            }

            Line("  .. " + sim.detail);
        }

        static Vector3 PrefabSize(GameObject prefab)
        {
            var probe = (GameObject)Object.Instantiate(prefab);
            probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var rs = probe.GetComponentsInChildren<MeshRenderer>(true);
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.zero, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            Object.DestroyImmediate(probe);
            return b.size;
        }

        /// <summary>
        /// The renderer the player actually gets.
        ///
        /// PSXGlobals.vertexSnap is a SERIALISED field, so turning the default
        /// off in code changes nothing about a scene that was baked before that
        /// — the old `true` is sitting in the .unity file, and the only thing
        /// that clears it is a rebuild. The failure mode is silent and
        /// venue-shaped: one circuit nobody rebuilt keeps jittering while every
        /// other one is clean, which reads as that TRACK being broken.
        ///
        /// Worth an assertion for a second reason too. Every preview tool in
        /// this project forces _PSXSnap to 0 before it shoots, so no screenshot
        /// pass can ever catch this — the tools were showing a renderer the game
        /// did not have. See PSXGlobals.vertexSnap.
        /// </summary>
        static void TestVertexSnapOff()
        {
            Line("renderer:");
            int found = 0, jittering = 0, missing = 0, overrun = 0, wasted = 0;
            string names = "", overruns = "", wastes = "";
            foreach (var entry in PSXRacingBuilder.SceneOrder())
            {
                if (!System.IO.File.Exists(entry)) { missing++; continue; }
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                    entry, UnityEditor.SceneManagement.OpenSceneMode.Additive);

                // The scene's OWN roots, not FindFirstObjectByType — this opens
                // additively, so a type search would happily answer out of
                // whatever scene the runner already had loaded and certify a
                // scene it never looked at.
                PSXRacing.PSXGlobals globals = null;
                Camera lens = null;
                bool hourly = false;
                foreach (var go in scene.GetRootGameObjects())
                {
                    var g = go.GetComponentInChildren<PSXRacing.PSXGlobals>(true);
                    if (g != null && globals == null) globals = g;
                    // Does this scene's fog get REWRITTEN at runtime? Only
                    // RaceHandoffApplier applies an hour, and it is on the
                    // drivable worlds (the circuits, the stages, Charlotte, the
                    // town, the home street) and not on the walk-in rooms,
                    // which keep the band they were baked with. Checking a
                    // garage against noon's 355 m is checking it against a
                    // table it never reads.
                    if (!hourly && go.GetComponentInChildren<PSXRacing.RaceHandoffApplier>(true) != null)
                        hourly = true;
                    foreach (var c in go.GetComponentsInChildren<Camera>(true))
                    {
                        // The WORLD lens, not the one that blits the finished
                        // framebuffer to the screen: OutputCamera draws a quad
                        // and keeps Unity's default 1000 m plane, which says
                        // nothing about how far this venue can see.
                        if (c.name == "PSXCamera" && lens == null) lens = c;
                    }
                }
                if (globals != null)
                {
                    found++;
                    if (globals.vertexSnap)
                    {
                        jittering++;
                        names += (names.Length > 0 ? ", " : "") +
                                 System.IO.Path.GetFileNameWithoutExtension(entry);
                    }
                    // THE FOG HAS TO CLOSE BEFORE THE FAR PLANE. The band and
                    // the plane are two numbers baked by two different lines of
                    // the builder, and they have to agree or the edge of the
                    // world is visible: fog short of the plane leaves geometry
                    // popping into a clear distance, and a plane short of the
                    // fog throws away terrain that is being drawn and then
                    // painted over. Both halves have been true here — the
                    // stages closed 364 m early until the band went to 4.0x.
                    //
                    // Measured at NOON, the longest of the seven hours: a saved
                    // scene carries the band it was baked in (sunset), and the
                    // runtime multiplies the same fogScale through whichever
                    // hour the handoff picks, so noon is the case that has to
                    // fit. Only for the scenes that actually read that table.
                    if (lens != null && hourly && globals.fogFar > 0f)
                    {
                        float scale = Mathf.Max(0.01f, globals.fogScale);
                        float longest = TimeOfDay.At(TimeOfDay.Noon).fogFar * scale;
                        if (longest > lens.farClipPlane + 0.5f)
                        {
                            overrun++;
                            overruns += (overruns.Length > 0 ? ", " : "") +
                                        System.IO.Path.GetFileNameWithoutExtension(entry) +
                                        " (" + longest.ToString("0") + " > " +
                                        lens.farClipPlane.ToString("0") + ")";
                        }
                        else if (longest < lens.farClipPlane * 0.80f)
                        {
                            wasted++;
                            wastes += (wastes.Length > 0 ? ", " : "") +
                                      System.IO.Path.GetFileNameWithoutExtension(entry) +
                                      " (" + longest.ToString("0") + " of " +
                                      lens.farClipPlane.ToString("0") + ")";
                        }
                    }
                }
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, false);
            }
            Check(missing == 0, "every scene in the order is built", missing + " missing");
            Check(found > 0, "scenes carry a PSXGlobals to check", found);
            Check(jittering == 0, "no scene ships with vertex snapping on",
                  jittering == 0 ? "all " + found + " clean" : names);
            Check(overrun == 0, "no drivable scene's fog closes past its own far plane at noon",
                  overrun == 0 ? "all inside" : overruns);
            Check(wasted == 0, "and none of them draws a fifth of its distance in flat fog",
                  wasted == 0 ? "all within 20% of the plane" : wastes);
        }

        /// <summary>
        /// What the BUILT scenes carry at the edge of the tarmac, per venue,
        /// against the kerb policy TestTracks pins: the right texture, a
        /// per-venue material (the shared Materials/Kerb.mat is the trap
        /// where the last venue built repaints every other), the road layer
        /// on anything that grips, and on a street venue the ramp collider
        /// that is NOT the drawn face — plus its two numbers, and the drop
        /// across the forecourt driveway on the pad side only.
        ///
        /// Opened additively and read off the scene's OWN roots, never
        /// FindFirstObjectByType, for the reason TestVertexSnapOff gives.
        /// Also the one place StreetKerb.png's importer is asserted: a
        /// texture that misses ConfigureTextureImporters ships bilinear and
        /// mipmapped, and the first thing a mip averages away is a 2 px
        /// joint.
        ///
        /// And, while each scene is open, the roadside beyond the kerb
        /// (<see cref="CheckRoadside"/>) — one open per venue, not two.
        /// </summary>
        static void TestKerbBuild()
        {
            Line("kerbs and roadsides:");
            var imp = AssetImporter.GetAtPath(PSXRacingBuilder.StreetKerbTexPath) as TextureImporter;
            Check(imp != null, "StreetKerb.png is drawn by GenerateTrackTextures",
                  PSXRacingBuilder.StreetKerbTexPath);
            if (imp != null)
                Check(imp.filterMode == FilterMode.Point && !imp.mipmapEnabled && imp.maxTextureSize <= 256,
                      "StreetKerb.png imports point-filtered, no mips, <= 256",
                      imp.filterMode + "/" + (imp.mipmapEnabled ? "mips" : "no mips") + "/" + imp.maxTextureSize);

            int missing = 0;
            foreach (var t in TrackCatalog.Scened)
            {
                if (t.city) continue;            // no centreline, no kerb
                string scenePath = "Assets/PSXRacing/Scenes/" + t.id + ".unity";
                if (!System.IO.File.Exists(scenePath)) { missing++; continue; }
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                    scenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
                try
                {
                    Transform trackRoot = null;
                    foreach (var go in scene.GetRootGameObjects())
                        if (go.name == "Track") { trackRoot = go.transform; break; }
                    Check(trackRoot != null, t.id + " has a Track root");
                    if (trackRoot == null) continue;

                    var style = PSXRacingBuilder.KerbStyleFor(t);
                    bool street = style == PSXRacingBuilder.KerbStyle.Street;
                    string wantTex = street ? "StreetKerb"
                                   : style == PSXRacingBuilder.KerbStyle.Racing ? "Kerb"
                                   : PSXRacingBuilder.VergeTextureNameFor(t);
                    // The forecourt is planned on padSide = +1, i.e. KerbR;
                    // its presence in the scene is what says a drop is owed.
                    bool hasPad = false;
                    foreach (var tr in trackRoot.GetComponentsInChildren<Transform>(true))
                        if (tr.name == "GasStation") { hasPad = true; break; }

                    // A beach built with the Coast & Dunes sand (12-03; its marker is in the scene) wears that sand on
                    // the verge too, not the theme's own.
                    if (style == PSXRacingBuilder.KerbStyle.Verge && PSXRacingBuilder.BeachVenueId(t.id) &&
                        scene.GetRootGameObjects().Any(g => g.GetComponentsInChildren<Transform>(true).Any(x => x.name == "BeachDress")))
                        wantTex = PSXRacingBuilder.BeachSandName;

                    foreach (var name in new[] { "KerbL", "KerbR" })
                    {
                        string tag = t.id + " " + name;
                        var kerb = trackRoot.Find(name);
                        Check(kerb != null, tag + " exists");
                        if (kerb == null) continue;
                        var mr = kerb.GetComponent<MeshRenderer>();
                        var mf = kerb.GetComponent<MeshFilter>();
                        var mc = kerb.GetComponent<MeshCollider>();
                        var mat = mr != null ? mr.sharedMaterial : null;
                        var tex = mat != null ? mat.mainTexture : null;
                        Check(mat != null && mat.name == t.id + "_Kerb",
                              tag + " wears its own kerb material, not the shared Kerb.mat",
                              mat != null ? mat.name : "none");
                        Check(tex != null && tex.name == wantTex, tag + " is textured " + wantTex,
                              tex != null ? tex.name : "none");
                        Check((kerb.gameObject.layer == 8) == (style != PSXRacingBuilder.KerbStyle.Verge),
                              tag + " is on the Road layer exactly when it grips", kerb.gameObject.layer);
                        Check(mc != null && mc.sharedMesh != null && mf != null && mf.sharedMesh != null,
                              tag + " draws a mesh and carries a collider");
                        if (mc == null || mc.sharedMesh == null || mf == null || mf.sharedMesh == null) continue;

                        if (!street)
                        {
                            Check(mc.sharedMesh == mf.sharedMesh, tag + " flat strip collides on the mesh it draws");
                            continue;
                        }

                        string suffix = name == "KerbL" ? "L" : "R";
                        Check(mc.sharedMesh != mf.sharedMesh && mc.sharedMesh.name == t.id + "_KerbCollMesh" + suffix,
                              tag + " collides on its own ramp mesh, not the drawn face", mc.sharedMesh.name);
                        // Three verts per station, A / R / D: the rise is D-A,
                        // the ramp vertex R sits StreetKerbRamp out from A.
                        var v = mc.sharedMesh.vertices;
                        Check(v.Length % 3 == 0 && v.Length >= 6, tag + " ramp mesh is three verts per station", v.Length);
                        float maxRise = float.MinValue, minRise = float.MaxValue, worstRamp = 0f;
                        for (int i = 0; i + 2 < v.Length; i += 3)
                        {
                            float rise = v[i + 2].y - v[i].y;
                            maxRise = Mathf.Max(maxRise, rise);
                            minRise = Mathf.Min(minRise, rise);
                            Vector3 run = v[i + 1] - v[i]; run.y = 0f;
                            worstRamp = Mathf.Max(worstRamp, Mathf.Abs(run.magnitude - PSXRacingBuilder.StreetKerbRamp));
                        }
                        Check(Mathf.Abs(maxRise - PSXRacingBuilder.StreetKerbHeight) < 0.001f,
                              tag + " stands StreetKerbHeight at its tallest", maxRise.ToString("0.000"));
                        Check(worstRamp < 0.001f, tag + " ramp vertex lies StreetKerbRamp from the tarmac edge",
                              worstRamp.ToString("0.0000"));
                        // Dropped across the driveway on the forecourt side,
                        // and ONLY there — the far side has no drive to drop
                        // for, and a drop there would be a hole in the curb.
                        bool wantDrop = hasPad && name == "KerbR";
                        Check(wantDrop ? minRise < 0.001f : minRise > PSXRacingBuilder.StreetKerbHeight - 0.001f,
                              tag + (wantDrop ? " is dropped across the forecourt driveway"
                                              : " runs unbroken (no driveway on this side)"),
                              minRise.ToString("0.000"));
                    }

                    CheckRoadside(t, trackRoot);
                }
                finally
                {
                    UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, false);
                }
            }
            Check(missing == 0, "every circuit scene was there to read its kerb", missing + " missing");
        }

        // ---------------------------------------------------------------
        //  THE ROADSIDE: how a road meets the ground, and where it is railed
        // ---------------------------------------------------------------
        /// <summary>CollisionResponder.LandingNormalDot (0.7, private there):
        /// a contact whose normal is nearer horizontal than this is a crash,
        /// not a landing — to the car, a wall.</summary>
        const float WallNormalY = 0.7f;
        /// <summary>Slack on a designed grade read back off world vertices. A
        /// mountain stage stands 2 km up and several km out, where a float32
        /// is good to a few tenths of a millimetre, and the shortest ribbon
        /// step is 10 cm.</summary>
        const float GradeSlack = 0.005f;
        /// <summary>Where the clear zone ends, metres past the tarmac edge:
        /// the 0.9 m strip, the stage's 0.2 m paved shoulder (StageShoulderM,
        /// private to PSXRacingBuilder.Stage.cs), then RoadsideRules.ClearZoneM.
        /// A circuit's run-off meets its wall well inside it.</summary>
        static float ClearZoneEndE => PSXRacingBuilder.KerbWidth + 0.2f + RoadsideRules.ClearZoneM;
        /// <summary>The deck test BuildBridges and PlanStageRoadside share
        /// (PSXRacingBuilder.DeckBlendMin, private there).</summary>
        const float DeckBlendMin = 0.001f;
        /// <summary>How far past a stage's tarmac edge a deck station's rail
        /// is looked for: the obstacle audit's edge-profile reach. The stone's
        /// collider face stands 1.1 m out, flared as far as a rock toe (2.94 m)
        /// where an approach run hands over to a cut.</summary>
        const float StageRailReachM = 8f;

        /// <summary>
        /// THE CONTRACT ITSELF (RoadsideRules), before anything built to it.
        /// Every builder and every audit reads that one table, so a constant
        /// nudged out of order there moves the whole game's roadside at once
        /// and no single scene check would say which number did it. These are
        /// the orderings the design depends on, and the two mountable-curb
        /// ramps measured against them.
        /// </summary>
        static void TestRoadsideRules()
        {
            Line("roadside rules:");
            Check(RoadsideRules.EdgeDropM > 0f && RoadsideRules.EdgeDropM < RoadsideRules.EdgeDropFailM
                  && RoadsideRules.EdgeDropFailM <= RoadsideRules.CarClearanceFloorM,
                  "the inch at the edge sits under its ceiling, and the ceiling under the lowest body clearance",
                  RoadsideRules.EdgeDropM + " < " + RoadsideRules.EdgeDropFailM + " <= " + RoadsideRules.CarClearanceFloorM);
            Check(RoadsideRules.RecoverableSlope < RoadsideRules.SteepestRecoverableSlope
                  && RoadsideRules.SteepestRecoverableSlope < RoadsideRules.TraversableSlope
                  && RoadsideRules.BackSlope <= RoadsideRules.TraversableSlope,
                  "slopes run recoverable < steepest recoverable < traversable, and a backslope is no steeper");
            Check(RoadsideRules.ToeTuckM / RoadsideRules.ToeTuckRunM <= RoadsideRules.SteepestRecoverableSlope + 1e-4f,
                  "a shoulder's toe tuck is itself a recoverable slope",
                  (RoadsideRules.ToeTuckM / RoadsideRules.ToeTuckRunM).ToString("0.000"));
            Check(RoadsideRules.CityHideMarginM > 0f && RoadsideRules.CityHideMarginM <= RoadsideRules.HideMarginM,
                  "the lattice is held under every shoulder, the city's 8 m grid no deeper than the coarse grids'",
                  RoadsideRules.CityHideMarginM + " / " + RoadsideRules.HideMarginM);
            // What the edge audit calls a FACE has to be more than what the
            // rules allow a car to meet: the legal inch, and the steepest slope
            // still called traversable, both over the face's own run.
            float traversableRise = RoadsideRules.TraversableSlope * RoadsideRules.FaceRunM;
            Check(RoadsideRules.EdgeDropFailM < RoadsideRules.FaceRiseFailM
                  && traversableRise < RoadsideRules.FaceRiseFailM
                  && RoadsideRules.FaceRiseFailM < RoadsideRules.CarClearanceFloorM,
                  "a legal edge and a traversable slope both read as less than a face, and a face as less than the body's clearance",
                  "edge " + RoadsideRules.EdgeDropFailM + ", 1V:3H " + traversableRise.ToString("0.000") +
                  ", face " + RoadsideRules.FaceRiseFailM);
            // The two raised kerbs the owner kept ("concrete textured curbs")
            // are drawn as stone and COLLIDE as a ramp; the ramp is the part
            // a lowered car has to be able to climb.
            float streetCurb = PSXRacingBuilder.StreetKerbHeight / PSXRacingBuilder.StreetKerbRamp;
            float townCurb = WorldKit.KerbHeightM / WorldKit.KerbWidthM;
            Check(streetCurb <= RoadsideRules.TraversableSlope + 1e-4f && townCurb <= RoadsideRules.TraversableSlope + 1e-4f,
                  "the circuit street curb's and the town kerb's ramp colliders are mountable, 1V:3H or gentler",
                  (streetCurb * 100f).ToString("0.0") + "% / " + (townCurb * 100f).ToString("0.0") + "%");
            float deep = RoadsideRules.CriticalFallM + 0.5f;
            Check(RoadsideRules.IsCriticalFall(deep, 1f)
                  && !RoadsideRules.IsCriticalFall(RoadsideRules.CriticalFallM - 0.1f, 0f)
                  && !RoadsideRules.IsCriticalFall(deep, deep / RoadsideRules.TraversableSlope + 0.5f),
                  "a deep steep fall warrants a barrier; a shallow drop, or a deep one graded traversable, does not");
            var rays = RoadsideRules.BarrierRayHeights;
            bool raysOk = rays != null && rays.Length > 0 && rays[0] > RoadsideRules.FaceRiseFailM;
            for (int i = 1; raysOk && i < rays.Length; i++) raysOk = rays[i] > rays[i - 1];
            Check(raysOk, "barriers are looked for above any legal face, lowest height first");
            // A deck is carried one station onto each approach, and an approach
            // run's last EndFlareStations chords flare and sink: the full-height
            // stone has to reach past the carried station before that starts.
            Check(RoadsideRules.ApproachRailStations - RoadsideRules.EndFlareStations >= 2,
                  "an approach rail stands full height past the station each deck is carried onto",
                  RoadsideRules.ApproachRailStations + " stations, " + RoadsideRules.EndFlareStations + " flaring");
            Check(RoadsideRules.EndFlareRatio > 0f && RoadsideRules.EndFlareRatio <= 0.1f,
                  "a barrier terminal flares as a taper, not a kink", RoadsideRules.EndFlareRatio.ToString("0.000"));
            Check(Mathf.Abs(PSXRacingBuilder.KerbStripLift) < 0.001f
                  && PSXRacingBuilder.DeckTopBelowTarmac >= 0f
                  && PSXRacingBuilder.DeckTopBelowTarmac < RoadsideRules.EdgeDropFailM,
                  "the kerb strip is flush with the tarmac, and a deck's top within an edge drop under it",
                  PSXRacingBuilder.KerbStripLift + " / " + PSXRacingBuilder.DeckTopBelowTarmac);
            Check(Mathf.Approximately(PSXRacing.City.CityElevation.CorridorSink, RoadsideRules.CityHideMarginM),
                  "Charlotte sinks its lattice by the city hide margin", PSXRacing.City.CityElevation.CorridorSink);
            Check(PSXRacing.City.CityMeshes.RailW + PSXRacing.City.CityMeshes.RailOverhangM >= 0.6f,
                  "a Charlotte rail's collider is at least 0.6 m deep, like a stage wall's footing",
                  PSXRacing.City.CityMeshes.RailW + PSXRacing.City.CityMeshes.RailOverhangM);
        }

        /// <summary>
        /// THE ROADSIDE OF ONE BUILT VENUE, read off its saved meshes and
        /// colliders with no physics query, so it answers in a sandbox whose
        /// edit-mode physics scene never populated (the obstacle audit's
        /// physics pass is the other half, and needs one).
        ///
        /// The owner, 2026-09-13: "difficult to drive back onto tracks,
        /// especially mountain tracks because of their walls ... all sections
        /// of bridges should have walls", and the rule behind it, "roads
        /// sitting cm above the ground do not need rails/walls, they should
        /// meet the ground properly by DOT standards". So, per venue:
        ///   * no kerb collider has a face a car meets as a wall;
        ///   * the shoulder ribbon is there, collides, faces up, starts flush
        ///     on the kerb strip, and inside the clear zone neither falls
        ///     steeper than 1V:4H nor rises steeper than 1V:3H for more than an
        ///     edge drop — its toe tuck and skirt excepted, which lie under the
        ///     ground by design;
        ///   * every bridge span station, the station its deck is carried onto
        ///     and (on a stage) the full-height part of each approach run has a
        ///     barrier collider on BOTH sides at both barrier heights;
        ///   * a stage's rock cuts have solid tops, its tunnel mouths solid
        ///     portals, and its sea no collider at the height StuckRecovery reads.
        /// </summary>
        /// <summary>StageLab: the roadside checks on one freshly built scene,
        /// returned as text.</summary>
        public static string LabRoadside(TrackCatalog.TrackDef t, string scenePath)
        {
            log = new StringBuilder();
            failures = 0;
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                scenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                Transform trackRoot = null;
                foreach (var go in scene.GetRootGameObjects())
                    if (go.name == "Track") { trackRoot = go.transform; break; }
                if (trackRoot == null) return "no Track root";
                CheckRoadside(t, trackRoot);
                if (t.stage) CheckStageFurniture(t, trackRoot);
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
            return "roadside checks: " + failures + " failing" + System.Environment.NewLine + log;
        }

        static void CheckRoadside(TrackCatalog.TrackDef t, Transform trackRoot)
        {
            var path = trackRoot.GetComponent<TrackPath>();
            bool hasPath = path != null && path.waypoints != null && path.waypoints.Length > 2;
            Check(hasPath, t.id + " Track root carries the path it was built from");
            if (!hasPath) return;
            if (t.stage) TrackCatalog.EnsureStage(t);   // bridges and water come from the bake

            var wp = path.waypoints;
            int n = wp.Length;
            // PSXRacingBuilder.Loop and RightAt, restated: a row of the shoulder
            // is found by where the builder put its first vertex, so the
            // arithmetic has to be the builder's to the float.
            bool loop = !t.drag && !(t.stage && !t.loop);
            var right = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                int a = loop ? (i - 1 + n) % n : Mathf.Max(0, i - 1);
                int b = loop ? (i + 1) % n : Mathf.Min(n - 1, i + 1);
                right[i] = Vector3.Cross(Vector3.up, (wp[b] - wp[a]).normalized).normalized;
            }
            float half = path.roadWidth * 0.5f;

            CheckKerbColliders(t, trackRoot);
            CheckShoulderRibbon(t, trackRoot, wp, right, half);
            CheckDeckRails(t, trackRoot, wp, right, loop, half);
            if (t.stage) CheckStageFurniture(t, trackRoot);
        }

        /// <summary>Count a mesh collider's triangles, and those of them a car
        /// would meet as a wall (either winding: a concave collider is hit from
        /// both sides).</summary>
        static void CountWallTriangles(Mesh mesh, Transform xf, ref int tris, ref int walls)
        {
            if (mesh == null) return;
            var v = mesh.vertices;
            var t = mesh.triangles;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = xf.TransformPoint(v[t[i]]);
                Vector3 nrm = Vector3.Cross(xf.TransformPoint(v[t[i + 1]]) - a, xf.TransformPoint(v[t[i + 2]]) - a);
                if (nrm.sqrMagnitude < 1e-10f) continue;
                tris++;
                if (Mathf.Abs(nrm.normalized.y) < WallNormalY) walls++;
            }
        }

        /// <summary>
        /// NO KERB COLLIDER HAS A FACE. The picture of a street curb is a 15 cm
        /// battered stone; what the car collides with is a ramp, because the
        /// body box meets any vertical lip before a wheel ray lifts it. A
        /// flat racing or verge strip collides on the mesh it draws.
        /// </summary>
        static void CheckKerbColliders(TrackCatalog.TrackDef t, Transform trackRoot)
        {
            int boxes = 0, tris = 0, walls = 0;
            foreach (var name in new[] { "KerbL", "KerbR" })
            {
                var kerb = trackRoot.Find(name);
                if (kerb == null) continue;   // TestKerbBuild has already said so
                boxes += kerb.GetComponentsInChildren<BoxCollider>(true).Length;
                foreach (var mc in kerb.GetComponentsInChildren<MeshCollider>(true))
                    CountWallTriangles(mc.sharedMesh, mc.transform, ref tris, ref walls);
            }
            Check(boxes == 0 && tris > 0 && walls == 0,
                  t.id + " kerb colliders have no vertical face (a ramp or a flat strip, never a box)",
                  boxes + " boxes, " + walls + " of " + tris + " triangles steeper than a landing");
        }

        /// <summary>
        /// THE SHOULDER RIBBON, row by row. BuildShoulders lays each station
        /// and side as one run of vertices — the profile, the slope carried on
        /// to its catch where it ends on one, the toe tuck, the skirt — and
        /// every run starts exactly on the kerb strip's outer edge, so a row is
        /// recognised by that first vertex and its station read off it.
        /// </summary>
        static void CheckShoulderRibbon(TrackCatalog.TrackDef t, Transform trackRoot,
                                        Vector3[] wp, Vector3[] right, float half)
        {
            var chunks = new List<MeshFilter>();
            foreach (Transform c in trackRoot)
                if (c.name.StartsWith("RoadEdge") && c.GetComponent<MeshFilter>() is MeshFilter f && f.sharedMesh != null)
                    chunks.Add(f);
            Check(chunks.Count > 0, t.id + " has a shoulder ribbon (RoadEdge) beside its tarmac", chunks.Count);
            if (chunks.Count == 0) return;

            int n = wp.Length;
            bool street = PSXRacingBuilder.KerbStyleFor(t) == PSXRacingBuilder.KerbStyle.Street;
            // A crowned or banked road (PSXRacingBuilder.Bank): each side's
            // roadside stands on its own tarmac edge, as baked on the path.
            var bankPath = trackRoot.GetComponent<TrackPath>();
            bool banked = bankPath != null && bankPath.HasBank && bankPath.Count == n;
            float EdgeLift(int i, float s) => banked ? (s < 0f ? bankPath.bankL[i] : bankPath.bankR[i]) * half : 0f;
            // Where every row would start: one metre cells, 3x3 lookup.
            var starts = new Dictionary<long, List<int>>();
            long Cell(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
            Vector3 StartOf(int packed) =>
                wp[packed >> 1] + right[packed >> 1] * ((packed & 1) == 0 ? -1f : 1f) * (half + PSXRacingBuilder.KerbWidth);
            for (int i = 0; i < n; i++)
                for (int s = 0; s < 2; s++)
                {
                    Vector3 p = StartOf(i * 2 + s);
                    long key = Cell(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
                    if (!starts.TryGetValue(key, out var list)) starts[key] = list = new List<int>(2);
                    list.Add(i * 2 + s);
                }
            int MatchStart(Vector3 v)
            {
                int cx = Mathf.FloorToInt(v.x), cz = Mathf.FloorToInt(v.z);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!starts.TryGetValue(Cell(cx + dx, cz + dz), out var list)) continue;
                        foreach (int packed in list)
                        {
                            Vector3 p = StartOf(packed);
                            float ddx = p.x - v.x, ddz = p.z - v.z;
                            if (ddx * ddx + ddz * ddz < 0.005f * 0.005f) return packed;
                        }
                    }
                return -1;
            }

            int maxRowsPerChunk = 2 * (Mathf.FloorToInt(240f / TrackCatalog.Spacing) + 1);
            int badCollider = 0, down = 0, triCount = 0, rows = 0, widest = 0;
            int unparsed = 0, backwards = 0, offStrip = 0, foreslopes = 0, faces = 0, sliceVerts = 0;
            float worstFall = 0f, worstRise = 0f, worstStrip = 0f;
            string whereFall = "", whereRise = "", whereStrip = "", whereOrder = "";
            foreach (var mf in chunks)
            {
                var mesh = mf.sharedMesh;
                var mc = mf.GetComponent<MeshCollider>();
                if (mc == null || mc.sharedMesh != mesh || mf.gameObject.layer == PSXRacing.EditorTools.WorldKit.RoadLayer)
                    badCollider++;

                var xf = mf.transform;
                var local = mesh.vertices;
                var vs = new Vector3[local.Length];
                for (int k = 0; k < local.Length; k++) vs[k] = xf.TransformPoint(local[k]);
                var tr = mesh.triangles;
                for (int k = 0; k + 2 < tr.Length; k += 3)
                {
                    Vector3 nrm = Vector3.Cross(vs[tr[k + 1]] - vs[tr[k]], vs[tr[k + 2]] - vs[tr[k]]);
                    if (nrm.sqrMagnitude < 1e-10f) continue;
                    triCount++;
                    if (nrm.y < 0f) down++;
                }

                int rowStart = -1, rowPacked = -1, chunkRows = 0;
                // A row is one run from the strip's edge outward ON its
                // station's line. The vertices of a bend's slices (the ribbon
                // follows a curve between stations, SlicedShoulderZip) come
                // after every row in the chunk and lie between stations: the
                // first one off the open row's line ends it, and they are
                // counted, not parsed.
                bool OnLine(Vector3 v, int packedRow)
                {
                    int st = packedRow >> 1;
                    Vector3 d = v - wp[st];
                    Vector3 r = right[st];
                    float across = d.x * r.x + d.z * r.z;
                    float offX = d.x - r.x * across, offZ = d.z - r.z * across;
                    return offX * offX + offZ * offZ < 0.005f * 0.005f;
                }
                int sliceFrom = -1;
                for (int k = 0; k <= vs.Length; k++)
                {
                    int packed = k < vs.Length ? MatchStart(vs[k]) : -1;
                    if (k < vs.Length && packed < 0)
                    {
                        if (sliceFrom < 0 && rowStart >= 0 && !OnLine(vs[k], rowPacked)) sliceFrom = k;
                        continue;
                    }
                    int rowEnd = sliceFrom >= 0 ? sliceFrom : k;
                    if (sliceFrom >= 0) { sliceVerts += k - sliceFrom; sliceFrom = -1; }
                    if (rowStart < 0) unparsed += k;   // vertices before the first row this chunk
                    else
                    {
                        chunkRows++;
                        rows++;
                        int i = rowPacked >> 1;
                        float side = (rowPacked & 1) == 0 ? -1f : 1f;
                        string where = "wp " + i + (side < 0f ? " left" : " right");
                        int count = rowEnd - rowStart;
                        if (count < 3) { unparsed += count; }
                        else
                        {
                            Vector3 outw = right[i] * side;
                            float roadY = wp[i].y + PSXRacingBuilder.RoadLift + EdgeLift(i, side);
                            float prevE = 0f, prevDy = 0f, fallRun = 0f, riseRun = 0f;
                            bool rowFall = false, rowRise = false, rowOrder = false;
                            for (int q = 0; q < count; q++)
                            {
                                Vector3 v = vs[rowStart + q];
                                float e = (v.x - wp[i].x) * outw.x + (v.z - wp[i].z) * outw.z - half;
                                float dy = v.y - roadY;
                                if (q == 0)
                                {
                                    // Flush on the strip: its top is KerbStripLift
                                    // over the tarmac, plus a street curb's lift.
                                    float top = dy - PSXRacingBuilder.KerbStripLift;
                                    float over = Mathf.Max(-top, top - (street ? PSXRacingBuilder.StreetKerbHeight : 0f));
                                    if (over > 0.002f)
                                    {
                                        offStrip++;
                                        if (over > worstStrip) { worstStrip = over; whereStrip = where; }
                                    }
                                }
                                else
                                {
                                    float run = e - prevE;
                                    if (run < 0.005f) rowOrder = true;
                                    // The surface a car drives on: every point but
                                    // the last two (the toe tuck and the skirt,
                                    // which lie under the ground lattice).
                                    else if (q < count - 2 && prevE < ClearZoneEndE)
                                    {
                                        float fall = prevDy - dy;
                                        fallRun = fall > run * (RoadsideRules.SteepestRecoverableSlope + GradeSlack) ? fallRun + fall : 0f;
                                        riseRun = -fall > run * (RoadsideRules.TraversableSlope + GradeSlack) ? riseRun - fall : 0f;
                                        if (fallRun > RoadsideRules.EdgeDropFailM)
                                        {
                                            rowFall = true;
                                            if (fallRun > worstFall) { worstFall = fallRun; whereFall = where + " at e " + prevE.ToString("0.00"); }
                                        }
                                        if (riseRun > RoadsideRules.EdgeDropFailM)
                                        {
                                            rowRise = true;
                                            if (riseRun > worstRise) { worstRise = riseRun; whereRise = where + " at e " + prevE.ToString("0.00"); }
                                        }
                                    }
                                }
                                prevE = e; prevDy = dy;
                            }
                            if (rowFall) foreslopes++;
                            if (rowRise) faces++;
                            if (rowOrder) { backwards++; if (whereOrder == "") whereOrder = where; }
                        }
                    }
                    rowStart = k;
                    rowPacked = packed;
                }
                widest = Mathf.Max(widest, chunkRows);
            }

            Check(badCollider == 0,
                  t.id + " every shoulder chunk collides on the mesh it draws, off the Road layer",
                  badCollider + " of " + chunks.Count + " chunks wrong");
            Check(down == 0, t.id + " no shoulder triangle faces down", down + " of " + triCount);
            Check(rows > 0 && unparsed == 0 && backwards == 0,
                  t.id + " every shoulder row starts on the kerb strip's outer edge and runs strictly outward",
                  rows + " rows (+" + sliceVerts + " vertices on a bend's slices), " + unparsed + " vertices outside a row, " + backwards + " rows folding back" +
                  (whereOrder != "" ? " (first " + whereOrder + ")" : ""));
            Check(widest <= maxRowsPerChunk, t.id + " no shoulder chunk carries more than 240 m of road",
                  widest / 2 + " stations in the widest");
            Check(offStrip == 0, t.id + " every shoulder starts flush on the kerb strip's top",
                  offStrip == 0 ? rows + " rows" : offStrip + " rows off it, worst " + worstStrip.ToString("0.000") + " m at " + whereStrip);
            Check(foreslopes == 0,
                  t.id + " inside the clear zone no shoulder falls steeper than 1V:4H for more than an edge drop",
                  foreslopes == 0 ? rows + " rows" : foreslopes + " rows, worst " + worstFall.ToString("0.000") + " m at " + whereFall);
            Check(faces == 0,
                  t.id + " inside the clear zone no shoulder rises steeper than 1V:3H for more than an edge drop",
                  faces == 0 ? rows + " rows" : faces + " rows, worst " + worstRise.ToString("0.000") + " m at " + whereRise);
        }

        /// <summary>
        /// "ALL SECTIONS OF BRIDGES SHOULD HAVE WALLS." Every station a span
        /// covers (the deck's own blend test), the station the deck is carried
        /// onto either side, and on a stage the full-height part of each
        /// approach run (ApproachRailStations less the flaring terminal), cast
        /// outward from the tarmac edge at both barrier heights on both sides,
        /// at the station and mid-chord: each cast must cross a barrier.
        /// Geometric, against the boxes' own transforms and the wall solids'
        /// own triangles, so it needs no physics.
        ///
        /// A barrier is a box ("WallPortal", which is one box, and the chords
        /// of a scene built before the wall solids) or a WALL SOLID: every run
        /// of "Wall", "WallColl", "BankColl" and "WallTunnel" is one closed
        /// concave MeshCollider now, because the chained boxes' end faces
        /// stopped a car scraping them dead. Reading boxes only, this check
        /// would find no rail on any deck at all.
        /// </summary>
        static void CheckDeckRails(TrackCatalog.TrackDef t, Transform trackRoot,
                                   Vector3[] wp, Vector3[] right, bool loop, float half)
        {
            int n = wp.Length;
            if (t.drag || t.bridges == null || t.bridges.Length == 0) return;
            float lap = Mathf.Max(t.LengthM, 1f);
            var span = new bool[n];
            int spans = 0;
            for (int i = 0; i < n; i++)
                if (TrackCatalog.BridgeBlend(t, Mathf.Repeat(i * TrackCatalog.Spacing, lap)) > DeckBlendMin)
                { span[i] = true; spans++; }
            if (spans == 0) return;

            int carry = t.stage ? RoadsideRules.ApproachRailStations - RoadsideRules.EndFlareStations : 1;
            var need = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (!span[i]) continue;
                for (int o = -carry; o <= carry; o++)
                {
                    int j = i + o;
                    if (loop) j = (j % n + n) % n;
                    else if (j < 0 || j >= n) continue;
                    need[j] = true;
                }
            }

            // The barrier boxes: a tunnel's portals, and — in a scene built
            // before the wall solids — a stage's guard walls, tunnel walls and
            // rock faces and a circuit's perimeter wall, chord by chord. 16 m
            // cells. (The slab test is WallGeom.SegmentCrosses's.)
            var cells = new Dictionary<long, List<BoxCollider>>();
            long Cell(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
            foreach (var box in trackRoot.GetComponentsInChildren<BoxCollider>(true))
            {
                string nm = box.name;
                if (box.isTrigger || !(nm == "WallColl" || nm == "WallTunnel" || nm == "WallPortal" ||
                                       nm == "BankColl" || nm == "Wall")) continue;
                Vector3 c = box.transform.TransformPoint(box.center);
                long key = Cell(Mathf.FloorToInt(c.x / 16f), Mathf.FloorToInt(c.z / 16f));
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<BoxCollider>();
                list.Add(box);
            }
            // The wall solids: a run each, kilometres on a circuit, so they are
            // not bucketed by a centre — each is rejected by its own triangles'
            // box and asked by WallGeom, which buckets its triangles itself
            // (and is told to forget the last venue's first: its scene is gone).
            WallGeom.ClearCache();
            var solids = new List<(MeshCollider col, Bounds b)>();
            foreach (var mc in trackRoot.GetComponentsInChildren<MeshCollider>(true))
                if (WallGeom.IsWallSolid(mc)) solids.Add((mc, WallGeom.WorldBounds(mc)));
            bool Barred(Vector3 a, Vector3 b)
            {
                Vector3 mid = (a + b) * 0.5f;
                int cx = Mathf.FloorToInt(mid.x / 16f), cz = Mathf.FloorToInt(mid.z / 16f);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        if (cells.TryGetValue(Cell(cx + dx, cz + dz), out var list))
                            foreach (var box in list)
                                if (WallGeom.SegmentCrosses(box, a, b)) return true;
                Vector3 lo = Vector3.Min(a, b), hi = Vector3.Max(a, b);
                foreach (var (col, wb) in solids)
                {
                    if (hi.x < wb.min.x || lo.x > wb.max.x || hi.z < wb.min.z || lo.z > wb.max.z ||
                        hi.y < wb.min.y || lo.y > wb.max.y) continue;
                    if (WallGeom.SegmentCrosses(col, a, b)) return true;
                }
                return false;
            }

            float reach = t.stage ? StageRailReachM : PSXRacingBuilder.WallOffsetFor(t) - half + 1.5f;
            int casts = 0, open = 0;
            string firstOpen = null;
            // The rays stand over each side's own tarmac edge: a banked deck's
            // low side is up to 0.37 m under the centre line (PSXRacingBuilder.Bank).
            var bankPath = trackRoot.GetComponent<TrackPath>();
            bool banked = bankPath != null && bankPath.HasBank && bankPath.Count == n;
            float EdgeLift(int i, float s) => banked ? (s < 0f ? bankPath.bankL[i] : bankPath.bankR[i]) * half : 0f;
            for (int i = 0; i < n; i++)
            {
                if (!need[i]) continue;
                int nx = loop ? (i + 1) % n : i + 1;
                bool chord = nx < n && need[nx];
                for (int m = 0; m < (chord ? 2 : 1); m++)
                {
                    Vector3 c = m == 0 ? wp[i] : (wp[i] + wp[nx]) * 0.5f;
                    Vector3 r = m == 0 ? right[i] : (right[i] + right[nx]).normalized;
                    foreach (float side in new[] { -1f, 1f })
                        foreach (float h in RoadsideRules.BarrierRayHeights)
                        {
                            float lift = m == 0 ? EdgeLift(i, side) : 0.5f * (EdgeLift(i, side) + EdgeLift(nx, side));
                            Vector3 a = c + Vector3.up * (PSXRacingBuilder.RoadLift + lift + h) + r * (side * half);
                            casts++;
                            if (Barred(a, a + r * (side * reach))) continue;
                            open++;
                            if (firstOpen == null)
                                firstOpen = "wp " + i + (m == 1 ? "+half" : "") + (side < 0f ? " left" : " right") +
                                            " at +" + h.ToString("0.00") + " m";
                        }
                }
            }
            Check(open == 0,
                  t.id + " every bridge span station" + (t.stage ? ", its carried deck end and its approach" : " and its carried deck end") +
                  " has a barrier collider on both sides",
                  open == 0 ? spans + " span stations, " + casts + " casts"
                            : open + " of " + casts + " casts open (first " + firstOpen + ")");
        }

        /// <summary>
        /// A stage's furniture that has to be SOLID where it is drawn: every
        /// rock cut carries a rock top whose collider is the top and the face
        /// (at a cut's tapered ends no box stands, so it is the whole of the
        /// rock there); every tunnel has a portal box either side of each
        /// mouth; and the sea is a plane with NO collider at the height the
        /// bake says, because StuckRecovery finds it by the name "Sea" and
        /// recovers a car that goes under it — a collider would let a car
        /// drive on the water, and a missing plane turns the rule off
        /// silently.
        /// </summary>
        static void CheckStageFurniture(TrackCatalog.TrackDef t, Transform trackRoot)
        {
            int banks = 0, topless = 0, tunnels = 0, portals = 0;
            Transform sea = null;
            foreach (var tr in trackRoot.GetComponentsInChildren<Transform>(true))
            {
                string nm = tr.name;
                if (nm == "WallPortal") portals++;
                else if (nm == "Sea") sea = tr;
                else if (nm.Length > 6 && nm.StartsWith("Tunnel") && char.IsDigit(nm[6])) tunnels++;
                else if (nm.Length > 4 && nm.StartsWith("Bank") && char.IsDigit(nm[4]))
                {
                    banks++;
                    var top = tr.parent != null ? tr.parent.Find("BankTop" + nm.Substring(4)) : null;
                    var mc = top != null ? top.GetComponent<MeshCollider>() : null;
                    if (mc == null || mc.sharedMesh == null || top.gameObject.layer == PSXRacing.EditorTools.WorldKit.RoadLayer)
                        topless++;
                }
            }
            if (banks > 0)
                Check(topless == 0, t.id + " every rock cut has a solid rock top (BankTop, off the Road layer)",
                      banks + " cuts, " + topless + " without");
            if (tunnels > 0)
                Check(portals == 4 * tunnels, t.id + " every tunnel mouth is solid either side of the bore",
                      portals + " portal boxes for " + tunnels + " tube(s)");
            if (t.stageWaterY > 0f || sea != null)
            {
                var r = sea != null ? sea.GetComponent<Renderer>() : null;
                bool ok = sea != null && sea.gameObject.activeInHierarchy && r != null &&
                          sea.GetComponent<Collider>() == null &&
                          Mathf.Abs(r.bounds.center.y - t.stageWaterY) < 0.05f;
                Check(ok, t.id + " has an active Sea plane with no collider at the bake's water height",
                      sea == null ? "no Sea" : r == null ? "no renderer"
                          : "plane " + r.bounds.center.y.ToString("0.00") + " m, bake " + t.stageWaterY.ToString("0.00") + " m" +
                            (sea.GetComponent<Collider>() != null ? ", HAS A COLLIDER" : ""));
            }
        }

        /// <summary>Circumradius of waypoint triples, two apart so a single
        /// resampling wobble does not read as a hairpin.
        ///
        /// FLATTENED, like everything else here that asks a question about the
        /// SHAPE of a circuit rather than about its gradient. Once the tracks
        /// climb, a 10% crest bends the 3D triple by six degrees and reads here
        /// as a 240 m corner that is not there.</summary>
        static float MinCornerRadius(List<Vector3> pts)
        {
            int n = pts.Count;
            float min = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = Flat(pts[(i - 2 + n) % n]), b = Flat(pts[i]), c = Flat(pts[(i + 2) % n]);
                float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ca = Vector3.Distance(c, a);
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                if (area < 1e-4f) continue;      // straight
                min = Mathf.Min(min, ab * bc * ca / (4f * area));
            }
            return min == float.MaxValue ? 9999f : min;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>
        /// The two numbers an authored height profile can get wrong, plus the
        /// structural checks on the bridges.
        ///
        /// GRADE is the drivable one: past about 15% a car with this game
        /// power-to-weight stops climbing, and the AI reads curvature rather
        /// than gradient, so it would sit at the bottom of the hill with the
        /// throttle pinned and never work out why. VERTICAL RADIUS is the one
        /// nothing else would ever report. The ground mesh is a 9 m grid and the
        /// road ribbon rides 12 cm above it, so a crest tighter than about 90 m
        /// radius puts the linearised ground THROUGH the tarmac between its own
        /// vertices — the road carpeted in triangles of hillside, at a scale
        /// small enough to read as a texture bug rather than as geometry. The
        /// 200 m floor below keeps a 4x margin on that.
        /// </summary>
        static void CheckElevation(TrackCatalog.TrackDef t, List<Vector3> pts)
        {
            // A heights array out of step with the control points is silent:
            // Sample drops it and builds a flat circuit, so the only symptom is
            // a track that used to have hills and quietly does not.
            Check(t.controlHeights == null || t.controlPoints == null
                  || t.controlHeights.Length == t.controlPoints.Length,
                  t.id + " has one height per control point",
                  (t.controlHeights != null ? t.controlHeights.Length : 0) + " vs "
                  + (t.controlPoints != null ? t.controlPoints.Length : 0));

            int n = pts.Count;
            // A LOOP stage (the 277 belt) wraps like a circuit: its profile
            // was smoothed circularly by the bake, so the seam IS a grade.
            bool hasEnds = t.drag || (t.stage && !t.loop);
            float lo = float.MaxValue, hi = float.MinValue, maxGrade = 0f;
            for (int i = 0; i < n; i++)
            {
                lo = Mathf.Min(lo, pts[i].y); hi = Mathf.Max(hi, pts[i].y);
                // Clamped on a route with ends: wrapping measures the fake
                // "grade" between the finish and the start, which on a stage
                // that drops 46 m end to end reads as a cliff.
                int j = hasEnds ? Mathf.Min(i + 1, n - 1) : (i + 1) % n;
                maxGrade = Mathf.Max(maxGrade, Mathf.Abs(pts[j].y - pts[i].y) / TrackCatalog.Spacing);
            }

            if (t.drag)
            {
                // A strip that is not level is a strip where lane choice decides
                // the run before the tree does.
                Check(hi - lo < 0.01f, t.id + " is dead level", (hi - lo).ToString("0.000") + " m");
                Check(t.bridges == null || t.bridges.Length == 0, t.id + " has no bridges on it");
                return;
            }

            float minVertR = float.MaxValue;
            // On a route with ENDS, only where the whole window exists: at the
            // first and last three points the clamped window compared a point
            // with itself, read the road's own grade as a change of grade, and
            // called a sprint that starts on a steady 7% climb (the Blowing
            // Rock Parkway sprint, cut out of the loop mid-hill) a 176 m crest.
            for (int i = hasEnds ? 3 : 0; i < (hasEnds ? n - 3 : n); i++)
            {
                Vector3 a = pts[hasEnds ? Mathf.Max(0, i - 3) : (i - 3 + n) % n],
                        b = pts[i],
                        c = pts[hasEnds ? Mathf.Min(n - 1, i + 3) : (i + 3) % n];
                float g1 = (b.y - a.y) / (3f * TrackCatalog.Spacing);
                float g2 = (c.y - b.y) / (3f * TrackCatalog.Spacing);
                float dg = Mathf.Abs(g2 - g1) / (3f * TrackCatalog.Spacing);
                if (dg > 1e-6f) minVertR = Mathf.Min(minVertR, 1f / dg);
            }

            Check(maxGrade < 0.15f, t.id + " grade is drivable",
                  (maxGrade * 100f).ToString("0.0") + "%");
            Check(minVertR > 200f, t.id + " crests are gentler than the ground grid",
                  minVertR.ToString("0") + " m");
            Line("  ..   " + t.id + " climbs " + (hi - lo).ToString("0.0") + " m, "
                 + (maxGrade * 100f).ToString("0.0") + "% max, vertical radius "
                 + (minVertR > 1e5f ? "flat" : minVertR.ToString("0") + " m"));

            if (t.bridges == null || t.bridges.Length == 0) return;
            float lap = t.LengthM;
            foreach (var span in t.bridges)
            {
                float len = Mathf.Repeat(span.y - span.x, lap);
                // Shorter than two ramps and the gorge never reaches full depth,
                // so the deck ends up spanning a saucer rather than a valley.
                Check(len > 2f * TrackCatalog.BridgeRampM,
                      t.id + " bridge span is longer than its own approaches",
                      len.ToString("0") + " m vs " + (2f * TrackCatalog.BridgeRampM));
                Check(span.x >= 0f && span.x < lap && span.y >= 0f && span.y <= lap * 2f,
                      t.id + " bridge span is on the lap", span.x + ".." + span.y);
            }
            float deepest = 0f;
            for (int i = 0; i < n; i++)
                deepest = Mathf.Max(deepest, TrackCatalog.BridgeBlend(t, i * TrackCatalog.Spacing));
            Check(deepest > 0.98f, t.id + " bridge reaches full depth somewhere",
                  deepest.ToString("0.00"));
        }

        /// <summary>Nearest approach between two stretches of the circuit that
        /// are not neighbours along it, IN PLAN.
        ///
        /// Deliberately blind to height. Two stretches 20 m apart vertically
        /// still have their barriers, their buildings and their trees inside
        /// each other, and the only thing that legitimately passes over itself
        /// is a bridge — which none of these layouts has, because they are polar
        /// loops and cannot self-intersect. Counting vertical separation as
        /// clearance would let one in silently.</summary>
        /// <summary>Height apart at which two stretches of road close in plan
        /// are a grade separation rather than a collision: the bake lifts a
        /// crossing road 6.5 m; a parallel pair on a hillside sit within a
        /// metre or two of each other.</summary>
        const float GradeSepM = 4.5f;

        static float MinSelfClearance(List<Vector3> pts)
        {
            int n = pts.Count;
            float min = float.MaxValue;
            for (int i = 0; i < n; i++)
                for (int j = i + 22; j < n; j++)
                {
                    if (Mathf.Min(j - i, n - (j - i)) < 22) continue;
                    // A road passing OVER another is not running into it.
                    if (Mathf.Abs(pts[i].y - pts[j].y) >= GradeSepM) continue;
                    min = Mathf.Min(min, Vector3.Distance(Flat(pts[i]), Flat(pts[j])));
                }
            return min == float.MaxValue ? 9999f : min;
        }

        static int OpaquePixels(Texture2D tex)
        {
            int n = 0;
            foreach (var p in tex.GetPixels32()) if (p.a > 8) n++;
            return n;
        }

        // ---------------------------------------------------------------
        //  Hours
        // ---------------------------------------------------------------
        static void TestTimeOfDay()
        {
            Line("time of day:");
            Check(TimeOfDay.Count >= 5, "more than a morning/afternoon/night", TimeOfDay.Count);
            for (int i = 0; i < TimeOfDay.Count; i++)
            {
                var p = TimeOfDay.At(i);
                Check(!string.IsNullOrEmpty(p.name) && !string.IsNullOrEmpty(p.clock),
                      "hour " + i + " is named");
                // Fog is what an hour mostly IS here, and a near past its far
                // makes the whole world render at full fog colour.
                Check(p.fogNear < p.fogFar, p.name + " fog band is the right way round",
                      p.fogNear + ".." + p.fogFar);
                Check(p.sunIntensity > 0f, p.name + " has a sun", p.sunIntensity);
            }
            // Out-of-range slots must clamp rather than throw: TimeSlot came off
            // a save file and a corrupt one should not take the race scene down.
            Check(TimeOfDay.At(-5).name == TimeOfDay.At(0).name, "index clamps low");
            Check(TimeOfDay.At(999).name == TimeOfDay.At(TimeOfDay.Count - 1).name, "index clamps high");

            // A morning slot must never hand back a night, or the LifeSim's
            // clock and the sky stop agreeing with each other.
            // SIX BLOCKS (v21): each block is named for its sky, and EVENING
            // is the one holding two (SUNSET, DUSK).
            bool bandsHold = true, nightIsNight = true, eveningBoth = false, eveningSunset = false;
            int[] own = { TimeOfDay.Dawn, TimeOfDay.Morning, TimeOfDay.Noon, TimeOfDay.Afternoon, -1, TimeOfDay.Night };
            for (int day = 1; day <= 40; day++)
            {
                for (int slot = 0; slot < LifeRules.SlotCount; slot++)
                {
                    int h = TimeOfDay.ForSlot(slot, day);
                    // Whatever a block hands out unasked must be one of the hours
                    // the booking's picker offers for it, or the picker and the
                    // default are two clocks.
                    if (!TimeOfDay.InSlot(h, slot)) bandsHold = false;
                    if (own[slot] >= 0 && h != own[slot]) bandsHold = false;
                }
                int e = TimeOfDay.ForSlot(LifeRules.EveningSlot, day);
                if (e == TimeOfDay.Sunset) eveningSunset = true; else if (e == TimeOfDay.Dusk) eveningBoth = true;
                // THE NIGHT BLOCK IS NIGHT. It used to deal a sunset or a blue
                // hour on half the nights of a career, and the owner's report
                // of that was "I am unable to race at night".
                if (TimeOfDay.ForSlot(LifeRules.NightSlot, day) != TimeOfDay.Night) nightIsNight = false;
            }
            Check(LifeRules.SlotCount == 6 && LifeRules.SlotNames[LifeRules.NightSlot] == "NIGHT" &&
                  LifeRules.SlotNames[LifeRules.DawnSlot] == "DAWN",
                  "six blocks a day, DAWN to NIGHT", string.Join(",", LifeRules.SlotNames));
            Check(eveningBoth && eveningSunset, "the EVENING block deals both its skies, sunset and dusk");
            Check(bandsHold, "every slot stays inside its own band over 40 days");
            Check(nightIsNight, "and the night block is NIGHT, every night — dusk is a choice, not a roll");
            Check(TimeOfDay.ForSlot(0, 7) == TimeOfDay.ForSlot(0, 7), "the same day picks the same hour");

            // ---- the hour a race is booked at ---------------------------
            bool everyHourOnce = true;
            for (int h = 0; h < TimeOfDay.Count; h++)
            {
                int homes = 0;
                for (int slot = 0; slot < LifeRules.SlotCount; slot++) if (TimeOfDay.InSlot(h, slot)) homes++;
                if (homes != 1) everyHourOnce = false;
            }
            Check(everyHourOnce, "every one of the seven hours can be booked, in exactly one block");
            Check(TimeOfDay.StepHour(LifeRules.EveningSlot, TimeOfDay.Sunset) == TimeOfDay.Dusk &&
                  TimeOfDay.StepHour(LifeRules.EveningSlot, TimeOfDay.Dusk) == TimeOfDay.Sunset &&
                  TimeOfDay.StepHour(LifeRules.EveningSlot, -1) == TimeOfDay.Sunset &&
                  TimeOfDay.StepHour(LifeRules.NightSlot, TimeOfDay.Night) == TimeOfDay.Night,
                  "the TIME button walks a block's hours round and round");
            Check(LifeRules.SlotOfHour(TimeOfDay.Night) == LifeRules.NightSlot &&
                  LifeRules.SlotOfHour(TimeOfDay.Dusk) == LifeRules.EveningSlot &&
                  LifeRules.SlotOfHour(TimeOfDay.Dawn) == LifeRules.DawnSlot,
                  "every hour knows its block");

            var diary = new LifeState { day = 10, slotIndex = 0 };
            Check(LifeRules.Book(diary, 12, LifeRules.EveningSlot, 0, false, TimeOfDay.Dusk) &&
                  LifeRules.BookingHour(LifeRules.BookingOn(diary, 12)) == TimeOfDay.Dusk,
                  "a race written in at DUSK runs at dusk");
            Check(LifeRules.Book(diary, 13, LifeRules.NightSlot, 0, false, TimeOfDay.Noon) &&
                  LifeRules.BookingHour(LifeRules.BookingOn(diary, 13)) == TimeOfDay.Night,
                  "an hour from another block is not honoured — a night race is never at noon");
            // A booking from before the picker: JsonUtility hands it a zero.
            var old = new RaceBooking { day = 14, slot = LifeRules.NightSlot, hourPick = 0 };
            Check(LifeRules.BookingHour(old) == TimeOfDay.ForSlot(LifeRules.NightSlot, 14),
                  "a booking made before the picker existed runs at its block's own hour, not at DAWN");
            var round = JsonUtility.FromJson<RaceBooking>(JsonUtility.ToJson(
                new RaceBooking { day = 15, slot = LifeRules.EveningSlot, hourPick = TimeOfDay.Sunset + 1 }));
            Check(LifeRules.BookingHour(round) == TimeOfDay.Sunset, "and the chosen hour survives the save");

            // ---- the TRAFFIC a race is booked with (2026-09-30) ----------
            // "a toggle to determine traffic amount for each race (none,
            // light, medium, heavy, rush hour)".
            Check(TrafficLevels.Count == 5 && TrafficLevels.Name(TrafficLevels.None) == "NONE" &&
                  TrafficLevels.Name(TrafficLevels.RushHour) == "RUSH HOUR",
                  "five traffic levels, NONE to RUSH HOUR");
            bool denser = TrafficLevels.PerKm[TrafficLevels.None] == 0f;
            for (int i = 1; i < TrafficLevels.Count; i++)
                if (TrafficLevels.PerKm[i] <= TrafficLevels.PerKm[i - 1]) denser = false;
            Check(denser, "each level is denser than the one before, and NONE is empty");
            Check(TrafficLevels.CruiseMax[TrafficLevels.RushHour] < TrafficLevels.CruiseMin[TrafficLevels.Medium] &&
                  TrafficLevels.PlatoonShare[TrafficLevels.RushHour] > TrafficLevels.PlatoonShare[TrafficLevels.Heavy],
                  "RUSH HOUR is the slow, bunched one");
            bool stepsRound = true;
            int lv = TrafficLevels.None;
            for (int i = 0; i < TrafficLevels.Count; i++) lv = TrafficLevels.Step(lv);
            if (lv != TrafficLevels.None) stepsRound = false;
            Check(stepsRound && TrafficLevels.Step(-1) == TrafficLevels.Light,
                  "the TRAFFIC button walks NONE .. RUSH HOUR round");
            // Today's traffic, mapped: what each hour used to put on the road.
            Check(TrafficLevels.ForHour(TimeOfDay.Night) == TrafficLevels.Light &&
                  TrafficLevels.ForHour(TimeOfDay.Dusk) == TrafficLevels.Light &&
                  TrafficLevels.ForHour(TimeOfDay.Dawn) == TrafficLevels.Light &&
                  TrafficLevels.ForHour(TimeOfDay.Morning) == TrafficLevels.Medium &&
                  TrafficLevels.ForHour(TimeOfDay.Noon) == TrafficLevels.Medium,
                  "a race with no level set runs its hour's nearest: night LIGHT, the day MEDIUM",
                  TrafficLevels.Name(TrafficLevels.ForHour(TimeOfDay.Night)));
            // Owner 2026-11-15: a midnight meet race ran at RUSH HOUR (the PC
            // profile's level at every hour). A night with a calendar day is
            // NONE or LIGHT, never more, on every platform.
            bool nightQuiet = true;
            for (int d = 0; d < 14; d++)
            {
                int lvN = TrafficLevels.ForClock(d, TimeOfDay.Night);
                if (lvN != TrafficLevels.None && lvN != TrafficLevels.Light) nightQuiet = false;
            }
            Check(nightQuiet && TrafficLevels.ForClock(4, TimeOfDay.Night) == TrafficLevels.None &&
                  TrafficLevels.ForClock(5, TimeOfDay.Night) == TrafficLevels.Light &&
                  TrafficLevels.Resolve(-1, TimeOfDay.Night, 4) == TrafficLevels.None &&
                  TrafficLevels.Resolve(TrafficLevels.RushHour, TimeOfDay.Night, 4) == TrafficLevels.RushHour,
                  "a night race with no level set runs NONE or LIGHT by its day; a picked level stands");
            var tdiary = new LifeState { day = 10, slotIndex = 0 };
            Check(LifeRules.Book(tdiary, 12, LifeRules.EveningSlot, 0, false, TimeOfDay.Dusk, TrafficLevels.RushHour) &&
                  LifeRules.BookingTraffic(LifeRules.BookingOn(tdiary, 12)) == TrafficLevels.RushHour,
                  "a race written in with RUSH HOUR traffic runs in rush hour");
            Check(LifeRules.Book(tdiary, 13, LifeRules.EveningSlot, 0, false, TimeOfDay.Dusk, TrafficLevels.None) &&
                  LifeRules.BookingTraffic(LifeRules.BookingOn(tdiary, 13)) == TrafficLevels.None,
                  "and one written in with NONE has none (NONE is not 'unset')");
            var oldT = new RaceBooking { day = 14, slot = LifeRules.NoonSlot, hourPick = TimeOfDay.Noon + 1 };
            Check(LifeRules.BookingTraffic(oldT) == TrafficLevels.ForHour(TimeOfDay.Noon),
                  "a booking from before the setting runs the traffic its hour always had");
            var roundT = JsonUtility.FromJson<RaceBooking>(JsonUtility.ToJson(oldT));
            LifeRules.SetBookingTraffic(roundT, TrafficLevels.Heavy);
            roundT = JsonUtility.FromJson<RaceBooking>(JsonUtility.ToJson(roundT));
            Check(LifeRules.BookingTraffic(roundT) == TrafficLevels.Heavy,
                  "a booking's traffic changed on the pre-race page survives the save");
            // A strip has none to set.
            var strip = TrackCatalog.At(TrackCatalog.IndexOf("EmeraldIsle"));
            Check(strip != null && !TrafficLevels.VenueHasTraffic(strip) &&
                  TrafficLevels.VenueHasTraffic(TrackCatalog.At(TrackCatalog.IndexOf("BlueRidge"))),
                  "a drag strip has no traffic to set; a mountain road does");
        }

        // ---------------------------------------------------------------
        //  The Parkway loops
        // ---------------------------------------------------------------
        /// <summary>
        /// What a loop through a Parkway interchange owes on top of what
        /// every stage owes: its one self-crossing is a grade separation
        /// (the upper road clears the lower by the bake's clearance) sitting
        /// inside a bridge span, and a tunnel span reads back as one.
        /// </summary>
        static void TestParkwayLoops()
        {
            Line("parkway loops:");
            foreach (var id in new[] { "BlowingRock", "LittleSwitzerland" })
            {
                int idx = TrackCatalog.IndexOf(id);
                Check(idx >= 0, id + " is in the catalog");
                if (idx < 0) continue;
                var t = TrackCatalog.At(idx);
                Check(t.stage && t.loop, id + " is a loop stage");
                Check(t.CanReverse, id + " is offered backwards");
                var pts = TrackCatalog.Sample(t, TrackCatalog.Spacing);
                Check(t.crossings != null && t.crossings.Length >= 1, id + " crosses itself once", t.crossings?.Length ?? 0);
                if (t.crossings != null)
                    foreach (var c in t.crossings)
                    {
                        int up = Mathf.RoundToInt(c.x / TrackCatalog.Spacing) % pts.Count;
                        int lo = Mathf.RoundToInt(c.y / TrackCatalog.Spacing) % pts.Count;
                        float gap = pts[up].y - pts[lo].y;
                        Check(gap >= 6f, id + " upper road clears the lower at the crossing", gap.ToString("0.0") + " m");
                        Check(TrackCatalog.BridgeBlend(t, c.x) > 0.98f, id + " crossing sits on a span",
                              TrackCatalog.BridgeBlend(t, c.x).ToString("0.00"));
                        Check(Vector3.Distance(Flat(pts[up]), Flat(pts[lo])) < 6f,
                              id + " crossing pair meets in plan",
                              Vector3.Distance(Flat(pts[up]), Flat(pts[lo])).ToString("0.0") + " m");
                    }
            }
            var ls = TrackCatalog.At(TrackCatalog.IndexOf("LittleSwitzerland"));
            Check(ls.tunnels != null && ls.tunnels.Length == 1, "Little Switzerland has its tunnel", ls.tunnels?.Length ?? 0);
            if (ls.tunnels != null && ls.tunnels.Length == 1)
            {
                var span = ls.tunnels[0];
                Check(span.y - span.x > 150f && span.y - span.x < 250f, "the tunnel is about 190 m", (span.y - span.x).ToString("0"));
                Check(TrackCatalog.InTunnel(ls, (span.x + span.y) * 0.5f), "InTunnel reads true inside it");
                Check(!TrackCatalog.InTunnel(ls, span.x - 40f), "and false before it");
                Check(!TrackCatalog.InTunnel(ls, span.y + 40f), "and false after it");
            }
            var br = TrackCatalog.At(TrackCatalog.IndexOf("BlowingRock"));
            Check(br.tunnels == null || br.tunnels.Length == 0, "Blowing Rock has no tunnel");
            Check(!TrackCatalog.InTunnel(br, 100f), "and InTunnel says so");
            // The twins landed two places on: a v11 save's first twin is the
            // V21 layout's first twin (v22 reads it across from there by id).
            Check(TrackCatalog.RemapV11Index(TrackCatalog.V11AuthoredCount) == TrackCatalog.V21AuthoredCount,
                  "a v11 save's first twin is the v21 list's first twin",
                  TrackCatalog.RemapV11Index(TrackCatalog.V11AuthoredCount));
            Check(TrackCatalog.RemapV11Index(3) == 3, "and authored indices stand");

            // THE SPRINTS (2026-09-26): each is a stage with ends, each has
            // its twin, and the twins moved along again - a
            // v17 save's twin is the same twin today, whatever it is called.
            {
                int i = TrackCatalog.IndexOf("SwissNC226A");
                var d = TrackCatalog.At(i);
                Check(d.id == "SwissNC226A" && d.stage && !d.loop && d.FinishIndex > 0, "NC 226A is a sprint with a finish");
                Check(TrackCatalog.IndexOf("SwissNC226ARev") > 0, "and has its twin, the other way");
                Check(d.RaceMeters < 14200f, "and fits a tank at race load", (d.RaceMeters / 1000f).ToString("0.0") + " km");
            }
            int v17FirstTwin = TrackCatalog.V17AuthoredCount;
            Check(TrackCatalog.RemapV17Index(v17FirstTwin) == TrackCatalog.V21AuthoredCount,
                  "a v17 save's first twin is the v21 list's first twin", TrackCatalog.RemapV17Index(v17FirstTwin));
            Check(TrackCatalog.RemapV17Index(17) == 17, "and authored indices stand");
            {
                // A v17 save racing LITTLE SWITZERLAND II comes out on it still.
                var mig = new LifeState { saveVersion = 17 };
                int lsRev = TrackCatalog.IndexOf("LittleSwitzerlandRev");
                int oldLsRev = v17FirstTwin + (TrackCatalog.V21IndexOf("LittleSwitzerlandRev") - TrackCatalog.V21AuthoredCount);
                mig.trackIndex = oldLsRev;
                mig.bookings.Add(new RaceBooking { day = 3, trackIndex = oldLsRev });
                LifeSimManager.Migrate(mig);
                Check(mig.trackIndex == lsRev && mig.bookings[0].trackIndex == lsRev &&
                      mig.saveVersion == new LifeState().saveVersion,
                      "a v17 save's LITTLE SWITZERLAND II is still that road after the migration",
                      TrackCatalog.At(mig.trackIndex).id);
            }

            // GILLESPIE GAP (v19): in the list, a sprint with a finish, and a
            // v18 save's sprint section - which moved past Gillespie and its
            // twin - is the same section after the migration.
            {
                // IndexOf answers the first venue for an id it does not know,
                // never -1: ask for the id back rather than for a sign.
                int g = TrackCatalog.IndexOf("GillespieGap");
                Check(TrackCatalog.At(g).id == "GillespieGap" && g < TrackCatalog.SceneCount &&
                      TrackCatalog.At(g).FinishIndex > 0,
                      "Gillespie Gap is an authored sprint with a finish", g);
                // Everything appended since v18 that sits before the section
                // moved it along: Gillespie and its twin (v19), Chimney Rock
                // and its twin (v20).
                // Counted in the V21 layout, which is what RemapV18Index lands
                // on; v22 then reads it onto today's list by id.
                int now = TrackCatalog.IndexOf("SwissNC226ALowerRev");
                int now21 = TrackCatalog.V21IndexOf("SwissNC226ALowerRev");
                int shift = 0;
                foreach (var id in new[] { "GillespieGap", "GillespieGapRev", "ChimneyRock", "ChimneyRockRev" })
                {
                    int k = TrackCatalog.V21IndexOf(id);
                    if (k >= 0 && k < now21) shift++;
                }
                Check(shift == 4, "four venues went in before a v18 save's NC 226A LOWER II", shift);
                var mig18 = new LifeState { saveVersion = 18 };
                mig18.trackIndex = now21 - shift;
                mig18.bookings.Add(new RaceBooking { day = 3, trackIndex = now21 - shift });
                LifeSimManager.Migrate(mig18);
                Check(mig18.trackIndex == now && mig18.bookings[0].trackIndex == now &&
                      mig18.saveVersion == new LifeState().saveVersion,
                      "a v18 save's NC 226A LOWER II is still that section after the v19 and v20 migrations",
                      TrackCatalog.At(mig18.trackIndex).id);
                Check(TrackCatalog.RemapV18Index(3) == 3, "and v18 authored indices stand");
            }

            // CHIMNEY ROCK (v20): the park road's switchbacks, appended after
            // Gillespie Gap. In the list as the last scened venue, a sprint
            // with a finish and a twin in the same scene; a v19 save's twins
            // and sprint sections come out on the same road; and the trap the
            // v18 remap had to be fixed for is pinned: no old index, from a
            // v18 or a v19 save, may land on either Chimney Rock entry.
            {
                int c = TrackCatalog.IndexOf("ChimneyRock");
                var cd = TrackCatalog.At(c);
                Check(cd.id == "ChimneyRock" && c == TrackCatalog.SceneCount - 2 && TrackCatalog.At(TrackCatalog.SceneCount - 1).id == "LakeLure",
                      "Chimney Rock is the scened venue before Lake Lure, the last (v30)", c + " of " + TrackCatalog.SceneCount);
                Check(cd.stage && !cd.loop && cd.FinishIndex > 0, "Chimney Rock is a stage sprint with a finish",
                      cd.FinishIndex);
                int cr = TrackCatalog.IndexOf("ChimneyRockRev");
                Check(TrackCatalog.At(cr).id == "ChimneyRockRev" &&
                      TrackCatalog.SceneIndex(cr) == TrackCatalog.SceneIndex(c),
                      "and has its twin, raced in the same scene", cr);
                // Never a pizza drop, either way up: the par pace (22 m/s)
                // cannot be driven round its hairpins. The owner's call
                // whether it gets a par of its own instead.
                Check(cd.noDelivery && TrackCatalog.At(cr).noDelivery,
                      "Chimney Rock and its twin are out of the delivery roll");
                {
                    // The rolls draw on UnityEngine.Random; hand its state back
                    // afterwards, or every later check that reads a random tip
                    // (the missed-shift dock, TestShiftRoster) sees another day.
                    var keepRandom = Random.state;
                    var ds = new LifeState { day = 1 };
                    bool sentUp = false;
                    for (int i = 0; i < 400 && !sentUp; i++)
                    {
                        int t = LifeRules.DeliveryTrackIndex(ds);
                        if (t == c || t == cr) sentUp = true;
                    }
                    Random.state = keepRandom;
                    Check(!sentUp, "and 400 rolls never send a drop up the park road");
                }

                var mig19 = new LifeState { saveVersion = 19 };
                string[] probe = { "SwissNC226ALowerRev", "GillespieGapRev", "BlowingRockSprint" };
                int[] moved = { 2, 1, 2 };
                bool allSame = true;
                string firstWrong = null;
                for (int p = 0; p < probe.Length; p++)
                {
                    int nowIdx = TrackCatalog.IndexOf(probe[p]);
                    int oldIdx = TrackCatalog.V21IndexOf(probe[p]) - moved[p];
                    var m = new LifeState { saveVersion = 19, trackIndex = oldIdx };
                    m.bookings.Add(new RaceBooking { day = 3, trackIndex = oldIdx });
                    m.blChallenge = new RankChallenge { trackIndex = oldIdx };
                    LifeSimManager.Migrate(m);
                    bool same = TrackCatalog.At(nowIdx).id == probe[p] && m.trackIndex == nowIdx &&
                                m.bookings[0].trackIndex == nowIdx && m.blChallenge.trackIndex == nowIdx &&
                                m.saveVersion >= 20;
                    if (!same) { allSame = false; if (firstWrong == null) firstWrong = probe[p] + " -> " + TrackCatalog.At(m.trackIndex).id; }
                }
                Check(allSame, "a v19 save's NC 226A LOWER II, GILLESPIE GAP II and PARKWAY SPRINT are still those roads after the v20 migration",
                      firstWrong ?? "all three");
                LifeSimManager.Migrate(mig19);
                Check(mig19.saveVersion == CurrentSaveVersion && new LifeState().saveVersion == CurrentSaveVersion, "a v19 save migrates through to v23, where new careers start");
                Check(TrackCatalog.RemapV19Index(3) == 3, "and v19 authored indices stand");
                Check(TrackCatalog.RemapV19Index(19) == TrackCatalog.V21IndexOf("GillespieGap"),
                      "and v19's last authored venue is still Gillespie Gap", TrackCatalog.RemapV19Index(19));

                // The trap: the v18 and v19 lists are today's without what was
                // appended since. Leave an append in and every later index
                // lands one place off - a v18 CITY CIRCUIT II would come back
                // as CHIMNEY ROCK.
                int oldLen18 = TrackCatalog.V21Count - 4, oldLen19 = TrackCatalog.V21Count - 2;
                string leak = null;
                for (int k = 0; k < oldLen18 && leak == null; k++)
                {
                    string id = TrackCatalog.V21IdAt(TrackCatalog.RemapV18Index(k));
                    if (id == "ChimneyRock" || id == "ChimneyRockRev") leak = "v18 " + k + " -> " + id;
                }
                for (int k = 0; k < oldLen19 && leak == null; k++)
                {
                    string id = TrackCatalog.V21IdAt(TrackCatalog.RemapV19Index(k));
                    if (id == "ChimneyRock" || id == "ChimneyRockRev") leak = "v19 " + k + " -> " + id;
                }
                Check(leak == null, "no v18 or v19 index lands on Chimney Rock", leak ?? "none of " + oldLen18 + " / " + oldLen19);

                bool both = false;
                foreach (var h in TrackCatalog.HeldBack)
                    foreach (var a in TrackCatalog.All)
                        if (a.id == h.id) both = true;
                Check(!both, "no venue is both held back and in the list");

                // The car meets look venues up BY ID, and IndexOf answers 0 -
                // CITY CIRCUIT - for an id it does not know: every touge id
                // must be a listed venue, and the park road is one of them.
                var meetField = typeof(PSXRacing.LifeSim.CarMeets).GetField("TougeVenues",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var touge = meetField != null ? meetField.GetValue(null) as string[] : null;
                string unknown = null;
                if (touge != null)
                    foreach (var id in touge)
                        if (TrackCatalog.At(TrackCatalog.IndexOf(id)).id != id) unknown = id;
                Check(touge != null && unknown == null, "every car meet venue is in the list", unknown ?? "all");
                Check(touge != null && System.Array.IndexOf(touge, "ChimneyRock") >= 0,
                      "and the touge meets race up the park road");

                // IT SHIPPED ON FOUR NAMED LEDGES, NOT A WAIVER. The owner,
                // 2026-09-29: "Release now, fix after". All four are fixed and
                // their entries are out: the rise holds took 1040-1041 L and
                // 668 R, the end pad 2 L past the reach, and the fill tail -
                // the owner's pick over a guardrail - 983 R. Pinned: the list
                // is EMPTY, so every edge face on every venue fails again, and
                // the matcher passes none of the four spots it once named; any
                // entry ever added back must be one small, short, dated spot.
                var acc = TrackObstacleAudit.OwnerAccepted;
                Check(acc.Length == 0, "the obstacle audit's owner-accepted list is empty: all four Chimney Rock ledges are fixed", acc.Length);
                string badEntry = null;
                foreach (var e in acc)
                {
                    bool listedVenue = false;
                    foreach (var d in TrackCatalog.Scened) if (d.id == e.venue) listedVenue = true;
                    bool ok = listedVenue && e.venue == "ChimneyRock" && (e.side == -1 || e.side == 1) &&
                              e.fromWp >= 0 && e.toWp >= e.fromWp && e.toWp - e.fromWp <= 1 &&
                              // printed to the centimetre (668 R, since fixed, printed 0.06, just over the 0.06 line)
                              e.maxRiseM >= RoadsideRules.FaceRiseFailM && e.maxRiseM < 0.10f &&
                              e.atM > 0f && e.atM < 12f &&
                              e.accepted == "owner accepted 2026-09-29, fix pending" &&
                              !string.IsNullOrEmpty(e.what);
                    if (!ok && badEntry == null) badEntry = e.Where;
                }
                Check(badEntry == null,
                      "each is one listed spot: a side, at most two stations, under 0.10 m, dated and marked fix pending",
                      badEntry ?? "all");
                Check(TrackObstacleAudit.AcceptedFor("ChimneyRock", false, 1, 983, 0.08f, 7.60f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", false, 1, 983, 0.08f, 7.70f) < 0,
                      "983 R, filled, is a failure again if it ever comes back");
                Check(TrackObstacleAudit.AcceptedFor("ChimneyRock", false, -1, 1041, 0.08f, 5.40f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", false, -1, 1040, 0.09f, 5.60f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", false, 1, 668, 0.062f, 6.95f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", true, -1, 2, 0.08f, 8.85f) < 0,
                      "and so are the three fixed before it: 1040-1041 L, 668 R, 2 L past the reach");
                Check(TrackObstacleAudit.AcceptedFor("ChimneyRock", false, 1, 984, 0.08f, 7.60f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", false, 1, 982, 0.08f, 7.60f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", false, 1, 983, 0.09f, 7.60f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", false, -1, 983, 0.08f, 7.60f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", true, 1, 983, 0.08f, 7.60f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRock", false, 1, 983, 0.08f, 8.30f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("ChimneyRockRev", false, 1, 983, 0.08f, 7.60f) < 0 &&
                      TrackObstacleAudit.AcceptedFor("GillespieGap", false, 1, 983, 0.08f, 7.60f) < 0,
                      "and on nothing else: a station on, a centimetre taller, the other side or kind, half a metre off, another venue");
            }

            // THE BLOWING ROCK SPRINT RACES ON THE LOOP (owner: "just leave
            // the track alone and make start/finish at arbitrary halfway
            // points"). Driven through the applier on the loop's own bake:
            // the list is the whole loop, rotated to the sprint's start, with
            // the finish where the catalog says - both ways round.
            TrackCatalog.EnsureStage(br);
            foreach (var id in new[] { "BlowingRockSprint", "BlowingRockSprintRev" })
            {
                var v = TrackCatalog.At(TrackCatalog.IndexOf(id));
                Check(v.id == id && v.IsSprintVariant && v.sprintOf == "BlowingRock", id + " is a sprint on the loop");
                Check(Mathf.Abs(v.RaceMeters - 6328f) < 8f, id + " is the loop's first 6.3 km",
                      v.RaceMeters.ToString("0") + " m");
                var go = new GameObject("SprintProbe");
                try
                {
                    var tp = go.AddComponent<PSXRacing.TrackPath>();
                    tp.waypoints = (Vector3[])br.stagePts.Clone();
                    tp.spacing = TrackCatalog.Spacing;
                    var ap = go.AddComponent<PSXRacing.RaceHandoffApplier>();
                    ap.ApplySprint(tp, v);
                    int n = br.stagePts.Length;
                    int s0 = Mathf.RoundToInt(v.sprintStartM / TrackCatalog.Spacing) % n;
                    int s1 = Mathf.RoundToInt(v.sprintFinishM / TrackCatalog.Spacing) % n;
                    Check(tp.Count == n, id + " keeps the whole loop", tp.Count + " of " + n);
                    Check(Vector3.Distance(tp.waypoints[0], br.stagePts[s0]) < 0.01f,
                          id + " starts where it says", tp.waypoints[0].ToString("0.0"));
                    Check(tp.sprintFinish > 0 && Vector3.Distance(tp.waypoints[tp.sprintFinish], br.stagePts[s1]) < 0.01f,
                          id + " finishes where it says", tp.sprintFinish);
                    Check(Mathf.Abs(tp.sprintFinish * TrackCatalog.Spacing - v.RaceMeters) < 8f,
                          id + " finish is its quoted distance from the start", (tp.sprintFinish * TrackCatalog.Spacing).ToString("0") + " m");
                    // Driven the right way: the second waypoint is the road
                    // AFTER the start in the direction of the sprint.
                    int next = v.sprintReverse ? (s0 - 1 + n) % n : (s0 + 1) % n;
                    Check(Vector3.Distance(tp.waypoints[1], br.stagePts[next]) < 0.01f, id + " runs the right way round");
                }
                finally { Object.DestroyImmediate(go); }
            }
        }

        // ---------------------------------------------------------------
        //  The replay
        // ---------------------------------------------------------------
        /// <summary>The pure half of the replay: frames interpolate, the
        /// clock clamps, and a director plans lenses beside a road rather
        /// than on it. The play-mode half is tools/replay-check.ps1.</summary>
        static void TestReplay()
        {
            Line("replay:");
            var go = new GameObject("ReplayTest");
            try
            {
                var rp = go.AddComponent<RaceReplay>();
                var times = new List<float> { 0f, 1f, 2f };
                var frames = new List<RaceReplay.Frame>
                {
                    new RaceReplay.Frame { pos = new Vector3(0f, 0f, 0f), rot = Quaternion.identity, rpm = 1000f, gear = 1, place = 3 },
                    new RaceReplay.Frame { pos = new Vector3(10f, 0f, 0f), rot = Quaternion.identity, rpm = 3000f, gear = 2, place = 2 },
                    new RaceReplay.Frame { pos = new Vector3(20f, 0f, 0f), rot = Quaternion.Euler(0f, 90f, 0f), rpm = 5000f, gear = 3, place = 1 },
                };
                rp.InjectForTest(null, times, frames);
                Check(Mathf.Approximately(rp.Duration, 2f), "duration is the last sample's clock", rp.Duration);
                var mid = rp.SampleForTest(0.5f);
                Check(Mathf.Abs(mid.pos.x - 5f) < 1e-3f, "a pose halfway between two samples is halfway", mid.pos.x);
                Check(Mathf.Abs(mid.rpm - 2000f) < 1e-2f, "and so are the revs", mid.rpm);
                Check(mid.gear == 2, "the gear snaps to the nearer sample", mid.gear);
                var late = rp.SampleForTest(1.75f);
                Check(late.place == 1, "so does the position", late.place);
                Check(Mathf.Abs(rp.SampleForTest(-1f).pos.x) < 1e-3f, "before the first sample is the first sample");
                Check(Mathf.Abs(rp.SampleForTest(9f).pos.x - 20f) < 1e-3f, "after the last is the last");
                var turned = rp.SampleForTest(1.5f);
                Check(Mathf.Abs(Mathf.DeltaAngle(turned.rot.eulerAngles.y, 45f)) < 0.5f,
                      "rotation slerps between samples", turned.rot.eulerAngles.y);
                Check(!rp.Available, "a synthetic recording of two seconds is exactly the floor", rp.Available);
            }
            finally { Object.DestroyImmediate(go); }

            // The director, on a synthetic 200 m ring of 4 m stations.
            var tgo = new GameObject("ReplayRing");
            try
            {
                var path = tgo.AddComponent<TrackPath>();
                int n = 314;
                path.waypoints = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    float a = i / (float)n * Mathf.PI * 2f;
                    path.waypoints[i] = new Vector3(Mathf.Cos(a) * 200f, 0f, Mathf.Sin(a) * 200f);
                }
                path.curvatures = new float[n];
                path.spacing = 4f; path.roadWidth = 9.5f;
                var plan = ReplayCamera.Plan(path, 9.5f, (x, z) => 0f, (a, b) => false);
                int expect = Mathf.Max(1, n / Mathf.Max(8, Mathf.RoundToInt(ReplayCamera.StationEveryM / 4f)));
                Check(plan.Count == expect, "one lens per " + ReplayCamera.StationEveryM + " m of road", plan.Count + " vs " + expect);
                bool offRoad = true, onGround = true, lowsExist = false, ordered = true;
                for (int i = 0; i < plan.Count; i++)
                {
                    var st = plan[i];
                    float r = new Vector2(st.pos.x, st.pos.z).magnitude;
                    // Off the tarmac by at least the road's half width plus the
                    // low lens's stand-off, and never further than the high one.
                    if (Mathf.Abs(r - 200f) < 9.5f * 0.5f + ReplayCamera.LowStandoffM - 0.5f ||
                        Mathf.Abs(r - 200f) > 9.5f * 0.5f + ReplayCamera.HighStandoffM + 0.5f) offRoad = false;
                    float eye = st.low ? ReplayCamera.LowEyeM : ReplayCamera.HighEyeM;
                    if (Mathf.Abs(st.pos.y - eye) > 0.01f) onGround = false;
                    if (st.low) lowsExist = true;
                    if (i > 0 && st.idx <= plan[i - 1].idx) ordered = false;
                }
                Check(offRoad, "every lens stands beside the road, not on it");
                Check(onGround, "every lens stands at its eye height over the ground");
                Check(lowsExist, "some lenses are the low, wide, by-the-kerb kind");
                Check(ordered, "lenses are planted in route order");
                // A lens told to avoid the first quarter never stands there.
                var avoided = ReplayCamera.Plan(path, 9.5f, (x, z) => 0f, (a, b) => false, idx => idx < n / 4);
                bool none = true;
                foreach (var st in avoided) if (st.idx < n / 4) none = false;
                Check(none && avoided.Count < plan.Count, "a lens is never planted where it is told not to", avoided.Count);
            }
            finally { Object.DestroyImmediate(tgo); }
        }

        // ---------------------------------------------------------------
        //  The race map
        // ---------------------------------------------------------------
        /// <summary>The HUD's map and the picker's use one projection, and it
        /// puts every station of the road inside the picture with a margin.</summary>
        static void TestRaceMap()
        {
            Line("race map:");
            int checkedVenues = 0;
            foreach (var t in TrackCatalog.Scened)
            {
                if (t.IsRoam) continue;
                if (!TrackCatalog.MapFrameFor(t, 72, out var f)) { Check(false, t.id + " has a map frame"); continue; }
                var pts = TrackCatalog.Sample(t, TrackCatalog.Spacing);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var p in pts)
                {
                    lo = Mathf.Min(lo, Mathf.Min(f.X(p.x), f.Y(p.z)));
                    hi = Mathf.Max(hi, Mathf.Max(f.X(p.x), f.Y(p.z)));
                }
                Check(lo >= 4f && hi <= 68f, t.id + " map keeps the whole road inside the picture",
                      lo.ToString("0.0") + ".." + hi.ToString("0.0"));
                var hud = TrackCatalog.Thumbnail(t, 72, hud: true);
                var pick = TrackCatalog.Thumbnail(t, 128);
                Check(hud != null && hud.width == 72 && pick != null && pick.width == 128,
                      t.id + " HUD and picker maps are cached apart");
                checkedVenues++;
            }
            Check(checkedVenues >= 10, "every venue with a centreline was mapped", checkedVenues);
        }

        static void TestCameraViews()
        {
            Line("cameras:");
            int enumCount = System.Enum.GetValues(typeof(ChaseCamera.View)).Length;
            // The HUD indexes ViewNames by the enum value, so a view added to one
            // and not the other is an IndexOutOfRange the first time it is used.
            Check(ChaseCamera.ViewNames.Length == enumCount,
                  "every camera view has a name", ChaseCamera.ViewNames.Length + " vs " + enumCount);
            // The touch button indexes the short list every frame, so a view
            // added to the enum and not to it is an IndexOutOfRange in Update.
            Check(ChaseCamera.ShortNames.Length == enumCount,
                  "every camera view has a short name",
                  ChaseCamera.ShortNames.Length + " vs " + enumCount);
            Check(enumCount >= 7, "seven views or more", enumCount);
            // TOP DOWN has to stay the highest value in the enum. It is the one
            // conditional view — drag strips only — and the cycle drops it by
            // SHORTENING itself by one, which quietly cycles through the wrong
            // set the moment something is added after it.
            Check((int)ChaseCamera.View.TopDown == enumCount - 1,
                  "top-down is the last view in the cycle", (int)ChaseCamera.View.TopDown);
        }

        // ---------------------------------------------------------------
        //  Tools and inspection
        // ---------------------------------------------------------------
        static void TestToolbox()
        {
            Line("toolbox:");
            var s = LifeRules.SeedNewGame("TOOLS", 25, 3);
            Check(Toolbox.Owned(s, Toolbox.Jack), "the floor jack comes free with the first car");
            Check(!Toolbox.Owned(s, Toolbox.Lift), "the lift does not");

            s.money = 10;
            Check(Toolbox.Buy(s, Toolbox.Lift) != null, "cannot buy a lift with $10");
            s.money = 5000;
            Check(Toolbox.Buy(s, Toolbox.Lift) == null, "can buy one with $5,000");
            Check(Toolbox.Owned(s, Toolbox.Lift), "and then owns it");
            Check(s.money == 5000 - 2200, "and paid for it", s.money);
            Check(Toolbox.Buy(s, Toolbox.Lift) != null, "cannot buy it twice");
        }

        /// <summary>
        /// The invariant that matters most here is coverage: every fault the
        /// pools can roll must be findable somewhere on the inspection map. A
        /// hidden fault with no home is one the player can never diagnose and
        /// never repair, and nothing in the game would ever report that — the
        /// car would simply be permanently, inexplicably slow.
        /// </summary>
        static void TestInspection()
        {
            Line("inspection:");
            Check(Inspection.Order.Length == 8, "eight components", Inspection.Order.Length);

            var homes = new HashSet<string>();
            var subKeys = new HashSet<string>();
            foreach (var c in Inspection.Order)
            {
                var subs = Inspection.SubsOf(c);
                Check(subs.Length > 0, Inspection.Name(c) + " has sub-checks", subs.Length);
                foreach (var sub in subs)
                {
                    Check(subKeys.Add((int)c + ":" + sub.key),
                          "unique sub key " + Inspection.Name(c) + "/" + sub.key);
                    // A sub that can find something must say what finding it
                    // looks like, or the reveal prints an empty line.
                    Check(sub.ids.Length == 0 || !string.IsNullOrEmpty(sub.found),
                          sub.label + " has prose for a find");
                    Check(!string.IsNullOrEmpty(sub.clean), sub.label + " has prose for a clean check");
                    foreach (var id in sub.ids) homes.Add(id);
                }
            }

            var orphans = new List<string>();
            foreach (var p in FaultCatalog.Pools)
                if (!homes.Contains(p.id) && !orphans.Contains(p.id)) orphans.Add(p.id);
            Check(orphans.Count == 0, "every pool fault has somewhere to be found",
                  orphans.Count == 0 ? null : string.Join(", ", orphans.ToArray()));

            // The roll stays inside its band whatever the tools are, including
            // the worst case: an underside check with no lift and no lamp.
            // SeedNewGame(name, age, job) deliberately does NOT hand out a car —
            // the wizard picks one — so the fallback has to be seeded by hand or
            // ActiveCar is null and every car-shaped assertion below is an NRE
            // rather than a failure.
            var s = LifeRules.SeedNewGame("INSPECT", 25, 3);
            LifeRules.SeedFallbackCar(s);
            var bare = Toolbox.AccessFor(s, s.ActiveCar);
            var loaded = new Toolbox.Access { lift = true, impact = true, scope = true, lamp = true,
                                              raise = Toolbox.Raise.Lift };
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var c in Inspection.Order)
                foreach (var sub in Inspection.SubsOf(c))
                    foreach (var acc in new[] { bare, loaded })
                    {
                        s.mechSkill = acc.lift ? 100f : 0f;
                        float p = Inspection.FindChance(s, sub, acc);
                        lo = Mathf.Min(lo, p); hi = Mathf.Max(hi, p);
                    }
            Check(lo >= 0.05f && hi <= 0.95f, "find chance stays in 0.05-0.95",
                  lo.ToString("0.00") + ".." + hi.ToString("0.00"));

            // The raise ladder. Underside checks are the reason the jack exists,
            // so the thing worth asserting is that a car on the floor cannot
            // reach them and a car in the air can — and that the frame rails
            // stay behind the lift whatever else the player owns. Every one of
            // these reads as "the button did nothing" if it silently inverts.
            var oilPan = System.Array.Find(Inspection.SubsOf(Inspection.Comp.Engine),
                                           x => x.key == "oilpan");
            var rails = System.Array.Find(Inspection.SubsOf(Inspection.Comp.Body),
                                          x => x.key == "framerails");
            var plugCheck = System.Array.Find(Inspection.SubsOf(Inspection.Comp.Engine),
                                              x => x.key == "plugs");
            Check(oilPan != null && rails != null && plugCheck != null,
                  "the ladder's three worked examples exist");
            if (oilPan != null && rails != null && plugCheck != null)
            {
                var ground = new Toolbox.Access { raise = Toolbox.Raise.Ground };
                var stands = new Toolbox.Access { raise = Toolbox.Raise.Stands };
                var lifted = new Toolbox.Access { lift = true, raise = Toolbox.Raise.Lift };
                Check(!Inspection.Reachable(oilPan, ground), "no underside check on the ground");
                Check(Inspection.Reachable(oilPan, stands), "stands open the underside");
                Check(Inspection.Reachable(plugCheck, ground),
                      "a check you can make standing up needs no jack");
                Check(!Inspection.Reachable(rails, stands), "frame rails refuse the stands");
                Check(Inspection.Reachable(rails, lifted), "frame rails open on the lift");
                Check(!string.IsNullOrEmpty(Inspection.RefusalFor(oilPan, ground)) &&
                      !string.IsNullOrEmpty(Inspection.RefusalFor(rails, stands)),
                      "every refusal says what would fix it");
                s.mechSkill = 0f;
                Check(Inspection.FindChance(s, oilPan, lifted) >
                      Inspection.FindChance(s, oilPan, stands),
                      "the lift beats the stands underneath");

                // Nobody pulls a wheel with the car sat on it, so an impact
                // wrench on the ground buys nothing and the same wrench with
                // the car on stands buys everything.
                var pads = System.Array.Find(Inspection.SubsOf(Inspection.Comp.Wheels),
                                             x => x.key == "pads");
                var wrenchDown = new Toolbox.Access { impact = true, raise = Toolbox.Raise.Ground };
                var wrenchUp = new Toolbox.Access { impact = true, raise = Toolbox.Raise.Stands };
                Check(pads != null, "the brake pad check exists");
                if (pads != null)
                {
                    Check(Inspection.FindChance(s, pads, wrenchDown) <= 0.15f,
                          "a wrench with the car on the floor is still guesswork",
                          Inspection.FindChance(s, pads, wrenchDown));
                    Check(Inspection.FindChance(s, pads, wrenchUp) > 0.15f,
                          "the same wrench with it on stands takes the wheel off",
                          Inspection.FindChance(s, pads, wrenchUp));
                }
            }

            // Owning a lift is not the same as being under the car, and the two
            // must not drift: putting a car up puts THAT car up.
            var upCar = s.ActiveCar;
            if (upCar == null) { Check(false, "the seeded career has a car to raise"); return; }
            Check(Toolbox.RaiseOf(s, upCar) == Toolbox.Raise.Ground, "a car starts on its wheels");
            Toolbox.ToggleRaise(s, upCar);
            Check(Toolbox.RaiseOf(s, upCar) == Toolbox.Raise.Stands,
                  "with no lift owned, the jack is what you get", upCar.raised);
            s.tools.Add(Toolbox.Lift);
            Toolbox.ToggleRaise(s, upCar);      // down
            Toolbox.ToggleRaise(s, upCar);      // and back up, now onto the lift
            Check(Toolbox.RaiseOf(s, upCar) == Toolbox.Raise.Lift,
                  "a bought lift is what the same button raises onto", upCar.raised);
            s.tools.Remove(Toolbox.Lift);
            Check(Toolbox.RaiseOf(s, upCar) == Toolbox.Raise.Stands,
                  "a save claiming a lift nobody owns is clamped, not trusted");
            Toolbox.SetRaise(s, upCar, Toolbox.Raise.Ground);

            // Entering costs a slot; re-entering the same day does not, so a
            // mis-tap in the garage cannot burn a third of the player's day.
            var car = s.ActiveCar;
            Check(car != null, "the seeded career has a car to inspect");
            if (car == null) return;
            int slots = s.slotsActiveToday;
            Inspection.Enter(s, car);
            Check(s.slotsActiveToday == slots + 1, "opening an inspection costs a slot");
            int after = s.slotsActiveToday;
            Inspection.Enter(s, car);
            Check(s.slotsActiveToday == after, "re-entering the same day is free");

            // A planted hidden fault is findable, and the latch means one tap
            // per sub per day whatever the answer was.
            car.faults.Clear();
            car.faults.Add(new CarFault { id = "spark_plugs", label = "Worn Spark Plugs",
                                          hidden = true, diagnosed = false, stat = "engine" });
            s.mechSkill = 100f;
            var plugs = System.Array.Find(Inspection.SubsOf(Inspection.Comp.Engine),
                                          x => x.key == "plugs");
            Check(plugs != null, "the spark plug check exists");

            int found = 0;
            for (int attempt = 0; attempt < 40 && found == 0; attempt++)
            {
                car.inspectedSubs.Clear();
                var res = Inspection.Check(s, car, Inspection.Comp.Engine, plugs);
                if (res.revealed.Count > 0) found++;
                // Second call on the same day must latch rather than re-roll.
                var again = Inspection.Check(s, car, Inspection.Comp.Engine, plugs);
                Check(attempt > 0 || again.revealed.Count == 0, "a sub only rolls once a day");
                if (found > 0) break;
                car.faults[0].hidden = true; car.faults[0].diagnosed = false;
            }
            Check(found > 0, "a planted hidden fault can be found");
            Check(!car.faults[0].hidden, "and stops being hidden once it is");

            // A hidden fault afflicts the car BEFORE it is found. If it did not,
            // inspecting would only ever cost money.
            var sick = new OwnedCar();
            sick.faults.Add(new CarFault { id = "spark_plugs", hidden = true, label = "x" });
            var agg = FaultCatalog.Aggregate_(sick);
            var eff = FaultCatalog.Effect("spark_plugs");
            Check(Mathf.Abs(agg.accelMult - eff.accelMult) < 0.001f,
                  "a hidden fault still slows the car", agg.accelMult);
        }

        /// <summary>
        /// The X-ray reads the catalog's own engine and drivetrain strings, so
        /// the thing that can silently break is the PARSE: an eType this does
        /// not recognise falls back to an inline four, and a V12 drawn as a
        /// four-pot is wrong in a way no exception reports.
        /// </summary>
        static void TestCarXray()
        {
            Line("x-ray:");
            Check(CarXray.ShapeOf("L4 (DOHC)").kind == "inline", "L4 is an inline");
            Check(CarXray.ShapeOf("L4 (DOHC)").perBank == 4, "L4 has four pots",
                  CarXray.ShapeOf("L4 (DOHC)").perBank);
            Check(CarXray.ShapeOf("V8 (OHV)").kind == "vee", "V8 is a vee");
            Check(CarXray.ShapeOf("V8 (OHV)").perBank == 4, "V8 is four a bank",
                  CarXray.ShapeOf("V8 (OHV)").perBank);
            Check(CarXray.ShapeOf("Boxer4").kind == "flat", "a boxer lies flat");
            Check(CarXray.ShapeOf("Rotor2 (Rotary)").kind == "rotary", "Rotor2 is a rotary");
            // The source data carries one 'Rotar2' typo and special-cases it.
            Check(CarXray.ShapeOf("Rotar2").kind == "rotary", "so is the Rotar2 typo");
            Check(CarXray.ShapeOf(null).kind == "inline", "an unknown engine still draws something");

            if (!CarCatalog.Ready) { Check(false, "catalog loaded for the x-ray sweep"); return; }

            // Sweep the whole catalog: count how many fall through to the
            // default. A handful is expected (blank eType); a hundred means the
            // parser is missing a spelling the data actually uses.
            int unparsed = 0, cars = 0;
            var layouts = new HashSet<string>();
            foreach (var spec in CarCatalog.All)
            {
                cars++;
                if (!string.IsNullOrEmpty(spec.drv)) layouts.Add(spec.drv.ToUpperInvariant());
                if (string.IsNullOrEmpty(spec.eType)) continue;
                var sh = CarXray.ShapeOf(spec.eType);
                bool looksDefault = sh.kind == "inline" && sh.perBank == 4;
                bool reallyL4 = spec.eType.ToUpperInvariant().StartsWith("L4");
                if (looksDefault && !reallyL4) unparsed++;
            }
            Check(unparsed * 20 < cars, "the engine parser covers the catalog",
                  unparsed + " of " + cars + " fell through");

            // Every layout code the catalog uses must have a branch, or those
            // cars draw the FR fallback and quietly claim the wrong layout.
            var known = new HashSet<string> { "FR", "FF", "MR", "RR", "4WD" };
            var missing = new List<string>();
            foreach (var l in layouts) if (!known.Contains(l)) missing.Add(l);
            Check(missing.Count == 0, "every drivetrain code the catalog uses has a layout",
                  missing.Count == 0 ? null : string.Join(", ", missing.ToArray()));

            // Block dimensions have to stay inside the car, or the drawing
            // spills past the body outline.
            bool fits = true;
            foreach (var spec in CarCatalog.All)
            {
                var d = CarXray.EngineDims(CarXray.ShapeOf(spec.eType), 4.1f, 1.72f);
                if (d.x > 4.1f * 0.6f || d.y > 1.72f * 0.85f) fits = false;
            }
            Check(fits, "no engine block is drawn bigger than the car it is in");
        }

        static void TestCalendarPipeline()
        {
            Line("calendar (35 days):");
            var s = LifeRules.SeedNewGame("TESTER", 25, 3);   // OFFICE JOB
            s.money = 100000;                                  // isolate from bill pressure

            int paydays = 0, bills = 0;
            for (int i = 0; i < 35; i++)
            {
                int before = s.calendarLog.Count;
                s.pendingSalary += 100;      // stand in for a worked week
                s.workedToday = true;        // no-show ladder is not under test here
                s.foodStock = 1;
                LifeRules.EatMeal(s, "regular");
                LifeRules.SleepUntilMorning(s);
                for (int j = before; j < s.calendarLog.Count; j++)
                {
                    if (s.calendarLog[j].Contains("PAYDAY")) paydays++;
                    if (s.calendarLog[j].Contains("BILLS") ||
                        s.calendarLog[j].Contains("bills")) bills++;
                }
            }

            Check(s.day == 36, "35 sleeps land on day 36", s.day);
            // Day 1 is a Friday and months are a flat 30 days, so 35 days covers
            // Fridays 1/8/15/22/29 and exactly one 1st-of-month (day 31).
            Check(paydays == 5, "5 paydays in 35 days", paydays);
            Check(bills == 1, "1 bills fire in 35 days", bills);
            Check(s.health >= 95f, "a fed, rested month keeps health high", s.health);

            // The other direction: the hunger ladder must actually bite, or the
            // three-decisions-a-day tension the whole clock exists for is fake.
            var starve = LifeRules.SeedNewGame("TESTER", 25, 3);
            starve.money = 100000;
            for (int i = 0; i < 20; i++) { starve.workedToday = true; LifeRules.SleepUntilMorning(starve); }
            Check(starve.health <= 0f, "20 days without food is fatal-grade", starve.health);
            // NOTE: nothing currently CONSUMES health at 0 — faithful to RG2,
            // where health only gates gym level 3 and a recovery bonus. If the
            // starvation ladder should have teeth, that is a design decision to
            // make deliberately, not a port bug to fix quietly.
        }

        static void TestRepairEconomy()
        {
            Line("repair economy:");
            var s = LifeRules.SeedNewGame("TESTER", 25, 3);
            LifeRules.SeedFallbackCar(s);      // the lane picker is UI; take the built-in
            var car = s.ActiveCar;
            Check(car != null, "seeded car exists");
            if (car == null) return;

            // Grind the car down the way racing does, until something breaks.
            int races = 0;
            while (car.faults.Count == 0 && races < 40)
            {
                car.fuel = 100f;
                RaceHandoff.ResultReady = true;
                RaceHandoff.CarId = car.id;
                RaceHandoff.MetersDriven = 3f * 1168f;
                RaceHandoff.FinishPos = 2;
                RaceHandoff.FieldSize = 4;
                RaceHandoff.DriftSeconds = 8f;
                LifeRules.ApplyRaceResult(s);
                races++;
            }
            Check(car.faults.Count > 0, "a fault surfaces within 40 races (took " + races + ")",
                  car.faults.Count);
            if (car.faults.Count == 0) return;

            var f = car.faults[0];
            Check(!string.IsNullOrEmpty(f.label) && f.cost > 0,
                  "the fault is catalogued (named + priced): " + f.label + " $" + f.cost);
            Check(f.stat == "engine" || f.stat == "tires" || f.stat == "hp",
                  "fault sits on a real stat lane", f.stat);

            // The dealer is the QUICK one: it quotes no days, keeps the car for
            // the block it was dropped off in and hands it back at the next.
            var q = FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Dealer);
            var shop1 = BodyShop.VenueFor(f.id);   // (life148: the roll may be a dent, and that is the paint shop's)
            var qm = FaultCatalog.GetQuote(s, car, f, shop1);
            var qd = FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Diy);
            Check(q.price > qm.price && qm.price > qd.price,
                  "dealer > mechanic > DIY pricing", qd.price + "/" + qm.price + "/" + q.price);
            Check(q.days == 0 && qm.days >= 1, "dealer same-day, mechanic takes days");
            Check(!qd.available, "DIY is out of reach at starting skill 15 (diff " + qd.difficulty + ")");

            float before = StatOf(car, f.stat);
            s.money = 999999;
            s.slotIndex = LifeRules.MorningSlot;
            string err = LifeRules.OrderRepair(s, car, f, FaultCatalog.Venue.Dealer);
            Check(err == null, "dealer repair is accepted", err);
            Check(CarWhere.PlaceOf(s, car) == CarPlace.Dealership && CarWhere.Away(s, car),
                  "and the car is AT THE DEALERSHIP until it is done", CarWhere.PlaceOf(s, car));
            Check(StatOf(car, f.stat) <= before + 0.001f,
                  "nothing is fixed the moment the money changes hands", StatOf(car, f.stat));
            LifeRules.Sleep(s);   // morning -> day: one block
            Check(StatOf(car, f.stat) > before,
                  "one block later the repaired stat went UP", before + " -> " + StatOf(car, f.stat));
            Check(!car.faults.Exists(x => x.id == f.id), "the fault is gone");
            Check(!CarWhere.Away(s, car) && s.pendingParts.Count == 0,
                  "and the car is home, with nothing left in the queue", s.pendingParts.Count);

            // Queued repairs must not resolve early, and must resolve on time.
            if (car.faults.Count > 0)
            {
                var f2 = car.faults[0];
                var q2 = FaultCatalog.GetQuote(s, car, f2, BodyShop.VenueFor(f2.id));
                LifeRules.OrderRepair(s, car, f2, BodyShop.VenueFor(f2.id));
                Check(s.pendingParts.Count == 1, "the job is queued", s.pendingParts.Count);
                LifeRules.SleepUntilMorning(s);
                bool stillQueued = s.pendingParts.Count > 0;
                Check(q2.days <= 1 || stillQueued, "a multi-day job does not finish overnight");
                for (int i = 0; i < 8; i++) LifeRules.SleepUntilMorning(s);
                Check(s.pendingParts.Count == 0, "the job resolves once its day arrives",
                      s.pendingParts.Count);
            }

            // The whole point of L1: wear must be a round trip, not a ratchet.
            var worn = s.ActiveCar;
            worn.engine = 20f;
            int svcCost = LifeRules.ServiceCost(worn, LifeRules.MechanicServices[1].cost);
            s.money = svcCost;
            LifeRules.BuyService(s, worn, 1);   // ENGINE TUNE-UP +35
            Check(worn.engine > 20f, "a service restores condition", worn.engine);
            Check(s.money == 0, "and charges for it", s.money);
        }

        /// <summary>
        /// The pad's map of a page: down goes down, right goes right.
        ///
        /// Worth asserting because nothing else can see it. The navigation
        /// graph is built at runtime over a UI that is also built at runtime,
        /// so a compile proves nothing and a screenshot shows a page that looks
        /// perfectly fine while the cursor walks through it sideways — which is
        /// exactly what happened: every control was chained in CREATION order,
        /// so a repair row's DIY / MECH / DLR buttons, which sit side by side,
        /// were three presses of DOWN. A page with four faults on it took ten.
        ///
        /// Built from bare RectTransforms rather than from a real screen: with
        /// anchorMin == anchorMax a rect resolves from its own sizeDelta and
        /// needs no canvas, so this measures the graph and not the layout.
        /// </summary>
        static void TestMenuNavigation()
        {
            Line("menu navigation:");
            var root = new GameObject("NavTest", typeof(RectTransform));
            var rootRT = (RectTransform)root.transform;

            UnityEngine.UI.Selectable Btn(string name, float x, float y, float w, float h)
            {
                var go = new GameObject(name, typeof(RectTransform));
                go.transform.SetParent(rootRT, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(w, h);
                rt.anchoredPosition = new Vector2(x, y);
                var img = go.AddComponent<UnityEngine.UI.Image>();
                var b = go.AddComponent<UnityEngine.UI.Button>();
                b.targetGraphic = img;
                return b;
            }

            // A page shaped like the garage tab: a full-width caption row, then
            // a fault's three venue quotes side by side, then another one.
            var head = Btn("head", 0f, 0f, 600f, 44f);
            var diy1 = Btn("diy1", -260f, -60f, 250f, 40f);
            var mech1 = Btn("mech1", 0f, -60f, 250f, 40f);
            var dlr1 = Btn("dlr1", 260f, -60f, 250f, 40f);
            var diy2 = Btn("diy2", -260f, -140f, 250f, 40f);
            var all = new List<UnityEngine.UI.Selectable>
                { head, diy1, mech1, dlr1, diy2 };

            var lines = MenuNav.Lines(all);
            Check(lines.Count == 3, "three side-by-side buttons are ONE line, not three",
                  lines.Count + " lines");

            MenuNav.Grid(all);
            Check(diy1.navigation.selectOnRight == mech1, "right off DIY reaches MECH");
            Check(mech1.navigation.selectOnRight == dlr1, "and MECH reaches DLR");
            Check(diy1.navigation.selectOnDown == diy2,
                  "DOWN off DIY skips the rest of its row and lands on the next one");
            Check(dlr1.navigation.selectOnLeft == mech1, "left off DLR walks back");
            Check(dlr1.navigation.selectOnRight == null,
                  "and right off the last button in a row does not wrap across the page");
            Check(diy1.navigation.selectOnUp == head, "UP off the row reaches the caption above it");
            Check(mech1.navigation.selectOnUp == head,
                  "from every button in the row, not just the first");

            // ---- TWO COLUMNS THAT SHARE NO LINE ---------------------------
            //
            // The shape of the AT HOME page, and the one the pad could not
            // cross: a race column on the left and a day column on the right,
            // stepping on different pitches so no row of one lines up with a
            // row of the other. Wiring left/right strictly within a line left
            // the two halves as separate graphs — "I have to be on clock in to
            // go left" — and it only took ONE optional button going away.
            var colL = Btn("colL", -300f, -300f, 250f, 60f);
            var colR = Btn("colR", 300f, -340f, 250f, 46f);
            var two = new List<UnityEngine.UI.Selectable> { colL, colR };
            Check(MenuNav.Lines(two).Count == 2,
                  "the two columns really do not share a line in this fixture");
            MenuNav.Grid(two);
            Check(colL.navigation.selectOnRight == colR,
                  "RIGHT crosses the gutter even when nothing on that line is to the right");
            Check(colR.navigation.selectOnLeft == colL, "and LEFT crosses back");

            // ...but the fallback must not turn into the flinging the header
            // comment rejects: a control far up the page is not "to the left".
            var farUp = Btn("farUp", -300f, 400f, 250f, 40f);
            var lone = Btn("lone", 300f, -340f, 250f, 46f);
            var apart = new List<UnityEngine.UI.Selectable> { farUp, lone };
            MenuNav.Grid(apart);
            Check(lone.navigation.selectOnLeft == null,
                  "and does not fling the cursor to something 740 units up the page");

            // The tab bar joins to the LINE under it, at the column you left.
            var tabA = Btn("tabA", -260f, 120f, 250f, 44f);
            var tabB = Btn("tabB", 260f, 120f, 250f, 44f);
            var tabs = new List<UnityEngine.UI.Selectable> { tabA, tabB };
            MenuNav.JoinLines(tabs, all, tabB);
            Check(head.navigation.selectOnUp == tabB,
                  "UP off the body returns to the tab you are ON, not the first tab");
            // AND THE OTHER WAY. DOWN off the bottom row reached the tabs and
            // one more DOWN reached the top of the body, while UP off a tab
            // reached nothing at all: "when I go down to the bottom and press
            // down once more it puts me to the top, but when I press up it
            // doesn't put me back to the bottom."
            Check(tabB.navigation.selectOnUp == diy2,
                  "and UP off a tab reaches the bottom of the page, closing the wrap both ways");
            Check(diy2.navigation.selectOnDown == tabB,
                  "which is where DOWN off the bottom row came from");

            Object.DestroyImmediate(root);
        }

        /// <summary>
        /// A FAULT NEEDS A CAUSE. The owner's report: "new faults appear after
        /// a race... even when I clear all faults and do not damage the car,
        /// new faults appear the next time I warp."
        ///
        /// Both halves of that are asserted here, and the second is the one
        /// worth having: ApplyRaceResult runs on every stamped leg, including
        /// the ones that cover no ground (a town shop door, a crossing turned
        /// back at), so "did this leg go anywhere" is the question that decides
        /// whether anything can break. The shape of the curve is pinned rather
        /// than the roll, because the roll is a roll.
        /// </summary>
        static void TestWearFaultCause()
        {
            Line("wear faults have a cause:");

            // A warp is not a journey.
            Check(LifeRules.WearFaultChance(5f, 0f) == 0f,
                  "a leg of ZERO metres cannot break a thing, however worn");
            Check(LifeRules.WearFaultChance(5f, LifeRules.WearFaultMinM - 1f) == 0f,
                  "nor can the crawl off the driveway");

            // A healthy car is a healthy car however far it goes.
            Check(LifeRules.WearFaultChance(100f, 400000f) == 0f,
                  "a lane above the line never throws one, at any distance");
            Check(LifeRules.WearFaultChance(LifeRules.WearFaultBelow, 10000f) == 0f,
                  "and the line itself is not below the line");

            // It has to be a ROLL, not a certainty. This is the actual bug:
            // the old gate handed out a fault every time it was asked.
            float worn = LifeRules.WearFaultChance(20f, 5000f);
            Check(worn > 0f && worn < 1f,
                  "a worn lane over a race is a CHANCE, not a promise", worn);
            Check(worn < 0.5f,
                  "and not better than even over one race", worn);

            // Monotone in both inputs, which is the whole claim being made
            // about it: more wear, or more distance, means more risk.
            Check(LifeRules.WearFaultChance(5f, 5000f) > LifeRules.WearFaultChance(30f, 5000f),
                  "deeper wear is likelier than shallow over the same distance");
            Check(LifeRules.WearFaultChance(20f, 20000f) > LifeRules.WearFaultChance(20f, 2000f),
                  "and further is likelier than shorter on the same lane");
            Check(LifeRules.WearFaultChance(1f, 300000f) > 0.9f,
                  "a ruined lane driven far enough is near certain");

            // END TO END, through the real apply-back. A car with every lane
            // on the floor and no faults on it, banked over a leg that went
            // nowhere, must come back exactly as it went in. Run repeatedly
            // because the failure being guarded against was a CERTAINTY: one
            // pass of the old code would have added three.
            var s = LifeRules.SeedNewGame("TESTER", 25, 3);
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar;
            car.engine = car.tires = car.carHP = 5f;
            car.faults.Clear();
            for (int i = 0; i < 25; i++)
            {
                RaceHandoff.ClearAll();
                RaceHandoff.ResultReady = true;
                RaceHandoff.FreeRoam = true;
                RaceHandoff.CommuteLeg = true;      // a shop door, not a journey
                RaceHandoff.CarId = car.id;
                RaceHandoff.MetersDriven = 0f;
                RaceHandoff.DamageScore = 0f;
                LifeRules.ApplyRaceResult(s);
            }
            Check(car.faults.Count == 0,
                  "25 zero-metre warps on a ruined car leave it exactly as it was",
                  car.faults.Count);

            // And the other cause still works: a hard enough crash is a fault
            // whatever the distance, because that is a thing that happened.
            car.faults.Clear();
            RaceHandoff.ClearAll();
            RaceHandoff.ResultReady = true;
            RaceHandoff.CarId = car.id;
            RaceHandoff.MetersDriven = 0f;
            RaceHandoff.DamageScore = LifeRules.ImpactFaultThreshold * 3f;
            // R0a re-pin: the fault is rolled at the HIT now (CrashStopGap) and
            // the exit stamp hands it over; stand in for a 12 m/s nose-in
            // whose dice came up bumper and alignment.
            if (CrashStopGap.On)
            {
                var d = new CrashStopGap.Draws { paint = 0.5f, bumper = 0.1f, body = 0.5f, radiator = 0.9f, radAmt = 0.5f, align = 0.1f };
                CrashStopGap.StampOutcome(true, CrashStopGap.Resolve(CrashStopGap.ZoneFront, -1, 12f,
                                                                     CrashStopGap.Bumper.Plastic, d));
            }
            LifeRules.ApplyRaceResult(s);
            Check(car.faults.Count > 0, "but a heavy crash still bends something",
                  car.faults.Count);
            RaceHandoff.ClearAll();
        }

        static void TestFaultGate()
        {
            Line("fault gate:");
            var s = LifeRules.SeedNewGame("TESTER", 25, 3);
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar;
            car.faults.Clear();

            // One fault per stat at normal severity; a second only at severe.
            var a = FaultCatalog.RollWearFault(car, "engine", false);
            if (a != null) car.faults.Add(a);
            var b = FaultCatalog.RollWearFault(car, "engine", false);
            Check(a != null, "first engine fault rolls");
            Check(b == null, "a second normal-severity engine fault is refused");

            var c = FaultCatalog.RollWearFault(car, "engine", true);
            if (c != null) car.faults.Add(c);
            Check(c != null, "a severe roll still gets through");
            Check(c == null || c.id != a.id, "and is a different fault");

            var d = FaultCatalog.RollWearFault(car, "engine", true);
            Check(d == null, "but the lane caps at two");

            var t = FaultCatalog.RollWearFault(car, "tires", false);
            Check(t != null, "a different stat lane is unaffected");

            // Nothing diagnoses itself. This is the whole contract of the
            // inspection layer, and it was broken for a whole release by two
            // words in the roller — so it is asserted rather than assumed.
            Check(a == null || a.hidden, "a rolled fault arrives HIDDEN");
            Check(a == null || !a.diagnosed, "and undiagnosed");

            // ...and the two people you can pay to look. The dealer is the
            // deterministic one, so it is the one a test can assert on.
            s.money = 500000;
            car.faults.Clear();
            car.faults.Add(new CarFault { id = "spark_plugs", label = "Worn Plugs",
                                          stat = "engine", hidden = true, diagnosed = false });
            int before = s.slotIndex + s.day * 3;
            Inspection.BookPro(s, car, Inspection.Pro.Dealer);
            Check(!car.faults[0].hidden, "a dealer inspection reveals a hidden fault");
            Check(s.slotIndex + s.day * 3 > before, "and costs a time slot");
            Check(car.proInspectDay == s.day, "and leaves a mark on the CAR");

            TestOldSaveMigration();
        }

        // ---------------------------------------------------------------
        //  The coolant gauge
        // ---------------------------------------------------------------
        //
        // A temperature model is EXACTLY the kind of thing that cannot be
        // checked by looking at it: every constant in it is plausible and the
        // only question that matters is where the needle ends up. So this runs
        // the real integration — EngineTemp.Tick, the shipping constants, a
        // 60 Hz step — over the scenarios a player will actually produce, and
        // pins the answers. The numbers quoted in EngineTemp's own summary are
        // this test's output.
        //
        // The two halves are on purpose: TestEngineTemp is about WHERE IT
        // SETTLES, which is the gauge, and TestEngineDeath is about what
        // happens when it does not settle, which is the consequence.

        /// <summary>A bare model at a known ambient, with a cooling system you
        /// choose. The CarController that RequireComponent drags in is never
        /// touched — Tick takes its inputs as numbers precisely so this can be
        /// run without a car, a scene or play mode.</summary>
        static EngineTemp Bench(float ambient = 18f, float rad = 100f, float fan = 100f,
                                float hose = 100f, float coolant = 100f, float engine = 100f)
        {
            var go = new GameObject("TempBench");
            var t = go.AddComponent<EngineTemp>();
            t.radiatorCond = rad; t.fanCond = fan; t.hoseCond = hose;
            t.engineHealth = Mathf.Clamp01(engine * 0.01f);
            t.coolMult = 1f;
            t.StartCold(ambient);
            t.coolantPct = coolant;
            return t;
        }

        /// <summary>Run it for a while at one operating point and give back
        /// where the needle got to. Pedal and revs are what the driver is
        /// doing; the load and rev terms are derived through the SAME public
        /// helpers the component uses, so a change to either is caught here
        /// rather than in a screenshot.</summary>
        static float Settle(EngineTemp t, float seconds, float pedal, float revs, float kmh)
        {
            float load = EngineTemp.Load(pedal, revs), over = EngineTemp.OverRev(pedal, revs);
            int steps = Mathf.RoundToInt(seconds * 60f);
            for (int i = 0; i < steps; i++) t.Tick(1f / 60f, load, over, kmh);
            return t.celsius;
        }

        static void Kill(EngineTemp t) { if (t != null) Object.DestroyImmediate(t.gameObject); }

        static void TestEngineTemp()
        {
            Line("coolant temperature — where the needle sits:");

            // THE SCALE. The owner's ask was "normal operational range, just
            // below middle", and that is a property of the ENDS of the gauge,
            // not of the model: it is true only while 90 C maps below 0.5 of
            // the sweep. Asserted first because every other number here is read
            // against it.
            float normal = (EngineTemp.Normal - EngineTemp.ColdMark) /
                           (EngineTemp.HotMark - EngineTemp.ColdMark);
            Check(normal > 0.38f && normal < 0.48f,
                  "90 C sits just below the middle of the gauge", normal.ToString("0.000"));
            Check(EngineTemp.RedFrac > normal + 0.15f && EngineTemp.RedFrac < 0.85f,
                  "and the damage line (where the needle turns red) is well clear of it", EngineTemp.RedFrac.ToString("0.000"));
            Check(EngineTemp.RedMark < EngineTemp.SeizeFromC,
                  "damage starts before destruction does");

            // COLD START. A car on the grid has not been running, and a
            // January dawn is not an April one.
            var cold = Bench(ambient: 4f);
            Check(Mathf.Abs(cold.celsius - 4f) < 0.01f, "it starts at the ambient, not at 18");
            Check(cold.Gauge <= 0f, "so the needle is parked on C");
            // A minute of gentle driving from near freezing lifts it off the
            // stop but not to temperature; three minutes gets it there. That
            // pacing is the point of a cold start existing at all -- a race is
            // four or five minutes, so the first lap really is a cold engine.
            float after60 = Settle(cold, 60f, 0.3f, 0.35f, 60f);
            Check(after60 > 40f && after60 < 70f,
                  "a minute of gentle driving lifts it off the stop",
                  Mathf.RoundToInt(after60));
            float after180 = Settle(cold, 120f, 0.3f, 0.35f, 60f);
            Check(after180 > 84f && after180 < 92f,
                  "and three has it at working temperature", Mathf.RoundToInt(after180));
            Kill(cold);

            // THE THERMOSTAT. The whole point of the middle of the gauge is
            // that the needle STAYS there, so a cruise and a flat-out lap have
            // to land within a couple of degrees of each other.
            var cruise = Bench();
            float cruiseC = Settle(cruise, 600f, 0.3f, 0.35f, 60f);
            Kill(cruise);
            var flat = Bench();
            float flatC = Settle(flat, 600f, 1f, 0.8f, 200f);
            Kill(flat);
            Check(cruiseC > 84f && cruiseC < 92f, "a light cruise settles just under 90",
                  Mathf.RoundToInt(cruiseC));
            Check(flatC > 84f && flatC < 94f, "and 200 km/h flat out settles there too",
                  Mathf.RoundToInt(flatC));
            Check(Mathf.Abs(flatC - cruiseC) < 4f,
                  "because more air arrives with the extra heat",
                  Mathf.Abs(flatC - cruiseC).ToString("0.0"));
            Check(cruiseC < EngineTemp.RedMark && flatC < EngineTemp.RedMark,
                  "neither of them is anywhere near the red");

            // AMBIENT. A July afternoon is not a January dawn, and the engine
            // notices — but only by a degree or two on a healthy car.
            var july = Bench(ambient: 33f);
            float julyC = Settle(july, 600f, 1f, 0.8f, 200f);
            Kill(july);
            Check(julyC > flatC, "a hot day runs hotter", Mathf.RoundToInt(julyC));
            Check(julyC - flatC < 6f, "but a healthy car shrugs it off",
                  (julyC - flatC).ToString("0.0"));
            Check(julyC < EngineTemp.RedMark, "and stays out of the red");

            // REDLINING. Held against the limiter, standing still, is the one
            // thing a driver can do to a healthy car that will genuinely cook
            // it — and it has to be worse than the same standstill at idle.
            var idle = Bench();
            float idleC = Settle(idle, 300f, 0f, 0f, 0f);
            Kill(idle);
            var stall = Bench();
            Random.InitState(20260920);
            Settle(stall, 300f, 1f, 1f, 0f);
            float stallPeak = stall.PeakC;
            bool stallDied = stall.Seized;
            Kill(stall);
            Check(idleC < 95f, "a healthy car idles all day", Mathf.RoundToInt(idleC));
            Check(stallPeak > EngineTemp.SeizeFromC,
                  "but holding it on the limiter standing still cooks a healthy car",
                  Mathf.RoundToInt(stallPeak));
            Check(stallDied, "and five minutes of that destroys it outright");

            // THE FAN only matters when you are not moving. This is the whole
            // reason the parts are modelled separately, so it is asserted in
            // both directions.
            // Warmed on the move FIRST, then stopped, because that is the
            // actual scenario: a dead fan is discovered at a red light, at the
            // end of a run, not on a cold start on your own drive.
            var deadFanStopped = Bench(fan: 0f);
            Settle(deadFanStopped, 120f, 0.3f, 0.35f, 60f);
            float dfRolling = deadFanStopped.celsius;
            float dfStop = Settle(deadFanStopped, 420f, 0.1f, 0.1f, 0f);
            Kill(deadFanStopped);
            Check(dfRolling < EngineTemp.Normal + 4f,
                  "a dead fan is invisible while the car is rolling",
                  Mathf.RoundToInt(dfRolling));
            var deadFanMoving = Bench(fan: 0f);
            float dfMove = Settle(deadFanMoving, 300f, 0.3f, 0.35f, 60f);
            Kill(deadFanMoving);
            Check(dfStop > EngineTemp.RedMark,
                  "a dead fan boils the car at a standstill", Mathf.RoundToInt(dfStop));
            Check(dfMove < EngineTemp.Normal + 6f,
                  "and is invisible the moment it is moving", Mathf.RoundToInt(dfMove));

            // THE RADIATOR is the other way round: fine at a cruise, hopeless
            // under load. A part that failed the same way as the fan would not
            // be worth being a separate part.
            var badRadCruise = Bench(rad: 20f);
            float brCruise = Settle(badRadCruise, 600f, 0.25f, 0.3f, 70f);
            Kill(badRadCruise);
            var badRadHard = Bench(rad: 20f);
            float brHard = Settle(badRadHard, 300f, 1f, 0.85f, 150f);
            Kill(badRadHard);
            Check(brCruise < EngineTemp.RedMark,
                  "a silted core gets you home at a cruise", Mathf.RoundToInt(brCruise));
            Check(brHard > EngineTemp.RedMark,
                  "and cooks the engine on a fast lap", Mathf.RoundToInt(brHard));

            // HOSES do not cool anything; they hold pressure. Good ones never
            // weep, however hot it gets.
            // Held at 115 C on purpose: hot enough to weep, under the cap's
            // own boil-over, which is hose-INDEPENDENT by design. Letting the
            // thermal model run away here would empty both systems through the
            // cap and prove nothing at all about rubber.
            float goodLost = HeldCoolantLoss(115f, hose: 100f, seconds: 180f);
            float badLost = HeldCoolantLoss(115f, hose: 5f, seconds: 180f);
            Check(goodLost <= 0.01f, "sound hoses lose nothing at all, however hot it gets",
                  goodLost.ToString("0.0"));
            Check(badLost > 20f, "soft ones empty the system", Mathf.RoundToInt(badLost));

            // And the cap lifts whatever the hoses are like, which is what
            // makes a real overheat a spiral instead of a plateau.
            float boiled = HeldCoolantLoss(CoolingModel.BoilAboveC + 15f, hose: 100f,
                                           seconds: 60f);
            Check(boiled > 20f, "and past the boil even good ones cannot hold it",
                  Mathf.RoundToInt(boiled));

            // A car that has lost its coolant runs hotter for it. The loop
            // that turns one soft hose into a destroyed engine.
            var full = Bench(rad: 40f);
            float fullC = Settle(full, 300f, 0.8f, 0.7f, 110f);
            Kill(full);
            var empty = Bench(rad: 40f, coolant: 15f);
            float emptyC = Settle(empty, 300f, 0.8f, 0.7f, 110f);
            Kill(empty);
            Check(emptyC > fullC + 15f, "and the car that lost its coolant is far hotter",
                  Mathf.RoundToInt(fullC) + " -> " + Mathf.RoundToInt(emptyC));

            // AMBIENT, as the calendar produces it. Not a constant any more —
            // this is the term that decides whether a marginal cooling system
            // is a problem in April or only in July.
            // Since the climate (2026-10-25) a single day carries its own
            // spread, so the month's MEAN is what is pinned.
            int jan = LifeRules.DayNumber(new System.DateTime(1999, 1, 15));
            int jul = LifeRules.DayNumber(new System.DateTime(1999, 7, 15));
            float janDawn = 0f, julNoon = 0f;
            for (int y = 0; y < 5; y++)
                for (int k = -14; k <= 14; k++)
                {
                    janDawn += CoolingModel.AmbientC(jan + y * 365 + k, TimeOfDay.Dawn) / 145f;
                    julNoon += CoolingModel.AmbientC(jul + y * 365 + k, TimeOfDay.Afternoon) / 145f;
                }
            Check(janDawn < 4f, "a January dawn is near freezing (five Januaries' mean)", janDawn.ToString("0.0"));
            Check(julNoon > 28f, "a July afternoon is not", julNoon.ToString("0.0"));
            Check(CoolingModel.AmbientC(jul, TimeOfDay.Dawn) <
                  CoolingModel.AmbientC(jul, TimeOfDay.Afternoon),
                  "and the same day is colder at dawn than in the afternoon");
            Check(Mathf.Abs(CoolingModel.AmbientC(0, TimeOfDay.Noon) - 18f) < 0.01f,
                  "with no calendar at all it is a mild afternoon");

            // AND WHAT THE PLAYER IS TOLD BEFORE THEY GO. The only property of
            // this line worth pinning is that it SHUTS UP: the pre-race page
            // already carries a fuel warning and three faults, and a fourth
            // kind of red text that is always there turns all of them into
            // wallpaper.
            var good = new OwnedCar { id = "w1", displayName = "Good" };
            CoolingModel.Seed(good, 100f);
            Check(CoolingModel.PreRaceWarning(good, 16f) == null,
                  "a healthy car on a mild day is told nothing at all");
            Check(CoolingModel.PreRaceWarning(good, 33f) == null,
                  "and nothing on a hot one either");
            var tiredCool = new OwnedCar { id = "w2", displayName = "Tired" };
            CoolingModel.Seed(tiredCool, 100f);
            tiredCool.radiator = 20f;
            string mild = CoolingModel.PreRaceWarning(tiredCool, 16f);
            string hot = CoolingModel.PreRaceWarning(tiredCool, 33f);
            // R0a re-pin: with the crash stop-gap on (a crash lowers the core)
            // the warning stands but names no part; PSX_FAULT_CRASH=0 names it.
            // R0b re-pin: no cooling part is named outside inspection, whatever
            // PSX_FAULT_CRASH says.
            Check(mild != null && !mild.Contains("radiator") && mild.Contains("cooling"),
                  "a dead core is warned of on any day, as the cooling - no part named", mild);
            Check(hot != null && hot.Contains("33"),
                  "and a hot day says how hot", hot);
            tiredCool.coolant = 30f;
            string dry = CoolingModel.PreRaceWarning(tiredCool, 33f);
            // R0b re-pin: the overflow tank, not a percentage.
            Check(dry != null && dry.Contains("Overflow") && !dry.Contains("%"),
                  "but a system that is low outranks both — it is the cheap fix",
                  dry);
        }

        static void TestEngineDeath()
        {
            Line("coolant temperature — what ignoring it costs:");

            // POWER FIRST. The player has to FEEL it before they read it,
            // otherwise the gauge is the only warning and the gauge is small.
            var hot = Bench();
            hot.celsius = EngineTemp.RedMark - 5f;
            hot.Tick(1f / 60f, 0.5f, 0f, 100f);
            Check(hot.PowerMult > 0.999f, "under the red it pulls normally");
            hot.celsius = EngineTemp.SeizeFromC;
            hot.Tick(1f / 60f, 0.5f, 0f, 100f);
            Check(hot.PowerMult < 0.7f, "at the point of no return it is well down on power",
                  hot.PowerMult.ToString("0.00"));
            Kill(hot);

            // DAMAGE. Warm is free; the red is not, and deeper is worse than
            // longer — which is what makes lifting off the right answer rather
            // than pressing on to the flag.
            var warm = Bench();
            warm.celsius = EngineTemp.RedMark - 2f;
            for (int i = 0; i < 60 * 60; i++) warm.Tick(1f / 60f, 0f, 0f, 90f);
            Check(warm.EngineDamage <= 0f, "a minute at 110 costs nothing");
            Check(warm.OverheatSeconds <= 0f, "and does not count as an overheat");
            Kill(warm);

            float d120 = HeldDamage(120f), d135 = HeldDamage(135f);
            Check(d120 > 0.5f && d120 < 8f, "a minute at 120 costs a few engine points",
                  d120.ToString("0.0"));
            Check(d135 > d120 * 1.8f, "and a minute at 135 costs several times that",
                  d135.ToString("0.0"));

            // SEIZURE. Probabilistic, so it is asserted as a RATE over many
            // runs rather than as one outcome: the claim is that 150 C kills an
            // engine inside a minute nearly every time and that 120 C never
            // does, and a single roll cannot say either.
            Check(SeizeRate(EngineTemp.RedMark + 2f, 60f) == 0,
                  "an engine in the red but under the line never simply dies");
            int at150 = SeizeRate(150f, 60f);
            Check(at150 >= 17, "a minute pinned at 150 destroys it nearly every time",
                  at150 + "/20");
            int at140 = SeizeRate(140f, 60f);
            Check(at140 >= 3 && at140 <= 16,
                  "and a minute at 140 is a risk rather than a certainty", at140 + "/20");

            // A WORN ENGINE lets go sooner. Same temperature, same clock.
            int fresh = SeizeRate(138f, 30f, engine: 100f);
            int tired = SeizeRate(138f, 30f, engine: 5f);
            Check(tired >= fresh, "a worn-out engine is the first to let go",
                  tired + " vs " + fresh + "/20");

            // AND WHAT A SEIZURE IS. Not a low number — a different state.
            var dead = Bench();
            dead.Seize();
            Check(dead.Seized, "it is seized");
            Check(dead.PowerMult <= 0f, "with no drive at all");
            Check(dead.coolantPct <= 0f, "and whatever was in it is on the road");
            Kill(dead);

            // AND IT SURVIVES AN ABANDONED RACE. The result a seizure rides
            // home on is the same result that quitting and restarting both
            // throw away on purpose — and those are the two things a player
            // presses when the engine dies a mile from the flag. Banked from
            // the seat instead, through BlowEngine, which is idempotent.
            var abandoned = new LifeState { saveVersion = 15, day = 50 };
            var quit = new OwnedCar { id = "quit1", displayName = "Quitter", engine = 60f };
            quit.faults.Add(new CarFault { id = "spark_plugs", label = "Worn Plugs", stat = "engine" });
            // R0b: a gearbox and a charging fault ride along (design §7: an
            // engine job keeps what is not the engine).
            quit.faults.Add(new CarFault { id = "timing_belt", label = "Timing Belt Due", stat = "engine" });
            quit.faults.Add(new CarFault { id = "trans_slip", label = "Trans Slipping", stat = "engine" });
            quit.faults.Add(new CarFault { id = "alternator", label = "Alternator Failing", stat = "engine" });
            abandoned.cars.Add(quit);
            abandoned.activeCar = quit.id;
            Check(LifeRules.BlowEngine(abandoned, quit), "the engine can be blown from the seat");
            Check(quit.engineBlown && quit.engine <= 0f, "and it really is destroyed");
            if (FaultLeaks.ByClassOn)
            {
                Check(!quit.faults.Exists(f => f.id == "timing_belt"), "with the engine's insides gone with it");
                Check(quit.faults.Exists(f => f.id == "trans_slip") && quit.faults.Exists(f => f.id == "alternator"),
                      "R0b: A SEIZURE KEEPS THE GEARBOX AND THE CHARGING FAULT");
                Check(quit.faults.Exists(f => f.id == "spark_plugs"), "and the long block (plugs) until a rebuild");
            }
            else
                Check(!quit.faults.Exists(f => f.stat == "engine"),
                      "with its engine faults gone with it");
            Check(!LifeRules.BlowEngine(abandoned, quit),
                  "a second call does nothing — it is already dead");
            int logLines = abandoned.calendarLog.Count;
            LifeRules.BlowEngine(abandoned, quit);
            Check(abandoned.calendarLog.Count == logLines,
                  "and does not write the diary line twice");
            LifeRules.lastBlownEngine = null;

            // THE APPLY-BACK. The only path any of this reaches the save by.
            var s = new LifeState { saveVersion = 15, day = 100, money = 50000 };
            var car = new OwnedCar
            {
                id = "hot1", displayName = "Test Car", specId = "", catalogPrice = 15000,
                paidPrice = 15000, engine = 80f, odoMiles = 40000f,
            };
            s.cars.Add(car);
            s.activeCar = car.id;

            RaceHandoff.ClearAll();
            RaceHandoff.CarId = car.id;
            RaceHandoff.ResultReady = true;
            RaceHandoff.MetersDriven = 4000f;
            RaceHandoff.FreeRoam = true;
            RaceHandoff.HeatReported = true;
            RaceHandoff.PeakCelsius = 126f;
            RaceHandoff.OverheatSeconds = 45f;
            RaceHandoff.HeatEngineDamage = 6f;
            RaceHandoff.EndCoolantPct = 42f;
            float engineWas = car.engine, hosesWere = car.hoses;
            LifeRules.ApplyRaceResult(s);
            Check(car.engine < engineWas - 5f, "heat takes engine condition in the apply-back",
                  Mathf.RoundToInt(car.engine));
            Check(car.coolant < 50f, "the coolant that leaked out stays out",
                  Mathf.RoundToInt(car.coolant));
            Check(car.hoses < hosesWere - 2f, "and being hot ages the hoses fastest",
                  Mathf.RoundToInt(car.hoses));
            Check(!car.engineBlown, "a hot race that survived does not blow the engine");
            string note = LifeRules.DrainResultNote();
            Check(note != null && note.Contains("126"),
                  "the result screen leads with the peak, not with the fault it caused",
                  note);

            // Now kill it.
            RaceHandoff.ClearResult();
            RaceHandoff.ResultReady = true;
            RaceHandoff.MetersDriven = 1200f;
            RaceHandoff.FreeRoam = true;
            RaceHandoff.HeatReported = true;
            RaceHandoff.PeakCelsius = 158f;
            RaceHandoff.HeatEngineDamage = 30f;
            RaceHandoff.EngineSeized = true;
            car.faults.Add(new CarFault { id = "spark_plugs", label = "Worn Plugs", stat = "engine" });
            car.faults.Add(new CarFault { id = "carbon_buildup", label = "Carbon Buildup", stat = "engine" });
            car.faults.Add(new CarFault { id = "trans_hesitation", label = "Auto Trans Solenoid", stat = "engine" });
            car.faults.Add(new CarFault { id = "battery_drain", label = "Parasitic Battery Drain", stat = "engine" });
            LifeRules.ApplyRaceResult(s);
            Check(car.engineBlown, "a seizure out there blows the engine in here");
            Check(car.engine <= 0f, "and takes the condition with it");
            if (FaultLeaks.ByClassOn)
            {
                Check(!car.faults.Exists(f => f.id == "carbon_buildup"), "the engine's insides go with the engine");
                Check(car.faults.Exists(f => f.id == "trans_hesitation") && car.faults.Exists(f => f.id == "battery_drain"),
                      "R0b: the gearbox and the charging faults survive the seizure");
            }
            else
                Check(!car.faults.Exists(f => f.stat == "engine"),
                      "the engine faults go with the engine");
            Check(LifeRules.DriveRefusal(s, car) != null, "a blown car cannot be driven");
            Check(!LifeRules.CanDrive(s, car), "by any door");

            // THE WAY OUT. Two of them, and both have to end with a car that
            // moves — an unrecoverable state is a bug however well it is
            // signposted.
            Check(LifeRules.EngineJobOffered(car), "the garage offers the bottom end");
            int rebuild = LifeRules.EngineJobPrice(car, LifeRules.JobRebuild);
            int swap = LifeRules.EngineJobPrice(car, LifeRules.JobSwap);
            Check(swap < rebuild, "a swap is the cheaper answer", swap + " vs " + rebuild);
            Check(rebuild <= FaultCatalog.RepairPriceCap, "and neither is unbounded", rebuild);

            int before = s.money;
            string err = LifeRules.OrderEngineJob(s, car, LifeRules.JobRebuild);
            Check(err == null, "it books", err);
            Check(s.money == before - rebuild, "and is paid for now");
            Check(LifeRules.OrderEngineJob(s, car, LifeRules.JobSwap) != null,
                  "a second one cannot be booked on top of it");
            // A $50 oil change must not sweep away a four-thousand-dollar job.
            LifeRules.BuyService(s, car, 0);
            Check(s.pendingParts.Exists(p => p.carId == car.id && p.IsEngineJob),
                  "and a service does not quietly cancel it");

            // Wind the clock to the day it is promised for.
            var job = s.pendingParts.Find(p => p.carId == car.id && p.IsEngineJob);
            s.day = job.readyDay;
            s.slotIndex = LifeRules.MorningSlot;
            // A block going by is what resolves the queue — the same call the
            // menu makes when the player spends one.
            LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
            Check(!car.engineBlown, "the rebuild puts an engine back in");
            Check(car.engine >= 99f, "as new", Mathf.RoundToInt(car.engine));
            if (FaultLeaks.ByClassOn)
            {
                Check(!car.faults.Exists(f => f.id == "spark_plugs"), "the rebuild renews the long block (the plugs go)");
                Check(car.faults.Exists(f => f.id == "trans_hesitation") && car.faults.Exists(f => f.id == "battery_drain"),
                      "R0b: A REBUILD KEEPS THE GEARBOX AND THE CHARGING FAULT");
                car.faults.RemoveAll(f => f.id == "trans_hesitation" || f.id == "battery_drain");
            }
            Check(car.coolant >= 99f, "and full of coolant");
            Check(LifeRules.CanDrive(s, car), "and it drives again");

            // And the cooling system is buyable back, part by part.
            car.radiator = 10f; car.fan = 10f; car.hoses = 10f; car.coolant = 10f;
            car.faults.Add(new CarFault { id = "cooling_fail", label = "Cooling System Failure",
                                          stat = "engine" });
            Check(CoolingModel.Health(car) < 15f, "a dead cooling system reads as one");
            for (int i = 0; i < LifeRules.CoolingServices.Length; i++)
                LifeRules.BuyCoolingService(s, car, i);
            Check(CoolingModel.Health(car) > 99f, "and every part of it can be replaced");
            Check(!car.faults.Exists(f => f.id == "cooling_fail"),
                  "which clears the fault that named those parts");

            // AND THE OTHER WAY ROUND. cooling_fail is the one row in the
            // catalog whose NAME is a list of parts, so paying to repair it has
            // to leave those parts new — otherwise the bill is paid, the fault
            // is gone and the gauge climbs exactly as it did.
            car.radiator = 18f; car.hoses = 12f; car.coolant = 40f;
            var coolFault = FaultCatalog.MakeById("cooling_fail", "eur");
            Check(coolFault != null, "the cooling fault exists in the pools");
            if (coolFault != null)
            {
                car.faults.Add(coolFault);
                s.money = 50000;
                string booked = LifeRules.OrderRepair(s, car, coolFault,
                                                      FaultCatalog.Venue.Mechanic);
                Check(booked == null, "a cooling failure can be booked in", booked);
                var cjob = s.pendingParts.Find(p => p.carId == car.id && p.faultId == "cooling_fail");
                Check(cjob != null, "and lands in the queue");
                if (cjob != null)
                {
                    s.day = cjob.readyDay;
                    s.slotIndex = LifeRules.MorningSlot;
                    LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
                    Check(!car.faults.Exists(f => f.id == "cooling_fail"), "the fault is gone");
                    Check(car.radiator > 99f && car.hoses > 99f,
                          "and so are the tired parts it named",
                          Mathf.RoundToInt(car.radiator) + "/" + Mathf.RoundToInt(car.hoses));
                    Check(car.coolant > 99f, "with the system filled back up");
                }
            }

            // EVERY DOOR A CAR COMES THROUGH seeds one, or a 150,000-mile
            // bargain arrives with a radiator off the showroom floor and the
            // whole system only ever degrades through play.
            var rough = new OwnedCar { id = "rough", displayName = "Rough", engine = 30f };
            CoolingModel.Seed(rough, 30f);
            var mint = new OwnedCar { id = "mint", displayName = "Mint", engine = 100f };
            CoolingModel.Seed(mint, 100f);
            Check(mint.radiator > 99f, "a new car has a new cooling system",
                  Mathf.RoundToInt(mint.radiator));
            Check(rough.radiator < mint.radiator && rough.radiator >= 40f,
                  "a rough one does not, but is not scrap either",
                  Mathf.RoundToInt(rough.radiator));
            Check(rough.coolant > 99f, "and both are standing full on the forecourt");

            RaceHandoff.ClearAll();
        }

        /// <summary>Engine condition burned off by a minute held at one
        /// temperature. Held rather than simulated: the question is what the
        /// DAMAGE curve does, and letting the thermal model wander would be
        /// asking two questions at once.</summary>
        static float HeldDamage(float celsius)
        {
            var t = Bench();
            for (int i = 0; i < 60 * 60; i++)
            {
                t.celsius = celsius;
                t.Tick(1f / 60f, 0f, 0f, 0f);
                if (t.Seized) break;
            }
            float d = t.EngineDamage;
            Kill(t);
            return d;
        }

        /// <summary>Coolant lost, in percent, by a system held at one
        /// temperature. Held rather than simulated for the same reason
        /// <see cref="HeldDamage"/> is: the question is what the LEAK does, and
        /// a model left to run away answers a different one.</summary>
        static float HeldCoolantLoss(float celsius, float hose, float seconds)
        {
            var t = Bench(hose: hose);
            int steps = Mathf.RoundToInt(seconds * 60f);
            for (int i = 0; i < steps; i++)
            {
                t.celsius = celsius;
                t.Tick(1f / 60f, 0f, 0f, 0f);
            }
            float lost = 100f - t.coolantPct;
            Kill(t);
            return lost;
        }

        /// <summary>How many of twenty engines held at this temperature for
        /// this long let go. Seeded, so a run that fails is a run that can be
        /// repeated.</summary>
        static int SeizeRate(float celsius, float seconds, float engine = 100f)
        {
            Random.InitState(20260920);
            int dead = 0;
            int steps = Mathf.RoundToInt(seconds * 60f);
            for (int run = 0; run < 20; run++)
            {
                var t = Bench(engine: engine);
                for (int i = 0; i < steps && !t.Seized; i++)
                {
                    t.celsius = celsius;
                    t.Tick(1f / 60f, 0f, 0f, 0f);
                }
                if (t.Seized) dead++;
                Kill(t);
            }
            return dead;
        }

        /// <summary>
        /// The owner, 2026-09-21: "Race cars are assumed to already be maxed
        /// out by default so they don't get upgrades, but they should also be
        /// close to the upper limit of speed, handling, etc." The shop, the
        /// physics, the tuning gate, the garage's copy of the physics, and the
        /// save that bought parts for one before any of that was true.
        /// </summary>
        static void TestRaceCarsBuilt()
        {
            Line("race cars come built:");
            CarSpec race = null, road = null;
            foreach (var c in CarCatalog.All)
            {
                if (race == null && c.IsRaceCar) race = c;
                if (road == null && !c.IsBuiltToTune && !c.IsForcedInduction && c.builtHp > c.hp) road = c;
            }
            if (race == null || road == null) { Check(false, "a race car and an NA road car to compare"); return; }

            // ---- the shop ----------------------------------------------------
            int sold = 0;
            for (var k = Upgrades.Kind.Power; k <= Upgrades.LastKind; k++)
                if (k != Upgrades.Kind.Seat && Upgrades.RaceCarRefuses(race, k) == null) sold++;
            foreach (var mod in Upgrades.AllMods)
                if (Upgrades.CarRefuses(race, mod) == null) sold++;
            Check(sold == 0, "the shop sells a race car no performance stage and no part", sold + " on sale");
            Check(Upgrades.RaceCarRefuses(race, Upgrades.Kind.Seat) == null,
                  "but it can still have a pizza seat fitted — that is the pizza's, not the car's");
            var s = new LifeState { day = 5, money = 999999 };
            var owned = new OwnedCar { id = "race_built", specId = race.id, displayName = race.name };
            s.cars.Add(owned);
            Check(Upgrades.Order(s, owned, race, Upgrades.Kind.Power, true) == Upgrades.RaceCarBuilt &&
                  !Upgrades.NextStagePlan(s, owned, race, Upgrades.Kind.Tires).valid,
                  "ordering a stage for one is refused, and says why", race.name);

            // ---- the physics: race hardware, its own power, weight and ride ---
            // The sheet's tyre mu is the car's own; the race KIT (stage-4
            // brakes, suspension, tyres) goes on top, because the sheet carries
            // no tyre compound and its grip modifiers sit ~100 against a road
            // car's ~95 - a race car on its sheet alone corners like an RX-7.
            var claims = new CarTune.Stages { power = 4, weight = 4, brakes = 0, suspension = 0, tires = 0 };
            var rc = TuneBenchCar(race);
            rc.supercharged = true;               // a save that somehow fitted a blower
            rc.ApplySpec(race, claims);
            var hw = CarTune.HandlingOf(true, true, claims);
            Check(hw.brakes == CarTune.MaxStage && hw.suspension == CarTune.MaxStage && hw.tires == CarTune.MaxStage &&
                  hw.power == 0 && hw.weight == 0,
                  "a race car's handling is built from stage-4 brakes, suspension and tyres (power and weight: its own)");
            Check(Mathf.Approximately(rc.brakeDemandG, CarTune.BrakeDemandG(CarController.DefaultBrakeDemandG, hw)) &&
                  Mathf.Approximately(rc.gripBonus, CarTune.GripStageMult(CarTune.MaxStage)) &&
                  Mathf.Approximately(rc.corneringStiffness, Mathf.Min(
                      CarController.DefaultCorneringStiffness * CarTune.SuspStageMult(CarTune.MaxStage),
                      CarController.CorneringStiffnessCap)) &&
                  Mathf.Approximately(rc.tireMuFront, CarController.TireMuFrontOf(race)) &&
                  Mathf.Approximately(rc.tireMuRear, CarController.TireMuRearOf(race)),
                  "and the car on the road has exactly those, on the sheet's tyre mu — whatever the save says it bought",
                  rc.brakeDemandG.ToString("0.00") + " g, grip x" + rc.gripBonus.ToString("0.00") +
                  ", mu " + rc.tireMuFront.ToString("0.000") + "/" + rc.tireMuRear.ToString("0.000"));
            Check(Mathf.Approximately(rc.massKg, race.kg) && !rc.supercharged &&
                  Mathf.Approximately(rc.BuildTopSpeedMps, race.topSpeedMps),
                  "its weight, its engine and its top speed are its own: a race car's stock IS its race spec",
                  rc.massKg + " kg, " + (rc.BuildTopSpeedMps * 3.6f).ToString("0") + " km/h");
            Check(Mathf.Approximately(rc.restLength, CarController.DefaultRestLength),
                  "and it keeps its own ride height — the race kit does not lower it again",
                  Mathf.RoundToInt(rc.restLength * 1000f) + " mm");

            // ---- the garage's copy of the same car ---------------------------
            var bc = CarSetupBasis.FromController(rc);
            var bs = CarSetupBasis.FromSpec(race, claims, true, true);
            Check(Mathf.Approximately(bs.brakeDemandG, bc.brakeDemandG) &&
                  Mathf.Approximately(bs.corneringStiffness, bc.corneringStiffness) &&
                  Mathf.Approximately(bs.massKg, bc.massKg) && Mathf.Approximately(bs.restLength, bc.restLength) &&
                  Mathf.Approximately(bs.topSpeedMps, bc.topSpeedMps) && !bs.welded,
                  "the garage quotes the same race car the race builds");
            TuneDrop(rc);

            // ---- a RALLY car: built, but no race kit - its sheet -------------
            CarSpec rally = null;
            foreach (var c in CarCatalog.All)
                if (c.IsRallyCar && !c.IsRaceCar) { rally = c; break; }
            if (rally == null) Check(false, "a rally car to compare");
            else
            {
                var full = new CarTune.Stages { power = 4, weight = 4, brakes = 4, suspension = 4, tires = 4 };
                var lc = TuneBenchCar(rally);
                lc.ApplySpec(rally, full);
                Check(CarTune.HandlingOf(false, true, full).Equals(new CarTune.Stages { seat = full.seat }),
                      "a rally car's handling carries no stage, bought or given", rally.name);
                Check(Mathf.Approximately(lc.brakeDemandG, CarTune.BrakeDemandG(CarController.DefaultBrakeDemandG, default)) &&
                      Mathf.Approximately(lc.gripBonus, 1f) &&
                      Mathf.Approximately(lc.corneringStiffness, CarController.DefaultCorneringStiffness) &&
                      Mathf.Approximately(lc.tireMuFront, CarController.TireMuFrontOf(rally)) &&
                      Mathf.Approximately(lc.tireMuRear, CarController.TireMuRearOf(rally)) &&
                      Mathf.Approximately(lc.massKg, rally.kg),
                      "and it drives on its sheet: the sheet's grip, brakes, stiffness and weight",
                      lc.brakeDemandG.ToString("0.00") + " g, grip x" + lc.gripBonus.ToString("0.00") +
                      ", mu " + lc.tireMuFront.ToString("0.000") + "/" + lc.tireMuRear.ToString("0.000"));
                TuneDrop(lc);
            }

            // ---- the tuning gate: everything open ----------------------------
            var roadOwned = new OwnedCar { id = "road_stock", specId = road.id, displayName = road.name };
            Check(CarSetupGate.UnlockedCount(owned, race) == CarSetupGate.AdjustableCount(owned, race),
                  "every tuning row a race car physically has is open, with nothing bought",
                  CarSetupGate.UnlockedCount(owned, race) + " of " + CarSetupGate.AdjustableCount(owned, race));
            Check(CarSetupGate.UnlockedCount(roadOwned, road) < CarSetupGate.AdjustableCount(roadOwned, road),
                  "(a stock road car's are not)",
                  CarSetupGate.UnlockedCount(roadOwned, road) + " of " + CarSetupGate.AdjustableCount(roadOwned, road));

            // ---- a save from before (v15 -> v16) -----------------------------
            var old = new LifeState { saveVersion = 15, day = 30, money = 1000 };
            var oc = new OwnedCar { id = "race_old", specId = race.id, displayName = race.name,
                                    upPower = 3, upTires = 2, upSeat = 1, lsd = true };
            old.cars.Add(oc);
            old.pendingParts.Add(new PendingPart
            {
                carId = oc.id, upgradeKind = Upgrades.UpgradeKindKey(Upgrades.Kind.Brakes),
                upgradeStage = 1, label = "BRAKES STAGE 1", readyDay = 32,
            });
            LifeSimManager.Migrate(old);
            Check(old.saveVersion >= 16 && oc.upPower == 0 && oc.upTires == 0 && !oc.lsd,
                  "a v15 race car carrying stages and a plate pack has them taken off");
            Check(oc.upSeat == 1, "but keeps its pizza seat");
            Check(old.money > 1000 && !old.pendingParts.Exists(p => p.carId == oc.id),
                  "and the money comes back, the job still at the shop included",
                  MenuKit.Money(old.money - 1000));
            Check(old.calendarLog.Exists(l => l.Contains("race cars come built")), "and the diary says so");
        }

        static void TestOldSaveMigrationCooling()
        {
            Line("save migration (v14 -> v15): every car gets a cooling system");

            var s = new LifeState { saveVersion = 14, day = 60 };
            var tidy = new OwnedCar { id = "c1", displayName = "Tidy", engine = 95f };
            var tired = new OwnedCar { id = "c2", displayName = "Tired", engine = 15f };
            var failing = new OwnedCar { id = "c3", displayName = "Failing", engine = 60f };
            failing.faults.Add(new CarFault { id = "cooling_fail", label = "Cooling System Failure",
                                              stat = "engine" });
            s.cars.Add(tidy); s.cars.Add(tired); s.cars.Add(failing);
            LifeSimManager.Migrate(s);

            Check(s.saveVersion >= 15, "the save is stamped forward");
            Check(tidy.radiator > 90f, "a well-kept car keeps a good radiator",
                  Mathf.RoundToInt(tidy.radiator));
            Check(tired.radiator < tidy.radiator && tired.radiator >= 40f,
                  "a tired one is worse but not scrap", Mathf.RoundToInt(tired.radiator));
            Check(failing.radiator < 30f && failing.hoses < 30f,
                  "and cooling_fail lands on the two parts it names");
            Check(failing.fan > failing.radiator,
                  "but not on the fan, which that fault says nothing about");
            foreach (var c in s.cars)
                Check(c.coolant > 99f && !c.engineBlown,
                      c.displayName + " arrives full and unbroken");
        }

        /// <summary>
        /// A career carried over from before the hidden layer landed.
        ///
        /// Every fault rolled under the old rules was written
        /// hidden=false/diagnosed=true, so a save from then lists parts by name
        /// that nobody inspected for — which is how this was reported. The
        /// migration cannot know WHO found what, so it reads the car's own
        /// inspection history, and both halves of that judgement are worth
        /// pinning: the untouched car goes quiet, the one somebody has been
        /// under keeps what it knows.
        ///
        /// The trap under this one is that proInspectDay is an ADDED field.
        /// JsonUtility hands an old save back with it at 0, not the -1 it
        /// initialises to, and 0 is a day before the game starts — so a
        /// migration that reads it before normalising it decides every car has
        /// seen a dealer and re-hides nothing at all.
        /// </summary>
        static void TestOldSaveMigration()
        {
            Line("save migration (v6 -> v7):");

            var s = new LifeState { saveVersion = 6, day = 40 };

            var untouched = new OwnedCar { id = "old1", displayName = "Untouched" };
            untouched.proInspectDay = 0;      // what JsonUtility actually hands back
            untouched.faults.Add(new CarFault { id = "spark_plugs", label = "Worn Plugs",
                                                stat = "engine", hidden = false, diagnosed = true });

            var looked = new OwnedCar { id = "old2", displayName = "Inspected", inspectDay = 12 };
            looked.proInspectDay = 0;
            looked.faults.Add(new CarFault { id = "spark_plugs", label = "Worn Plugs",
                                             stat = "engine", hidden = false, diagnosed = true });

            s.cars.Add(untouched);
            s.cars.Add(looked);
            LifeSimManager.Migrate(s);

            Check(s.saveVersion >= 7, "the save is stamped forward");
            Check(untouched.faults[0].hidden,
                  "a fault on a car nobody inspected goes back to hidden");
            Check(!untouched.faults[0].diagnosed, "and undiagnosed with it");
            Check(!looked.faults[0].hidden,
                  "but a fault on a car the player HAS inspected is left alone");
            Check(untouched.proInspectDay < 0,
                  "and the 0 JsonUtility invents becomes -1, not day zero");

            // Idempotent: Migrate runs on every load, and a second pass must
            // not re-hide what an inspection has since revealed.
            untouched.faults[0].hidden = false;
            untouched.faults[0].diagnosed = true;
            untouched.proInspectDay = 41;
            LifeSimManager.Migrate(s);
            Check(!untouched.faults[0].hidden,
                  "a second load does not re-hide what has since been found");
        }

        /// <summary>
        /// Every car must have a voice, and every voice a folder on disk. The
        /// failure this guards against is silent by construction: a family key
        /// with no imported clips leaves EngineAudio with an empty band ladder,
        /// and an empty ladder is not a crash — it is a car that drives along in
        /// total silence, which is easy to miss in a race with four opponents.
        /// </summary>
        /// <summary>
        /// The body-shell layer. Everything it can get wrong is silent at
        /// runtime: a key with no baked prefab quietly falls back to the FD, a
        /// shell with no livery renders untextured, and a bad measurement gives
        /// a car a wheelbase from another vehicle. None of that throws.
        ///
        /// The FD's own numbers are asserted literally. It is the car every
        /// handling decision in this project was made against, and the baker is
        /// allowed to re-measure fifteen other models precisely because it is
        /// not allowed to move that one.
        /// </summary>
        static void TestCarModels()
        {
            Line("car models:");

            int missing = 0, noSkin = 0, noMesh = 0;
            var absent = new List<string>();
            foreach (var m in CarModelLibrary.Models)
            {
                string prefab = "Assets/PSXRacing/Resources/CarModels/" + m.key + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(prefab) == null)
                {
                    missing++; absent.Add(m.key); continue;
                }
                var def = CarModelLibrary.Load(m.key);
                if (def == null) { missing++; absent.Add(m.key); continue; }
                if (def.bodyMesh == null || def.wheelMesh == null) noMesh++;
                if (def.SkinCount == 0) noSkin++;
            }
            Check(missing == 0, "every library key has a baked prefab",
                  missing > 0 ? string.Join(",", absent) : null);
            Check(noMesh == 0, "every shell has a body and a wheel mesh", noMesh + " without");
            Check(noSkin == 0, "every shell has at least one livery", noSkin + " without");
            if (missing > 0) return;

            // The bonnet camera sits at the measured cowl, and a cowl measured
            // AT ROOF HEIGHT puts the lens on the roof of a car it is supposed
            // to be looking along. That is exactly what the first version of the
            // scan produced on the fastbacks, and it is invisible in a build
            // log — the numbers all look like numbers.
            var badCowl = new List<string>();
            var badRoof = new List<string>();
            var badLens = new List<string>();
            var badEye = new List<string>();
            var badCabin = new List<string>();
            var hoodShort = new List<string>();
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null) continue;
                float halfLen = def.colliderSize.z * 0.5f;
                // Behind the nose, not behind the BOX: the collider is a 0.955
                // fit, and a cab-over's windscreen base is legitimately a few
                // centimetres ahead of its front face.
                bool zOk = def.cowlZ > def.colliderCenter.z - halfLen &&
                           def.cowlZ <= def.noseZ;
                // Well below the roof, not merely below it. Every version of
                // this scan that failed did so by stopping ON the roof, and at
                // a two-centimetre margin all of them passed: a Land Rover, a
                // CX and an A80 all measured a cowl within 6 cm of their own
                // roofline and the check called it fine. The whole pack now
                // clears 0.35 m, so 0.15 is a floor no honest car goes near.
                bool yOk = def.cowlY > 0.45f && def.cowlY < def.roofY - 0.15f;
                // How much of the car is bonnet. Every way this scan has gone
                // wrong lands outside this band and NOTHING ELSE would say so:
                // a wing mistaken for the roof gave a Daytona a bonnet 95% of
                // its own length, and a bumper mistaken for the cowl gave a
                // Charger one 7% long. A cab-over van is the honest low end at
                // about 0.18.
                float frac = (def.noseZ - def.cowlZ) / Mathf.Max(def.colliderSize.z, 0.01f);
                bool fracOk = frac >= -0.01f && frac < 0.62f;
                if (!zOk || !yOk || !fracOk)
                    badCowl.Add(m.key + "(z" + def.cowlZ.ToString("0.00") + " y" +
                                def.cowlY.ToString("0.00") + " " + frac.ToString("0.00") + "L)");
                if (def.roofY < 0.8f || def.roofY > 2.6f) badRoof.Add(m.key);

                // And then the thing the measurement is FOR. A cowl that reads
                // like a cowl can still leave the lens inside the car, which is
                // what shipped: the bonnet camera stood 10 cm off a cowl that
                // was itself 10 cm low, put the lens 3 mm above the windscreen,
                // and the near plane did the rest — the whole nose of the car
                // vanished and the player looked out through their own engine
                // bay. So check the camera, not just the number under it.
                // (2026-10-16: solved per car, ChaseCamera.HoodFor - at the cowl
                // as before, or stepped back behind it by at most HoodBackMax
                // with the shell cut there, and never closer to the panel.)
                var hoodLens = ChaseCamera.HoodFor(def.colliderCenter, def.colliderSize, def);
                Vector3 lens = ChaseCamera.MountOffset(ChaseCamera.View.Hood,
                                                       def.colliderCenter, def.colliderSize, def);
                bool onMeasurement = lens == hoodLens.pos && lens.z <= def.cowlZ + 0.0501f &&
                                     lens.z >= def.cowlZ - ChaseCamera.HoodBackMax - 0.001f &&
                                     hoodLens.cut == (lens.z < def.cowlZ);
                bool clearsPanel = lens.y - def.cowlY >= ChaseCamera.MountNearClip * 0.8f;
                if (!hoodLens.reached) hoodShort.Add(m.key);
                if (!onMeasurement || !clearsPanel)
                    badLens.Add(m.key + "(lens " + lens.y.ToString("0.00") + " over " +
                                def.cowlY.ToString("0.00") + (onMeasurement ? "" : " FALLBACK") + ")");

                // The driver's seat, same argument. A cockpit eye is wrong in
                // exactly two silent ways — through the roof, or out in front of
                // the windscreen looking back at nothing — and both of them are
                // a picture rather than an exception. It also has to stay INSIDE
                // the body box lengthways: a cab-forward shell has its cowl near
                // the middle of the car, and half a metre further back from
                // there is a camera in the boot.
                Vector3 eye = ChaseCamera.MountOffset(ChaseCamera.View.Cockpit,
                                                      def.colliderCenter, def.colliderSize, def);
                float eyeHalfLen = def.colliderSize.z * 0.5f;
                bool inCabin = eye.y > def.cowlY && eye.y < def.roofY;
                bool inBody = eye.z < def.cowlZ &&
                              eye.z > def.colliderCenter.z - eyeHalfLen &&
                              eye.z < def.colliderCenter.z + eyeHalfLen;
                bool offCentre = eye.x < -0.15f && eye.x > -def.colliderSize.x * 0.5f;
                // ...and a right-hand drive car seats its driver on the mirror side.
                offCentre &= Mathf.Abs(ChaseCamera.MountOffset(ChaseCamera.View.Cockpit, def.colliderCenter,
                                       def.colliderSize, def, 1f, 0f, true).x + eye.x) < 1e-4f;
                if (!inCabin || !inBody || !offCentre)
                    badEye.Add(m.key + "(eye " + eye.y.ToString("0.00") + "/" +
                               eye.z.ToString("0.00") + " cowl " + def.cowlY.ToString("0.00") +
                               "/" + def.cowlZ.ToString("0.00") + " roof " + def.roofY.ToString("0.00") + ")");

                // The owner's 3D cabin (CockpitInterior) is scaled about that
                // eye until its windscreen base lands on the cowl. Past the
                // cowl, the shell's bonnet pokes up through the dash; well
                // short of it, there is a slot of road under the car between
                // the two. And the fit must not be riding a clamp. (A shell
                // whose cowl the eye does not trust is fitted off the box, as
                // the eye is, and only the clamps apply.)
                var cabinFit = CockpitInterior.FitFor(def.colliderCenter, def.colliderSize, def);
                float dashFront = cabinFit.eye.z + CockpitInterior.ZRef * cabinFit.scale;
                // LIFE-SIZE (2026-10-16, "the cockpit shell is the physical
                // barrier"): the cabin is the owner's real size wherever the
                // body has room for his reach, and the line over his dash
                // meets the shell at or above its cowl - under it, the line
                // runs beneath the bonnet's back edge and the dash shows a slot
                // of road where the car's own bonnet should be.
                bool roomy = cabinFit.eye.z > def.colliderCenter.z - def.colliderSize.z * 0.35f + 0.001f;
                float sightAtCut = cabinFit.eye.y - CockpitInterior.SightDrop * cabinFit.scale;
                bool lifeSize = !roomy || Mathf.Abs(cabinFit.scale - ChaseCamera.CabinScale) < 0.001f;
                bool noSlot = !cabinFit.measured || eye.y >= def.roofY - 0.031f || sightAtCut >= def.cowlY;
                if (cabinFit.measured && (dashFront > def.cowlZ + 0.02f || dashFront < def.cowlZ - 0.10f) ||
                    cabinFit.scale <= CockpitInterior.MinScale || cabinFit.scale >= CockpitInterior.MaxScale ||
                    !lifeSize || !noSlot)
                    badCabin.Add(m.key + "(dash " + dashFront.ToString("0.00") + " cowl " +
                                 def.cowlZ.ToString("0.00") + " x" + cabinFit.scale.ToString("0.00") +
                                 (noSlot ? "" : " SLOT " + (sightAtCut - def.cowlY).ToString("0.000")) + ")");
            }
            // THE LAMPS ARE ON THE CAR (owner, 2026-09-26: "off of the car, in
            // the car, in front of or behind the cars"). Measured by the baker,
            // seated on the skin: inside the body's width, between the ground
            // and the roof, and at the right END - within half a metre of the
            // nose (the Viper's sit back on its fenders) or of the tail.
            var badLamp = new List<string>();
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null) continue;
                if (!def.LampsMeasured) { badLamp.Add(m.key + "(unmeasured)"); continue; }
                float halfW = def.colliderSize.x / 0.915f * 0.5f + 0.03f;
                float tailZ = def.colliderCenter.z - def.colliderSize.z / 0.955f * 0.5f;
                bool headOk = def.headLamp.x > 0.1f && def.headLamp.x < halfW &&
                              def.headLamp.y > 0.2f && def.headLamp.y < def.roofY &&
                              def.headLamp.z <= def.noseZ + 0.02f && def.headLamp.z > def.noseZ - 0.5f &&
                              def.headLampNormal.z > 0f;
                bool tailOk = def.tailLamp.x > 0.1f && def.tailLamp.x < halfW &&
                              def.tailLamp.y > 0.2f && def.tailLamp.y < def.roofY &&
                              def.tailLamp.z >= tailZ - 0.05f && def.tailLamp.z < tailZ + 0.5f &&
                              def.tailLampNormal.z < 0f;
                if (!headOk || !tailOk)
                    badLamp.Add(m.key + "(head " + def.headLamp.ToString("0.00") + " nose " + def.noseZ.ToString("0.00") +
                                ", tail " + def.tailLamp.ToString("0.00") + " end " + tailZ.ToString("0.00") + ")");
            }
            Check(badLamp.Count == 0, "every shell's head and tail lamps are seated on its own nose and tail",
                  badLamp.Count == 0 ? null : string.Join(" ", badLamp.ToArray()));
            Check(badCowl.Count == 0, "every shell's cowl is on the car and below its roof",
                  badCowl.Count == 0 ? null : string.Join(" ", badCowl.ToArray()));
            Check(badRoof.Count == 0, "every shell has a believable roof height",
                  badRoof.Count == 0 ? null : string.Join(" ", badRoof.ToArray()));
            Check(badLens.Count == 0, "every shell's bonnet camera clears its own bonnet",
                  badLens.Count == 0 ? null : string.Join(" ", badLens.ToArray()));
            Check(badCabin.Count == 0, "every shell's 3D cockpit is life-size and its dash ends on its own windscreen base, the bonnet showing over it",
                  badCabin.Count == 0 ? null : string.Join(" ", badCabin.ToArray()));
            // Information, not a failure: the shells whose bonnet is so short or
            // steep that the hood lens stops at its limits short of HoodEdgeU.
            Debug.Log("[SelfTest] hood lens short of the bonnet target on " + hoodShort.Count + " shells: " +
                      string.Join(" ", hoodShort.ToArray()));
            Check(badEye.Count == 0, "every shell seats its driver in its own cabin",
                  badEye.Count == 0 ? null : string.Join(" ", badEye.ToArray()));
            // The standoff and the near plane are one decision, and it is the
            // near plane that sets it: the bonnet enters frame at clearance /
            // tan(halfFOV + pitch), so a standoff under about 0.77x the near
            // plane puts bodywork closer to the lens than the plane it is
            // clipped against. Tightening one without the other silently
            // reopens the bug for every car at once.
            Check(ChaseCamera.MountClearance >= ChaseCamera.MountNearClip * 0.77f,
                  "mounted-camera standoff clears its own near plane",
                  ChaseCamera.MountClearance + " vs " + ChaseCamera.MountNearClip);

            var fd = CarModelLibrary.Load(CarModelLibrary.Default);
            Check(Mathf.Abs(fd.wheelbase - 2.425f) < 0.005f, "reference FD wheelbase unmoved", fd.wheelbase);
            Check(Mathf.Abs(fd.trackWidth - 1.46f) < 0.005f, "reference FD track unmoved", fd.trackWidth);
            Check(Mathf.Abs(fd.wheelRadius - 0.31f) < 0.002f, "reference FD tyre unmoved", fd.wheelRadius);
            Check(fd.wheelMaterial != null, "reference FD keeps its own wheel material");

            // Geometry sanity across the set. A wheelbase outside this band or a
            // tyre outside that one means a mesh was measured in the wrong axis
            // or the wrong units, which is the failure this whole bake is built
            // to make impossible.
            int odd = 0;
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def.wheelbase < 2.0f || def.wheelbase > 3.3f) odd++;
                else if (def.trackWidth < 1.0f || def.trackWidth > 2.0f) odd++;
                else if (def.wheelRadius < 0.22f || def.wheelRadius > 0.42f) odd++;
                else if (def.colliderSize.z < 2.5f || def.colliderSize.z > 6f) odd++;
            }
            Check(odd == 0, "every shell measures like a road car", odd + " out of band");

            if (!CarCatalog.Ready) { Check(false, "catalog loaded"); return; }

            // TO SPEC (owner, 2026-10-07: "Everything should be designed to
            // spec and scale"). Every catalog car's chassis is its sheet's -
            // wheelbase, each axle's track and tyre - and its stretched shell
            // puts its axles on that wheelbase too, unless the stretch hit its
            // fence (logged, and listed in the mapping report).
            {
                var offSpec = new List<string>();
                int fenced = 0, rearMeasured = 0, baked = 0, overCap = 0;
                foreach (var m in CarModelLibrary.Models)
                {
                    var d = CarModelLibrary.Load(m.key);
                    if (d == null || m.key == CarModelLibrary.Default) continue;
                    baked++;
                    if (d.trackRear > 0.1f && d.tyreRadiusRear > 0.05f && d.tyreWidthRear > 0.02f) rearMeasured++;
                }
                Check(rearMeasured == baked, "every baked shell measured its rear axle", rearMeasured + "/" + baked);
                foreach (var c in CarCatalog.All)
                {
                    var d = CarModelLibrary.LoadFor(c);
                    if (d == null) continue;
                    var f = CarModelLibrary.Fit(d, c);
                    bool chassis = Mathf.Abs(f.wheelbase * 1000f - c.wheelbaseMm) < 5f
                                && Mathf.Abs(f.trackF * 1000f - c.trackFMm) < 5f
                                && Mathf.Abs(f.trackR * 1000f - c.trackRMm) < 5f
                                && Mathf.Abs(f.radiusF * 2000f - c.tyreFDiaMm) < 5f
                                && Mathf.Abs(f.radiusR * 2000f - c.tyreRDiaMm) < 5f;
                    bool shell = Mathf.Abs(d.wheelbase * f.sz * 1000f - c.wheelbaseMm) < 5f;
                    if (f.clampZ) fenced++;
                    if (f.camberF > CarModelLibrary.CamberCapDeg + 0.01f || f.camberR > CarModelLibrary.CamberCapDeg + 0.01f) overCap++;
                    if (!chassis || (!shell && !f.clampZ)) offSpec.Add(c.name);
                }
                Check(offSpec.Count == 0, "every catalog car is built to its spec sheet (shell stretched onto it)",
                      offSpec.Count == 0 ? fenced + " fenced" : string.Join(" | ", offSpec.Take(6)));
                Check(overCap == 0, "no fitted camber past the cap", overCap);

                // End to end through CarBody: the chassis the RIG ends up on.
                CarSpec delSol = null;
                foreach (var c in CarCatalog.All) if (c.name.Contains("del Sol")) { delSol = c; break; }
                if (delSol != null)
                {
                    var go = new GameObject("SpecFitBench") { hideFlags = HideFlags.HideAndDontSave };
                    var rig = go.AddComponent<CarController>();
                    var shellBody = go.AddComponent<CarBody>();
                    shellBody.car = rig;
                    shellBody.box = go.AddComponent<BoxCollider>();
                    shellBody.ApplySpec(delSol);
                    bool onSpec = Mathf.Abs(rig.wheelbase * 1000f - delSol.wheelbaseMm) < 1f
                               && Mathf.Abs(rig.TrackOf(0) * 1000f - delSol.trackFMm) < 1f
                               && Mathf.Abs(rig.TrackOf(2) * 1000f - delSol.trackRMm) < 1f
                               && Mathf.Abs(rig.WheelRadiusOf(0) * 2000f - delSol.tyreFDiaMm) < 1f
                               && Mathf.Abs(rig.WheelRadiusOf(2) * 2000f - delSol.tyreRDiaMm) < 1f
                               && Mathf.Abs(rig.wheelRadius - shellBody.Fit.driveRadius) < 1e-4f;
                    Check(onSpec, "a del Sol's rig stands on the del Sol's sheet, not its hatch shell's",
                          $"wb {rig.wheelbase:0.000} track {rig.TrackOf(0):0.000}/{rig.TrackOf(2):0.000} r {rig.WheelRadiusOf(0):0.000}");
                    Object.DestroyImmediate(go);
                }
            }

            int unresolved = 0, hand = 0;
            var used = new Dictionary<string, int>();
            foreach (var c in CarCatalog.All)
            {
                string key = CarModelLibrary.KeyFor(c);
                if (CarModelLibrary.Get(key) == null) { unresolved++; continue; }
                used[key] = (used.TryGetValue(key, out int n) ? n : 0) + 1;
                if (CarModelLibrary.HandKey(c) != null) hand++;

                var def = CarModelLibrary.Load(key);
                int skin = def.SkinFor(c.color, 0);
                if (skin < 0 || skin >= def.SkinCount) unresolved++;
            }
            Check(unresolved == 0, "every catalog car resolves to a real shell and livery", unresolved);
            // THE HAND RULES, as written (KeyFor(c, false): the mapping before 12-05). Since 12-05 every row
            // is then moved onto the owner's current models (CarModelLibrary.Own, TestCarsOwnModels).
            // The owner's FlatSix Coupe (2026-09-26): every RUF - a 911 under
            // the badge - and any Porsche 911 wears it.
            {
                int rufs = 0, flat = 0;
                foreach (var c in CarCatalog.All)
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(c.name, @"RUF |Porsche.*911")) continue;
                    rufs++;
                    // The CTR2 `96 is a 993: the owner's FlatSix Turbo 96
                    // (2026-10-01); every other RUF and 911, the FlatSix Coupe.
                    // 2026-11-11: the CTR "Yellow Bird" `87 the whale-tail variant.
                    string want = c.name.Contains("CTR2") ? "flatsix_turbo_96"
                                : c.name.Contains("Yellow Bird") ? "flatsix_coupe_87" : "flatsix_coupe";
                    if (CarModelLibrary.KeyFor(c, false) == want) flat++;
                }
                Check(rufs >= 3 && flat == rufs, "every RUF and 911 wears a FlatSix shell (the CTR2 the Turbo 96, the Yellow Bird the whale tail, the rest the Coupe)", flat + " of " + rufs);
                int nsx = 0, nsxOk = 0, miata = 0, miataOk = 0, ae86 = 0, ae86Ok = 0;
                foreach (var c in CarCatalog.All)
                {
                    if (c.name.Contains("NSX")) { nsx++; if (CarModelLibrary.KeyFor(c, false) == "midship_coupe") nsxOk++; }
                    // 2026-10-05: the pop-up first generation ("(NA" rows) wears the
                    // owner's pop-up roadster, the rest the Classic Roadster.
                    if (c.name.Contains("MX-5") || c.name.Contains("Miata")) { miata++; if (CarModelLibrary.KeyFor(c, false) == (System.Text.RegularExpressions.Regex.IsMatch(c.name, @"\(NA\b") ? "roadster_na_popup" : "classic_roadster")) miataOk++; }
                    if (c.name.Contains("(AE86)")) { ae86++; if ((CarModelLibrary.KeyFor(c, false) == "hatch_83_popup") == c.name.Contains("TRUENO")) ae86Ok++; }
                }
                Check(nsx >= 12 && nsxOk == nsx, "every NSX wears the owner's Midship Coupe", nsxOk + " of " + nsx);
                Check(miata >= 8 && miataOk == miata, "every first-generation roadster wears the pop-up roadster, the rest the Classic Roadster", miataOk + " of " + miata);
                Check(ae86 >= 2 && ae86Ok == ae86, "the 1983 pop-up hatch dresses only the pop-up-lamp variant", ae86Ok + " of " + ae86);
                int gti = 0, gtiOk = 0;
                foreach (var c in CarCatalog.All)
                    if (c.name.Contains("Golf I GTI")) { gti++; if (CarModelLibrary.KeyFor(c, false) == "hatch_76") gtiOk++; }
                Check(gti >= 1 && gtiOk == gti, "the 1976 GTI wears the owner's Hatch 76", gtiOk + " of " + gti);
                // 2026-10-26: the owner's GT Liftback 97 dresses the two `97 rows of
                // its body only; the older generation stays on the grand tourer.
                int a80 = 0, a80Ok = 0;
                foreach (var c in CarCatalog.All)
                    if (c.name.StartsWith("Toyota SUPRA")) { a80++; if ((CarModelLibrary.KeyFor(c, false) == "gt_liftback_97") == c.name.EndsWith("`97")) a80Ok++; }
                Check(a80 >= 4 && a80Ok == a80, "the GT Liftback 97 dresses only the catalog's `97 rows of its body", a80Ok + " of " + a80);
                // 2026-10-07: the owner's Rally Coupe 98 dresses every car of its family
                // (saloons, wagon, coupes, the rally car), none left on the R32 or the Volvo.
                int rc98 = 0, rc98Ok = 0;
                foreach (var c in CarCatalog.All)
                    if (c.name.Contains("IMPREZA")) { rc98++; if (CarModelLibrary.KeyFor(c, false) == "rally_coupe_98") rc98Ok++; }
                Check(rc98 >= 10 && rc98Ok == rc98, "every car of the Rally Coupe 98's family wears the owner's Rally Coupe 98", rc98Ok + " of " + rc98);
                // 2026-10-10: the owner's three new shells, each on its exact rows only:
                // the S30 240ZG, the three `99 Evolution VIs, the 240SX `96 (the S13
                // Silvias and the SILEIGHTY stay on the 180SX shell).
                int z30 = 0, z30Ok = 0, evo6 = 0, evo6Ok = 0, s13 = 0, s13Ok = 0;
                foreach (var c in CarCatalog.All)
                {
                    string k = CarModelLibrary.KeyFor(c, false);
                    bool isZ = c.name == "Nissan 240ZG (HS30) `71";
                    bool isEvo = System.Text.RegularExpressions.Regex.IsMatch(c.name, @"^Mitsubishi Lancer Evolution VI (RS|GSR|Rally Car) `99$");
                    bool isFb = c.name == "Nissan 240SX `94";   // the fastback, a '94 US car since 11-12
                    if (isZ) z30++; if (isZ && k == "longnose_71") z30Ok++;
                    if (isEvo) evo6++; if (isEvo && k == "rally_sedan_99") evo6Ok++;
                    if (isFb) s13++; if (isFb && k == "fastback_96") s13Ok++;
                    if ((k == "longnose_71" && !isZ) || (k == "rally_sedan_99" && !isEvo) || (k == "fastback_96" && !isFb)) { z30Ok = -99; }
                    if (c.name.StartsWith("SILEIGHTY") && k != "nissan_180sx") s13Ok = -99;
                    if (c.name.Contains("(S13)") && k != "coupe_88") s13Ok = -99;   // cars-1116: the owner's S13 notchback
                }
                Check(z30 == 1 && z30Ok == 1, "the S30 240ZG wears the owner's Long-nose Coupe 71 (and nothing else does)", z30Ok + " of " + z30);
                Check(evo6 == 3 && evo6Ok == 3, "the three `99 Evolution VIs wear the owner's Rally Sedan 99", evo6Ok + " of " + evo6);
                Check(s13 == 1 && s13Ok == 1, "the 240SX `96 wears the owner's Fastback 96; the S13 Silvias wear the Coupe 88, SILEIGHTY keeps the 180SX shell", s13Ok + " of " + s13);
                // cars-1116 (2026-11-16): the owner's five new shells, each on its exact rows only.
                {
                    var want = new System.Collections.Generic.Dictionary<string, string>
                    {
                        { "coupe_88", @"^Nissan SILVIA (K|Q)'s \(S13\) `(88|91)$" },
                        { "rotary_coupe_87", @"^Mazda RX-7 .*\(FC, J\) `\d\d$" },
                        { "lux_coupe_97", @"^Lexus SC300 `97$" },
                        { "gt_liftback_88", @"^Toyota SUPRA (3\.0GT Turbo A `88|2\.5GT Twin Turbo R `90)$" },
                        { "pony_coupe_67", @"^Chevrolet Camaro SS 350 `67$" },
                        { "pony_coupe_96", @"^Pony Coupe GT `96$" },   // cars-1127: the owner's 1996 pony coupe, new row
                        { "gt_coupe_92", @"^Mitsubishi 3000GT .*`9[568]$" },   // cars2-1222: his GTO on the eight 3000GT rows
                        { "gtr_97", @"^Nissan SKYLINE GT-R .*\(R33\) `9[567]$|^NISMO (400R `96|GT-R LM Road Going Version `95)$" },   // cars5-1223: his R33
                        { "coupe_97", @"^Nissan (SILVIA (Q|K)'s AERO|240SX) \(S14\) `9[36]$|^NISMO 270R `94$" },   // cars5-1223: his S14
                    };
                    var rows = new System.Collections.Generic.Dictionary<string, int>();
                    int stray = 0;
                    foreach (var c in CarCatalog.All)
                    {
                        string k = CarModelLibrary.KeyFor(c, false);
                        foreach (var kv in want)
                        {
                            bool named = System.Text.RegularExpressions.Regex.IsMatch(c.name, kv.Value);
                            if (named && k == kv.Key) rows[kv.Key] = (rows.TryGetValue(kv.Key, out int n) ? n : 0) + 1;
                            else if (named != (k == kv.Key)) stray++;
                        }
                    }
                    int Rows(string k) => rows.TryGetValue(k, out int n) ? n : 0;
                    Check(stray == 0 && Rows("coupe_88") == 4 && Rows("rotary_coupe_87") == 3 && Rows("lux_coupe_97") == 1 &&
                          Rows("gt_liftback_88") == 2 && Rows("pony_coupe_67") == 1 && Rows("pony_coupe_96") == 1 && Rows("gt_coupe_92") == 8 && Rows("gtr_97") == 10 && Rows("coupe_97") == 5,
                          "cars-1116/1127: the S13 notchback, FC, Z30, A70, `67 and `96 pony coupes dress exactly their rows",
                          $"S13 {Rows("coupe_88")}/4 FC {Rows("rotary_coupe_87")}/3 Z30 {Rows("lux_coupe_97")}/1 A70 {Rows("gt_liftback_88")}/2 67 {Rows("pony_coupe_67")}/1 96 {Rows("pony_coupe_96")}/1 3000GT {Rows("gt_coupe_92")}/8 R33 {Rows("gtr_97")}/10 S14 {Rows("coupe_97")}/5, stray {stray}");
                }
                // The owner's 2026-10-02 set.
                int integra = 0, integraOk = 0, s2k = 0, s2kOk = 0, prelude = 0, preludeOk = 0;
                foreach (var c in CarCatalog.All)
                {
                    if (c.name.Contains("INTEGRA TYPE R (DC2)")) { integra++; if (CarModelLibrary.KeyFor(c, false) == "liftback_95") integraOk++; }
                    if (c.name.Contains("S2000")) { s2k++; if (CarModelLibrary.KeyFor(c, false) == "roadster_99") s2kOk++; }
                    if (System.Text.RegularExpressions.Regex.IsMatch(c.name, "PRELUDE (SiR|Type S)")) { prelude++; if (CarModelLibrary.KeyFor(c, false) == "coupe_99") preludeOk++; }
                }
                Check(integra >= 4 && integraOk == integra, "every Integra Type R DC2 (Spoon's too) wears the owner's Liftback 95", integraOk + " of " + integra);
                Check(s2k >= 1 && s2kOk == s2k, "the S2000 wears the owner's Roadster 99", s2kOk + " of " + s2k);
                Check(prelude >= 4 && preludeOk == prelude, "every fifth-generation Prelude wears the owner's Coupe 99", preludeOk + " of " + prelude);
            }
            Line($"  ..   {hand}/{CarCatalog.All.Count} hand-mapped, " +
                 $"{used.Count} of {CarModelLibrary.Models.Length} shells raced " +
                 "(the van and the work truck are scenery)");
            // A scorer that collapses onto one shell is worse than no scorer:
            // it would mean the weights are not separating anything.
            Check(used.Count >= 10, "the field is spread across the pack", used.Count);
        }

        static void TestEngineVoices()
        {
            Line("engine voices:");
            if (!CarCatalog.Ready) { Check(false, "catalog loaded"); return; }

            var families = new Dictionary<string, int>();
            int noFamily = 0, noAsp = 0;
            foreach (var c in CarCatalog.All)
            {
                if (string.IsNullOrEmpty(c.engineFamily)) noFamily++;
                else families[c.engineFamily] =
                    (families.TryGetValue(c.engineFamily, out int n) ? n : 0) + 1;
                if (c.asp != "NA" && c.asp != "TURBO" && c.asp != "SuperCharger") noAsp++;
            }
            Check(noFamily == 0, "every car names an engine family", noFamily + " without");
            Check(noAsp == 0, "every car has a known aspiration", noAsp + " odd");
            Line("  ..   " + families.Count + " distinct families across " +
                 CarCatalog.All.Count + " cars");

            int missingDir = 0;
            var missingNames = new List<string>();
            foreach (var fam in families.Keys)
            {
                // Checked on disk rather than through Resources.Load: in
                // batchmode the Resources cache can answer for an asset the
                // importer has not finished with, and "the file is there" is the
                // claim that actually matters for the build.
                if (FamilyDir(EngineVoiceLibrary.Canonical(fam)) == null) { missingDir++; missingNames.Add(fam); }
            }
            Check(missingDir == 0, "every family has an imported clip folder",
                  missingDir > 0 ? string.Join(",", missingNames) : null);

            // PHASE 2: every family but the default is an on-demand bundle.
            // Each catalog family must resolve to a planned bundle or to the
            // default (which must be in Resources, so a car always has a voice);
            // and once the bundles have been built, each one must be on disk
            // and named in the manifest the player reads.
            string def = EngineVoiceLibrary.DefaultFamily;
            Check(AssetDatabase.IsValidFolder("Assets/PSXRacing/Resources/Engines/" + def) &&
                  ClipExists(def, "idle"), "the default family (" + def + ") is in Resources");
            var plan = EngineBundleBuilder.Plan();
            var planned = new HashSet<string>(plan.Select(p => p.name));
            int unresolved = 0;
            var unresolvedNames = new List<string>();
            foreach (var key in families.Keys)
            {
                string fam = EngineVoiceLibrary.Canonical(key);
                if (fam == def || planned.Contains(EngineVoiceLibrary.PackName(fam, EngineVoiceLibrary.Set.Exterior))) continue;
                unresolved++; unresolvedNames.Add(fam);
            }
            Check(unresolved == 0, "every catalog family resolves to a bundle or the default",
                  unresolved > 0 ? string.Join(",", unresolvedNames) : null);
            Check(!AssetDatabase.IsValidFolder("Assets/PSXRacing/Resources/Engines") ||
                  System.IO.Directory.GetDirectories(Application.dataPath + "/PSXRacing/Resources/Engines").Length == 1,
                  "only the default family rides in the main data (Resources/Engines)");
            if (System.IO.Directory.Exists(EngineBundleBuilder.BundleDir))
            {
                var man = AssetDatabase.LoadAssetAtPath<TextAsset>(EngineBundleBuilder.ManifestAsset);
                string mtext = man != null ? man.text : "";
                int noFile = 0, noLine = 0;
                foreach (var p in plan)
                {
                    if (!System.IO.File.Exists(EngineBundleBuilder.BundleDir + "/" + p.name + ".bundle")) noFile++;
                    if (!mtext.Contains("\n" + p.name + " ") && !mtext.StartsWith(p.name + " ")) noLine++;
                }
                Check(noFile == 0, "every planned engine bundle is built (StreamingAssets/engines)", noFile + " missing");
                Check(noLine == 0, "every engine bundle is in the manifest (Resources/EngineBundles.txt)", noLine + " missing");
                Line("  ..   " + plan.Count + " engine bundles planned and built");
            }
            else Line("  ..   engine bundles not built in this project (PSXBuildWebGL builds them) - " + plan.Count + " planned");

            // The vendor rig (Resources/res2_rig.json) names the takes it plays;
            // a family missing one of them loses that take silently, and a family
            // with no baked rig plays nothing at all.
            int missingClips = 0, missingRigs = 0;
            foreach (var key in families.Keys)
            {
                string fam = EngineVoiceLibrary.Canonical(key);
                var rig = EngineVoiceLibrary.RigFor(fam);
                if (rig == null) { missingRigs++; continue; }
                foreach (var t in rig.hq)
                {
                    if (!ClipExists(fam, t.onClip)) missingClips++;
                    if (t.offClip != null && !ClipExists(fam, t.offClip)) missingClips++;
                }
                foreach (var extra in new[] { "maxRPM", "intake_on", "intake_off", "startup", "engine_stop" })
                    if (!ClipExists(fam, extra)) missingClips++;
            }
            Check(missingRigs == 0, "every family has a baked vendor rig", missingRigs + " missing");
            Check(missingClips == 0, "every family has every clip the vendor rig plays",
                  missingClips + " missing");

            // PHASE 2: the aggressiveness pair beside the exterior takes, a
            // cockpit set (rig + every take it plays) for every family, and
            // the crackle one-shots.
            int noAgg = 0, noInterior = 0, interiorClips = 0;
            foreach (var key in families.Keys)
            {
                string fam = EngineVoiceLibrary.Canonical(key);
                var rig = EngineVoiceLibrary.RigFor(fam);
                if (rig == null) continue;
                if (rig.aggMaster > 0f && (!ClipExists(fam, "aggressiveness_on") || !ClipExists(fam, "aggressiveness_off"))) noAgg++;
                var inner = EngineVoiceLibrary.InteriorRigFor(fam);
                if (inner == null) { noInterior++; continue; }
                string idir = EngineBundleBuilder.SrcRoot + "/" + fam + "/Interior/";
                foreach (var t in inner.hq)
                {
                    if (!System.IO.File.Exists(idir + t.onClip + ".ogg")) interiorClips++;
                    if (t.offClip != null && !System.IO.File.Exists(idir + t.offClip + ".ogg")) interiorClips++;
                }
                foreach (var extra in new[] { "maxRPM", "intake_on", "intake_off", "aggressiveness_on", "aggressiveness_off", "startup", "engine_stop" })
                    if (!System.IO.File.Exists(idir + extra + ".ogg")) interiorClips++;
            }
            Check(noAgg == 0, "every family has its aggressiveness pair", noAgg + " missing");
            Check(noInterior == 0, "every family has a cockpit rig (interior prefab baked)", noInterior + " missing");
            Check(interiorClips == 0, "every family has every cockpit take its rig plays", interiorClips + " missing");
            int crackles = 0;
            for (int i = 1; i <= EngineVoiceLibrary.CrackleCount; i++)
                foreach (var pre in new[] { "crackle_", "crackle_int_" })
                    if (System.IO.File.Exists(Application.dataPath + "/PSXRacing/Resources/" + EngineVoiceLibrary.CrackleRoot + pre + i.ToString("00") + ".ogg")) crackles++;
            Check(crackles == 2 * EngineVoiceLibrary.CrackleCount, "the crackle one-shots are in Resources (outside + cockpit)", crackles);

            int turbo = 0, sc = 0;
            foreach (var c in CarCatalog.All)
            {
                if (c.IsTurbo) turbo++;
                if (c.IsSupercharged) sc++;
            }
            Line("  ..   forced induction: " + turbo + " turbo, " + sc + " supercharged, " +
                 (CarCatalog.All.Count - turbo - sc) + " NA");
            Check(turbo > 0 && sc > 0 && turbo + sc < CarCatalog.All.Count,
                  "aspiration actually varies across the catalog");

            CheckLoopSeams();
        }

        /// <summary>
        /// The loop-seam repair, on real takes.
        ///
        /// Two things are worth asserting and neither is audible from here. The
        /// first is that it CANNOT return silence: every failure path in
        /// LoopSeam is meant to hand back the original clip, and the one way
        /// this fix could be much worse than the tick it removes is by quietly
        /// replacing the engine with an empty buffer. The second is that the
        /// seam it produces really is continuous — the repaired clip's last
        /// sample and its first have to be neighbours in the recording, which
        /// is checkable by walking the source and finding them.
        /// </summary>
        static void CheckLoopSeams()
        {
            string fam = EngineVoiceLibrary.DefaultFamily;
            int checkedClips = 0, silent = 0, unshortened = 0, discontinuous = 0, decoded = 0;
            float worstSeam = 0f, worstInterior = 0f;

            foreach (var name in new[] { "low_on", "med_high_off", "very_high_on",
                                         "intake_off", "idle" })
            {
                var src = EngineVoiceLibrary.Clip(fam, name);
                if (src == null || src.loadState != AudioDataLoadState.Loaded) continue;
                decoded++;
                var fixedClip = LoopSeam.Seamless(src);
                if (fixedClip == null || fixedClip == src) { unshortened++; continue; }
                checkedClips++;

                var d = new float[fixedClip.samples * fixedClip.channels];
                if (!fixedClip.GetData(d, 0)) { silent++; continue; }
                float energy = 0f;
                for (int i = 0; i < d.Length; i += 41) energy += d[i] * d[i];
                if (energy <= 1e-9f) { silent++; continue; }

                // The step across the loop point, against what the clip's own
                // waveform does everywhere else. A repaired seam is ordinary
                // waveform; the raw takes jump several times their own p99.
                int ch = fixedClip.channels, n = fixedClip.samples;
                float seam = Mathf.Abs(d[0] - d[(n - 1) * ch]);
                float interior = 0f;
                for (int i = 1; i < n; i++)
                    interior = Mathf.Max(interior, Mathf.Abs(d[i * ch] - d[(i - 1) * ch]));
                if (seam > interior) discontinuous++;
                worstSeam = Mathf.Max(worstSeam, seam);
                worstInterior = Mathf.Max(worstInterior, interior);
            }

            // A batchmode editor may decline to decode audio at all, and a
            // check that fails for that reason is a check that gets ignored.
            // Say so instead.
            if (decoded == 0)
            {
                Line("  ..   loop-seam repair not checked: this editor decoded no audio");
                return;
            }
            Check(checkedClips > 0, "loop-seam repair produced shortened clips",
                  checkedClips + " of " + decoded + " (" + unshortened + " refused)");
            Check(silent == 0, "no repaired loop came back silent", silent + " silent");
            Check(discontinuous == 0,
                  "every repaired seam is smaller than the clip's own biggest step",
                  discontinuous + " discontinuous");
            Line("  ..   worst seam step " + worstSeam.ToString("0.0000") +
                 " against an interior max of " + worstInterior.ToString("0.0000"));
        }

        /// <summary>Where a family's exterior takes live: Resources for the
        /// default, EngineSrc (bundled) for the rest; null if nowhere.</summary>
        static string FamilyDir(string family)
        {
            foreach (var root in new[] { "Assets/PSXRacing/Resources/Engines/", EngineBundleBuilder.SrcRoot + "/" })
                if (AssetDatabase.IsValidFolder(root + family) &&
                    System.IO.File.Exists(root + family + "/idle.ogg")) return root + family;
            return null;
        }

        static bool ClipExists(string family, string clip)
        {
            var dir = FamilyDir(family);
            return dir != null && System.IO.File.Exists(dir + "/" + clip + ".ogg");
        }

        /// <summary>
        /// The tuning ladder. The two things worth asserting are that it always
        /// moves the numbers the right WAY (a stage must never make a car slower
        /// or heavier) and that its prices stay inside a range a career can
        /// actually pay — an $80k stage-1 on a supercar is how an economy quietly
        /// becomes decorative.
        /// </summary>
        static void TestUpgrades()
        {
            Line("upgrades:");
            if (!CarCatalog.Ready) { Check(false, "catalog loaded"); return; }

            int badHeadroom = 0;
            foreach (var c in CarCatalog.All)
                if (c.builtHp < c.hp || c.minKg > c.kg || c.minKg <= 0) badHeadroom++;
            Check(badHeadroom == 0, "built HP >= stock and min weight <= stock",
                  badHeadroom + " inverted");

            int nonMonotonic = 0;
            foreach (var c in CarCatalog.All)
            {
                for (int st = 1; st <= CarTune.MaxStage; st++)
                {
                    if (CarTune.PowerAtStage(c.hp, c.builtHp, st) <
                        CarTune.PowerAtStage(c.hp, c.builtHp, st - 1)) { nonMonotonic++; break; }
                    if (CarTune.WeightAtStage(c.kg, c.minKg, st) >
                        CarTune.WeightAtStage(c.kg, c.minKg, st - 1)) { nonMonotonic++; break; }
                }
            }
            Check(nonMonotonic == 0, "every stage is an improvement", nonMonotonic + " backwards");

            // Brakes must never out-run the tyres. Stock rubber caps at 1.05 g,
            // and a full brake build on a strong car would otherwise reach 1.3.
            var stock = new CarTune.Stages { brakes = 4, tires = 0 };
            var built = new CarTune.Stages { brakes = 4, tires = 4 };
            Check(CarTune.BrakeDemandG(0.9f, stock) <= CarTune.BrakeGCapStock + 1e-4f,
                  "stage-4 brakes on stock tyres stay under the tyre cap",
                  CarTune.BrakeDemandG(0.9f, stock).ToString("0.000") + " g");
            Check(CarTune.BrakeDemandG(0.9f, built) > CarTune.BrakeDemandG(0.9f, stock),
                  "tyres raise the ceiling the brakes work against");

            // Quote every stage of every category on a cheap car and an exotic.
            // The dearest ROAD car: the dearest car of all is a race car, and a
            // race car is sold no stages (TestRaceCarsBuilt).
            var s = LifeRules.SeedNewGame("TUNER", 25, 0);
            s.money = 100000000;
            s.mechSkill = 100f;
            CarSpec exotic = null;
            foreach (var c in CarCatalog.All)
                if (!c.IsRaceCar && (exotic == null || c.price > exotic.price)) exotic = c;
            foreach (var probe in new[] { CarCatalog.All[0], exotic })
            {
                var car = new OwnedCar
                {
                    id = "probe_" + probe.id, displayName = probe.name, specId = probe.id,
                    catalogPrice = probe.price, paidPrice = probe.price,
                };
                s.cars.Add(car);
                s.activeCar = car.id;

                int cheapest = int.MaxValue, dearest = 0;
                for (int k = 0; k <= (int)Upgrades.LastKind; k++)
                {
                    var kind = (Upgrades.Kind)k;
                    for (int st = 1; st <= CarTune.MaxStage; st++)
                    {
                        var plan = Upgrades.NextStagePlan(s, car, probe, kind);
                        if (!plan.valid) { Check(false, "plan " + kind + " stage " + st); break; }
                        cheapest = Mathf.Min(cheapest, plan.diyPrice);
                        dearest = Mathf.Max(dearest, plan.shopPrice);
                        Check(plan.shopPrice > plan.diyPrice, "shop costs more than DIY (" + kind + ")");
                        // Order it and land it, so the next iteration quotes the
                        // real next stage rather than the same one five times.
                        string err = Upgrades.Order(s, car, probe, kind, false);
                        Check(err == null, "order " + kind + " stage " + st, err);
                        // Sleep the build off. Going through Sleep rather than
                        // poking s.day is the point: it proves a stage actually
                        // lands through the same rollover the repairs use, which
                        // is where a job with no fault id could have been dropped.
                        for (int d = 0; d < plan.days; d++) LifeRules.SleepUntilMorning(s);
                    }
                    Check(Upgrades.GetStage(car, kind) == CarTune.MaxStage,
                          "four stages of " + kind + " land", Upgrades.GetStage(car, kind));
                }
                Line("  ..   " + probe.name + " (" + MenuKit.Money(probe.price) + "): stages cost " +
                     MenuKit.Money(cheapest) + " - " + MenuKit.Money(dearest));
                Check(cheapest >= 40 && dearest < 200000,
                      "stage prices stay in a payable range for " + probe.name);

                Check(Upgrades.EffectiveHp(car, probe) == probe.CeilingHp(car.turbo),
                      "a full power build reaches the ceiling of its path",
                      Upgrades.EffectiveHp(car, probe) + " of " + probe.CeilingHp(car.turbo));
                Check(Upgrades.EffectiveKg(car, probe) == probe.minKg,
                      "a full weight build reaches the minimum weight",
                      Upgrades.EffectiveKg(car, probe));
            }

            // Mods. The one rule with teeth is that a car which already makes
            // boost cannot be sold a supercharger — the offer has to READ the
            // catalog's aspiration, not just assume every car is a candidate.
            CarSpec na = null, turbo = null;
            foreach (var c in CarCatalog.All)
            {
                if (na == null && c.asp == "NA") na = c;
                if (turbo == null && c.IsTurbo) turbo = c;
                if (na != null && turbo != null) break;
            }
            if (na != null && turbo != null)
            {
                var naCar = new OwnedCar { id = "m_na", specId = na.id, displayName = na.name };
                var tCar = new OwnedCar { id = "m_t", specId = turbo.id, displayName = turbo.name };
                s.cars.Add(naCar); s.cars.Add(tCar);
                Check(Upgrades.OfferFor(s, naCar, na, Upgrades.Mod.Supercharger).available,
                      "a blower is offered on an NA car");
                Check(!Upgrades.OfferFor(s, tCar, turbo, Upgrades.Mod.Supercharger).available,
                      "a blower is refused on a turbo car",
                      Upgrades.OfferFor(s, tCar, turbo, Upgrades.Mod.Supercharger).blockedReason);
                Check(Upgrades.OfferFor(s, tCar, turbo, Upgrades.Mod.WeldedDiff).available,
                      "a welded diff is offered on any car");

                Check(Upgrades.OrderMod(s, naCar, na, Upgrades.Mod.Supercharger) == null,
                      "the blower can be bought");
                Check(naCar.supercharged, "and it lands on the car");
                Check(!Upgrades.OfferFor(s, naCar, na, Upgrades.Mod.Supercharger).available,
                      "and cannot be bought twice");
            }
        }

        /// <summary>
        /// TWO POWER PATHS (owner, 2026-09-25: "cars need options for turbos
        /// ... an alternate power path than NA builds"). An NA road car picks
        /// NA or TURBO with its first power stage; a factory turbo has the
        /// turbo ladder only; the blower is an NA part; the engine can be put
        /// back to stock to change path. And the physics: a turbo engine has
        /// lag that grows with the build, and still tops out on its figure.
        /// </summary>
        static void TestTurboPath()
        {
            Line("turbo path:");
            var s = LifeRules.SeedNewGame("TURBO", 25, 0);
            s.money = 100000000;
            s.mechSkill = 100f;
            CarSpec na = null, factory = null, blowerNa = null;
            foreach (var c in CarCatalog.All)
            {
                if (c.IsRaceCar || c.builtHp <= c.hp) continue;
                if (na == null && c.CanFitTurboKit && c.dispCc > 0 && c.dispCc < 2500) na = c;
                else if (blowerNa == null && c.CanFitTurboKit) blowerNa = c;
                if (factory == null && c.IsTurbo) factory = c;
            }
            Check(na != null && factory != null && blowerNa != null, "the catalog has NA and turbo road cars");
            if (na == null || factory == null || blowerNa == null) return;

            // ---- ceilings -------------------------------------------------------
            Check(na.CeilingHp(true) == na.builtHp, "an NA engine's turbo ceiling is its build ceiling",
                  na.CeilingHp(true) + " vs " + na.builtHp);
            Check(na.CeilingHp(false) < na.CeilingHp(true) && na.CeilingHp(false) > na.hp,
                  "and its NA ceiling sits between stock and that", na.hp + " < " + na.CeilingHp(false) + " < " + na.CeilingHp(true));
            Check(factory.CeilingHp(false) == factory.builtHp && factory.OnTurboPath(false),
                  "a factory turbo is on the turbo path with its full ceiling");
            Check(na.BuildTopSpeedMps(4, false, false) < na.BuildTopSpeedMps(4, false, true),
                  "a full NA build is slower at the top than a full turbo build",
                  (na.BuildTopSpeedMps(4, false, false) * 3.6f).ToString("0") + " vs " +
                  (na.BuildTopSpeedMps(4, false, true) * 3.6f).ToString("0") + " km/h");
            Check(Mathf.Abs(factory.BuildTopSpeedMps(4, false, false) -
                            factory.topSpeedMps * CarTune.TopSpeedMult(4, false)) < 0.01f,
                  "a factory turbo's build keeps the full +15%");

            // ---- torque beside the horsepower (owner, 2026-09-26) ---------------
            Check(na.TorqueAtStage(0, false) == na.peakTorqueNm, "stock torque is the catalog's peak",
                  na.TorqueAtStage(0, false) + " Nm");
            float hpRatio = na.HpAtStage(4, true) / (float)na.hp;
            float tqRatio = na.TorqueAtStage(4, true) / (float)na.peakTorqueNm;
            Check(Mathf.Abs(hpRatio - tqRatio) < 0.02f, "a build scales torque with the horsepower (the curve scales)",
                  "hp x" + hpRatio.ToString("0.00") + ", torque x" + tqRatio.ToString("0.00"));

            // ---- the shop: choosing the path ------------------------------------
            var car = new OwnedCar { id = "tp_na", specId = na.id, displayName = na.name,
                                     catalogPrice = na.price, paidPrice = na.price };
            s.cars.Add(car);
            Check(Upgrades.TurboKitPlan(s, car, na).valid, "a stock NA car is offered a turbo kit", Upgrades.TurboKitRefuses(s, car, na));
            Check(Upgrades.NextStagePlan(s, car, na, Upgrades.Kind.Power).stageName == "INTAKE + EXHAUST",
                  "and the NA ladder beside it", Upgrades.NextStagePlan(s, car, na, Upgrades.Kind.Power).stageName);
            var kitPlan = Upgrades.TurboKitPlan(s, car, na);
            Check(kitPlan.stageName == "TURBO KIT" && kitPlan.toVal > Upgrades.NextStagePlan(s, car, na, Upgrades.Kind.Power).toVal,
                  "the turbo kit makes more at stage 1 than the NA stage", kitPlan.toVal + " hp");
            Check(kitPlan.fromTqNm == na.peakTorqueNm && kitPlan.toTqNm > kitPlan.fromTqNm,
                  "and quotes its torque too", kitPlan.fromTqNm + " -> " + kitPlan.toTqNm + " Nm");
            Check(Upgrades.Order(s, car, na, Upgrades.Kind.Power, false, turboKit: true) == null, "the kit can be ordered");
            Check(car.turbo, "and ordering it commits the car to the turbo path");
            for (int d = 0; d < kitPlan.days; d++) LifeRules.SleepUntilMorning(s);
            Check(Upgrades.GetStage(car, Upgrades.Kind.Power) == 1, "the kit lands as power stage 1");
            Check(Upgrades.EffectiveHp(car, na) == na.HpAtStage(1, true), "at the turbo path's stage-1 figure",
                  Upgrades.EffectiveHp(car, na));
            Check(Upgrades.NextStagePlan(s, car, na, Upgrades.Kind.Power).stageName == "BIGGER TURBO + INTERCOOLER",
                  "and the POWER row now sells the turbo ladder",
                  Upgrades.NextStagePlan(s, car, na, Upgrades.Kind.Power).stageName);
            Check(!Upgrades.OfferFor(s, car, na, Upgrades.Mod.Supercharger).available,
                  "a turbo build is not sold a blower", Upgrades.OfferFor(s, car, na, Upgrades.Mod.Supercharger).blockedReason);
            Check(!Upgrades.TurboKitPlan(s, car, na).valid, "and is not offered a second kit");

            // ---- reverting ------------------------------------------------------
            int before = s.money;
            Check(Upgrades.RevertEngine(s, car, na, out int back) == null && back > 0,
                  "the engine goes back to stock, parts sold", MenuKit.Money(back));
            Check(s.money == before + back, "and the money arrives");
            Check(!car.turbo && Upgrades.GetStage(car, Upgrades.Kind.Power) == 0, "and the car is stock again");
            Check(Upgrades.TurboKitPlan(s, car, na).valid, "so either path is open again");

            // ---- the NA path blocks the kit; the blower is NA -------------------
            var naCar = new OwnedCar { id = "tp_na2", specId = blowerNa.id, displayName = blowerNa.name,
                                       catalogPrice = blowerNa.price, paidPrice = blowerNa.price };
            s.cars.Add(naCar);
            Check(Upgrades.OrderMod(s, naCar, blowerNa, Upgrades.Mod.Supercharger) == null, "a blower goes on an NA car");
            Check(!Upgrades.TurboKitPlan(s, naCar, blowerNa).valid, "and blocks the turbo kit",
                  Upgrades.TurboKitRefuses(s, naCar, blowerNa));

            // ---- factory turbo: one path ----------------------------------------
            var fCar = new OwnedCar { id = "tp_f", specId = factory.id, displayName = factory.name };
            s.cars.Add(fCar);
            Check(!Upgrades.TurboKitPlan(s, fCar, factory).valid, "a factory turbo is not sold a turbo kit",
                  Upgrades.TurboKitRefuses(s, fCar, factory));
            Check(Upgrades.NextStagePlan(s, fCar, factory, Upgrades.Kind.Power).stageName == "ECU + BOOST",
                  "its POWER row is the turbo ladder", Upgrades.NextStagePlan(s, fCar, factory, Upgrades.Kind.Power).stageName);
            Check(Upgrades.RevertRefuses(s, fCar, factory) != null, "and it has no other path to revert to");

            // ---- the physics ----------------------------------------------------
            var stockNa = TuneBenchCar(na);
            stockNa.ApplySpec(na, default);
            Check(!stockNa.HasTurbo, "a stock NA engine has no turbo lag");
            TuneDrop(stockNa);

            var tStock = TuneBenchCar(factory);
            tStock.ApplySpec(factory, default);
            Check(tStock.HasTurbo && Mathf.Abs(tStock.turboOffBoost - 0.75f) < 0.01f,
                  "a stock factory turbo makes 75% off boost", tStock.turboOffBoost.ToString("0.00"));
            TuneDrop(tStock);

            var kit1 = TuneBenchCar(na);
            kit1.turboKit = true;
            kit1.ApplySpec(na, new CarTune.Stages { power = 1 });
            var kit4 = TuneBenchCar(na);
            kit4.turboKit = true;
            kit4.ApplySpec(na, new CarTune.Stages { power = 4 });
            Check(kit1.HasTurbo && kit4.turboOffBoost < kit1.turboOffBoost,
                  "a bigger turbo build is more of the engine off boost",
                  "stage 1 " + kit1.turboOffBoost.ToString("0.00") + ", stage 4 " + kit4.turboOffBoost.ToString("0.00"));
            Check(Mathf.Abs(kit4.BuildTopSpeedMps - na.BuildTopSpeedMps(4, false, true)) < 0.01f,
                  "the race car's build top speed is the turbo path's");
            Check(CarTune.SpoolRate(0.7f, 4) < CarTune.SpoolRate(0.7f, 1) &&
                  CarTune.BoostAvailable(0.35f, 4) < CarTune.BoostAvailable(0.35f, 1),
                  "a bigger turbo spools slower and comes on later");
            Check(CarTune.BoostAvailable(0.8f, 4) >= 1f,
                  "every turbo is on full boost by 80% of the rev range (where top speed is set)");
            TuneDrop(kit1); TuneDrop(kit4);

            // A turbo-kit car still takes a blower on the handoff? No: the kit
            // replaces it, on the race side too.
            var both = TuneBenchCar(na);
            both.turboKit = true;
            both.supercharged = true;
            both.ApplySpec(na, new CarTune.Stages { power = 2 });
            Check(!both.supercharged, "a turbo kit and a blower are never on one engine");
            TuneDrop(both);

            // ---- v17: builds made on the old single ladder -----------------------
            // That ladder was a turbo build in all but name, so an NA car with
            // stages keeps every horsepower on the turbo path; a blown NA build
            // stays NA and is paid the difference.
            var old = LifeRules.SeedNewGame("V16", 25, 0);
            old.saveVersion = 16;
            var built = new OwnedCar { id = "v16_na", specId = na.id, displayName = na.name, upPower = 3 };
            var blown = new OwnedCar { id = "v16_bl", specId = blowerNa.id, displayName = blowerNa.name,
                                       upPower = 4, supercharged = true };
            old.cars.Add(built); old.cars.Add(blown);
            int hpBefore = CarTune.PowerAtStage(na.hp, na.builtHp, 3);
            int money0 = old.money;
            LifeSimManager.Migrate(old);
            Check(old.saveVersion >= 17, "the save migrates to v17", old.saveVersion);
            Check(built.turbo && Upgrades.EffectiveHp(built, na) == hpBefore,
                  "an old NA build keeps its power on the turbo path",
                  Upgrades.EffectiveHp(built, na) + " hp, was " + hpBefore);
            Check(!blown.turbo && blown.supercharged, "a blown NA build stays NA");
            int owed = (blowerNa.HpAtStage(4, true) - blowerNa.HpAtStage(4, false)) * Upgrades.PerHp;
            Check(old.money == money0 + owed, "and is paid for the horsepower the NA ceiling takes back",
                  MenuKit.Money(old.money - money0) + " of " + MenuKit.Money(owed));
        }

        /// <summary>
        /// Advanced tuning: the parts that unlock the sliders, the ranges the
        /// garage quotes for one particular car, and what the race scene
        /// actually does with the numbers.
        ///
        /// Almost everything this system can get wrong is silent. A range whose
        /// default does not sit at t=0 hands the player a car that is already
        /// tuned before they touch anything; a setting applied twice compounds
        /// and only shows up as "the car feels different the second time I load
        /// this race"; a Default* constant that drifts from its field
        /// initialiser makes the garage quote a spring rate the stopwatch will
        /// not honour. None of it throws, and none of it is visible in a
        /// screenshot — so it is asserted here instead.
        ///
        /// The per-car invariants are swept over the WHOLE catalog. A range that
        /// inverts on one kei car out of 317 is exactly the kind of thing a
        /// spot-check on the FD would never find, and the failure message names
        /// the worst offender so a failure is a car to go and look at rather
        /// than a number to stare at.
        /// </summary>
        static void TestAdvancedTuning()
        {
            Line("advanced tuning:");
            if (!CarCatalog.Ready) { Check(false, "catalog loaded for the tuning sweep"); return; }

            // ---- the parameter table -----------------------------------
            // Adding a parameter is one enum entry and two switch arms. These
            // are the checks that say whether all three actually happened.
            int paged = 0;
            for (int pg = 0; pg < CarSetupTable.PageNames.Length; pg++)
                paged += CarSetupTable.Page((SetupPage)pg).Length;
            Check(paged == CarSetupTable.Count,
                  "every parameter lives on exactly one page — a row with no page is a row "
                  + "the player can never reach", paged + " of " + CarSetupTable.Count);
            Check(CarSetupTable.PageNames.Length == CarSetupTable.PageTitles.Length &&
                  CarSetupTable.PageNames.Length == System.Enum.GetValues(typeof(SetupPage)).Length,
                  "and every page has both a tab and a title");

            int unnamed = 0;
            for (int i = 0; i < CarSetupTable.Count; i++)
            {
                var p = (SetupParam)i;
                CarSetupTable.EndLabels(p, out string lo, out string hi);
                if (string.IsNullOrEmpty(CarSetupTable.Label(p)) || string.IsNullOrEmpty(lo) ||
                    string.IsNullOrEmpty(hi) || string.IsNullOrEmpty(CarSetupTable.Help(p))) unnamed++;
            }
            Check(unnamed == 0, "every row is captioned at both ends and explained",
                  unnamed + " blank");
            Check(CarSetupTable.GearIndex(SetupParam.Gear1) == 0 &&
                  CarSetupTable.GearIndex(SetupParam.Gear8) == CarSetup.MaxGears - 1 &&
                  CarSetupTable.GearIndex(SetupParam.FinalDrive) < 0,
                  "the gear rows map onto gear indices, and the final drive is not one of them");

            // A missing switch arm in Get or Set is a slider that moves on the
            // screen and changes nothing on the car.
            var probe = new CarSetup();
            int dropped = 0;
            for (int i = 0; i < CarSetupTable.Count; i++)
            {
                probe.Set((SetupParam)i, 0.4f);
                if (Mathf.Abs(probe.Get((SetupParam)i) - 0.4f) > 1e-5f) dropped++;
            }
            Check(dropped == 0, "every parameter stores what it is set to", dropped + " dropped");
            Check(!probe.IsFactory, "a setup with every row moved does not read as factory");
            Check(new CarSetup().IsFactory, "and a fresh one does");
            probe.Set(SetupParam.SpringFront, 5f);
            Check(probe.Get(SetupParam.SpringFront) == 1f,
                  "a setting cannot be pushed past the end of its own slider",
                  probe.Get(SetupParam.SpringFront));
            var twin = probe.Clone();
            twin.Set(SetupParam.Gear1, -1f);
            Check(probe.Get(SetupParam.Gear1) != twin.Get(SetupParam.Gear1),
                  "a cloned setup owns its own gear array — Sanitize hands out copies, and a "
                  + "shared array would let a race edit the save");

            // ---- the gate: what a car has bought ------------------------
            // An OPEN-DIFF car (2026-10-07): a factory LSD (CarSpec.HasFactoryLsd -
            // every 4WD on the sheet has one) is FITTED and opens its diff rows,
            // so "adjusts nothing" is a car that left the factory with none.
            CarSpec gateSpec = null;
            foreach (var c in CarCatalog.All)
                if (!c.IsBuiltToTune && !c.HasFactoryLsd && (gateSpec == null || (c.drv == "4WD" && gateSpec.drv != "4WD"))) gateSpec = c;
            if (gateSpec == null) gateSpec = CarCatalog.All[0];

            var stockCar = new OwnedCar { id = "tune_stock", specId = gateSpec.id,
                                          displayName = gateSpec.name };
            int mute = 0; string firstMute = null;
            for (int i = 0; i < CarSetupTable.Count; i++)
            {
                var p = (SetupParam)i;
                string why = CarSetupGate.BlockedReason(stockCar, gateSpec, p);
                if (!string.IsNullOrEmpty(why)) continue;
                mute++;
                if (firstMute == null) firstMute = CarSetupTable.Label(p);
            }
            Check(CarSetupGate.UnlockedCount(stockCar, gateSpec) == 0,
                  "a stock car can adjust nothing at all — the setup screen is the parts shop's "
                  + "best advertisement", CarSetupGate.UnlockedCount(stockCar, gateSpec));
            Check(mute == 0, "and every padlock names the part that opens it", firstMute);

            var builtCar = new OwnedCar { id = "tune_built", specId = gateSpec.id,
                                          displayName = gateSpec.name };
            Upgrades.SetStage(builtCar, Upgrades.Kind.Power, 4);
            Upgrades.SetStage(builtCar, Upgrades.Kind.Weight, 4);
            Upgrades.SetStage(builtCar, Upgrades.Kind.Brakes, 4);
            Upgrades.SetStage(builtCar, Upgrades.Kind.Suspension, 4);
            Upgrades.SetStage(builtCar, Upgrades.Kind.Tires, 4);
            builtCar.swayBars = builtCar.steeringRack = builtCar.lsd = true;
            builtCar.finalDriveSet = builtCar.gearSet = builtCar.aeroKit = true;
            Check(CarSetupGate.UnlockedCount(builtCar, gateSpec) ==
                  CarSetupGate.AdjustableCount(builtCar, gateSpec),
                  "a fully-built car can adjust every row the car physically has",
                  CarSetupGate.UnlockedCount(builtCar, gateSpec) + " of " +
                  CarSetupGate.AdjustableCount(builtCar, gateSpec));

            // ---- adjustable aero is a RACE part ------------------------
            // gateSpec is a road car, and builtCar has the aero kit "fitted"
            // above — which the shop will no longer sell it and the gate no
            // longer honours. Both halves are asserted, because a padlock
            // reading NEEDS ADJUSTABLE AERO beside a shop that refuses to sell
            // one is worse than either rule on its own.
            Check(!Upgrades.AeroKitAllowed(gateSpec),
                  "a road car cannot have adjustable aero — it was not a thing you could "
                  + "buy in 1999", gateSpec.name);
            Check(CarSetupGate.BlockedReason(builtCar, gateSpec, SetupParam.AeroLevel)
                  == "NOT A RACE CAR",
                  "and the tuning row says so as a fact rather than as a shopping list",
                  CarSetupGate.BlockedReason(builtCar, gateSpec, SetupParam.AeroLevel));
            // stockCar, not builtCar: builtCar has the kit flag set by hand
            // above, and OfferFor answers FITTED before it looks at anything
            // else — so the shop refusal would pass for the wrong reason.
            var aeroOffer = Upgrades.OfferFor(null, stockCar, gateSpec, Upgrades.Mod.AeroKit);
            Check(!aeroOffer.available && aeroOffer.blockedReason == "RACE CARS ONLY",
                  "and the parts shop will not sell one either", aeroOffer.blockedReason);
            CarSpec raceSpec = null;
            foreach (var sp in CarCatalog.All) if (sp.IsRaceCar) { raceSpec = sp; break; }
            Check(raceSpec != null && Upgrades.AeroKitAllowed(raceSpec),
                  "a real race car still can", raceSpec != null ? raceSpec.name : "none in catalog");

            // ---- a part changes the car even when it unlocks no slider ----
            // The whole point of the ride-height pass: LOWERING SPRINGS lower
            // the car, and the RIDE HEIGHT row stays padlocked until coilovers.
            {
                var sprung = new OwnedCar { id = "tune_springs", specId = gateSpec.id,
                                            displayName = gateSpec.name };
                Upgrades.SetStage(sprung, Upgrades.Kind.Suspension, 1);
                var stockBasis = CarSetupGate.BasisFor(stockCar, gateSpec);
                var lowBasis = CarSetupGate.BasisFor(sprung, gateSpec);
                Check(lowBasis.restLength < stockBasis.restLength - 1e-4f,
                      "lowering springs actually lower the car",
                      Mathf.RoundToInt((stockBasis.restLength - lowBasis.restLength) * 1000f)
                      + " mm");
                Check(lowBasis.cgHeight < stockBasis.cgHeight - 1e-4f,
                      "and the centre of gravity comes down with it — a ride height that moves "
                      + "nothing but the drawing is a part that does nothing");
                Check(!string.IsNullOrEmpty(
                          CarSetupGate.BlockedReason(sprung, gateSpec, SetupParam.RideHeight)),
                      "and the height is still not ADJUSTABLE — a 1999 lowering spring is a "
                      + "height you chose in the catalogue, not one you set with a spanner");
                var coil = new OwnedCar { id = "tune_coil", specId = gateSpec.id,
                                          displayName = gateSpec.name };
                Upgrades.SetStage(coil, Upgrades.Kind.Suspension, 3);
                Check(CarSetupGate.Unlocked(coil, gateSpec, SetupParam.RideHeight),
                      "coilovers are where it becomes yours");
                var coilRange = CarSetupRanges.Of(CarSetupGate.BasisFor(coil, gateSpec),
                                                  SetupParam.RideHeight);
                Check(coilRange.min >= 0.20f - 1e-4f && coilRange.def <= coilRange.max,
                      "and its slider is still a sane span around the height the coilovers "
                      + "put it at",
                      Mathf.RoundToInt(coilRange.min * 1000f) + ".." +
                      Mathf.RoundToInt(coilRange.max * 1000f) + " mm");
            }

            // ---- a gear the car does not have is not drawn at all ---------
            {
                int gears = Mathf.Clamp(gateSpec.gears, 3, CarSetup.MaxGears);
                int hidden = 0;
                for (int g = 0; g < CarSetup.MaxGears; g++)
                    if (CarSetupGate.Absent(builtCar, gateSpec, CarSetupTable.GearParam(g)))
                        hidden++;
                Check(hidden == CarSetup.MaxGears - gears,
                      "every gear the car does not have is hidden, and every one it does have "
                      + "is drawn", hidden + " hidden on a " + gears + "-speed");
                // Hiding is for GEARS and nothing else: a row the car can never
                // adjust is still worth printing when the reason is a fact
                // about the car the player is shopping against ("NO CENTRE
                // DIFF", "NOT A RACE CAR").
                int hiddenNonGear = 0;
                for (int i = 0; i < CarSetupTable.Count; i++)
                {
                    var p = (SetupParam)i;
                    if (CarSetupTable.GearIndex(p) < 0 &&
                        CarSetupGate.Absent(builtCar, gateSpec, p)) hiddenNonGear++;
                }
                Check(hiddenNonGear == 0,
                      "and nothing BUT a gear is ever hidden — CENTRE SPLIT and DOWNFORCE stay "
                      + "on screen saying why", hiddenNonGear + " hidden");
            }

            builtCar.welded = true;
            Check(CarSetupGate.BlockedReason(builtCar, gateSpec, SetupParam.DiffAccel)
                  == "DIFF IS WELDED",
                  "a welded diff has nothing left to adjust, and says so rather than showing "
                  + "three sliders that do nothing",
                  CarSetupGate.BlockedReason(builtCar, gateSpec, SetupParam.DiffAccel));
            builtCar.welded = false;

            // The gate is ENFORCED, not advisory: a hand-edited save must not be
            // able to race a tune it never bought.
            var hacked = CarSetupGate.SetupOf(stockCar);
            for (int i = 0; i < CarSetupTable.Count; i++) hacked.Set((SetupParam)i, 0.7f);
            var sanitized = CarSetupGate.Sanitize(stockCar, gateSpec);
            Check(sanitized != null && sanitized.IsFactory,
                  "a stock car sanitizes back to factory whatever the save says");
            Check(!CarSetupGate.SetupOf(stockCar).IsFactory,
                  "and sanitizing does not wipe the player's own numbers — it hands back a copy");
            Check(CarSetupGate.Sanitize(null, null) != null,
                  "even a null car yields a setup, so the race scene has one shape to handle");

            var keptSetup = CarSetupGate.SetupOf(builtCar);
            keptSetup.Set(SetupParam.SpringFront, 0.5f);
            Check(CarSetupGate.Sanitize(builtCar, gateSpec).Get(SetupParam.SpringFront) == 0.5f,
                  "a car that owns the coilovers keeps the spring rate it chose");

            // ---- the ranges, over the whole catalog ---------------------
            // Two builds per car: stock, and everything bolted on. The mass
            // moves between them, and every spring, damper and bar range is
            // derived from mass.
            var tunes = new[]
            {
                default(CarTune.Stages),
                new CarTune.Stages { power = 4, weight = 4, brakes = 4, suspension = 4, tires = 4 },
            };

            int inverted = 0, offDefault = 0, unphysical = 0, endsWrong = 0;
            string worstInverted = null, worstDefault = null, worstUnphysical = null;
            float worstDefaultErr = 0f;

            foreach (var spec in CarCatalog.All)
            {
                foreach (var tune in tunes)
                {
                    var basis = CarSetupBasis.FromSpec(spec, tune, false);
                    for (int i = 0; i < CarSetupTable.Count; i++)
                    {
                        var p = (SetupParam)i;
                        var r = CarSetupRanges.Of(basis, p);

                        if (!(r.min <= r.def + 1e-6f && r.def <= r.max + 1e-6f))
                        {
                            inverted++;
                            if (worstInverted == null)
                                worstInverted = spec.name + " " + CarSetupTable.Label(p) + " " +
                                    r.min.ToString("0.###") + " / " + r.def.ToString("0.###") +
                                    " / " + r.max.ToString("0.###");
                        }

                        // t = 0 IS the factory value. If it is not, the player
                        // opens the screen onto a car that is already tuned.
                        float err = Mathf.Abs(r.Value(0f) - r.def);
                        if (err > worstDefaultErr)
                        {
                            worstDefaultErr = err;
                            worstDefault = spec.name + " " + CarSetupTable.Label(p);
                        }
                        if (r.Value(0f) != r.def) offDefault++;
                        // The ends are lerped rather than assigned, so they get a
                        // tolerance; the DEFAULT above does not, because t=0
                        // returns the stored number untouched and anything else
                        // is a real bug.
                        float span = Mathf.Max(1e-6f, r.max - r.min);
                        if (Mathf.Abs(r.Value(-1f) - r.min) > span * 1e-4f ||
                            Mathf.Abs(r.Value(1f) - r.max) > span * 1e-4f) endsWrong++;

                        string bad = TuneUnphysical(basis, p, r);
                        if (bad != null)
                        {
                            unphysical++;
                            if (worstUnphysical == null)
                                worstUnphysical = spec.name + ": " + bad;
                        }
                    }

                    // Every gear the car has is offered, and no gear it does not.
                    int gears = Mathf.Clamp(spec.gears, 3, CarSetup.MaxGears);
                    for (int g = 0; g < CarSetup.MaxGears; g++)
                    {
                        var rg = CarSetupRanges.Of(basis, CarSetupTable.GearParam(g));
                        bool shouldExist = g < gears;
                        if (rg.absent == shouldExist && worstUnphysical == null)
                            worstUnphysical = spec.name + " " + spec.gears + "-speed: " +
                                CarSetupTable.Label(CarSetupTable.GearParam(g)) +
                                (shouldExist ? " missing" : " invented");
                        if (rg.absent == shouldExist) unphysical++;
                    }
                }
            }

            Check(inverted == 0, "no slider on any car in the catalog reads min > def or def > max",
                  inverted + " inverted, worst " + worstInverted);
            Check(offDefault == 0,
                  "the middle of every slider IS that car's own factory value — a screen that "
                  + "opens onto a car already tuned is one nobody can tune from",
                  offDefault + " off, worst " + worstDefault);
            Check(endsWrong == 0, "and the two ends of every slider are the two ends of its range",
                  endsWrong + " wrong");
            Check(unphysical == 0,
                  "no car is offered a setting it cannot physically hold",
                  unphysical + " offered, worst " + worstUnphysical);

            // ---- the physics: one bare car on a bench -------------------
            // Edit mode runs no lifecycle callbacks, so Awake goes in by
            // reflection the same way the controls test and the preview tools
            // do it. Everything below is the real ApplySpec / ApplySetup path.
            var benchSpec = FindSpec("RX-7 Type RS") ?? CarCatalog.All[0];
            var benchTune = new CarTune.Stages { power = 2, weight = 1, brakes = 3,
                                                 suspension = 2, tires = 2 };

            var car = TuneBenchCar(benchSpec);
            Check(car != null && car.Body != null,
                  "a CarController stands up headlessly, Rigidbody and all");
            car.ApplySpec(benchSpec, benchTune);

            float baseSpringF = car.springRateFront, baseSpringR = car.springRateRear;
            float baseBrakeShare = car.brakeFrontShare, baseBrakeG = car.brakeDemandG;
            float baseSteerLock = car.maxSteerLowSpeedDeg, baseSteerRate = car.steerRateDeg;
            float baseMuF = car.tireMuFront, baseMuR = car.tireMuRear;
            float baseStiff = car.corneringStiffness, baseRest = car.restLength;
            float baseCg = car.cgHeight, baseDf = car.downforceWeightFractionAtVmax;
            float baseSplit = car.frontDriveShare;
            var baseRatios = (float[])car.gearRatios.Clone();
            float baseAccelLock = car.diffAccelLock, baseDecelLock = car.diffDecelLock;
            float basePreload = car.diffPreloadN;

            Check(car.activeSetup == null,
                  "a car nobody has tuned races with no setup at all");
            // The FACTORY differential: open (DiffShare reduces to the even
            // split, bit-for-bit the line it replaced) unless the sheet fitted an
            // LSD at the factory, which is then exactly the sheet's.
            Check(baseAccelLock == CarController.FactoryDiffAccelOf(benchSpec) &&
                  baseDecelLock == CarController.FactoryDiffDecelOf(benchSpec) &&
                  basePreload == CarController.FactoryDiffPreloadOf(benchSpec, car.wheelRadius) &&
                  (benchSpec.HasFactoryLsd || baseAccelLock + baseDecelLock + basePreload == 0f),
                  "and the FACTORY differential — open, or the sheet's own LSD",
                  baseAccelLock + " / " + baseDecelLock + " / " + basePreload);

            // A factory setup is not the same object as no setup, but it must be
            // the same car. This is the guarantee that the player who never opens
            // the screen is driving what they always drove.
            car.SetSetup(new CarSetup());
            bool chassisSame =
                car.springRateFront == baseSpringF && car.springRateRear == baseSpringR &&
                car.brakeFrontShare == baseBrakeShare && car.brakeDemandG == baseBrakeG &&
                car.maxSteerLowSpeedDeg == baseSteerLock && car.steerRateDeg == baseSteerRate &&
                car.tireMuFront == baseMuF && car.tireMuRear == baseMuR &&
                car.corneringStiffness == baseStiff && car.restLength == baseRest &&
                car.cgHeight == baseCg && car.downforceWeightFractionAtVmax == baseDf &&
                car.frontDriveShare == baseSplit && TuneSameRatios(car.gearRatios, baseRatios);
            Check(chassisSame,
                  "a factory setup leaves the chassis bit-for-bit as the derivations left it");
            Check(car.diffAccelLock == baseAccelLock && car.diffDecelLock == baseDecelLock &&
                  car.diffPreloadN == basePreload,
                  "and leaves the differential open — every player car is handed a sanitized "
                  + "setup, so a range default above zero fits the whole catalog an LSD "
                  + "nobody bought",
                  car.diffAccelLock + " / " + car.diffDecelLock + " / " +
                  car.diffPreloadN.ToString("0"));

            // Alignment and camber are ADDED fields, zero before this feature.
            Check(car.camberFrontDeg == 0f && car.camberRearDeg == 0f &&
                  car.toeFrontDeg == 0f && car.toeRearDeg == 0f,
                  "and the wheels pointing straight ahead with no camber on them");

            // THE test. ApplySpec ends with CaptureSetupBaseline(); ApplySetup(),
            // and the baseline is restored before it is re-captured — so the
            // fourth race of the evening must load the same car as the first.
            // Without the restore each pass would tune the previous pass's
            // result and the car would drift a little stiffer, a little more
            // front-braked and a little shorter-geared every time.
            var tuned = TuneNonTrivialSetup();
            car.SetSetup(tuned);
            float s1 = 0f, b1 = 0f, k1 = 0f, g1 = 0f;
            bool identical = true;
            for (int pass = 0; pass < 3; pass++)
            {
                car.ApplySpec(benchSpec, benchTune);
                if (pass == 0)
                {
                    s1 = car.springRateFront; b1 = car.brakeFrontShare;
                    k1 = car.maxSteerLowSpeedDeg; g1 = car.gearRatios[0];
                }
                else if (car.springRateFront != s1 || car.brakeFrontShare != b1 ||
                         car.maxSteerLowSpeedDeg != k1 || car.gearRatios[0] != g1)
                    identical = false;
            }
            Check(identical,
                  "applying the same setup three times is applying it once — a race loaded "
                  + "twice is the same car twice",
                  car.springRateFront.ToString("0.0") + " vs " + s1.ToString("0.0"));

            // And ten SetSetup calls, which is the path the garage takes when a
            // player nudges one slider ten times.
            for (int i = 0; i < 10; i++) car.SetSetup(tuned);
            Check(car.springRateFront == s1 && car.brakeFrontShare == b1 &&
                  car.maxSteerLowSpeedDeg == k1 && car.gearRatios[0] == g1,
                  "and re-handing the car the same setup ten times cannot compound either",
                  car.springRateFront.ToString("0.0"));

            // The setup is not inert: it must actually move the numbers.
            Check(car.springRateFront != baseSpringF && car.brakeFrontShare != baseBrakeShare &&
                  car.maxSteerLowSpeedDeg != baseSteerLock,
                  "a real setup moves springs, brake balance and steering lock off factory");

            // Handing the setup back is the undo the garage's RESET button is.
            car.SetSetup(null);
            Check(car.springRateFront == baseSpringF && car.brakeFrontShare == baseBrakeShare &&
                  car.maxSteerLowSpeedDeg == baseSteerLock && car.diffAccelLock == baseAccelLock &&
                  TuneSameRatios(car.gearRatios, baseRatios),
                  "and taking the setup away puts the car back exactly where it started");
            TuneDrop(car);

            // ---- the final drive is applied by scaling the gears ---------
            // BuildGearRatios solves for the PRODUCT ratio*finalDrive, so the
            // field cancels out of its own definition and writing it does
            // precisely nothing. Proven here rather than argued, because a
            // future edit that "fixes" ApplySetup to write finalDrive would look
            // more correct and would silently do nothing at all.
            var fdRatiosA = benchSpec.BuildGearRatios(0.31f, 4.10f);
            var fdRatiosB = benchSpec.BuildGearRatios(0.31f, 8.20f);
            Check(Mathf.Abs(fdRatiosA[0] * 4.10f - fdRatiosB[0] * 8.20f) < 1e-3f,
                  "doubling the final drive halves every ratio — the field cancels out, so "
                  + "writing it would be a setting that does nothing",
                  (fdRatiosA[0] * 4.10f).ToString("0.000") + " vs " +
                  (fdRatiosB[0] * 8.20f).ToString("0.000"));

            var fdCar = TuneBenchCar(benchSpec);
            fdCar.ApplySpec(benchSpec, benchTune);
            float fdField = fdCar.finalDrive;
            var fdStock = (float[])fdCar.gearRatios.Clone();

            var shortFd = new CarSetup();
            shortFd.Set(SetupParam.FinalDrive, 1f);
            fdCar.SetSetup(shortFd);
            float shortest = fdCar.gearRatios[0] / fdStock[0];
            bool uniform = true;
            for (int g = 0; g < fdStock.Length; g++)
                if (Mathf.Abs(fdCar.gearRatios[g] / fdStock[g] - shortest) > 1e-3f) uniform = false;
            Check(fdCar.finalDrive == fdField,
                  "a final-drive setting never writes the finalDrive field", fdCar.finalDrive);
            Check(Mathf.Abs(shortest - 1.30f) < 0.01f,
                  "it scales the whole gearbox instead, and the shortest setting is a real 30% "
                  + "— the setting is not inert", shortest.ToString("0.000"));
            Check(uniform,
                  "and it moves every gear by the same amount — a final drive is not a gear set");

            shortFd.Set(SetupParam.FinalDrive, -1f);
            fdCar.SetSetup(shortFd);
            Check(Mathf.Abs(fdCar.gearRatios[0] / fdStock[0] - 0.80f) < 0.01f,
                  "and the longest setting is a real 20% the other way",
                  (fdCar.gearRatios[0] / fdStock[0]).ToString("0.000"));
            TuneDrop(fdCar);

            // ---- the differential ---------------------------------------
            Check(CarController.DiffShare(0.72f, 0.5f, 0f) == 0.5f,
                  "an open differential splits exactly evenly — not nearly evenly",
                  CarController.DiffShare(0.72f, 0.5f, 0f));
            Check(CarController.DiffShare(0.72f, 0.5f, 1f) == 0.72f,
                  "a solid one feeds the loaded wheel entirely");
            Check(CarController.DiffShare(0.72f, 0.5f, -3f) == 0.5f &&
                  CarController.DiffShare(0.72f, 0.5f, 9f) == 0.72f,
                  "and the lock clamps at both ends rather than extrapolating");

            var weldCar = TuneBenchCar(benchSpec);
            weldCar.weldedDiff = true;
            weldCar.SetSetup(TuneNonTrivialSetup());
            weldCar.ApplySpec(benchSpec, benchTune);
            Check(weldCar.diffAccelLock == 1f && weldCar.diffDecelLock == 1f &&
                  weldCar.diffPreloadN == 0f,
                  "a weld is not a setting: it is locked both ways whatever the sliders say",
                  weldCar.diffAccelLock + " / " + weldCar.diffDecelLock);
            TuneDrop(weldCar);

            // The weld must survive being fitted in EITHER order. It once did
            // not: the race scene set weldedDiff after ApplySpec, ApplySpec is
            // what applies the setup, and the setup is what reads weldedDiff —
            // so the one mod in the shop with no slider was also the one that
            // did nothing at all, keeping the weld's wheelspin penalty and none
            // of its lock. The call site was fixed AND weldedDiff became a
            // self-applying property; this is the assertion that says the
            // ordering can no longer matter.
            var lateWeld = TuneBenchCar(benchSpec);
            lateWeld.SetSetup(TuneNonTrivialSetup());
            lateWeld.ApplySpec(benchSpec, benchTune);
            lateWeld.weldedDiff = true;
            Check(lateWeld.diffAccelLock == 1f,
                  "and a weld fitted AFTER the spec still locks the diff — no call site can put "
                  + "this back by getting the order wrong", lateWeld.diffAccelLock);
            TuneDrop(lateWeld);

            // ---- the fence: the garage and the stopwatch agree ----------
            // FromSpec reproduces what ApplySpec computes, with no CarController
            // anywhere. It is a deliberate duplication, and this is what stops
            // it rotting: quote a range in the menu that the race will not
            // honour and the player tunes one car and drives another.
            int basisBad = 0; string basisWorst = null; float basisWorstRel = 0f;
            void Agree(string who, string field, float onTrack, float inMenu)
            {
                float scale = Mathf.Max(Mathf.Abs(onTrack), Mathf.Abs(inMenu), 1e-3f);
                float rel = Mathf.Abs(onTrack - inMenu) / scale;
                if (rel <= 1e-3f) return;
                basisBad++;
                if (rel <= basisWorstRel) return;
                basisWorstRel = rel;
                basisWorst = who + " " + field + " " + onTrack.ToString("0.####") +
                             " vs " + inMenu.ToString("0.####");
            }

            int gearboxBad = 0; string gearboxWorst = null;
            int gateBad = 0; string gateWorst = null;
            var sweepTune = new CarTune.Stages { power = 2, weight = 1, brakes = 3,
                                                 suspension = 2, tires = 2 };
            var trims = TuneExtremeSetups();

            // THE TOP-SPEED RULE, on every car, on the physics itself. Its own
            // gearbox reaches the build's figure; no gearing the sliders allow
            // beats it by more than the power curve's shape round its peak.
            int reachBad = 0; string reachWorst = null; float reachWorstRel = 0f;
            float overWorst = 0f; string overName = null;
            var gearingTrims = new[] { -1f, -0.6f, -0.3f, 0.3f, 1f };
            void Reach(CarController car, string who)
            {
                float build = car.BuildTopSpeedMps;
                float rel = Mathf.Abs(car.ReachableTopSpeedMps / build - 1f);
                if (rel > 0.015f)
                {
                    reachBad++;
                    if (rel > reachWorstRel)
                    {
                        reachWorstRel = rel;
                        reachWorst = who + " reaches " + (car.ReachableTopSpeedMps * 3.6f).ToString("0") +
                                     " of " + (build * 3.6f).ToString("0") + " km/h";
                    }
                }
                foreach (float t in gearingTrims)
                {
                    var s = new CarSetup();
                    s.Set(SetupParam.FinalDrive, t);
                    for (int g = 0; g < CarSetup.MaxGears; g++) s.Set(CarSetupTable.GearParam(g), t);
                    car.SetSetup(s);
                    float over = car.ReachableTopSpeedMps / build;
                    if (over > overWorst) { overWorst = over; overName = who + " at " + t.ToString("0.0"); }
                }
                car.SetSetup(null);
            }

            foreach (var spec in CarCatalog.All)
            {
                var c = TuneBenchCar(spec);
                c.ApplySpec(spec, sweepTune);
                Reach(c, spec.name);

                var fromCar = CarSetupBasis.FromController(c);
                var fromSpec = CarSetupBasis.FromSpec(spec, sweepTune, false);

                // A BLOWER moves the power peak, and top gear is anchored
                // there: the garage has to be told about it to draw the same
                // gearbox the race builds.
                if (!spec.IsForcedInduction && !spec.IsBuiltToTune)
                {
                    var blown = TuneBenchCar(spec);
                    blown.supercharged = true;
                    blown.ApplySpec(spec, sweepTune);
                    Reach(blown, spec.name + " +blower");
                    var bCar = CarSetupBasis.FromController(blown);
                    var bSpec = CarSetupBasis.FromSpec(spec, sweepTune, false, supercharged: true);
                    Agree(spec.name + " +blower", "top speed", bCar.topSpeedMps, bSpec.topSpeedMps);
                    if (bCar.GearCount == bSpec.GearCount)
                        for (int g = 0; g < bCar.GearCount; g++)
                            Agree(spec.name + " +blower", "gear " + (g + 1),
                                  bCar.gearRatios[g], bSpec.gearRatios[g]);
                    TuneDrop(blown);

                    // A TURBO KIT: a different ceiling, the same gearbox rule.
                    // The garage must quote the race's top speed and gears.
                    var kit = TuneBenchCar(spec);
                    kit.turboKit = true;
                    kit.ApplySpec(spec, sweepTune);
                    Reach(kit, spec.name + " +turbo kit");
                    var kCar = CarSetupBasis.FromController(kit);
                    var kSpec = CarSetupBasis.FromSpec(spec, sweepTune, false, turboKit: true);
                    Agree(spec.name + " +turbo kit", "top speed", kCar.topSpeedMps, kSpec.topSpeedMps);
                    Agree(spec.name + " +turbo kit", "first gear force", kCar.firstGearForceN, kSpec.firstGearForceN);
                    if (kCar.GearCount == kSpec.GearCount)
                        for (int g = 0; g < kCar.GearCount; g++)
                            Agree(spec.name + " +turbo kit", "gear " + (g + 1),
                                  kCar.gearRatios[g], kSpec.gearRatios[g]);
                    TuneDrop(kit);
                }
                Agree(spec.name, "mass", fromCar.massKg, fromSpec.massKg);
                Agree(spec.name, "wheel radius", fromCar.wheelRadius, fromSpec.wheelRadius);
                Agree(spec.name, "static load", fromCar.staticWheelLoad, fromSpec.staticWheelLoad);
                Agree(spec.name, "brake demand", fromCar.brakeDemandG, fromSpec.brakeDemandG);
                Agree(spec.name, "brake share", fromCar.brakeFrontShare, fromSpec.brakeFrontShare);
                Agree(spec.name, "mu front", fromCar.tireMuFront, fromSpec.tireMuFront);
                Agree(spec.name, "mu rear", fromCar.tireMuRear, fromSpec.tireMuRear);
                Agree(spec.name, "cornering stiffness",
                      fromCar.corneringStiffness, fromSpec.corneringStiffness);
                Agree(spec.name, "steer lock",
                      fromCar.maxSteerLowSpeedDeg, fromSpec.maxSteerLowSpeedDeg);
                Agree(spec.name, "steer lock (high)",
                      fromCar.maxSteerHighSpeedDeg, fromSpec.maxSteerHighSpeedDeg);
                Agree(spec.name, "steer lock (drift)",
                      fromCar.maxSteerDriftDeg, fromSpec.maxSteerDriftDeg);
                Agree(spec.name, "steer rate", fromCar.steerRateDeg, fromSpec.steerRateDeg);
                Agree(spec.name, "steer rate (drift)",
                      fromCar.steerRateDriftDeg, fromSpec.steerRateDriftDeg);
                Agree(spec.name, "spring front", fromCar.springRateFront, fromSpec.springRateFront);
                Agree(spec.name, "spring rear", fromCar.springRateRear, fromSpec.springRateRear);
                Agree(spec.name, "damper front", fromCar.damperFront, fromSpec.damperFront);
                Agree(spec.name, "damper rear", fromCar.damperRear, fromSpec.damperRear);
                Agree(spec.name, "bar front", fromCar.antiRollFront, fromSpec.antiRollFront);
                Agree(spec.name, "bar rear", fromCar.antiRollRear, fromSpec.antiRollRear);
                Agree(spec.name, "mu front (sheet)", fromCar.tireMuFront, fromSpec.tireMuFront);
                Agree(spec.name, "factory diff accel", fromCar.factoryDiffAccel, fromSpec.factoryDiffAccel);
                Agree(spec.name, "factory diff decel", fromCar.factoryDiffDecel, fromSpec.factoryDiffDecel);
                Agree(spec.name, "factory diff preload", fromCar.factoryDiffPreloadN, fromSpec.factoryDiffPreloadN);
                Agree(spec.name, "rest length", fromCar.restLength, fromSpec.restLength);
                Agree(spec.name, "cg height", fromCar.cgHeight, fromSpec.cgHeight);
                Agree(spec.name, "drive split", fromCar.frontDriveShare, fromSpec.frontDriveShare);
                Agree(spec.name, "downforce",
                      fromCar.downforceWeightFractionAtVmax,
                      fromSpec.downforceWeightFractionAtVmax);
                Agree(spec.name, "aero balance",
                      fromCar.downforceBalanceFront, fromSpec.downforceBalanceFront);
                Agree(spec.name, "final drive", fromCar.finalDrive, fromSpec.finalDrive);
                Agree(spec.name, "top speed", fromCar.topSpeedMps, fromSpec.topSpeedMps);
                Agree(spec.name, "redline", fromCar.redlineRPM, fromSpec.redlineRPM);
                Agree(spec.name, "efficiency",
                      fromCar.drivetrainEfficiency, fromSpec.drivetrainEfficiency);
                Agree(spec.name, "first-gear force",
                      fromCar.firstGearForceN, fromSpec.firstGearForceN);
                if (fromCar.GearCount != fromSpec.GearCount)
                    Agree(spec.name, "gear count", fromCar.GearCount, fromSpec.GearCount);
                else
                    for (int g = 0; g < fromCar.GearCount; g++)
                        Agree(spec.name, "gear " + (g + 1),
                              fromCar.gearRatios[g], fromSpec.gearRatios[g]);
                if (fromCar.fourWheelDrive != fromSpec.fourWheelDrive)
                    Agree(spec.name, "4wd", fromCar.fourWheelDrive ? 1f : 0f,
                          fromSpec.fourWheelDrive ? 1f : 0f);

                // The gearbox has to stay a gearbox under any trim the sliders
                // can reach. A second gear taller than first is a car that
                // cannot pull away, and the shift logic assumes the order.
                foreach (var trim in trims)
                {
                    c.SetSetup(trim);
                    var r = c.gearRatios;
                    if (r == null || r.Length != fromSpec.GearCount)
                    {
                        gearboxBad++;
                        if (gearboxWorst == null) gearboxWorst = spec.name + " lost a gear";
                        continue;
                    }
                    for (int g = 0; g < r.Length; g++)
                    {
                        if (r[g] > 0f && (g == 0 || r[g] < r[g - 1])) continue;
                        gearboxBad++;
                        if (gearboxWorst == null)
                            gearboxWorst = spec.name + " gear " + (g + 1) + " = " +
                                r[g].ToString("0.000") +
                                (g == 0 ? "" : " against " + r[g - 1].ToString("0.000"));
                        break;
                    }
                }
                TuneDrop(c);

                // Per-car gate facts: no car is offered a gear it does not have,
                // and every gear it does have is offered once the set is bought.
                var gearCar = new OwnedCar { id = "g_" + spec.id, specId = spec.id,
                                             displayName = spec.name, gearSet = true };
                int gears = Mathf.Clamp(spec.gears, 3, CarSetup.MaxGears);
                for (int g = 0; g < CarSetup.MaxGears; g++)
                {
                    bool open = CarSetupGate.Unlocked(gearCar, spec, CarSetupTable.GearParam(g));
                    if (open == (g < gears)) continue;
                    gateBad++;
                    if (gateWorst == null)
                        gateWorst = spec.name + " (" + spec.gears + "-speed) " +
                                    CarSetupTable.Label(CarSetupTable.GearParam(g)) +
                                    (open ? " offered" : " locked");
                }
            }

            Check(basisBad == 0,
                  "the garage and the race scene derive the same car — FromSpec still mirrors "
                  + "ApplySpec on all " + CarCatalog.All.Count + " cars",
                  basisBad + " fields apart, worst " + basisWorst);
            SpecHandlingChecks();
            Check(gearboxBad == 0,
                  "every gearbox in the catalog stays strictly descending under any legal trim",
                  gearboxBad + " inverted, worst " + gearboxWorst);
            Check(gateBad == 0, "and no car is offered a gear it does not have",
                  gateBad + " wrong, worst " + gateWorst);
            Check(reachBad == 0,
                  "every car, stock gearing, reaches its build's top speed to within 1.5% — the "
                  + "percentage is what the physics does, not just what the shop says",
                  reachBad + " off, worst " + reachWorst);
            Check(overWorst < 1.03f,
                  "and no gearing the sliders allow beats it by more than 3% — top gear sits on the "
                  + "power peak, so the stock box is already the fastest one",
                  "worst +" + ((overWorst - 1f) * 100f).ToString("0.0") + "%, " + overName);

            // ---- the constants fence ------------------------------------
            // The garage quotes ranges off these consts for a car that has no
            // CarController in the scene. If one drifts from the field
            // initialiser it is quoting a car nobody will ever drive.
            var refCarGO = new GameObject("SetupConstProbe")
                { hideFlags = HideFlags.HideAndDontSave };
            var refCar = refCarGO.AddComponent<CarController>();
            var constPairs = new[]
            {
                new[] { "brakeDemandG", "DefaultBrakeDemandG" },
                new[] { "brakeFrontShare", "DefaultBrakeFrontShare" },
                new[] { "tireMuFront", "DefaultTireMuFront" },
                new[] { "tireMuRear", "DefaultTireMuRear" },
                new[] { "corneringStiffness", "DefaultCorneringStiffness" },
                new[] { "restLength", "DefaultRestLength" },
                new[] { "cgHeight", "DefaultCgHeight" },
                new[] { "maxSteerLowSpeedDeg", "DefaultMaxSteerLowSpeedDeg" },
                new[] { "maxSteerHighSpeedDeg", "DefaultMaxSteerHighSpeedDeg" },
                new[] { "steerSpeedFalloff", "DefaultSteerSpeedFalloff" },
                new[] { "maxSteerDriftDeg", "DefaultMaxSteerDriftDeg" },
                new[] { "steerRateDeg", "DefaultSteerRateDeg" },
                new[] { "steerRateDriftDeg", "DefaultSteerRateDriftDeg" },
                new[] { "downforceWeightFractionAtVmax", "DefaultDownforceWeightFraction" },
                new[] { "drivetrainEfficiency", "DefaultDrivetrainEfficiency" },
                new[] { "finalDrive", "DefaultFinalDrive" },
                new[] { "massKg", "ChassisRefMass" },
                new[] { "springRateFront", "SpringFrontRef" },
                new[] { "springRateRear", "SpringRearRef" },
                new[] { "damperFront", "DamperFrontRef" },
                new[] { "damperRear", "DamperRearRef" },
                new[] { "antiRollFront", "AntiRollFrontRef" },
                new[] { "antiRollRear", "AntiRollRearRef" },
            };
            int drifted = 0; string driftWorst = null;
            foreach (var pair in constPairs)
            {
                var field = typeof(CarController).GetField(pair[0],
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                var konst = typeof(CarController).GetField(pair[1],
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (field == null || konst == null)
                {
                    drifted++;
                    if (driftWorst == null)
                        driftWorst = pair[0] + " / " + pair[1] + " no longer exist as a pair";
                    continue;
                }
                float fv = (float)field.GetValue(refCar), kv = (float)konst.GetValue(null);
                if (fv == kv) continue;
                drifted++;
                if (driftWorst == null)
                    driftWorst = pair[1] + " = " + kv + " but " + pair[0] + " = " + fv;
            }
            UnityEngine.Object.DestroyImmediate(refCarGO);
            Check(drifted == 0,
                  "every constant the garage quotes from IS the number the car starts life with",
                  drifted + " drifted, first " + driftWorst);
            Check(PlayerCarInput.DefaultSteerReleaseRate > 0f &&
                  CarSetupRanges.PressureDownPsi > 0f && CarSetupRanges.PressureUpPsi > 0f,
                  "and the self-centring and pressure spans are real spans");

            // ---- the save ------------------------------------------------
            // Zero is the C# default AND the factory value, so a save written
            // before this feature existed has to load as a factory tune with no
            // migration step at all. That is the whole reason the setup is
            // stored as normalized offsets; this is the assertion that says so.
            var saveState = LifeRules.SeedNewGame("TUNER", 25, LifeRules.DefaultJobIndex);
            int stampedVersion = saveState.saveVersion;
            var savedCar = new OwnedCar { id = "save1", specId = benchSpec.id,
                                          displayName = benchSpec.name, gearSet = true };
            var savedSetup = CarSetupGate.SetupOf(savedCar);
            savedSetup.Set(SetupParam.SpringFront, 0.4f);
            savedSetup.Set(SetupParam.BrakeBalance, -0.6f);
            savedSetup.Set(SetupParam.Gear2, -0.3f);
            saveState.cars.Add(savedCar);

            string json = JsonUtility.ToJson(saveState);
            Check(json.Contains("\"setup\""), "a setup is written into the save at all");
            var reloaded = JsonUtility.FromJson<LifeState>(json);
            var reloadedSetup = CarSetupGate.SetupOf(reloaded.cars[0]);
            Check(Mathf.Abs(reloadedSetup.Get(SetupParam.SpringFront) - 0.4f) < 1e-4f &&
                  Mathf.Abs(reloadedSetup.Get(SetupParam.BrakeBalance) + 0.6f) < 1e-4f,
                  "and comes back off disk with the same numbers on it",
                  reloadedSetup.Get(SetupParam.SpringFront));
            Check(Mathf.Abs(reloadedSetup.Get(SetupParam.Gear2) + 0.3f) < 1e-4f,
                  "including the per-gear trims, which travel as an array",
                  reloadedSetup.Get(SetupParam.Gear2));

            // An old save: the same JSON with the setup block cut out. No braces
            // nest inside it (the gear trims are an array), so the cut is exact.
            string oldJson = System.Text.RegularExpressions.Regex.Replace(
                json, "\"setup\":\\{[^{}]*\\}", "");
            oldJson = oldJson.Replace(",}", "}").Replace("{,", "{").Replace(",,", ",");
            Check(oldJson.IndexOf("\"setup\"") < 0, "the old-save fixture really has no setup block");

            LifeState old = null; string loadErr = null;
            try { old = JsonUtility.FromJson<LifeState>(oldJson); }
            catch (System.Exception e) { loadErr = e.GetType().Name + ": " + e.Message; }
            Check(loadErr == null, "a save written before advanced tuning existed still loads",
                  loadErr);
            Check(old != null && old.cars.Count == 1, "with its garage intact",
                  old == null ? "null" : old.cars.Count.ToString());
            if (old != null && old.cars.Count == 1)
            {
                Check(old.cars[0].setup == null || old.cars[0].setup.IsFactory,
                      "and the car reads as factory — no sentinel, no migration step");
                Check(CarSetupGate.SetupOf(old.cars[0]).IsFactory,
                      "the setup the garage builds on demand for it is a factory one");
                Check(old.saveVersion == stampedVersion,
                      "and the save format did not have to be bumped to say so",
                      old.saveVersion);
            }

            // The handoff must not leak one car's tune into the next race.
            RaceHandoff.Setup = TuneNonTrivialSetup();
            RaceHandoff.ClearAll();
            Check(RaceHandoff.Setup == null,
                  "clearing the handoff drops the setup with it — a tune left behind would be "
                  + "applied to whatever car raced next");
        }

        /// <summary>A bare CarController on a bench: a GameObject, a Rigidbody,
        /// and Awake invoked by reflection the way edit mode never does. The
        /// wheel radius comes off the same shell resolver CarBody uses, because
        /// ApplySpec builds the gearbox from it.</summary>
        /// <summary>
        /// TO SPEC handling (owner, 2026-10-07: "I want everything to spec").
        /// Every catalog car, stock: the centre of mass on the sheet's weight
        /// split, the sheet's spring rates, its per-axle grip off the FD's,
        /// its rev limiter, a factory LSD exactly where the sheet shows one,
        /// and every engine's peak power at hp x 735.5 W (the sheet is PS).
        /// </summary>
        static void SpecHandlingChecks()
        {
            int n = 0, comBad = 0, springBad = 0, muBad = 0, revBad = 0, lsdBad = 0, lsdCars = 0, psBad = 0;
            string comW = null, springW = null, muW = null, revW = null, lsdW = null, psW = null;
            foreach (var spec in CarCatalog.All)
            {
                n++;
                var c = TuneBenchCar(spec);
                c.ApplySpec(spec);
                float split = (c.Body.centerOfMass.z + c.wheelbase * 0.5f) / c.wheelbase;
                if (spec.wdFront <= 0 || Mathf.Abs(split - spec.wdFront / 100f) > 0.01f)
                { comBad++; comW = comW ?? spec.name + " " + split.ToString("0.000") + " vs " + spec.wdFront + "%"; }
                float kF = spec.springF * CarController.KgfPerMm, kR = spec.springR * CarController.KgfPerMm;
                if (spec.springF <= 0f || spec.springR <= 0f ||
                    Mathf.Abs(c.springRateFront - kF) > 0.01f * kF || Mathf.Abs(c.springRateRear - kR) > 0.01f * kR)
                { springBad++; springW = springW ?? spec.name + " " + c.springRateFront.ToString("0") + "/" + c.springRateRear.ToString("0") + " N/m vs " + spec.springF + "/" + spec.springR + " kgf/mm"; }
                float muF = CarController.DefaultTireMuFront * spec.gripF / 96f;
                float muR = CarController.DefaultTireMuRear * spec.gripR / 96f;
                if (spec.gripF <= 0 || Mathf.Abs(c.tireMuFront - muF) > 1e-4f || Mathf.Abs(c.tireMuRear - muR) > 1e-4f)
                { muBad++; muW = muW ?? spec.name + " " + c.tireMuFront.ToString("0.000") + "/" + c.tireMuRear.ToString("0.000"); }
                if (spec.revLimit < spec.redline || Mathf.Abs(c.revLimitRPM - spec.revLimit) > 0.5f)
                { revBad++; revW = revW ?? spec.name + " " + c.revLimitRPM + " vs " + spec.revLimit; }
                bool locked = c.diffAccelLock > 0f || c.diffDecelLock > 0f || c.diffPreloadN > 0f;
                if (locked != spec.HasFactoryLsd) { lsdBad++; lsdW = lsdW ?? spec.name; }
                if (spec.HasFactoryLsd) lsdCars++;
                spec.Decode();
                float peak = 0f;
                for (int i = 0; i < spec.curveNm.Length; i++)
                    peak = Mathf.Max(peak, spec.curveNm[i] * spec.curveRPM[i] * Mathf.PI / 30f);
                if (Mathf.Abs(peak / (spec.hp * CarSpec.PsWatts) - 1f) > 1e-3f)
                { psBad++; psW = psW ?? spec.name + " " + (peak / 1000f).ToString("0.0") + " kW for " + spec.hp + " PS"; }
                TuneDrop(c);
            }
            Check(n > 300 && comBad == 0, "every catalog car's centre of mass sits on its sheet weight split (within 1%)",
                  comBad + " of " + n + " off" + (comW != null ? ", first " + comW : ""));
            Check(springBad == 0, "every catalog car runs its sheet's stock spring rates (within 1%)",
                  springBad + " off" + (springW != null ? ", first " + springW : ""));
            Check(muBad == 0, "every car's tyre grip is the sheet's per-axle modifier over the tuned FD's 96",
                  muBad + " off" + (muW != null ? ", first " + muW : ""));
            Check(revBad == 0, "every car's rev limiter is the sheet's (never under its redline)",
                  revBad + " off" + (revW != null ? ", first " + revW : ""));
            Check(lsdBad == 0 && lsdCars > 0, "a factory LSD on exactly the cars whose sheet shows one on the driven axle",
                  lsdCars + " fitted, " + lsdBad + " wrong" + (lsdW != null ? ", first " + lsdW : ""));
            Check(psBad == 0, "every engine peaks at hp x 735.5 W: the sheet's power is metric PS",
                  psBad + " off" + (psW != null ? ", first " + psW : ""));
            Check(CarSpec.ToHp(255) == 252 && CarSpec.ToHp(100) == 99, "the player reads mechanical hp (255 PS = 252 hp)",
                  CarSpec.ToHp(255));

            // The tuned FD is the reference: its grip and balance are what they were.
            CarSpec fd = null;
            foreach (var c in CarCatalog.All) if (c.name == "Mazda RX-7 Type R (FD, J) `91") fd = c;
            Check(fd != null && CarController.TireMuFrontOf(fd) == CarController.DefaultTireMuFront &&
                  CarController.TireMuRearOf(fd) == CarController.DefaultTireMuRear &&
                  CarController.WeightDistFrontOf(fd) == 0.5f,
                  "the tuned FD keeps tireMu 1.000 / 1.050 and 50:50");

            // FACTORY PARTS ARE NOT TUNEABLE (2026-10-07, the owner: "Factory
            // parts are not tuneable (exception is race cars and rally cars
            // since they're built to be customized and can't receive different
            // parts)"). A road car's factory LSD works at its factory figures,
            // opens no slider, and the shop sells the adjustable plate pack
            // over it; only the BOUGHT part opens the diff rows. A weld
            // replaces the factory LSD, and it is never refunded.
            CarSpec open = null;
            foreach (var c in CarCatalog.All) if (!c.HasFactoryLsd && !c.IsBuiltToTune) { open = c; break; }
            if (fd != null && open != null)
            {
                var mine = new OwnedCar { id = "lsd_t", specId = fd.id, displayName = fd.name };
                var offer = Upgrades.OfferFor(null, mine, fd, Upgrades.Mod.LimitedSlip);
                Check(!fd.IsBuiltToTune && Upgrades.HasMod(mine, Upgrades.Mod.LimitedSlip) &&
                      !Upgrades.Bought(mine, Upgrades.Mod.LimitedSlip) && !offer.owned && offer.available,
                      "the shop sells the adjustable LSD over a road car's factory LSD", offer.blockedReason);
                Check(CarSetupGate.BlockedReason(mine, fd, SetupParam.DiffAccel) == CarSetupGate.FactoryNeeds &&
                      CarSetupGate.BlockedReason(mine, fd, SetupParam.DiffPreload) == CarSetupGate.FactoryNeeds &&
                      CarSetupGate.UnlockedCount(mine, fd) == 0,
                      "a road car's factory LSD opens no slider (factory parts are not tuneable)",
                      CarSetupGate.BlockedReason(mine, fd, SetupParam.DiffAccel));
                var fdSetup = CarSetupGate.SetupOf(mine);
                fdSetup.Set(SetupParam.DiffAccel, 0.8f);
                Check(CarSetupGate.Sanitize(mine, fd).Get(SetupParam.DiffAccel) == 0f &&
                      CarSetupRanges.Of(CarSetupBasis.FromSpec(fd, default, false), SetupParam.DiffAccel).Value(0f) > 0f,
                      "...so it races at its factory lock (the row is zeroed, and zero is the sheet's figure)");
                mine.lsd = true;
                Check(CarSetupGate.Unlocked(mine, fd, SetupParam.DiffAccel) &&
                      Upgrades.OfferFor(null, mine, fd, Upgrades.Mod.LimitedSlip).blockedReason == "INSTALLED",
                      "a BOUGHT LSD opens the diff rows, and the shop then calls it INSTALLED");
                mine.lsd = false;
                mine.setup = null;
                mine.welded = true;
                Check(!Upgrades.HasMod(mine, Upgrades.Mod.LimitedSlip), "a weld replaces the factory LSD");
                var plain = new OwnedCar { id = "lsd_o", specId = open.id, displayName = open.name };
                Check(!Upgrades.HasMod(plain, Upgrades.Mod.LimitedSlip) &&
                      CarSetupRanges.Of(CarSetupBasis.FromSpec(open, default, false), SetupParam.DiffAccel).def == 0f,
                      "an open-diff car still has none, and its diff rows still default open", open.name);
                Check(CarSetupRanges.Of(CarSetupBasis.FromSpec(fd, default, false), SetupParam.DiffAccel).def > 0f,
                      "a factory-LSD car's diff rows start at the sheet's lock");
            }
            // RACE AND RALLY CARS keep every row their hardware supports, with
            // nothing bought. Rally cars are NOT IsRaceCar ("Rally Car"), so
            // IsBuiltToTune names them (and the sheet's other adjustable race
            // suspensions: touring cars, the JGTC GT-R).
            int rally = 0, builtBad = 0, builtN = 0; string builtW = null;
            foreach (var c in CarCatalog.All)
            {
                if (c.IsRallyCar) { rally++; if (c.IsRaceCar || !c.IsBuiltToTune) { builtBad++; builtW = builtW ?? c.name; } }
                if (c.name.Contains("Road Car") && c.IsBuiltToTune) { builtBad++; builtW = builtW ?? c.name; }
                if (!c.IsBuiltToTune) continue;
                builtN++;
                var bare = new OwnedCar { id = "built_t", specId = c.id, displayName = c.name };
                if (CarSetupGate.UnlockedCount(bare, c) != CarSetupGate.AdjustableCount(bare, c))
                { builtBad++; builtW = builtW ?? c.name; }
            }
            Check(rally > 0 && builtN > rally && builtBad == 0,
                  "race and rally cars open every row their hardware has with nothing bought ("
                  + builtN + " cars, " + rally + " rally)", builtW);

            // BUILT CARS TAKE NO PARTS AND DRIVE ON THEIR SHEET (2026-10-07, the
            // owner: "Factory parts are not tuneable (exception is race cars and
            // rally cars since they're built to be customized and can't receive
            // different parts)" + "everything to spec"). Every IsBuiltToTune car:
            // the shop refuses every ladder but the seat, every mod (the weld
            // and the blower too) and the turbo kit, in the same words the
            // garage, the bench and the junkyard read; a car carrying a full
            // build from an old save builds the SAME chassis as a bare one -
            // the sheet's. A RACE car's handling adds the stage-4 race kit
            // (2026-09-21: "close to the upper limit of speed, handling, etc.";
            // the sheet has no tyre compound); every other built car's adds
            // nothing.
            int shopBad = 0, physBad = 0, kitN = 0, sheetN = 0;
            string shopW = null, physW = null, physWhy = null;
            foreach (var c in CarCatalog.All)
            {
                if (!c.IsBuiltToTune) continue;
                string why = Upgrades.AlreadyBuilt(c);
                var maxed = new OwnedCar { id = "built_m", specId = c.id, displayName = c.name };
                for (var k = Upgrades.Kind.Power; k <= Upgrades.LastKind; k++)
                {
                    if ((Upgrades.RaceCarRefuses(c, k) == null) != (k == Upgrades.Kind.Seat) ||
                        (k != Upgrades.Kind.Seat && DebugCarOps.SetStage(maxed, k, Upgrades.MaxStage)))
                    { shopBad++; shopW = shopW ?? c.name + " " + k; }
                    Upgrades.SetStage(maxed, k, Upgrades.MaxStage);
                }
                foreach (var mod in Upgrades.AllMods)
                {
                    if (Upgrades.OfferFor(null, maxed, c, mod).blockedReason != why ||
                        DebugCarOps.SetMod(maxed, c, mod, true) == null)
                    { shopBad++; shopW = shopW ?? c.name + " " + mod; }
                }
                maxed.welded = maxed.supercharged = maxed.swayBars = maxed.steeringRack = true;
                maxed.aeroKit = maxed.finalDriveSet = maxed.lsd = maxed.gearSet = true;
                maxed.turbo = true;
                if (why == null || Upgrades.TurboKitRefuses(null, maxed, c) != why || c.CanFitTurboKit)
                { shopBad++; shopW = shopW ?? c.name + " turbo"; }

                float stockTop = c.topSpeedMps > 1f ? c.topSpeedMps : 60f;
                var full = Upgrades.StagesOf(maxed);
                var built = CarSetupBasis.FromSpec(c, full, true, true, true);
                var sheet = CarSetupBasis.FromSpec(c, default, false);
                var kitHw = c.IsRaceCar
                    ? new CarTune.Stages { brakes = CarTune.MaxStage, suspension = CarTune.MaxStage,
                                           tires = CarTune.MaxStage, seat = full.seat }
                    : new CarTune.Stages { seat = full.seat };
                if (c.IsRaceCar) kitN++; else sheetN++;
                string bad =
                    !Mathf.Approximately(c.BuildTopSpeedMps(Upgrades.MaxStage, true, true), stockTop) ? "top speed" :
                    Upgrades.EffectiveHp(maxed, c) != c.hp || Upgrades.EffectiveKg(maxed, c) != c.kg ||
                    Upgrades.EffectiveTorqueNm(maxed, c) != c.peakTorqueNm ? "hp/kg/torque" :
                    !CarTune.HandlingOf(c.IsRaceCar, true, full).Equals(kitHw) ? "HandlingOf" :
                    !Mathf.Approximately(built.brakeDemandG, sheet.brakeDemandG) ||
                    !Mathf.Approximately(sheet.brakeDemandG, CarTune.BrakeDemandG(CarController.DefaultBrakeDemandG, kitHw)) ? "brakes" :
                    !Mathf.Approximately(built.rawCorneringStiffness,
                        CarController.DefaultCorneringStiffness * CarTune.SuspStageMult(kitHw.suspension)) ||
                    !Mathf.Approximately(built.corneringStiffness, sheet.corneringStiffness) ? "stiffness" :
                    !Mathf.Approximately(built.massKg, sheet.massKg) || !Mathf.Approximately(built.restLength, sheet.restLength) ||
                    !Mathf.Approximately(built.topSpeedMps, sheet.topSpeedMps) || built.welded ? "chassis" : null;
                if (bad != null) { physBad++; physW = physW ?? c.name; physWhy = physWhy ?? bad; }
            }
            Check(shopBad == 0,
                  "a built car (race, rally, touring) is sold no part: every ladder but the seat, every mod, the turbo kit - shop, bench and garage in one voice",
                  shopW);
            Check(physBad == 0 && kitN > 0 && sheetN > 0,
                  "a built car drives on its sheet: a full old-save build changes nothing; the " + kitN +
                  " race cars carry the stage-4 race kit, the other " + sheetN + " (rally, touring) nothing on top",
                  physW == null ? null : physW + " (" + physWhy + ")");

            // A BUILT car's spring and ride-height sliders are its own coilover's
            // range off the sheet (Stock Springs / Stock Height Min..Max): the
            // generic 0.70x..1.45x span passed 20 kgf/mm on the Lister, the
            // Calsonic and JGTC GT-Rs, the Panoz and the C2's rear.
            int fenced = 0, fenceBad = 0; string fenceW = null;
            foreach (var c in CarCatalog.All)
            {
                if (!c.HasSheetSpringRange) continue;
                fenced++;
                var bs = CarSetupBasis.FromSpec(c, default, false);
                var sf = CarSetupRanges.Of(bs, SetupParam.SpringFront);
                var sr = CarSetupRanges.Of(bs, SetupParam.SpringRear);
                float k = CarController.KgfPerMm;
                bool ok = Mathf.Abs(sf.min - c.springMinF * k) < 1f && Mathf.Abs(sf.max - c.springMaxF * k) < 1f &&
                          Mathf.Abs(sr.min - c.springMinR * k) < 1f && Mathf.Abs(sr.max - c.springMaxR * k) < 1f &&
                          Mathf.Approximately(sf.def, c.springF * k) && Mathf.Approximately(sr.def, c.springR * k);
                if (ok && c.HasSheetRideRange)
                {
                    var rh = CarSetupRanges.Of(bs, SetupParam.RideHeight);
                    float stockMm = 0.5f * (c.rideFMm + c.rideRMm);
                    ok = Mathf.Abs((rh.max - rh.def) * 1000f - (c.rideMaxMm - stockMm)) < 0.5f &&
                         Mathf.Abs((rh.def - rh.min) * 1000f - Mathf.Min(stockMm - c.rideMinMm, (rh.def - 0.20f) * 1000f)) < 0.5f;
                }
                if (!ok) { fenceBad++; fenceW = fenceW ?? c.name; }
            }
            Check(fenced > 40 && fenceBad == 0,
                  "a built car's spring and ride-height sliders span its sheet's coilover range, never past it (" + fenced + " cars)",
                  fenceW);

            // An old save's rally car with a build on it: stripped and refunded
            // on load, once.
            CarSpec rallySpec = null;
            foreach (var c in CarCatalog.All)
                if (c.IsRallyCar && !c.IsRaceCar && c.IsNaturallyAspirated) { rallySpec = c; break; }
            if (rallySpec == null) foreach (var c in CarCatalog.All) if (c.IsRallyCar) { rallySpec = c; break; }
            if (rallySpec != null)
            {
                var st = new LifeState { money = 1000 };
                var rc = new OwnedCar { id = "rally_old", specId = rallySpec.id, displayName = rallySpec.name };
                Upgrades.SetStage(rc, Upgrades.Kind.Power, 2);
                Upgrades.SetStage(rc, Upgrades.Kind.Tires, 3);
                Upgrades.SetStage(rc, Upgrades.Kind.Seat, 1);
                rc.welded = true;
                rc.turbo = rallySpec.IsNaturallyAspirated;
                st.cars.Add(rc);
                int back = LifeSimManager.StripBuiltCars(st);
                int again = LifeSimManager.StripBuiltCars(st);
                Check(back > 0 && again == 0 && st.money == 1000 + back && !rc.turbo &&
                      Upgrades.GetStage(rc, Upgrades.Kind.Power) == 0 && Upgrades.GetStage(rc, Upgrades.Kind.Tires) == 0 &&
                      Upgrades.GetStage(rc, Upgrades.Kind.Seat) == 1 && !Upgrades.Bought(rc, Upgrades.Mod.WeldedDiff),
                      "an old save's rally-car build comes off on load and is refunded once (seat stays)",
                      rallySpec.name + " back " + back + ", again " + again);
            }
        }

        static CarController TuneBenchCar(CarSpec spec)
        {
            var go = new GameObject("SetupTestCar") { hideFlags = HideFlags.HideAndDontSave };
            go.AddComponent<Rigidbody>();
            var car = go.AddComponent<CarController>();
            typeof(CarController).GetMethod("Awake",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?.Invoke(car, null);
            var def = CarModelLibrary.LoadFor(spec);
            if (def != null && def.wheelRadius > 0.05f) car.wheelRadius = CarModelLibrary.Fit(def, spec).driveRadius;
            return car;
        }

        static void TuneDrop(CarController car)
        {
            if (car != null) UnityEngine.Object.DestroyImmediate(car.gameObject);
        }

        static bool TuneSameRatios(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>A setup with something on every page, none of it at factory.
        /// Deliberately asymmetric — a symmetric one can hide a sign error.
        /// </summary>
        static CarSetup TuneNonTrivialSetup()
        {
            var s = new CarSetup();
            s.Set(SetupParam.TyrePressureFront, -0.6f);
            s.Set(SetupParam.TyrePressureRear, 0.3f);
            s.Set(SetupParam.BrakePressure, -0.4f);
            s.Set(SetupParam.BrakeBalance, 0.5f);
            s.Set(SetupParam.SteerLock, 0.8f);
            s.Set(SetupParam.SteerRate, -0.2f);
            s.Set(SetupParam.SelfCentre, 0.4f);
            s.Set(SetupParam.CamberFront, -0.7f);
            s.Set(SetupParam.CamberRear, -0.3f);
            s.Set(SetupParam.ToeFront, 0.25f);
            s.Set(SetupParam.ToeRear, -0.25f);
            s.Set(SetupParam.SpringFront, 0.6f);
            s.Set(SetupParam.SpringRear, -0.5f);
            s.Set(SetupParam.DamperFront, 0.35f);
            s.Set(SetupParam.DamperRear, -0.15f);
            s.Set(SetupParam.ArbFront, -0.9f);
            s.Set(SetupParam.ArbRear, 0.7f);
            s.Set(SetupParam.RideHeight, -0.8f);
            s.Set(SetupParam.DiffAccel, 0.6f);
            s.Set(SetupParam.DiffDecel, 0.2f);
            s.Set(SetupParam.DiffPreload, 0.5f);
            s.Set(SetupParam.DriveSplit, -0.4f);
            s.Set(SetupParam.FinalDrive, 0.3f);
            s.Set(SetupParam.AeroLevel, 0.45f);
            s.Set(SetupParam.AeroBalance, -0.35f);
            for (int g = 0; g < CarSetup.MaxGears; g++)
                s.Set(CarSetupTable.GearParam(g), g % 2 == 0 ? 0.4f : -0.4f);
            return s;
        }

        /// <summary>The four corners of the gearing screen: both ends of every
        /// gear against both ends of the final drive. The alternating pairs are
        /// the ones that matter — a long third against a short fourth is how two
        /// gears cross over.</summary>
        static CarSetup[] TuneExtremeSetups()
        {
            var all = new CarSetup[4];
            for (int k = 0; k < 4; k++)
            {
                var s = new CarSetup();
                s.Set(SetupParam.FinalDrive, (k % 2 == 0) ? -1f : 1f);
                for (int g = 0; g < CarSetup.MaxGears; g++)
                {
                    float t = k < 2 ? (g % 2 == 0 ? -1f : 1f)
                                    : (g % 2 == 0 ? 1f : -1f);
                    s.Set(CarSetupTable.GearParam(g), t);
                }
                all[k] = s;
            }
            return all;
        }

        /// <summary>Settings a car cannot physically hold, as one string naming
        /// the offence, or null when the range is honest. These are the ends
        /// that are not just "a bit much" — they invert a blend, unload a
        /// spring, or ask for a share outside 0..1.</summary>
        static string TuneUnphysical(in CarSetupBasis b, SetupParam p, in CarSetupRange r)
        {
            switch (p)
            {
                case SetupParam.TyrePressureFront:
                case SetupParam.TyrePressureRear:
                    return r.min < 15f ? "tire pressure down to " + r.min.ToString("0") + " psi"
                                       : null;
                case SetupParam.BrakePressure:
                    // The tires cap the brakes (CarTune.BrakeDemandG). A slider
                    // that raised the demand would breach the ceiling the whole
                    // upgrade ladder was built around.
                    return r.max > 1f + 1e-4f
                        ? "brake pressure above 100% (" + r.max.ToString("0.00") + ")" : null;
                case SetupParam.BrakeBalance:
                    return (r.min < 0.05f || r.max > 0.95f)
                        ? "brake balance out at " + r.min.ToString("0.00") + ".." +
                          r.max.ToString("0.00") : null;
                case SetupParam.SteerLock:
                    // maxSteerDriftDeg is blended TO while sliding, so a lock set
                    // above it makes the drift blend a REDUCTION and inverts the
                    // whole thing.
                    return r.max >= b.maxSteerDriftDeg
                        ? "steering lock " + r.max.ToString("0.0") + " deg at or above the " +
                          b.maxSteerDriftDeg.ToString("0.0") + " drift lock" : null;
                case SetupParam.SteerRate:
                    return r.max >= b.steerRateDriftDeg
                        ? "steering rate " + r.max.ToString("0") + " d/s at or above the drift rate"
                        : null;
                case SetupParam.SpringFront:
                case SetupParam.SpringRear:
                case SetupParam.DamperFront:
                case SetupParam.DamperRear:
                case SetupParam.ArbFront:
                case SetupParam.ArbRear:
                    return r.min <= 0f
                        ? CarSetupTable.Label(p) + " down to " + r.min.ToString("0") : null;
                case SetupParam.RideHeight:
                    // Floored so the spring still carries the car statically.
                    return r.min < 0.20f - 1e-4f
                        ? "ride height " + (r.min * 1000f).ToString("0") + " mm" : null;
                case SetupParam.DiffAccel:
                case SetupParam.DiffDecel:
                    return (r.min < 0f || r.max > 1f)
                        ? CarSetupTable.Label(p) + " outside 0..1" : null;
                case SetupParam.DiffPreload:
                    return r.min < 0f ? "negative preload" : null;
                case SetupParam.DriveSplit:
                    if (!b.fourWheelDrive)
                        return r.absent ? null : "a centre split on a two-wheel-drive car";
                    return (r.min < 0f || r.max > 1f) ? "centre split outside 0..1" : null;
                case SetupParam.AeroLevel:
                    return (r.min <= 0f || r.max > 1.5f)
                        ? "downforce " + (r.min * 100f).ToString("0") + ".." +
                          (r.max * 100f).ToString("0") + "% of weight" : null;
                case SetupParam.AeroBalance:
                    return (r.min < 0f || r.max > 1f) ? "aero balance outside 0..1" : null;
                default:
                    int g = CarSetupTable.GearIndex(p);
                    if (g < 0) return null;
                    if (r.absent) return null;
                    return r.min <= 0f
                        ? CarSetupTable.Label(p) + " down to " + r.min.ToString("0.00") : null;
            }
        }

        static void TestCarCatalog()
        {
            Line("car catalog:");
            Check(CarCatalog.Ready, "rg2_cars.json loads", CarCatalog.All.Count);
            if (!CarCatalog.Ready) return;

            int noCurve = 0, badGears = 0, badTop = 0;
            foreach (var c in CarCatalog.All)
            {
                if (c.curveRPM == null || c.curveRPM.Length < 2) noCurve++;
                if (c.gears < 3 || c.gears > 8) badGears++;
                if (c.topSpeedMps < 20f || c.topSpeedMps > 130f) badTop++;
            }
            Check(noCurve == 0, "every car has a torque curve", noCurve + " without");
            Check(badGears == 0, "gear counts are sane (3-8)", badGears + " odd");
            Check(badTop == 0, "top speeds are sane (72-468 km/h)", badTop + " odd");

            // ---- top speed: GT4's, and a build adds a percentage (2026-09-21)
            // "Something is very wrong with top speeds. One car has over
            // 300MPH." The stock figures were every one of them 1.290x RG2's
            // own formula (a unit slip in the first bake), and a build then
            // gained the cube root of its power with nothing to stop the
            // gearing sliders using all of it. tools/bake_topspeed.py solves
            // each car's stock figure from GT4's spec fields instead.
            float fastestStock = 0f, fastestRoad = 0f; string fastestName = null;
            foreach (var c in CarCatalog.All)
            {
                if (c.topSpeedMps > fastestStock) { fastestStock = c.topSpeedMps; fastestName = c.name; }
                if (!c.IsRaceCar) fastestRoad = Mathf.Max(fastestRoad, c.topSpeedMps);
            }
            Check(fastestStock < 110f, "no car in the catalog is faster than ~246 mph stock",
                  fastestName + " " + (fastestStock * 3.6f / 1.609344f).ToString("0") + " mph");
            Check(fastestRoad < 100f, "and no ROAD car is faster than ~224 mph stock",
                  (fastestRoad * 3.6f / 1.609344f).ToString("0") + " mph");
            float fullBuild = fastestRoad * CarTune.TopSpeedMult(CarTune.MaxStage, true);
            Check(fullBuild < 115f, "so the fastest road car fully built, blower and all, stays under 260 mph",
                  (fullBuild * 3.6f / 1.609344f).ToString("0") + " mph");
            Check(Mathf.Approximately(CarTune.TopSpeedMult(0, false), 1f) &&
                  Mathf.Approximately(CarTune.TopSpeedMult(CarTune.MaxStage, false), 1f + CarTune.BuiltTopSpeedGain),
                  "a stock engine adds nothing and a full build adds exactly the stated percentage",
                  "+" + CarTune.TopSpeedGainPct(CarTune.MaxStage, false) + "%");
            bool rising = true;
            for (int st = 1; st <= CarTune.MaxStage; st++)
                if (CarTune.TopSpeedMult(st, false) <= CarTune.TopSpeedMult(st - 1, false)) rising = false;
            Check(rising, "and every power stage adds some");

            var rx7 = FindSpec("RX-7 Type RS");
            var raceSpec = FindSpec("Race Car");
            if (rx7 != null)
                Check(Mathf.Approximately(rx7.BuildTopSpeedMps(CarTune.MaxStage, false),
                                          rx7.topSpeedMps * (1f + CarTune.BuiltTopSpeedGain)),
                      "a road car's build is its stock figure times the percentage",
                      (rx7.topSpeedMps * 3.6f).ToString("0") + " -> " +
                      (rx7.BuildTopSpeedMps(CarTune.MaxStage, false) * 3.6f).ToString("0") + " km/h");
            if (raceSpec != null)
                Check(Mathf.Approximately(raceSpec.BuildTopSpeedMps(CarTune.MaxStage, true), raceSpec.topSpeedMps),
                      "a race car takes no percentage — it is already built", raceSpec.name);

            // Gear ratios must descend: if the derivation inverts, first gear
            // becomes an overdrive and the car cannot pull away.
            int nonMonotonic = 0;
            foreach (var c in CarCatalog.All)
            {
                var r = c.BuildGearRatios(0.31f, 4.10f);
                for (int i = 1; i < r.Length; i++)
                    if (r[i] >= r[i - 1]) { nonMonotonic++; break; }
            }
            Check(nonMonotonic == 0, "gear ratios descend on every car",
                  nonMonotonic + " inverted");

            var fd = FindSpec("RX-7 Type RS");
            if (fd != null)
            {
                var r = fd.BuildGearRatios(0.31f, 4.10f);
                Line("  ..   FD ratios: " + string.Join(" / ",
                     System.Array.ConvertAll(r, v => v.ToString("0.00"))));
                Check(r[0] > 2f && r[r.Length - 1] < 1.2f,
                      "FD first gear is a real reduction and top is an overdrive");
            }

            // Drivetrain coverage — FF and 4WD only became drivable this pass.
            int ff = 0, awd = 0;
            foreach (var c in CarCatalog.All)
            {
                if (c.drv == "FF") ff++;
                if (c.drv == "4WD") awd++;
            }
            Check(ff > 0 && awd > 0, "FF and 4WD cars exist in the catalog",
                  ff + " FF, " + awd + " 4WD");
            var ffCar = FindDrv("FF");
            Check(ffCar != null && ffCar.FrontDriveShare == 1f, "FF sends all torque forward");
            var awdCar = FindDrv("4WD");
            Check(awdCar != null && awdCar.FrontDriveShare > 0f && awdCar.FrontDriveShare < 1f,
                  "4WD splits torque", awdCar?.FrontDriveShare);
            var frCar = FindDrv("FR");
            Check(frCar != null && frCar.FrontDriveShare == 0f, "FR stays rear-driven");

            // The launch note sits UNDER the upshift trigger on every car. It
            // was a flat 5200, and five cars redline at 5400 or below — a
            // standing start pushed them past 0.96 x redline before they had
            // moved and the box shifted to second from rest.
            int launchOver = 0, lowRedline = 0;
            foreach (var c in CarCatalog.All)
            {
                float upshift = c.redline * 0.96f;
                if (upshift < CarController.LaunchTargetRPM) lowRedline++;
                if (CarController.LaunchRPMFor(c.idleRPM, upshift, 1f) >= upshift) launchOver++;
            }
            Check(launchOver == 0, "every car's full-pedal launch rpm sits under its upshift point",
                  launchOver + " over");
            Check(lowRedline >= 5, "and the five low-redline cars this exists for are still in the catalog",
                  lowRedline);
        }

        // ---------------------------------------------------------------
        //  Sense of speed + handling (the Black Box pass)
        // ---------------------------------------------------------------
        /// <summary>
        /// Every number the sense-of-speed and handling pass chose, pinned, so
        /// the next tuning pass sees what moved. None of these is a feel
        /// judgement — those are made in the car — but each is a curve that
        /// has a wrong shape (a blur in town, a camera that rolls at rest, a
        /// wind bed that never arrives, engine braking that locks a rear
        /// axle) and the wrong shape is what this catches.
        /// </summary>
        static void TestSenseOfSpeed()
        {
            Line("sense of speed + handling:");

            // ---- the camera rig --------------------------------------------
            float full = ChaseCamera.DefaultSpeedFullMps;
            Check(ChaseCamera.SpeedT(0f, full) == 0f, "the speed rig is fully off at rest");
            Check(Mathf.Approximately(ChaseCamera.SpeedT(full, full), 1f), "and fully wound in at 200 km/h");
            bool mono = true; float prevT = -1f;
            for (float v = 0f; v <= 90f; v += 0.5f)
            {
                float t = ChaseCamera.SpeedT(v, full);
                if (t < prevT - 1e-6f) mono = false;
                prevT = t;
            }
            Check(mono, "and monotonic in speed");
            Check(ChaseCamera.SpeedT(10f, full) < 0.1f, "and nearly nothing at town speed (36 km/h)",
                  ChaseCamera.SpeedT(10f, full).ToString("0.000"));

            // The chase pair's lenses are the NFS U / MW rig's (2026-09-28),
            // not offsets from the scene's 58: FOVFor ignores baseFOV for them.
            float fovRest = ChaseCamera.FOVFor(ChaseCamera.View.Chase, 58f, 0f, full);
            float fov100 = ChaseCamera.FOVFor(ChaseCamera.View.Chase, 58f, 100f / 3.6f, full);
            float fov200 = ChaseCamera.FOVFor(ChaseCamera.View.Chase, 58f, 200f / 3.6f, full);
            Check(fovRest == 58f, "chase FOV at rest is 58 at 16:9 (MW05's far camera, hFOV 89)", fovRest);
            Check(fov100 > 62f && fov100 < 64f, "chase FOV at 100 km/h is ~63 — the road streams wider as the speed builds", fov100.ToString("0.0"));
            Check(Mathf.Abs(fov200 - 68f) < 0.1f,
                  "chase FOV at 200 km/h is 68 (2026-10-25, was 61.5: the lens comes in as it widens, so the car still shrinks only MW's 5-9%)",
                  fov200.ToString("0.0"));
            float phoneRest = ChaseCamera.FOVFor(ChaseCamera.View.Chase, 58f, 0f, full, 19.5f / 9f);
            Check(Mathf.Abs(phoneRest - 48.9f) < 0.2f,
                  "a 19.5:9 phone holds the 16:9 HORIZONTAL field (vertical ~48.9, not 58: the car would shrink by a fifth)",
                  phoneRest.ToString("0.0"));
            Check(ChaseCamera.FOVFor(ChaseCamera.View.Close, 58f, 0f, full) == 54f,
                  "the close chase has its own, longer lens: 54 at 16:9 (MW05's close camera)",
                  ChaseCamera.FOVFor(ChaseCamera.View.Close, 58f, 0f, full));
            // THE COCKPIT LENS (2026-10-13, the generic 3D cabin): 58 at 16:9,
            // about 89 deg across, whatever the scene's base FOV; the 16:9
            // HORIZONTAL field held on a wider phone; and no speed pull - the
            // cabin is geometry now and a dashboard that zooms is the car
            // breathing, not speed. Was baseFOV + 6 = 64 plus the mounted 9.
            float cockpitRest = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 64f, 0f, full);
            float cockpitFast = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 64f, 200f / 3.6f, full);
            Check(ChaseCamera.CockpitFOV == 53.7f && cockpitRest == 53.7f && cockpitFast == 53.7f &&
                  ChaseCamera.ViewFOV(ChaseCamera.View.Cockpit, 64f) == 53.7f &&
                  ChaseCamera.MountPitch(ChaseCamera.View.Cockpit) == 5.83f,
                  "the cockpit lens is the owner's v08 camera (53.7 at 16:9, 5.83 deg down) and never pulls with speed",
                  cockpitRest.ToString("0.0") + " at rest, " + cockpitFast.ToString("0.0") + " at 200");
            float cockpitPhone = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 58f, 0f, full, 19.5f / 9f);
            Check(Mathf.Abs(cockpitPhone - 45.1f) < 0.2f,
                  "a 19.5:9 phone holds the cockpit's 16:9 horizontal field (~45.1 vertical)",
                  cockpitPhone.ToString("0.0"));
            // The near plane against the owner's 3D cabin: the wheel and hands
            // ahead, the cabin at full look-over. The cabin is scaled about
            // the eye per car, so the near plane follows the fit (on the
            // default shell here and at the smallest fit the clamps allow),
            // with room for the impact shake - and never so near that the
            // depth buffer goes to pieces down the road.
            {
                var dShell = CarModelLibrary.Load(CarModelLibrary.Default);
                var dFit = dShell != null
                    ? CockpitInterior.FitFor(dShell.colliderCenter, dShell.colliderSize, dShell)
                    : default;
                float dNear = CockpitInterior.NearClipFor(dFit.scale);
                float minNear = CockpitInterior.NearClipFor(CockpitInterior.MinScale);
                bool layoutOk = CockpitInterior.L != null;
                // (The margin is exactly 1.5 by construction: compared with a
                // hair of float slack.)
                const float slack = 0.9999f;
                Check(layoutOk && dShell != null &&
                      CockpitInterior.NearestM(dFit.scale) >= dNear * 1.5f * slack &&
                      CockpitInterior.NearestM(CockpitInterior.MinScale) >= minNear * 1.5f * slack &&
                      // (ahead here; the near plane follows the head, checked per side below)
                      CockpitInterior.L.nearForward * dFit.scale >= dNear * 1.5f * slack &&
                      dNear >= 0.04f && dNear <= ChaseCamera.CockpitNearClip &&
                      CockpitInterior.NearClipFor(dFit.scale, -1f) * 1.5f * slack <= CockpitInterior.L.nearDoor * dFit.scale &&
                      CockpitInterior.NearClipFor(dFit.scale, 1f) * 1.5f * slack <= CockpitInterior.L.nearPassenger * dFit.scale,
                      "the cockpit near plane never cuts the 3D wheel, the hands or the cabin at full look-over",
                      (layoutOk ? CockpitInterior.NearestM(dFit.scale).ToString("0.000") : "no layout") +
                      " m vs near " + dNear.ToString("0.000") + " x1.5 at fit x" + dFit.scale.ToString("0.000"));
            }
            // THE OWNER'S COCKPIT v08 (2026-10-16): his parts, both drive sides,
            // the drawn gauges, the glass, and the per-car drive-side table.
            {
                var parts = CockpitModel.Parts;
                var lay = CockpitInterior.L;
                // The model must NOT be in the main data (MAIN's WebGL.data is
                // near GitHub's 100 MB wall): only the layout is in Resources;
                // the rest is CockpitSrc, built into StreamingAssets/cockpit.bundle.
                bool srcOnly = true;
                foreach (var a in CockpitModel.BundleAssets)
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(a);
                    srcOnly &= AssetDatabase.LoadMainAssetAtPath(CockpitModel.EditorSrc + a) != null
                                && Resources.Load(CockpitModel.Dir + name) == null;
                }
                Check(srcOnly && !CockpitModel.EditorSrc.Contains("/Resources/"),
                      "cockpit v08: the model and its textures are bundle-only (CockpitSrc), not in Resources", null);
                string[] need = { "cabin", "mirror", "wheel", "hands", "gauge_temp", "gauge_tach", "gauge_speed",
                                  "gauge_fuel", "glass_windshield", "glass_door_l", "glass_door_r", "glass_rear" };
                int have = 0, cabinTris = 0;
                if (parts != null)
                    foreach (var n in need) if (parts.ContainsKey(n)) have++;
                if (parts != null && parts.TryGetValue("cabin", out var cab))
                    for (int sm = 0; sm < cab.mesh.subMeshCount; sm++) cabinTris += (int)cab.mesh.GetIndexCount(sm) / 3;
                // cars-1127: the v25 cockpit (11-26) draws its cabin in 25,218 tris (v09: 55,169); a cabin under 20,000 is a lost part
                Check(have == need.Length && cabinTris > 20000 && lay != null,
                      "cockpit v08: every part of the owner's model loads (cabin, mirror, wheel, hands, 4 gauges, 4 panes)",
                      have + "/" + need.Length + " parts, cabin " + cabinTris + " tris");
                {
                    // crackglass143: a crack is laid on the pane from the part's own arrays - the player's meshes have no copy to read
                    bool blind = parts != null, same = parts != null;
                    float offM = 0f, offDeg = 0f;
                    var toW = Matrix4x4.TRS(new Vector3(410f, 12f, -95f), Quaternion.Euler(4f, 131f, 2f), new Vector3(-0.83f, 0.9f, 0.86f));   // an RHD fit, out on a road
                    Vector3 ahead = Quaternion.Euler(4f, 131f, 2f) * Vector3.forward;
                    foreach (var n in new[] { "glass_windshield", "glass_door_l", "glass_door_r", "glass_rear" })
                    {
                        if (parts == null || !parts.TryGetValue(n, out var gp)) { same = false; continue; }
                        var copy = Object.Instantiate(gp.mesh);
                        bool read = DamageLook.PanePlane(copy.vertices, copy.triangles, toW, ahead, out var n0, out var c0);
                        copy.UploadMeshData(true);
                        blind &= !copy.isReadable;
                        Object.DestroyImmediate(copy);
                        same &= read && DamageLook.PanePlane(gp.points, gp.tris, toW, ahead, out var n1, out var c1);
                        if (!same) break;
                        DamageLook.PanePlane(gp.points, gp.tris, toW, ahead, out n1, out c1);
                        offM = Mathf.Max(offM, (c1 - c0).magnitude); offDeg = Mathf.Max(offDeg, Vector3.Angle(n0, n1));
                    }
                    Check(blind && same && offM < 0.02f && offDeg < 2f && !DamageLook.PanePlane(new Vector3[0], new int[0], toW, ahead, out _, out _),
                          "cockpit glass: a crack's pane is measured without the mesh (unreadable in the player), as its own corners give it; no corners = no pane",
                          offM.ToString("0.0000") + " m, " + offDeg.ToString("0.00") + " deg off at most");
                }
                Check(Shader.Find("PSX/Cabin") != null && Shader.Find("PSX/CabinGauge") != null && Shader.Find("PSX/CabinGlass") != null
                      && CockpitModel.Mat("vinyl") != null && CockpitModel.Mat("solid") != null,
                      "cockpit v08: PSX/Cabin, PSX/CabinGauge and PSX/CabinGlass exist and the shared materials build", null);
                GaugeLookChecks();
                {
                    // The windscreen's reflection rides its own renderer and
                    // shader: with it off (a phone, or REFLECTIONS off) that
                    // renderer is disabled and PSX/CabinGlass is untouched.
                    bool reflOk = CockpitReflection.SelfCheck(out string reflWhy);
                    var glassSh = Shader.Find("PSX/CabinGlass");
                    Check(reflOk && Shader.Find("PSX/CabinGlassReflect") != null && glassSh != null
                          && glassSh.FindPropertyIndex("_ReflTex") < 0,
                          "cockpit windscreen reflection: off on phones, on for desktop with REFLECTIONS; a mirror across the glass; the glass shader itself unchanged",
                          reflWhy);
                }
                if (lay != null)
                {
                    // Driver-left to right: temp, tach, speed, fuel - in the LHD
                    // file, and in the mirrored RHD cabin once the roles swap.
                    string lhd = "", rhd = "";
                    var byX = new System.Collections.Generic.List<CockpitModel.GaugeDef>(lay.gauges);
                    byX.Sort((a, b) => a.centre.x.CompareTo(b.centre.x));
                    foreach (var g in byX) lhd += g.key + " ";
                    byX.Sort((a, b) => (-a.centre.x).CompareTo(-b.centre.x));
                    foreach (var g in byX) rhd += CockpitInterior.Swap(g.key) + " ";
                    Check(lhd == "temp tach speed fuel " && rhd == lhd,
                          "cockpit v08: the four gauges read temp, tach, speedo, fuel from the driver's left in both drive sides",
                          "LHD " + lhd + "/ RHD " + rhd);
                    var mc = lay.MirroredCargo();
                    Check(lay.stack.centre.x > 0.2f && Mathf.Abs(mc.stack.centre.x + lay.stack.centre.x) < 1e-5f
                          && Mathf.Abs(mc.room.doorX + lay.room.doorX) < 1e-5f && lay.eye.x < -0.2f,
                          "cockpit v08: the cargo rides the passenger seat on the far side from the driver in both drive sides",
                          "seat x " + lay.stack.centre.x.ToString("0.000") + ", eye x " + lay.eye.x.ToString("0.000"));
                }
                Check(CockpitGauges.TachMaxFor(8000f) == 9000f && CockpitGauges.SpeedMaxFor(300f, true) >= 300f * 0.621371f
                      && CockpitGauges.SpeedMaxFor(300f, false) >= 300f && CockpitGauges.SpeedMaxFor(150f, true) <= 120f,
                      "cockpit v08: the drawn tach ends past the limiter, the speedo past the car's top speed",
                      CockpitGauges.SpeedMaxFor(300f, true) + " mph dial for 300 km/h");
                var table = DriveSide.Table;
                int rh = 0, lh = 0;
                foreach (var kv in table) { if (kv.Value) rh++; else lh++; }
                bool missing = false;
                foreach (var spec in CarCatalog.All) if (!table.ContainsKey(spec.id)) { missing = true; break; }
                Check(!missing && rh > 100 && lh > 50 &&
                      DriveSide.IsRHD("nissan_skyline_gt_r_v_spec__r34___99") && !DriveSide.IsRHD("acura_nsx__91"),
                      "drive side: every catalog row has a side (Japanese-market RHD, US-market LHD)",
                      rh + " RHD, " + lh + " LHD" + (missing ? ", ROWS MISSING" : ""));
            }
            // Every shell the catalog can put a player in has a rear silhouette
            // for the chase rig's width fit; without one the car is framed as a
            // box (the probe's numbers only hold for shells with a row).
            var noSil = new System.Collections.Generic.List<string>();
            foreach (var m in CarModelLibrary.Models)
                if (!ChaseSilhouettes.TryGet(m.key, out _)) noSil.Add(m.key);
            Check(noSil.Count == 0, "every body shell has a chase-camera silhouette row (Camera Framing Probe -Emit)",
                  string.Join(", ", noSil));
            // The fit on the reference FD at 16:9: a quarter of the frame, lens
            // off the tail inside the rig's range, over the roof, and the NFS
            // pitch (the reference: CHASE 2 +-1 deg, CLOSE 4.5 +-1).
            {
                var fdShell = CarModelLibrary.Load(CarModelLibrary.Default);
                if (fdShell != null)
                {
                    var fr = ChaseCamera.FrameOf(fdShell.colliderCenter,
                        new Vector3(fdShell.colliderSize.x * CarModelLibrary.WidthScale(fdShell, 0), fdShell.colliderSize.y, fdShell.colliderSize.z),
                        fdShell, fdShell.wheelbase, CarModelLibrary.WidthScale(fdShell, 0), 0);
                    var fit = ChaseCamera.Fit(ChaseCamera.View.Chase, 16f / 9f, fr, default);
                    Check(fit.D >= ChaseCamera.FarRig.dMin && fit.D <= ChaseCamera.FarRig.dMax,
                          "the FD's chase lens stands inside the rig's range off its tail", fit.D.ToString("0.00") + " m");
                    Check(fit.h0 >= fdShell.roofY + 0.25f,
                          "and high enough over its roof to show the road", fit.h0.ToString("0.00") + " m");
                    Check(fit.D1 < fit.D && fit.D1 >= ChaseCamera.FarRig.dMin,
                          "and at full speed the wider lens stands closer, inside the rig's range (the car keeps its size)",
                          fit.D.ToString("0.00") + " -> " + fit.D1.ToString("0.00") + " m");
                    var shape = ChaseCamera.Shape(ChaseCamera.View.Chase, fit, 0f, 16f / 9f);
                    Check(shape.pitch >= 1f && shape.pitch <= 3f, "and nearly level, NFS-style (pitch 2 +-1 deg)",
                          shape.pitch.ToString("0.0"));
                    var closeFit = ChaseCamera.Fit(ChaseCamera.View.Close, 16f / 9f, fr, default);
                    var closeShape = ChaseCamera.Shape(ChaseCamera.View.Close, closeFit, 0f, 16f / 9f);
                    Check(closeShape.pitch >= 3.5f && closeShape.pitch <= 5.5f && closeFit.D < fit.D,
                          "and the close view nearer, pitched 4.5 +-1 deg (not the 7-15 deg of a lens looking down on the car)",
                          closeShape.pitch.ToString("0.0") + " deg, " + closeFit.D.ToString("0.00") + " m");
                    // ON A HILL the rig stands in the road's frame: the pose on
                    // a 7% grade, seen from the car, is the level pose exactly.
                    // A level rig (the lens a fixed height over the car, aimed
                    // along the level) loses the road over the roof on every
                    // descent — the CLOSE FD's grazing line met a -7% road
                    // 400 m out or never (tools\camframe-play-check.ps1).
                    var carGo = new GameObject("SelfTestGradeCar");
                    try
                    {
                        float gDeg = Mathf.Atan(0.07f) * Mathf.Rad2Deg;
                        var ct = carGo.transform;
                        ct.SetPositionAndRotation(new Vector3(10f, 5f, -3f), Quaternion.Euler(0f, 30f, 0f));
                        ChaseCamera.PoseOf(closeShape, ct, out Vector3 lvlPos, out Quaternion lvlRot);
                        Vector3 lvlLocal = ct.InverseTransformPoint(lvlPos);
                        Quaternion lvlLocalRot = Quaternion.Inverse(ct.rotation) * lvlRot;
                        ct.rotation = Quaternion.Euler(-gDeg, 30f, 0f);   // nose up the grade
                        ChaseCamera.PoseOf(closeShape, ct, out Vector3 upPos, out Quaternion upRot, gDeg);
                        float dp = (ct.InverseTransformPoint(upPos) - lvlLocal).magnitude;
                        float da = Quaternion.Angle(Quaternion.Inverse(ct.rotation) * upRot, lvlLocalRot);
                        Check(dp < 0.001f && da < 0.01f,
                              "on a 7% climb the close lens stands, seen from the car, exactly where it does on the level (the rig turns onto the grade)",
                              dp.ToString("0.0000") + " m, " + da.ToString("0.000") + " deg");
                    }
                    finally { Object.DestroyImmediate(carGo); }
                }
            }
            // The grade is low-passed off the car's travel: fast enough to
            // hold the lens over the roof through a K 25 vertical curve at
            // 200 km/h, slow enough that a bump's heave does not tip the view.
            Check(ChaseCamera.GradeFollowRate >= 2f && ChaseCamera.GradeFollowRate <= 6f && ChaseCamera.GradeMaxDeg >= 8f,
                  "the chase rig follows the road's grade at 2-6 /s, to at least 8 deg",
                  ChaseCamera.GradeFollowRate + " /s, " + ChaseCamera.GradeMaxDeg + " deg");
            float hoodMax = ChaseCamera.FOVFor(ChaseCamera.View.Hood, 58f, 90f, full);
            float bumperMax = ChaseCamera.FOVFor(ChaseCamera.View.Bumper, 58f, 90f, full);
            Check(hoodMax <= ChaseCamera.HoodMaxFOV, "the hood cam never passes its 80 deg cap", hoodMax);
            Check(bumperMax <= ChaseCamera.BumperMaxFOV, "nor the bumper cam its 86", bumperMax);
            // The near-plane geometry MountClearance was sized against: the
            // bonnet must cross the bottom of the frame further out than the
            // mounted near plane, with the same 1.2-1.3x margin the clearance
            // comment derives, at the WIDEST lens the hood cam can reach.
            float entry = ChaseCamera.PanelEntryM(hoodMax, ChaseCamera.MountPitch(ChaseCamera.View.Hood));
            Check(entry >= ChaseCamera.MountNearClip * 1.2f,
                  "at the hood cam's widest lens (" + hoodMax.ToString("0") + " deg) the bonnet enters the " +
                  "frame past the near plane with margin",
                  entry.ToString("0.000") + " m vs " + ChaseCamera.MountNearClip + " m x1.2");
            Check(ChaseCamera.FOVFor(ChaseCamera.View.TopDown, 58f, 90f, full) == 52f,
                  "top-down gets no pull at all");

            Check(ChaseCamera.RollDegFor(0.5f) == 0f, "no camera roll under the roll's start latG");
            Check(Mathf.Approximately(ChaseCamera.RollDegFor(9f), ChaseCamera.MaxRollDeg),
                  "and MaxRollDeg at full (Sh2dow's roll bias)", ChaseCamera.RollDegFor(9f));
            float rollLimit = ChaseCamera.RollDegFor(1.3f * 9.81f * ChaseCamera.LatGScale);
            // ORDINARY CORNERING MUST NOT ROLL. The owner drove the first
            // version and reported the lens "swings with every micro
            // adjustment to the steering wheel like its a drone following a
            // drift event": at LatGStart 1.0 a normal corner sat astride the
            // threshold and wound the roll in and out on every correction.
            // The roll is now a DRIFT cue and nothing else.
            Check(rollLimit == 0f, "a 1.3 g grip-limit corner does not roll the camera at all",
                  rollLimit.ToString("0.0"));
            float rollDrift = ChaseCamera.RollDegFor(1f * 30f * ChaseCamera.LatGScale);
            Check(rollDrift > 1.2f, "and a 1 rad/s drift at 30 m/s still leans the lens — the roll is a drift cue",
                  rollDrift.ToString("0.0"));

            Check(ChaseCamera.SpeedShakeDeg(17f, true) == 0f, "no road noise under 40 mph");
            Check(ChaseCamera.SpeedShakeDeg(44.7f, true) > 0.03f, "and some by 100 mph (it began at 105 until 2026-10-25)",
                  ChaseCamera.SpeedShakeDeg(44.7f, true));
            Check(ChaseCamera.SpeedShakeDeg(80f, true) <= 0.15f && ChaseCamera.SpeedShakeDeg(80f, true) >= 0.05f,
                  "road noise tops out around a tenth of a degree on tarmac — the car jerked at a quarter",
                  ChaseCamera.SpeedShakeDeg(80f, true));
            Check(ChaseCamera.SpeedShakeDeg(80f, false) <= 0.9f, "and at most 3x that on gravel",
                  ChaseCamera.SpeedShakeDeg(80f, false));
            Check(3.4f >= 10f * ChaseCamera.DefaultSpeedShakeDeg,
                  "an impact shake (3.4 deg) stays an order of magnitude over road noise");
            // THE CAR STAYS IN THE MIDDLE (2026-10-02, the owner over NFS Carbon
            // drift videos): whatever the follow's lag, the car's bearing from
            // the lens ends inside the hold, softly - and a lens already
            // square on the car is left alone.
            {
                Vector3 lens = Vector3.zero, carAt = new Vector3(0f, 0f, 6f);
                float Bearing(Quaternion r)
                {
                    Vector3 f = r * Vector3.forward; f.y = 0f;
                    return Vector3.SignedAngle(f, carAt - lens, Vector3.up);
                }
                var off = ChaseCamera.HoldCentre(Quaternion.Euler(8f, 40f, 0f), lens, carAt, ChaseCamera.CarCentreHoldDeg);
                var square = ChaseCamera.HoldCentre(Quaternion.Euler(8f, 0f, 0f), lens, carAt, ChaseCamera.CarCentreHoldDeg);
                Check(Mathf.Abs(Bearing(off)) <= ChaseCamera.CarCentreHoldDeg + 0.01f && Mathf.Abs(Bearing(square)) < 0.01f
                      && Mathf.Abs(off.eulerAngles.x - 8f) < 0.01f && ChaseCamera.CarCentreHoldDeg <= 8f,
                      "a lens 40 deg off the car is brought inside the centre hold (pitch kept); a square one is untouched",
                      Bearing(off).ToString("0.00") + " deg");
            }

            // ---- the speed blur: the owner's four speeds ---------------------
            // "30mph+ initiates very subtle blur, 60mph+ noticeable blur,
            // 100mph+ substantial blur, 140mph+ extreme blur", "a more
            // restricted tunnel vision of clearness". Bands, not the table's
            // own numbers: a retune inside a word's meaning passes, one that
            // changes which word applies does not.
            const float Mph = SpeedBlur.MpsPerMph;
            var at60 = SpeedBlur.LookFor(60f * Mph);
            var at100 = SpeedBlur.LookFor(100f * Mph);
            var at140 = SpeedBlur.LookFor(140f * Mph);
            Check(SpeedBlur.StrengthFor(0f) == 0f && SpeedBlur.StrengthFor(29f * Mph) == 0f,
                  "no blur under 30 mph — a car park never smears");
            Check(SpeedBlur.StrengthFor(33f * Mph) > 0f && SpeedBlur.StrengthFor(40f * Mph) <= 0.025f,
                  "30 mph+ BEGINS it, and very subtly", SpeedBlur.StrengthFor(40f * Mph).ToString("0.000") + " at 40");
            Check(at60.strength >= 0.05f && at60.strength <= 0.09f, "60 mph+ is noticeable", at60.strength.ToString("0.000"));
            Check(at100.strength >= 0.15f && at100.strength <= 0.22f, "100 mph+ is substantial", at100.strength.ToString("0.000"));
            Check(at140.strength >= 0.28f && at140.strength <= 0.40f, "140 mph+ is extreme", at140.strength.ToString("0.000"));
            Check(SpeedBlur.StrengthFor(250f * Mph) == at140.strength && SpeedBlur.MaxStrength == at140.strength,
                  "and that is the most it ever is — the smear never reaches half way to the focus");
            bool closesOneWay = true, hasRamp = true;
            var slower = SpeedBlur.LookFor(0f);
            for (int mph = 1; mph <= 200; mph++)
            {
                var now = SpeedBlur.LookFor(mph * Mph);
                if (now.strength < slower.strength - 1e-6f || now.inner > slower.inner + 1e-6f
                    || now.outer > slower.outer + 1e-6f) closesOneWay = false;
                if (now.outer < now.inner + 0.2f) hasRamp = false;
                slower = now;
            }
            Check(closesOneWay, "faster is never LESS smear and never a WIDER tunnel — tunnel vision closes one way");
            Check(hasRamp, "and the smear always has a ramp to come up over, never a hard ring round the tunnel");
            Check(at60.inner >= 0.4f && at140.inner <= 0.12f,
                  "the clear tunnel at 140 is a quarter of the one at 60",
                  at60.inner.ToString("0.00") + " -> " + at140.inner.ToString("0.00"));
            Check(Shader.Find(SpeedBlur.ShaderName) != null, "PSX/SpeedBlur compiles and is found");
            TestSpeedBlurOnEveryPipeline();
            TestSpeedBlurHudSplit();
            TestMotionLadderAndMask();
            TestHalationGlow();

            // ---- the headlights ---------------------------------------------
            Check(Shader.Find("PSX/Beam") != null, "PSX/Beam compiles and is found");
            // Nothing in any scene references PSX/Beam (CarLights makes its
            // material at runtime), so a player build would strip it and
            // Shader.Find would hand back null on the phone alone. The
            // always-included list is the only thing keeping it in.
            var gfx = System.IO.File.ReadAllText(
                System.IO.Path.Combine(Application.dataPath, "..", "ProjectSettings", "GraphicsSettings.asset"));
            Check(gfx.Contains("26c3a241d27b43d1a8b9585a3a9b7713"),
                  "PSX/Beam is in GraphicsSettings' always-included shaders");
            Check(CarLights.MaxLights == 16 && CarLights.LegacyLights == 8,
                  "sixteen headlight slots in the table (room for eight cars: CarLights.HeadCarsPC; four cars fill eight, as before)");
            Check(CarLights.BeamRange >= 60f && CarLights.BeamRange <= 100f,
                  "a halogen low beam reaches 60-100 m", CarLights.BeamRange);
            Check(CarLights.Halogen.r > CarLights.Halogen.g && CarLights.Halogen.g > CarLights.Halogen.b,
                  "the lamps are halogen-warm (r > g > b), not LED white");
            Check(CarLights.BeamOuterDeg > CarLights.BeamInnerDeg && CarLights.BeamOuterDeg <= 45f,
                  "the beam spreads wider than its core and under 45 degrees a side");

            // ---- the wind bed ---------------------------------------------
            var low = Resources.Load<AudioClip>(WindAudio.LowClipPath);
            var high = Resources.Load<AudioClip>(WindAudio.HighClipPath);
            Check(low != null && high != null, "both wind loops exist under Resources/Sfx (tools/gen_wind.mjs)");
            if (low != null) Check(low.length <= 3f && low.channels == 1, "wind_low is a short mono loop",
                                   low.length.ToString("0.00") + " s x" + low.channels);
            if (high != null) Check(high.length <= 3f && high.channels == 1, "wind_high is a short mono loop",
                                    high.length.ToString("0.00") + " s x" + high.channels);
            Check(WindAudio.LowGain(0f) == 0f, "no wind at rest");
            Check(WindAudio.LowGain(50f) > 0.25f, "the low bed is full at 180 km/h", WindAudio.LowGain(50f).ToString("0.00"));
            Check(WindAudio.HighGain(20f) == 0f, "the hiss has not arrived at 72 km/h");
            Check(WindAudio.HighGain(70f) > 0.2f, "and is full at 252 km/h", WindAudio.HighGain(70f).ToString("0.00"));
            Check(WindAudio.HighPitch(70f) > WindAudio.HighPitch(0f), "and pitches up with speed — the filter without a filter");

            // ---- the field cannot out-run the player on a straight ----------
            Check(AIDriver.TargetSpeedCap(1.05f, 56.7f) <= 56.7f * AIDriver.PlayerVmaxMargin + 1e-3f,
                  "a Miata's field is capped at 1.05x a Miata", AIDriver.TargetSpeedCap(1.05f, 56.7f).ToString("0.0"));
            Check(Mathf.Approximately(AIDriver.TargetSpeedCap(0.9f, 121.8f), 61.2f),
                  "and an XJR-9's at the AI's own 68 x skill", AIDriver.TargetSpeedCap(0.9f, 121.8f).ToString("0.0"));
            Check(AIDriver.TargetSpeedCap(1f, 0f) == 68f, "no player known, no player cap");

            // The opponent pool after the 1.15x vmax trim. Counted over the
            // WHOLE catalog at every tier: the trim must not starve the grid,
            // and the one car it does starve is known by name.
            int starvedTiers = 0, leaks = 0;
            var starvedCars = new HashSet<string>();
            foreach (var c in CarCatalog.All)
                for (int tier = 0; tier < 4; tier++)
                {
                    var pool = LifeRules.OpponentPool(c.price, c.topSpeedMps, tier, out bool trimmed);
                    if (!trimmed) { starvedTiers++; starvedCars.Add(c.name); continue; }
                    foreach (var o in pool)
                        if (o.topSpeedMps > c.topSpeedMps * LifeRules.OpponentVmaxCeiling + 1e-3f) leaks++;
                }
            Check(leaks == 0, "a trimmed pool holds nothing over 1.15x the player's top speed", leaks);
            Check(starvedCars.Count <= 1,
                  "the trimmed pool fills the grid for every catalog car at every tier but one",
                  starvedCars.Count + " starved (" + string.Join(", ", starvedCars) + ")");
            Check(starvedTiers <= 4, "and that one falls back to an untrimmed field rather than to no race",
                  starvedTiers + " car-tiers");

            // ---- handling: engine braking -----------------------------------
            var fd = FindSpec("RX-7 Type RS");
            float peak = fd != null ? CarController.PeakTorque(fd.curveNm) : 0f;
            Check(peak > 250f && peak < 350f, "the FD's stock peak is ~297 Nm", peak.ToString("0"));
            float lift = CarController.EngineBrakeTorque(peak, 0.66f, 0f,
                CarController.DefaultEngineBrakeFracIdle, CarController.DefaultEngineBrakeFracRedline);
            Check(lift > 120f && lift < 155f, "lift-off in third at 100 km/h drags ~138 Nm of crank (was 64)",
                  lift.ToString("0"));
            Check(CarController.EngineBrakeTorque(peak, 0.66f, 1f,
                      CarController.DefaultEngineBrakeFracIdle, CarController.DefaultEngineBrakeFracRedline) == 0f,
                  "and none with the pedal down");
            Check(CarController.DefaultEngineBrakeFracRedline < 0.7f,
                  "engine braking stays under MW's 0.7 — through tyres, not a script",
                  CarController.DefaultEngineBrakeFracRedline);
            float share = CarController.EngineBrakeRearCircleShare;
            float lateralKept = Mathf.Sqrt(1f - share * share);
            Check(share <= 0.5f && lateralKept >= 0.85f,
                  "and is fenced so the rear keeps at least 85% of its lateral grip on a lift",
                  (lateralKept * 100f).ToString("0") + "% at " + share);
            float smallestPeak = float.MaxValue;
            foreach (var c in CarCatalog.All)
            {
                float p = CarController.PeakTorque(c.curveNm);
                if (p > 0f && p < smallestPeak) smallestPeak = p;
            }
            Check(smallestPeak < 78f,
                  "the old flat 78 Nm at redline was MORE than the smallest catalog engine makes at all — "
                  + "why it is a fraction of the car's own peak now", smallestPeak.ToString("0") + " Nm");

            // ---- handling: downforce ---------------------------------------
            Check(CarController.DefaultDownforceWeightFraction == 0.7f,
                  "downforce at vmax is 70% of weight (was 35%)", CarController.DefaultDownforceWeightFraction);
            if (fd != null)
            {
                float df30 = CarController.DownforceFractionAt(CarController.DefaultDownforceWeightFraction, 30f, fd.topSpeedMps);
                float df50 = CarController.DownforceFractionAt(CarController.DefaultDownforceWeightFraction, 50f, fd.topSpeedMps);
                Check(df30 > 0.08f && df30 < 0.12f, "the FD carries ~10% of its weight at 30 m/s (was 5%)",
                      (df30 * 100f).ToString("0.0") + "%");
                // ~31% since 2026-09-21: the FD's stock top speed came down from
                // an inflated 81 m/s to GT4's 74.6, and the fraction is set AT
                // that speed. 27% before; the built-in FD sits at 42%.
                Check(df50 > 0.26f && df50 < 0.36f, "and ~31% at 50 m/s (was 13%)",
                      (df50 * 100f).ToString("0.0") + "%");
                // The lateral budget mu*g*(1 + df/W) and the damper's share of it.
                float budget50 = 1.25f * CarController.DefaultTireMuFront * (1f + df50);
                Check(0.45f / budget50 < 0.30f,
                      "so at 50 m/s the arcade damper is under 30% of the tyre budget (was 31%)",
                      (0.45f / budget50 * 100f).ToString("0") + "% of " + budget50.ToString("0.00") + " g");
            }
            float satDeg = 1.25f * CarController.DefaultTireMuFront / CarController.DefaultCorneringStiffness
                           * Mathf.Rad2Deg;
            Check(satDeg > 6f && satDeg < 7.5f,
                  "the front's saturation slip angle is still ~6.6 deg — downforce scales Fz and C alike, "
                  + "so steering lock is still not the lever", satDeg.ToString("0.0"));

            // ---- handling: the launch, the release, the lean, the lever -----
            Check(CarController.LaunchRPMFor(900f, 7200f, 1f) == 5200f, "a 7500 rpm car still launches at 5200");
            Check(CarController.LaunchRPMFor(700f, 4800f, 1f) < 4800f, "a 5000 rpm car launches under its upshift",
                  CarController.LaunchRPMFor(700f, 4800f, 1f));
            Check(CarController.LaunchRPMFor(900f, 7200f, 0f) == 900f, "and idles with no pedal");

            float r0 = PlayerCarInput.ReleaseRateAt(0f, PlayerCarInput.DefaultSteerReleaseRate);
            float r20 = PlayerCarInput.ReleaseRateAt(20f, PlayerCarInput.DefaultSteerReleaseRate);
            float r40 = PlayerCarInput.ReleaseRateAt(40f, PlayerCarInput.DefaultSteerReleaseRate);
            float r60 = PlayerCarInput.ReleaseRateAt(60f, PlayerCarInput.DefaultSteerReleaseRate);
            Check(Mathf.Approximately(r0, 1.5f) && Mathf.Approximately(r20, 3f) &&
                  Mathf.Approximately(r40, 4.5f) && r60 == r40,
                  "the wheel unwinds at 1.5 / 3.0 / 4.5 units/s at 0 / 20 / 40+ m/s",
                  r0.ToString("0.0") + " / " + r20.ToString("0.0") + " / " + r40.ToString("0.0"));
            bool underActuator = true;
            for (float v = 0f; v <= 60f; v += 1f)
            {
                float lockDeg = Mathf.Lerp(CarController.DefaultMaxSteerLowSpeedDeg,
                                           CarController.DefaultMaxSteerHighSpeedDeg,
                                           Mathf.Clamp01(v / CarController.DefaultSteerSpeedFalloff));
                float actuatorUnitsPerSec = CarController.DefaultSteerRateDeg / lockDeg;
                if (PlayerCarInput.ReleaseRateAt(v, PlayerCarInput.DefaultSteerReleaseRate) > actuatorUnitsPerSec)
                    underActuator = false;
            }
            Check(underActuator, "and the release is the slower of the two filters at every speed, "
                                 + "so the car never waits on the input");

            Check(CarBodyLean.RollDegFor(1f) < 0f &&
                  Mathf.Approximately(Mathf.Abs(CarBodyLean.RollDegFor(1f)), CarBodyLean.RollDegPerG),
                  "a 1 g left turn drops the right sill by the roll rate", CarBodyLean.RollDegFor(1f));
            // A FLOOR AS WELL AS A CEILING. The ceiling alone passed at 1.69
            // against 3.0 with 78% slack, so an edit that took the lean to a
            // fifth of a degree — or back to the amplitude the owner called
            // too aggressive — would sail through unchanged. The point of the
            // layer is that a drift READS from a chase camera.
            Check(Mathf.Abs(CarBodyLean.RollDegFor(1.3f)) >= 1.0f,
                  "a full-g corner still visibly leans the shell — the lean is a cue, not a rounding error",
                  Mathf.Abs(CarBodyLean.RollDegFor(1.3f)).ToString("0.00") + " deg");
            Check(Mathf.Abs(CarBodyLean.RollDegFor(5f)) <= 3f,
                  "and the render lean caps under 3 deg — the springs already roll the car",
                  CarBodyLean.RollDegFor(5f));
            Check(CarBodyLean.PitchDegFor(-1f) > 0f && CarBodyLean.PitchDegFor(1f) < 0f,
                  "braking dives the nose, throttle squats it");

            // ROLL-1222: the lean comes off the car's own suspension (BodyRoll).
            // Every catalogue car: no stage leans more than the one below, and
            // on a stock car a stiffer spring, a stiffer bar and a lower ride
            // each lean less, worn dampers settle later and lean no less.
            int stageOdd = 0, partOdd = 0, asked = 0;
            string oddName = "";
            foreach (var s in CarCatalog.All)
            {
                float prev = float.MaxValue;
                for (int k = 0; k <= CarTune.MaxStage; k++)
                {
                    float d = BodyRoll.Of(s, new CarTune.Stages { suspension = k }).DrawnDegPerG;
                    if (d > prev + 0.005f) { stageOdd++; oddName = s.name; }
                    prev = d;
                }
                if (s.IsBuiltToTune) continue;
                asked++;
                float stock = BodyRoll.Of(s, default).rollDegPerG;
                if (BodyRoll.Of(s, default, new CarSetup { springFront = 1f, springRear = 1f }).rollDegPerG >= stock ||
                    BodyRoll.Of(s, default, new CarSetup { arbFront = 1f, arbRear = 1f }).rollDegPerG >= stock ||
                    BodyRoll.Of(s, default, new CarSetup { rideHeight = -1f }).rollDegPerG >= stock) { partOdd++; oddName = s.name; }
            }
            Check(stageOdd == 0, "no car leans more on a better suspension stage", stageOdd + " " + oddName);
            Check(partOdd == 0, "a stiffer spring, a stiffer bar or a lower car leans less (" + asked + " road cars)", partOdd + " " + oddName);
            var sound = new BodyRoll.Chassis { massKg = 1400f, weightFront = 0.55f, wheelbase = 2.6f, trackF = 1.5f, trackR = 1.5f,
                springF = 30000f, springR = 28000f, barF = 12000f, barR = 8000f, damperF = 3000f, damperR = 2800f,
                cgOverRoad = 0.5f, inertiaRoll = 500f, inertiaPitch = 2100f };
            var worn = sound;
            float left = FaultCatalog.DamperMultOf("strut_wear");
            worn.damperF *= left; worn.damperR *= left;
            Check(BodyRoll.Of(worn).rollDamping < BodyRoll.Of(sound).rollDamping * 0.5f &&
                  Mathf.Approximately(BodyRoll.Of(worn).rollDegPerG, BodyRoll.Of(sound).rollDegPerG),
                  "worn struts take the damping out of the roll, not the springs", BodyRoll.Of(worn).rollDamping);

            Check(Mathf.Approximately(CarController.EbrakeKickScrub, 0.0275f),
                  "a handbrake kick scrubs 2.75% of speed at full steer and vmax", CarController.EbrakeKickScrub);
        }

        static CarSpec FindSpec(string namePart)
        {
            foreach (var c in CarCatalog.All)
                if (c.name.Contains(namePart)) return c;
            return null;
        }

        static CarSpec FindDrv(string drv)
        {
            foreach (var c in CarCatalog.All) if (c.drv == drv) return c;
            return null;
        }

        static void TestMarket()
        {
            Line("used-car market:");
            var s = LifeRules.SeedNewGame("TESTER", 25, 3);
            Check(s.cars.Count == 0, "the character seeds with NO car (lane picker follows)",
                  s.cars.Count);
            Check(s.creditScore >= 350 && s.creditScore <= 850,
                  "starting credit is in range", s.creditScore);
            Check(s.newspaper.Count > 0, "the classifieds have listings", s.newspaper.Count);

            var lanes = CarMarket.RollStartingLanes(s.basePay, s.creditScore);
            Check(lanes.Count >= 2, "starting lanes are offered", lanes.Count);
            foreach (var lane in lanes)
                Check(lane.spec != null && lane.price > 0,
                      "lane '" + lane.label + "' is a real car: " + lane.spec?.name +
                      " " + MenuKit.Money(lane.price));

            // The owner's starters: the 240SX and an EG Civic, every game, in
            // both roles over enough games, at different condition and mileage.
            int s13Rough = 0, s13Tidy = 0, egRough = 0, egTidy = 0, both = 0, rolls = 40;
            float odoLo = float.MaxValue, odoHi = 0f; int condLo = 101, condHi = -1;
            for (int r = 0; r < rolls; r++)
            {
                var ls = CarMarket.RollStartingLanes(s.basePay, s.creditScore);
                var bl = ls.Find(l => l.label == "BEATER");
                var ul = ls.Find(l => l.label == "USED, RELIABLE");
                string bk = bl != null ? CarModelLibrary.KeyFor(bl.spec) : null;
                string uk = ul != null ? CarModelLibrary.KeyFor(ul.spec) : null;
                if (CarMarket.StarterBodyOf(bk) == 0) s13Rough++; if (bk == "civic_eg") egRough++;
                if (CarMarket.StarterBodyOf(uk) == 0) s13Tidy++; if (uk == "civic_eg") egTidy++;
                int bf = CarMarket.StarterBodyOf(bk), uf = CarMarket.StarterBodyOf(uk);
                if (bf >= 0 && uf >= 0 && bf != uf) both++;
                foreach (var l in ls)
                {
                    if (l.label == "NEW, ON FINANCE") continue;
                    odoLo = Mathf.Min(odoLo, l.odoMiles); odoHi = Mathf.Max(odoHi, l.odoMiles);
                    condLo = Mathf.Min(condLo, l.cond); condHi = Mathf.Max(condHi, l.cond);
                }
            }
            Check(both == rolls, "every new game offers the 240SX `96 and an EG Civic as starters",
                  both + " of " + rolls);
            Check(s13Rough > 0 && s13Tidy > 0 && egRough > 0 && egTidy > 0,
                  "each turns up both rough (beater) and tidy (used)",
                  "240SX " + s13Rough + "/" + s13Tidy + ", Civic " + egRough + "/" + egTidy);
            Check(odoHi - odoLo > 50000f && condHi - condLo > 20,
                  "in varying condition and mileage",
                  "cond " + condLo + "-" + condHi + ", " + odoLo.ToString("N0") + "-" + odoHi.ToString("N0") + " mi");

            // H1287: picking a financed lane must not touch starting cash.
            var financed = lanes.Find(l => l.financed);
            if (financed != null)
            {
                int before = s.money;
                CarMarket.ApplyStartingLane(s, financed);
                Check(s.money == before, "a financed lane does NOT deduct savings (H1287)",
                      before + " -> " + s.money);
                Check(s.carLoans.Count == 1, "but the loan follows you", s.carLoans.Count);
                Check(s.carLoans[0].monthlyPayment > 0, "with a real monthly payment",
                      s.carLoans[0].monthlyPayment);
            }
            Check(s.cars.Count == 1 && !string.IsNullOrEmpty(s.activeCar),
                  "the chosen car is owned and active");
            var owned = s.ActiveCar;
            Check(owned.catalogPrice > 0, "the owned car carries its catalog price",
                  owned.catalogPrice);
            Check(CarCatalog.Get(owned.specId) != null, "and resolves back to a catalog spec");

            // A CAR TO TRADE FROM, WHICHEVER WAY THE LANES ROLLED.
            //
            // Everything below needs the player to already own one, and the
            // only thing that gave them one was the financed-lane branch above —
            // which is conditional, because RollStartingLanes builds its lanes
            // from price bands off a RANDOMISED basePay and creditScore
            // (LifeRules.SeedNewGame), and a low roll can leave those pools
            // empty. When that happened the buy made the first car rather than
            // the second and `s.cars[1]` threw, taking the whole suite's log
            // with it. Seed the fallback instead of hoping.
            if (s.cars.Count == 0) LifeRules.SeedFallbackCar(s);
            Check(s.cars.Count == 1, "a car to trade from", s.cars.Count);

            // Buying: cash path, garage cap, and the value model.
            // The classifieds are rolled from the whole catalog, so the first
            // listing can be a $741,000 exotic; the purse has to cover whatever
            // it is, or this checks the dice instead of the cash path.
            s.garageSlots = 2;
            s.money = 50000000;
            var listing = s.newspaper[0];
            var cash = CarMarket.FinanceOptions(s, listing)[0];
            string err = CarMarket.Buy(s, listing, cash);
            Check(err == null, "a cash purchase is accepted", err);
            Check(s.cars.Count == 2, "the car lands in the garage", s.cars.Count);
            Check(!s.newspaper.Contains(listing), "and leaves the classifieds");

            var third = s.newspaper.Count > 0 ? s.newspaper[0] : null;
            if (third != null)
            {
                string capped = CarMarket.Buy(s, third, CarMarket.FinanceOptions(s, third)[0]);
                Check(capped != null, "a full garage refuses the next purchase", capped);
            }

            // Selling: the last car is never sellable, and loans are paid off.
            int money0 = s.money;
            var toSell = s.cars[1];
            Check(CarMarket.QuickSell(s, toSell) == null, "quick-sell works with a spare car");
            Check(s.money > money0, "and pays out", s.money - money0);
            Check(CarMarket.QuickSell(s, s.cars[0]) != null, "the only car cannot be sold");

            // Value model: condition and mileage both have to bite.
            var a = s.cars[0];
            a.engine = a.tires = a.carHP = a.paint = 100f; a.odoMiles = 0f;
            int mint = CarMarket.CarValue(a);
            a.engine = a.tires = a.carHP = a.paint = 40f;
            int rough = CarMarket.CarValue(a);
            a.odoMiles = 150000f;
            int roughHighMiles = CarMarket.CarValue(a);
            Check(mint > rough && rough > roughHighMiles,
                  "value falls with condition, then with mileage",
                  mint + " > " + rough + " > " + roughHighMiles);

            // Depreciation model (starting lanes only) must actually depreciate.
            int fresh = CarMarket.DepreciatedPrice(30000, 1998, 1999, 100f, 12000f);
            int old = CarMarket.DepreciatedPrice(30000, 1985, 1999, 60f, 180000f);
            Check(fresh < 30000 && old < fresh, "depreciation compounds with age",
                  fresh + " vs " + old);

            // Loan amortization sanity: paying monthly*months must exceed principal.
            int pay = CarMarket.LoanPayment(10000f, 0.105f, 48);
            Check(pay * 48 > 10000, "a loan costs more than the principal", pay + "/mo");
            Check(CarMarket.LoanPayment(1200f, 0f, 12) == 100, "0% APR splits evenly");
        }

        /// <summary>
        /// The salvage yard. Four things worth asserting, and they are the four
        /// that would break silently:
        ///
        ///   * the shelves stock, stay inside their slot counts, and do not
        ///     double up within a shelf;
        ///   * the three CLOCKS are actually three — a yard whose shelves all
        ///     expire together is one shelf drawn three times, and nothing on
        ///     screen would say so;
        ///   * a purchase queues a real job that a rollover actually installs,
        ///     which is the whole join between this and the rest of the game;
        ///   * the fault risk rides the JOB rather than firing at the till.
        /// </summary>
        static void TestJunkyard()
        {
            Line("salvage yard:");
            if (!CarCatalog.Ready) { Check(false, "catalog loaded"); return; }

            var s = LifeRules.SeedNewGame("TESTER", 25, 3);
            // A CATALOG car, not SeedFallbackCar's RX-7. The fallback is the one
            // car in the game written by hand rather than baked, so its specId
            // is empty and CarCatalog.Get hands back null — which silently
            // skipped every hardware assertion below on the first two runs of
            // this test. A quote that cannot be taken proves nothing.
            var testCar = CarMarket.MakeOwnedCar(s, CarCatalog.All[0], 70, 60000f, 9000);
            s.activeCar = testCar.id;
            Check(s.junkyard.Count > 0, "a new career opens onto a stocked yard",
                  s.junkyard.Count);

            int slotTotal = 0;
            for (int sh = 0; sh < Junkyard.ShelfNames.Length; sh++)
            {
                var shelf = (Junkyard.Shelf)sh;
                var rows = Junkyard.OnShelf(s, shelf);
                slotTotal += Junkyard.SlotsOn(shelf);
                Check(rows.Count == Junkyard.SlotsOn(shelf),
                      "'" + Junkyard.ShelfNames[sh] + "' fills its slots",
                      rows.Count + "/" + Junkyard.SlotsOn(shelf));
                var seen = new System.Collections.Generic.HashSet<string>();
                bool dupe = false;
                foreach (var p in rows) if (!seen.Add(p.label)) dupe = true;
                Check(!dupe, "  and holds no two of the same part");
            }
            Check(s.junkyard.Count == slotTotal, "the yard is exactly its shelves",
                  s.junkyard.Count + "/" + slotTotal);

            // The three clocks. Compared as MINIMA rather than averages: the
            // bin's longest life still has to be shorter than the back lot's
            // shortest, which is what makes them different shelves.
            int binMax = 0, weekMin = int.MaxValue, weekMax = 0, lotMin = int.MaxValue;
            foreach (var p in s.junkyard)
            {
                int life = p.expiresDay - s.day;
                if (p.shelf == (int)Junkyard.Shelf.Bin) binMax = Mathf.Max(binMax, life);
                else if (p.shelf == (int)Junkyard.Shelf.Week)
                { weekMin = Mathf.Min(weekMin, life); weekMax = Mathf.Max(weekMax, life); }
                else lotMin = Mathf.Min(lotMin, life);
            }
            Check(binMax < weekMin, "the bin turns over faster than the week's pulls",
                  binMax + "d vs " + weekMin + "d");
            Check(weekMax < lotMin, "and the week's pulls faster than the back lot",
                  weekMax + "d vs " + lotMin + "d");

            // Grade drives price, restoration and risk, all in the same
            // direction. Checked on one part rather than on the shelf, because
            // the shelf is random and the relationship is not.
            Check(Junkyard.EffectiveAdd(20, 100) > Junkyard.EffectiveAdd(20, 25),
                  "a clean pull restores more than a scrap one",
                  Junkyard.EffectiveAdd(20, 100) + " vs " + Junkyard.EffectiveAdd(20, 25));
            Check(Junkyard.FaultRisk(90) == 0 && Junkyard.FaultRisk(25) > 0,
                  "and only a rough one can bring something with it",
                  Junkyard.FaultRisk(90) + " / " + Junkyard.FaultRisk(25));
            Check(Junkyard.CarMult(CarCatalog.All[0]) <= 1.8f,
                  "the yard's car multiplier is capped well under the shop's 3.5x",
                  Junkyard.CarMult(CarCatalog.All[0]));

            // Buying: it has to leave the shelf, cost money, and land as a job
            // that a rollover installs. A part that vanished into a receipt is
            // the failure this exists to catch.
            var car = s.ActiveCar;
            car.engine = 40f;
            var spec = CarCatalog.Get(car.specId);
            YardPart svc = null;
            foreach (var p in s.junkyard)
                if (!p.IsUpgrade && p.stat == "engine") { svc = p; break; }
            if (svc == null) { Check(false, "the yard offers an engine part to buy"); return; }

            s.money = 50000;
            int before = s.money, shelfBefore = s.junkyard.Count;
            var quote = Junkyard.GetQuote(s, car, spec, svc);
            Check(quote.available, "an engine part quotes for the active car",
                  quote.blockedReason);
            string err = Junkyard.Buy(s, car, spec, svc);
            Check(err == null, "and can be bought", err);
            Check(s.money < before, "  it costs money", before + " -> " + s.money);
            Check(s.junkyard.Count == shelfBefore - 1, "  it leaves the shelf");
            var job = s.pendingParts.Find(p => p.label == svc.label);
            Check(job != null, "  and lands as a job in the queue");
            if (job != null)
            {
                Check(job.readyDay > s.day, "  that takes real days", job.readyDay - s.day);
                Check(job.junkRisk == Junkyard.FaultRisk(svc.grade),
                      "  carrying its own fault risk to install day", job.junkRisk);
            }

            // The mechanic must not sweep it. A booked repair is an appointment
            // and cancelling it is a favour; a bought part is a part.
            if (job != null)
            {
                LifeRules.BuyService(s, car, 0);          // OIL CHANGE, engine lane
                Check(s.pendingParts.Contains(job),
                      "an oil change does not void a paid-for yard part");
            }

            // A second engine part must be refused while the first is queued —
            // the same one-job-per-lane rule the mechanic bench keeps.
            YardPart second = null;
            foreach (var p in s.junkyard)
                if (!p.IsUpgrade && p.stat == "engine") { second = p; break; }
            if (second != null)
                Check(!Junkyard.GetQuote(s, car, spec, second).available,
                      "a second job on the same lane is refused while one is booked");

            // Roll forward to install day. The condition has to actually move,
            // which is the join between the shelf and the car.
            // SleepUntilMorning, not Sleep: Sleep steps ONE activity slot and
            // only rolls the day from the last one, so a loop of it advances
            // the calendar a third as fast as it reads — and the back lot's
            // parts take five days, which a twelve-nap loop would never reach.
            float engineBefore = car.engine;
            for (int guard = 0; guard < 10 && s.pendingParts.Count > 0; guard++)
                LifeRules.SleepUntilMorning(s);
            Check(car.engine > engineBefore, "sleeping until it is fitted raises the lane",
                  engineBefore + " -> " + car.engine);

            // Hardware: quoted against the car's NEXT stage, and refused
            // outright when the car has already outgrown the pull.
            Check(spec != null, "the test car resolves to a catalog spec");
            if (spec != null)
            {
                var hw = new YardPart
                {
                    shelf = (int)Junkyard.Shelf.Week,
                    label = "TEST HARDWARE",
                    grade = 80,
                    upgradeKind = Upgrades.UpgradeKindKey(Upgrades.Kind.Tires),
                    maxStage = 1,
                    stat = "engine",
                    expiresDay = s.day + 5,
                };
                s.junkyard.Add(hw);
                s.mechSkill = 100f;
                var q1 = Junkyard.GetQuote(s, car, spec, hw);
                var plan = Upgrades.NextStagePlan(s, car, spec, Upgrades.Kind.Tires);
                Check(q1.available && q1.stage == 1, "a stage-1 pull quotes stage 1",
                      q1.available ? (object)q1.stage : q1.blockedReason);
                Check(q1.price < plan.diyPrice, "  and undercuts building it new",
                      q1.price + " vs " + plan.diyPrice);

                Upgrades.SetStage(car, Upgrades.Kind.Tires, 2);
                Check(!Junkyard.GetQuote(s, car, spec, hw).available,
                      "  but a car past it is told so rather than sold it",
                      Junkyard.GetQuote(s, car, spec, hw).blockedReason);
            }
        }

        // ---------------------------------------------------------------
        // P2: the field the player actually races.

        static void TestRaceField()
        {
            Line("race field:");
            var s = LifeRules.SeedNewGame("TESTER", 25, 3);
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar;

            RaceHandoff.ClearAll();
            Check(LifeRules.FillOpponentField(s), "a field is chosen for the seeded car");
            var ids = (RaceHandoff.OpponentSpecIds ?? "").Split(';');
            var skills = (RaceHandoff.OpponentSkills ?? "").Split(';');
            Check(ids.Length >= LifeRules.FieldOpponentsMin && ids.Length <= LifeRules.FieldOpponents,
                  "the grid fills to " + LifeRules.FieldOpponentsMin + "-" + LifeRules.FieldOpponents, ids.Length);
            Check(skills.Length == ids.Length, "skills are parallel to ids", skills.Length);

            int unresolved = 0, dupes = 0;
            var seen = new HashSet<string>();
            float cheapest = float.MaxValue, dearest = 0f;
            foreach (var id in ids)
            {
                var spec = CarCatalog.Get(id);
                if (spec == null) { unresolved++; continue; }
                if (!seen.Add(id)) dupes++;
                cheapest = Mathf.Min(cheapest, spec.price);
                dearest = Mathf.Max(dearest, spec.price);
            }
            Check(unresolved == 0, "every opponent id resolves to a catalog car", unresolved);
            Check(dupes == 0, "and no car shows up twice", dupes);
            Check(cheapest > car.catalogPrice * 0.3f && dearest < car.catalogPrice * 4f,
                  "the field is priced near the player's car",
                  MenuKit.Money((int)cheapest) + "-" + MenuKit.Money((int)dearest) +
                  " vs " + MenuKit.Money(car.catalogPrice));

            foreach (var sk in skills)
            {
                float.TryParse(sk, System.Globalization.NumberStyles.Float,
                               System.Globalization.CultureInfo.InvariantCulture, out float v);
                Check(v >= 0.80f && v <= 1.05f, "skill " + sk + " is in AIDriver's range");
            }

            // Reputation should raise the company the player keeps. Sampled
            // rather than compared once: the band overlaps between tiers by
            // design, so a single draw proves nothing either way.
            float lowRep = MeanFieldPrice(s, 0f, 12);
            float highRep = MeanFieldPrice(s, 90f, 12);
            Check(highRep > lowRep, "a high-rep field averages further up the catalog",
                  MenuKit.Money((int)lowRep) + " -> " + MenuKit.Money((int)highRep));

            // NINE HARD HITS COST PANELS AND NOTHING ELSE. There used to be an
            // at-fault incident tally beside the repair bill, feeding a BILLS
            // row and an insurance multiplier that was never built. Cut at the
            // owner's ask -- "the player is punished enough by repairing
            // damages to their car" -- so what a crash costs is the crash.
            RaceHandoff.ClearAll();
            car.fuel = 100f;
            float hpBeforeHits = car.carHP;
            RaceHandoff.ResultReady = true;
            RaceHandoff.CarId = car.id;
            RaceHandoff.MetersDriven = 3f * 1168f;
            RaceHandoff.FinishPos = 2;
            RaceHandoff.FieldSize = 4;
            RaceHandoff.HardHits = 9;
            RaceHandoff.DamageScore = 60f;
            LifeRules.ApplyRaceResult(s);
            Check(car.carHP < hpBeforeHits,
                  "a race full of hard hits still costs bodywork",
                  hpBeforeHits.ToString("0") + " -> " + car.carHP.ToString("0"));
        }

        /// <summary>Average catalog price of a field drawn at a given rep.</summary>
        static float MeanFieldPrice(LifeState s, float rep, int samples)
        {
            float repWas = s.streetRep;
            s.streetRep = rep;
            float total = 0f; int n = 0;
            for (int i = 0; i < samples; i++)
            {
                RaceHandoff.ClearAll();
                if (!LifeRules.FillOpponentField(s)) continue;
                foreach (var id in RaceHandoff.OpponentSpecIds.Split(';'))
                {
                    var spec = CarCatalog.Get(id);
                    if (spec != null) { total += spec.price; n++; }
                }
            }
            s.streetRep = repWas;
            RaceHandoff.ClearAll();
            return n > 0 ? total / n : 0f;
        }

        // ---------------------------------------------------------------
        // L4: the blacklist ladder — an ORDER with the player in it.
        //
        // The thing worth asserting is not that a challenge works: it is that
        // the board can only ever be moved by a race. Every rung the player
        // gains or loses in here is traced back to legs raced, forfeited or
        // walked out on, because a ladder that can shuffle by any other means
        // is a ladder whose rank means nothing.

        static void TestBlacklist()
        {
            Line("blacklist:");
            Check(Blacklist.Rivals.Length == 10, "ten rivals", Blacklist.Rivals.Length);
            Check(Blacklist.BoardSize == 11, "eleven names on the board — the player is one of them",
                  Blacklist.BoardSize);

            int unresolved = 0;
            float prevSkill = 0f;
            bool skillAscends = true;
            for (int start = 10; start >= 1; start--)
            {
                var r = RivalByStart(start);
                if (r == null) { unresolved++; continue; }
                if (Blacklist.ResolveCar(r) == null) unresolved++;
                if (r.skill < prevSkill) skillAscends = false;
                prevSkill = r.skill;
            }
            Check(unresolved == 0, "every rival resolves a signature car from the catalog",
                  unresolved + " unresolved");
            // Worth printing: the roster is name patterns against a baked
            // catalog, so a re-bake can silently hand a rival a different car.
            for (int start = 10; start >= 1; start--)
            {
                var r = RivalByStart(start);
                var rc = Blacklist.ResolveCar(r);
                Line("  ..   #" + start + " " + r.alias.PadRight(9) + " skill " +
                     r.skill.ToString("0.00") + "  " +
                     (rc != null ? rc.name + " (" + rc.hp + "hp " + rc.drv + ", " +
                                   MenuKit.Money(rc.price) + ")" : "UNRESOLVED"));
            }
            // Skill travels with the NAME now, so it has to climb with the
            // START order or a fresh board is not a ladder at all.
            Check(skillAscends, "AI skill climbs from the bottom rung to the top");

            // ---- a fresh board -------------------------------------------
            var s = LifeRules.SeedNewGame("TESTER", 25, 0);
            LifeRules.SeedFallbackCar(s);
            var board = Blacklist.Board(s);
            Check(board.Count == 11, "a new career opens onto eleven rungs", board.Count);
            Check(Blacklist.PlayerRank(s) == 11, "and the player is on the bottom one",
                  Blacklist.PlayerRank(s));
            Check(Blacklist.Below(s) == null, "nobody is below a beginner, so nobody calls them out");
            Check(Blacklist.Above(s) != null && Blacklist.Above(s).alias == "JUICE",
                  "the entry rival is the one rung up");
            Check(Blacklist.AliasAt(s, 1) == "CALLAHAN", "and the boss is still #1");

            // The board repairs itself: a save that lost a name gets it back
            // rather than leaving somebody with no rank at all.
            s.blBoard.RemoveAt(3);
            s.blBoard.Add(new RankEntry { alias = "JUICE" });     // a duplicate, too
            Check(Blacklist.Board(s).Count == 11, "a damaged board is repaired to eleven",
                  Blacklist.Board(s).Count);
            Check(Blacklist.RankOf(s, "JUICE") > 0 && Blacklist.PlayerRank(s) > 0,
                  "with every name on it exactly once");
            Blacklist.SeedBoard(s);

            // ---- the invitation (owner, 2026-10-31) ------------------------
            Check(!s.blInvited && !Blacklist.CanChallengeUp(s) && Blacklist.OpenRival(s) == null,
                  "a new career is not on the list: no call-outs, no rival at the meet");
            Check(Blacklist.CheckInvite(s) == null && !s.blInvited, "and no rep is no invitation");
            s.streetRep = Blacklist.InviteRep;
            string inv = Blacklist.CheckInvite(s);
            Check(inv != null && s.blInvited && s.mail.Exists(m => m.subject == inv),
                  "KNOWN rep gets the invitation, in the mail", inv);
            Check(Blacklist.CheckInvite(s) == null, "and it is only sent once");
            s.streetRep = 0f;

            // ---- who names the road (owner, 2026-10-31) --------------------
            s.blIncomingReadyDay = 0;
            Blacklist.ChallengeUp(s);
            var series = s.blChallenge;
            Check(!series.yourPick && TrackCatalog.Offered(series.trackIndex),
                  "calling a rival out: the challenged rival names the first road",
                  series.trackIndex >= 0 ? TrackCatalog.At(series.trackIndex).id : "-1");
            int road1 = series.trackIndex;
            Blacklist.BeginLeg(s);
            Blacklist.RecordLeg(s, "JUICE", true);
            Check(!series.yourPick && TrackCatalog.Offered(series.trackIndex) && series.trackIndex != road1,
                  "the rival lost race 1, so they name race 2 - and not the same road",
                  series.trackIndex >= 0 ? TrackCatalog.At(series.trackIndex).id : "-1");
            Blacklist.BeginLeg(s);
            Blacklist.RecordLeg(s, "JUICE", false);
            Check(series.yourPick && Blacklist.AwaitingYourPick(s) && series.trackIndex < 0,
                  "the player lost race 2, so race 3 is theirs to name");
            Check(!Blacklist.PickRoad(s, road1) && !Blacklist.RoadChoices(s).Contains(road1),
                  "a road this series already raced cannot be named again");
            int twin = Blacklist.TwinOf(road1);
            Check(twin < 0 || Blacklist.RoadChoices(s).Contains(twin),
                  "but its reverse can", twin >= 0 ? TrackCatalog.At(twin).id : "no twin");
            var free = Blacklist.RoadChoices(s);
            Check(free.Count > 0 && Blacklist.PickRoad(s, free[0]) && series.trackIndex == free[0] &&
                  !Blacklist.AwaitingYourPick(s), "the player names it");
            Blacklist.Decline(s);
            s.blChallenge = new RankChallenge();
            s.blRematchAlias = ""; s.blRematchDay = 0;
            Blacklist.SeedBoard(s);

            // ---- opening a series ----------------------------------------
            Check(Blacklist.CanChallengeUp(s), "the rung above can be called out");
            string head = Blacklist.ChallengeUp(s);
            Check(head != null && s.blChallenge.Live, "the call-out opens a series", head);
            Check(s.blChallenge.alias == "JUICE" && !s.blChallenge.incoming,
                  "against the name above, outgoing");
            Check(s.blChallenge.deadlineDay == s.day + Blacklist.ChallengeDays,
                  "with a deadline on it", s.blChallenge.deadlineDay - s.day);
            Check(!Blacklist.CanChallengeUp(s), "and a second call-out is refused while it runs");

            // ---- best of three -------------------------------------------
            Blacklist.RecordLeg(s, "JUICE", true);
            Check(Blacklist.PlayerRank(s) == 11, "one win does not take the rank",
                  Blacklist.PlayerRank(s));
            Check(s.blChallenge.Live, "the series is still open at 1-0");
            Blacklist.RecordLeg(s, "JUICE", false);
            Check(s.blChallenge.Live && s.blChallenge.LegNumber == 3,
                  "1-1 goes to a decider");
            float rep0 = s.streetRep; int money0 = s.money;
            Blacklist.RecordLeg(s, "JUICE", true);
            Check(!s.blChallenge.Live, "winning two of three settles it");
            Check(Blacklist.PlayerRank(s) == 10, "and the player takes the rank",
                  Blacklist.PlayerRank(s));
            Check(Blacklist.RankOf(s, "JUICE") == 11, "the name they beat drops to theirs",
                  Blacklist.RankOf(s, "JUICE"));
            Check(s.streetRep > rep0, "taking a rank pays rep", s.streetRep - rep0);
            Check(s.money > money0, "and a purse", s.money - money0);
            var me = Blacklist.EntryOf(s, Blacklist.PlayerKey);
            Check(me.wins == 2 && me.losses == 1, "the record counts legs, not series",
                  me.wins + "W " + me.losses + "L");

            // ---- losing a call-out you made costs the legs, not the rank ---
            Blacklist.SeedBoard(s);
            var boardBefore = Blacklist.PlayerRank(s);
            s.blChallenge = new RankChallenge();
            s.blRematchAlias = ""; s.blRematchDay = 0;
            Blacklist.ChallengeUp(s);
            Blacklist.RecordLeg(s, "JUICE", false);
            Blacklist.RecordLeg(s, "JUICE", false);
            Check(!s.blChallenge.Live, "losing two of three settles it too");
            Check(Blacklist.PlayerRank(s) == boardBefore,
                  "a call-out you lose costs you nothing but the races",
                  Blacklist.PlayerRank(s));
            Check(s.blRematchAlias == "JUICE" && s.blRematchDay > s.day,
                  "and they will not take your call for a couple of days");
            Check(!Blacklist.CanChallengeUp(s), "which is what the board says when you ask");

            // ---- THE OWNER'S RULE: a race you do not run is a race you lose --
            s.blRematchDay = 0;
            s.blChallenge = new RankChallenge();
            int juiceWas = Blacklist.EntryOf(s, "JUICE").wins;
            Blacklist.ChallengeUp(s);
            string declined = Blacklist.Decline(s);
            Check(!s.blChallenge.Live, "walking away ends the series", declined);
            // EXACTLY the races it took to settle it. Forfeit walks the legs
            // one at a time and the second one ends the fight; a stale
            // reference that still read Live scored the third into a series
            // that was over, which resolved it twice and swapped the board
            // back — the rank handed straight back to whoever had just lost it.
            Check(Blacklist.EntryOf(s, "JUICE").wins == juiceWas + Blacklist.LegsToWin,
                  "and hands them the races that settled it, and not one more",
                  Blacklist.EntryOf(s, "JUICE").wins - juiceWas);

            // The same rule pointed the other way: an INCOMING call-out that is
            // declined is a rank handed over without a wheel being turned.
            Blacklist.SeedBoard(s);
            // Put the player one rung up so somebody is standing below them.
            var b2 = Blacklist.Board(s);
            var mine = b2[b2.Count - 1]; b2.RemoveAt(b2.Count - 1); b2.Insert(b2.Count - 1, mine);
            Check(Blacklist.PlayerRank(s) == 10 && Blacklist.Below(s) != null,
                  "the player has somebody below them", Blacklist.PlayerRank(s));
            s.blChallenge = new RankChallenge();
            string knock = Blacklist.ChallengeDown(s);
            Check(knock != null && s.blChallenge.Live && s.blChallenge.incoming,
                  "the rung below can call the player out", knock);
            Check(s.mail.Exists(m => m.expiresDay == s.blChallenge.deadlineDay),
                  "and it lands in the mail with the deadline on it");
            Check(s.blChallenge.yourPick && Blacklist.AwaitingYourPick(s),
                  "called out, the player names the first road");
            Blacklist.Decline(s);
            Check(Blacklist.PlayerRank(s) == 11,
                  "declining hands over the rank", Blacklist.PlayerRank(s));

            // Missing it does exactly the same thing. This is the deadline
            // path rather than the button, and it must not be gentler.
            Blacklist.SeedBoard(s);
            b2 = Blacklist.Board(s);
            mine = b2[b2.Count - 1]; b2.RemoveAt(b2.Count - 1); b2.Insert(b2.Count - 1, mine);
            s.blChallenge = new RankChallenge();
            Blacklist.ChallengeDown(s);
            s.day = s.blChallenge.deadlineDay + 1;
            Blacklist.TickLadder(s);
            Check(!s.blChallenge.Live && Blacklist.PlayerRank(s) == 11,
                  "a call-out that runs out of days is a call-out you lost",
                  Blacklist.PlayerRank(s));

            // And so does walking out of a race that had already started.
            Blacklist.SeedBoard(s);
            s.blChallenge = new RankChallenge();
            s.blRematchAlias = ""; s.blRematchDay = 0;
            Blacklist.ChallengeUp(s);
            Blacklist.BeginLeg(s);
            Check(s.blChallenge.legInFlight, "a launched leg is committed at the start line");
            string walk = Blacklist.SweepInFlight(s);
            Check(walk != null && s.blChallenge.themLegs == 1,
                  "coming home without a result loses that race", walk);
            Check(Blacklist.SweepInFlight(s) == null, "and it is only counted once");

            // ---- the board moves on its own -------------------------------
            Blacklist.SeedBoard(s);
            s.blChallenge = new RankChallenge();
            s.blNews.Clear();
            string order0 = OrderOf(s);
            for (int i = 0; i < 60; i++) Blacklist.TickLadder(s);
            Check(OrderOf(s) != order0, "the ten of them shuffle themselves over two months");
            Check(s.blNews.Count > 0, "and say so on the board", s.blNews.Count);
            Check(Blacklist.Board(s).Count == 11, "without anybody falling off it");
            Line("  ..   " + OrderOf(s));

            // The player's row is a WALL: nothing may pass it without racing
            // them. Stood in the MIDDLE of the board — the only place the
            // question can be asked, since nobody can climb past somebody
            // standing on the bottom rung — sixty nights of churn must leave
            // them exactly where they were.
            Blacklist.SeedBoard(s);
            s.blChallenge = new RankChallenge();
            var mid = Blacklist.Board(s);
            var row = mid[mid.Count - 1]; mid.RemoveAt(mid.Count - 1); mid.Insert(5, row);
            Check(Blacklist.PlayerRank(s) == 6, "stand the player mid-board",
                  Blacklist.PlayerRank(s));
            s.blIncomingReadyDay = s.day + 9999;   // no knocks: this is the sim only
            bool stayed = true;
            string wallAbove = AliasesAbovePlayer(s);
            for (int i = 0; i < 60; i++)
            {
                Blacklist.TickLadder(s);
                if (Blacklist.PlayerRank(s) != 6) stayed = false;
            }
            Check(stayed, "nobody climbs past the player without racing them");
            // The names above can reorder themselves all they like — that is
            // the churn working. What they cannot do is CHANGE SIDES, so the
            // set of them is the thing that must not move.
            Check(AliasesAbovePlayer(s) == wallAbove,
                  "and the five names above stay above: nobody changes sides",
                  AliasesAbovePlayer(s));
            s.blIncomingReadyDay = 0;

            // Odds are fenced: an upset has to stay possible or the order
            // freezes into the roster's own list and the board is furniture.
            Check(Blacklist.LegOdds(0.90f, 1.05f) >= 0.25f &&
                  Blacklist.LegOdds(1.05f, 0.90f) <= 0.75f,
                  "leg odds stay inside the fence",
                  Blacklist.LegOdds(0.90f, 1.05f).ToString("0.00"));

            // ---- the race half -------------------------------------------
            // The challenge field is 1v1 in the rival's car.
            Blacklist.SeedBoard(s);
            s.blChallenge = new RankChallenge();
            s.blRematchAlias = ""; s.blRematchDay = 0;
            var up = Blacklist.Above(s);
            RaceHandoff.ClearAll();
            Check(LifeRules.FillRivalField(up), "the challenge field builds");
            Check(!RaceHandoff.OpponentSpecIds.Contains(";"),
                  "a challenge is 1v1", RaceHandoff.OpponentSpecIds);
            Check(CarCatalog.Get(RaceHandoff.OpponentSpecIds) != null,
                  "against a real catalog car: " + Blacklist.CarName(up));

            // A challenge must not spend the daily purse race, but must still
            // reset the rep-decay clock — and it banks ONE LEG, by NAME.
            Blacklist.ChallengeUp(s);
            var car = s.ActiveCar;
            car.fuel = 100f;
            s.lastRaceDay = 0; s.lastAnyRaceDay = 0;
            RaceHandoff.ResultReady = true;
            RaceHandoff.CarId = car.id;
            RaceHandoff.MetersDriven = 3f * 1168f;
            RaceHandoff.FinishPos = 1;
            RaceHandoff.FieldSize = 2;
            RaceHandoff.RivalRank = Blacklist.StakeRank(s);
            RaceHandoff.RivalAlias = up.alias;
            RaceHandoff.PurseWin = Blacklist.Purse(RaceHandoff.RivalRank);
            money0 = s.money;
            int rankBefore = Blacklist.PlayerRank(s);
            LifeRules.ApplyRaceResult(s);
            Check(s.blChallenge.youLegs == 1, "the apply-back banks one leg",
                  s.blChallenge.youLegs);
            Check(Blacklist.PlayerRank(s) == rankBefore,
                  "one race does not move the board", Blacklist.PlayerRank(s));
            Check(s.lastRaceDay == 0, "a challenge does not burn the daily race", s.lastRaceDay);
            Check(s.lastAnyRaceDay == s.day, "but does reset the rep-decay clock",
                  s.lastAnyRaceDay + " vs day " + s.day);
            Check(s.money > money0, "and pays its purse", s.money - money0);
            RaceHandoff.ClearAll();

            // ---- the v14 migration ---------------------------------------
            // An existing career stands where it fought to: above every name
            // it had beaten, below every name it had not.
            var old = LifeRules.SeedNewGame("MIGRANT", 25, 0);
            LifeRules.SeedFallbackCar(old);
            old.saveVersion = 13;
            old.blBoard = new System.Collections.Generic.List<RankEntry>();
            old.blDefeated = new System.Collections.Generic.List<int> { 10, 9, 8 };
            LifeSimManager.Migrate(old);
            Check(Blacklist.PlayerRank(old) == 8,
                  "a career that had taken three names comes back at #8",
                  Blacklist.PlayerRank(old));
            Check(Blacklist.RankOf(old, "DEACON") == 9 && Blacklist.RankOf(old, "JUICE") == 11,
                  "with the names it beat below it");
            Check(!old.blChallenge.Live, "and nothing hanging over it");
        }

        /// <summary>The rival who STARTS on a rung. Ranks move now, so the
        /// roster's own order is the only fixed thing to walk.</summary>
        static BlacklistRival RivalByStart(int startRank)
        {
            foreach (var r in Blacklist.Rivals) if (r.startRank == startRank) return r;
            return null;
        }

        /// <summary>Who is above the player, SORTED — the set rather than the
        /// order, because the order up there is supposed to change.</summary>
        static string AliasesAbovePlayer(LifeState s)
        {
            var names = new List<string>();
            foreach (var e in Blacklist.Board(s))
            {
                if (e.IsPlayer) break;
                names.Add(e.alias);
            }
            names.Sort();
            return string.Join(" ", names.ToArray());
        }

        /// <summary>The board as one line, for printing and for comparing.</summary>
        static string OrderOf(LifeState s)
        {
            var sb = new StringBuilder();
            foreach (var e in Blacklist.Board(s))
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(e.IsPlayer ? "[YOU]" : e.alias);
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------
        //  The debug bench: any fault, any part, onto the car being driven
        // ---------------------------------------------------------------
        /// <summary>
        /// The bench is a test instrument, so the thing to pin is that it does
        /// not LIE: that "any fault" is every fault, that a row promising
        /// something to feel delivers it, that a change made at the wheel
        /// reaches the physics by the same road a scene load takes — and,
        /// above all, that taking everything back off leaves the stock car to
        /// the last decimal. A bench that leaves residue corrupts every test
        /// run after it, and nothing on screen would ever say so.
        /// </summary>
        /// <summary>
        /// Drive side as a SPEC, and the debug career's pick (owner,
        /// 2026-10-16: "RHD and LHD should be a spec shown when viewing/
        /// inspecting the car. In Debug mode, option to choose RHD or LHD
        /// should be an option if there is a choice"). The words the menus
        /// print are the CSV's own; only a debug career, and only on a car
        /// whose real counterpart was sold both ways, can move the wheel; and
        /// when the bench moves it, the live car's cockpit moves with it.
        /// </summary>
        static void TestDriveSideSpec()
        {
            Line("drive side as a spec + the debug pick:");
            if (!CarCatalog.Ready) { Check(false, "catalog loaded for the drive-side checks"); return; }
            const string R32 = "nissan_skyline_gt_r__r32___89", S14 = "nissan_240sx__s14___96",
                         EG = "honda_civic_sir_ii__eg___91";
            var ta = Resources.Load<TextAsset>(DriveSide.ResourcePath);
            if (ta == null) { Check(false, "Resources/DriveSide.csv is there to read"); return; }
            var csv = new Dictionary<string, string[]>();
            foreach (var row in ta.text.Split('\n'))
            {
                var f = DriveSide.SplitCsv(row);
                if (f.Count >= 5 && f[0].Length > 0 && f[0] != "id") csv[f[0]] = new[] { f[2].Trim(), f[4].Trim() };
            }
            string Csv(string id) => csv.TryGetValue(id, out var r) ? r[0] + (r[1] == "yes" ? " (both)" : "") : "missing";
            Check(DriveSide.Label(R32) == "RHD" && Csv(R32) == "RHD" && !DriveSide.Either(R32),
                  "drive side spec: an R32 GT-R prints RHD, as the CSV says", DriveSide.Label(R32) + " vs csv " + Csv(R32));
            Check(DriveSide.Label(S14) == "LHD" && Csv(S14) == "LHD" && !DriveSide.Either(S14),
                  "drive side spec: a 240SX (the US name) prints LHD, as the CSV says", DriveSide.Label(S14) + " vs csv " + Csv(S14));
            Check(Csv(EG) == DriveSide.Label(EG) + " (both)" && DriveSide.Either(EG),
                  "drive side spec: an EG Civic SiR-II prints its CSV side and is flagged as sold both ways",
                  DriveSide.Label(EG) + " vs csv " + Csv(EG));
            int wrong = 0, both = 0;
            string firstWrong = null;
            foreach (var kv in csv)
            {
                bool amb = kv.Value[1] == "yes";
                if (amb) both++;
                if (DriveSide.Label(kv.Key) != kv.Value[0] || DriveSide.Either(kv.Key) != amb)
                { wrong++; if (firstWrong == null) firstWrong = kv.Key; }
            }
            Check(wrong == 0 && both > 0, "drive side spec: every CSV row's side and both-ways flag read back through DriveSide",
                  csv.Count + " rows, " + both + " both ways" + (wrong > 0 ? ", " + wrong + " WRONG, e.g. " + firstWrong : ""));

            var egSpec = CarCatalog.Get(EG);
            var r32Spec = CarCatalog.Get(R32);
            if (egSpec == null || r32Spec == null) { Check(false, "the EG Civic and R32 rows are in the catalog"); return; }
            var s = LifeRules.SeedNewGame("SIDES", 25, LifeRules.DefaultJobIndex);
            var eg = new OwnedCar { id = "ds_eg", specId = EG, displayName = egSpec.name };
            var r32 = new OwnedCar { id = "ds_r32", specId = R32, displayName = r32Spec.name };
            s.cars.Add(eg); s.cars.Add(r32); s.activeCar = eg.id;
            s.debugMode = false;
            bool refused = !DebugCarOps.SetDriveSide(s, eg, false);
            eg.debugDriveSide = "LHD";
            Check(refused && !DebugCarOps.CanPickSide(s, eg) && DebugCarOps.SideLabel(s, eg) == "RHD" &&
                  DebugCarOps.SidePick(s, eg) == "",
                  "drive side pick: outside a debug career there is no choice, and a pick left on the car is inert");
            eg.debugDriveSide = "";
            s.debugMode = true;
            Check(DebugCarOps.CanPickSide(s, eg) && !DebugCarOps.CanPickSide(s, r32) &&
                  !DebugCarOps.SetDriveSide(s, r32, false) && DebugCarOps.SideLabel(s, r32) == "RHD",
                  "drive side pick: a debug career gets the choice on the EG Civic, not on the R32 (sold one way)");
            Check(DebugCarOps.SetDriveSide(s, eg, false) && eg.debugDriveSide == "LHD" && DebugCarOps.SideLabel(s, eg) == "LHD",
                  "drive side pick: LHD is stored on the car and printed as its spec", eg.debugDriveSide);

            // ---- onto the live car: request -> applier -> cockpit --------
            var car = TuneBenchCar(egSpec);
            var tank = car.gameObject.AddComponent<FuelTank>();
            tank.car = car;
            var host = new GameObject("SideApplier") { hideFlags = HideFlags.HideAndDontSave };
            var applier = host.AddComponent<RaceHandoffApplier>();
            applier.playerCar = car;
            var bc = new Vector3(0f, 0.72f, 0.05f);
            var bs = new Vector3(1.72f, 1.0f, 4.1f);
            try
            {
                RaceHandoff.ClearAll();
                RaceHandoff.FromLifeSim = true;
                RaceHandoff.CarId = eg.id;
                RaceHandoff.CarSpecId = EG;
                DebugCarOps.SetDriveSide(s, eg, true);
                LifeHomeScreen.FillCarRequestFor(s, eg);
                applier.ReapplyCar();
                bool before = DriveSide.IsRHD(car);
                var fitBefore = CockpitInterior.FitFor(bc, bs, null, 1f, 0f, before);
                DebugCarOps.SetDriveSide(s, eg, false);
                LifeHomeScreen.FillCarRequestFor(s, eg);
                applier.ReapplyCar();
                bool after = DriveSide.IsRHD(car);
                var fitAfter = CockpitInterior.FitFor(bc, bs, null, 1f, 0f, after);
                Check(before && !after && RaceHandoff.DriveSidePick == "LHD" && fitBefore.rhd && !fitAfter.rhd &&
                      fitBefore.eye.x > 0.1f && fitAfter.eye.x < -0.1f,
                      "drive side pick: the bench's flip reaches the live car, and the cockpit's variant and eye move right to left",
                      (before ? "RHD" : "LHD") + " -> " + (after ? "RHD" : "LHD") + ", eye x " +
                      fitBefore.eye.x.ToString("0.00") + " -> " + fitAfter.eye.x.ToString("0.00"));
                // A stale pick on a car sold one way is ignored by the car.
                RaceHandoff.CarSpecId = R32;
                RaceHandoff.DriveSidePick = "LHD";
                applier.ReapplyCar();
                Check(DriveSide.IsRHD(car), "drive side pick: a stale LHD pick cannot move an R32's wheel");
            }
            finally
            {
                DriveSide.Pick(car, null);
                RaceHandoff.ClearAll();
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(car.gameObject);
            }
        }

        static void TestDebugBench()
        {
            Line("debug bench:");
            if (!CarCatalog.Ready || !FaultCatalog.Ready)
            { Check(false, "catalogs loaded for the bench"); return; }

            // ---- ANY fault means any -----------------------------------
            var ids = FaultCatalog.AllIdsWithUsed();   // pools + R0b's used rows + R1a's hit rows: the bench lists them all
            var poolIds = new HashSet<string>();
            foreach (var p in FaultCatalog.Pools) poolIds.Add(p.id);
            bool allPools = true;
            foreach (var pid in poolIds) allPools &= ids.Contains(pid);
            Check(ids.Count > 0 && allPools && ids.Count >= poolIds.Count,
                  "the bench knows every fault the pools can roll (and the used and hit rows besides)",
                  ids.Count + " ids, " + poolIds.Count + " pool ids");

            int unmade = 0; string firstUnmade = null;
            foreach (var origin in new[] { "jpn", "usa", "eur", "nowhere" })
                foreach (var id in ids)
                {
                    var f = FaultCatalog.MakeById(id, origin);
                    bool ok = f != null && f.id == id && !string.IsNullOrEmpty(f.label) &&
                              f.hidden && !f.diagnosed &&
                              (f.stat == "engine" || f.stat == "tires" || f.stat == "hp");
                    if (ok) continue;
                    unmade++;
                    if (firstUnmade == null) firstUnmade = origin + ":" + id;
                }
            Check(unmade == 0, "and can mint every one of them for a car of any origin — hidden, "
                  + "like a rolled one", firstUnmade);
            Check(FaultCatalog.MakeById("no_such_fault", "jpn") == null,
                  "an id no pool knows mints nothing");

            // Minted and rolled must be the same object in everything but the
            // dice, or the bench is testing a fault the game never makes.
            var diceCar = new OwnedCar { id = "bench_dice", odoMiles = 200000f };
            var rolled = FaultCatalog.RollWearFault(diceCar, "engine", false, "wear", "usa");
            if (rolled == null) Check(false, "a wear fault rolled to compare against");
            else
            {
                var minted = FaultCatalog.MakeById(rolled.id, "usa");
                Check(minted != null && minted.label == rolled.label && minted.cost == rolled.cost &&
                      minted.days == rolled.days && minted.add == rolled.add &&
                      minted.stat == rolled.stat && minted.repairType == rolled.repairType,
                      "a minted fault is the fault the dice would have made — name, price, days, repair",
                      rolled.id);
            }

            CarSpec naSpec = null, turboSpec = null, raceSpec = null;
            foreach (var c in CarCatalog.All)
            {
                c.Decode();
                bool curve = c.curveNm != null && c.curveNm.Length >= 2 && c.builtHp > c.hp && c.minKg < c.kg;
                if (naSpec == null && curve && !c.IsForcedInduction && !c.IsBuiltToTune) naSpec = c;
                if (turboSpec == null && c.IsTurbo && !c.IsBuiltToTune) turboSpec = c;
                if (raceSpec == null && c.IsRaceCar) raceSpec = c;
            }
            if (naSpec == null || turboSpec == null || raceSpec == null)
            { Check(false, "an NA road car, a turbo road car and a race car to bench"); return; }

            // ---- the page's rows ---------------------------------------
            Check(DebugCarOps.Lanes.Length == DebugCarOps.LaneTitles.Length,
                  "every fault lane has a heading");
            int listed = 0, blank = 0, lied = 0; string firstLie = null;
            var seen = new HashSet<string>();
            foreach (var lane in DebugCarOps.Lanes)
                foreach (var row in DebugCarOps.FaultRows(naSpec, lane))
                {
                    listed++;
                    seen.Add(row.id);
                    if (string.IsNullOrEmpty(row.name) || string.IsNullOrEmpty(row.effect)) blank++;

                    // Does the row tell the truth about whether there is
                    // anything to FEEL? Asked of the game's own aggregate, on
                    // a car carrying this fault and nothing else.
                    var lone = new OwnedCar { id = "bench_lone", specId = naSpec.id };
                    DebugCarOps.SetFault(lone, naSpec, row.id, true);
                    var a = FaultCatalog.Aggregate_(lone);
                    // (R0a re-pin: the alignment pull is in degrees, steerPullDeg.)
                    bool moves = a.accelMult < 0.999f || a.gripMult < 0.999f || a.brakeMult < 0.999f ||
                                 Mathf.Abs(a.steerPull) > 0.001f || Mathf.Abs(a.steerPullDeg) > 0.0001f ||
                                 a.shiftMult > 1.001f ||
                                 a.fuelMult > 1.001f || a.engineWearMult > 1.001f ||
                                 a.hideGauges || a.rpmFlutter;
                    if (moves == row.felt) continue;
                    lied++;
                    if (firstLie == null) firstLie = row.id;
                }
            Check(listed == ids.Count && seen.Count == ids.Count,
                  "every fault has a switch, in exactly one lane — an id outside the lanes is a "
                  + "fault the bench can never throw", listed + " rows, " + seen.Count + " ids");
            Check(blank == 0, "and every switch is named and says what it does", blank + " blank");
            Check(lied == 0, "a row that promises something to feel delivers it, and one that says "
                  + "there is nothing is right about that too", firstLie);

            // ---- switches -----------------------------------------------
            string foreign = null;
            foreach (var id in ids)
            {
                var row = FaultCatalog.PoolRow(id, naSpec.origin);
                if (row != null && row.origin != naSpec.origin) { foreign = id; break; }
            }
            var owned = new OwnedCar { id = "bench_car", specId = naSpec.id, displayName = naSpec.name };
            if (foreign == null) Check(false, "a fault from another origin's pool to borrow");
            else
            {
                Check(DebugCarOps.SetFault(owned, naSpec, foreign, true) && owned.faults.Count == 1,
                      "a car can be handed a fault its own origin's pool does not carry", foreign);
                Check(!DebugCarOps.SetFault(owned, naSpec, foreign, true) && owned.faults.Count == 1,
                      "switching one on twice does not stack two", owned.faults.Count);
                Check(Inspection.HiddenCount(owned) == 1,
                      "it arrives HIDDEN — so the inspection layer has something real to find");
                Check(DebugCarOps.SetFault(owned, naSpec, foreign, false) && owned.faults.Count == 0,
                      "and off is off", owned.faults.Count);
            }

            // ---- "available to the car" is the shop's rule --------------
            var s = LifeRules.SeedNewGame("BENCH", 25, LifeRules.DefaultJobIndex);
            s.debugMode = true;
            var turboCar = new OwnedCar { id = "bench_turbo", specId = turboSpec.id };
            var raceCar = new OwnedCar { id = "bench_race", specId = raceSpec.id };
            Check(DebugCarOps.SetMod(turboCar, turboSpec, Upgrades.Mod.Supercharger, true) != null &&
                  !turboCar.supercharged,
                  "a blower is refused on a turbo engine, wallet or no wallet");
            Check(DebugCarOps.ModRefusal(turboSpec, Upgrades.Mod.Supercharger) ==
                  Upgrades.OfferFor(s, turboCar, turboSpec, Upgrades.Mod.Supercharger).blockedReason,
                  "in the parts shop's own words — one rule, asked twice",
                  DebugCarOps.ModRefusal(turboSpec, Upgrades.Mod.Supercharger));
            Check(DebugCarOps.SetMod(owned, naSpec, Upgrades.Mod.AeroKit, true) != null && !owned.aeroKit,
                  "a road car still cannot have a wing");
            // A race car is not sold one either (2026-09-21): it comes with
            // every tuning row open, the aero rows included.
            Check(DebugCarOps.SetMod(raceCar, raceSpec, Upgrades.Mod.AeroKit, true) == Upgrades.RaceCarBuilt &&
                  !raceCar.aeroKit && CarSetupGate.Unlocked(raceCar, raceSpec, SetupParam.AeroLevel),
                  "and a race car needs none — it is already built, its aero rows open without one");

            DebugCarOps.SetMod(owned, naSpec, Upgrades.Mod.LimitedSlip, true);
            DebugCarOps.SetMod(owned, naSpec, Upgrades.Mod.WeldedDiff, true);
            Check(owned.welded && !owned.lsd, "fitting a weld takes the plate pack out — the same hole in the car");
            DebugCarOps.SetMod(owned, naSpec, Upgrades.Mod.LimitedSlip, true);
            Check(owned.lsd && !owned.welded, "and the other way round");

            DebugCarOps.BuildEverything(owned, naSpec);
            Check(Upgrades.TotalStages(owned) == Upgrades.KindCount * Upgrades.MaxStage,
                  "BUILD EVERYTHING tops out all six ladders", Upgrades.TotalStages(owned));
            Check(owned.lsd && !owned.welded && owned.supercharged && !owned.aeroKit &&
                  owned.swayBars && owned.steeringRack && owned.finalDriveSet && owned.gearSet,
                  "and fits every part THIS car takes: the blower, no wing, the plate pack not the weld");
            DebugCarOps.StripEverything(owned);
            bool anyMod = false;
            foreach (var mod in Upgrades.AllMods) anyMod |= Upgrades.HasMod(owned, mod);
            Check(Upgrades.IsStock(owned) && !anyMod, "BACK TO STOCK leaves no stage and no part");

            // ---- ONTO THE CAR, mid-drive --------------------------------
            // The request rewritten by the garage's own method and read back
            // by the scene's own applier: the path Commit drives, minus the
            // scene lookup and the save, neither of which exists on a bench.
            var car = TuneBenchCar(naSpec);
            var tank = car.gameObject.AddComponent<FuelTank>();
            tank.car = car;   // edit mode runs no Awake
            var host = new GameObject("BenchApplier") { hideFlags = HideFlags.HideAndDontSave };
            var applier = host.AddComponent<RaceHandoffApplier>();
            applier.playerCar = car;
            try
            {
                RaceHandoff.ClearAll();
                RaceHandoff.FromLifeSim = true;
                RaceHandoff.CarId = owned.id;
                RaceHandoff.CarSpecId = naSpec.id;
                s.cars.Add(owned);
                s.activeCar = owned.id;
                Check(DebugCarOps.TargetCar(s) == owned, "the bench finds the car being driven");

                void Push() { LifeHomeScreen.FillCarRequestFor(s, owned); applier.ReapplyCar(); }

                Push();
                // THE SPEEDOMETER'S SCALE. The dial is marked out from what the
                // car can reach; a stock car reaches its sheet figure, and that
                // is what DeriveDrag exists to guarantee.
                float reach0 = car.ReachableTopSpeedMps;
                Check(reach0 > car.topSpeedMps - 1.5f && reach0 < car.topSpeedMps + 1.5f,
                      "a stock car tops out at the speed on its spec sheet",
                      reach0.ToString("0.0") + " vs " + car.topSpeedMps.ToString("0.0") + " m/s");
                float rpm = 0.6f * car.redlineRPM;
                float mass0 = car.massKg, tq0 = car.GetTorqueAtRPM(rpm), brake0 = car.brakeDemandG;
                float grip0 = car.gripBonus, rest0 = car.restLength, cg0 = car.cgHeight;
                float stiff0 = car.corneringStiffness, mpg0 = tank.Profile.mpg;
                var gears0 = (float[])car.gearRatios.Clone();

                DebugCarOps.BuildEverything(owned, naSpec);
                Push();
                Check(car.massKg < mass0 - 1f, "weight stage 4 comes off the car under the player",
                      mass0 + " -> " + car.massKg);
                Check(car.GetTorqueAtRPM(rpm) > tq0 * 1.2f,
                      "power stage 4 and the blower are in the torque curve",
                      tq0.ToString("0") + " -> " + car.GetTorqueAtRPM(rpm).ToString("0") + " Nm");
                Check(car.brakeDemandG > brake0 && car.gripBonus > grip0 && car.corneringStiffness > stiff0,
                      "brakes, tyres and suspension all bite harder");
                Check(car.restLength < rest0 - 0.05f && car.cgHeight < cg0,
                      "and race coilovers sit it down on the road",
                      Mathf.RoundToInt((rest0 - car.restLength) * 1000f) + " mm");
                Check(tank.Profile.mpg < mpg0 - 0.01f,
                      "the tank burns like the engine that is in the car NOW — the profile follows "
                      + "the build, not the scene load", mpg0.ToString("0.0") + " -> " +
                      tank.Profile.mpg.ToString("0.0") + " mpg");
                // ...and out-runs its own spec sheet, which is why the dial is
                // scaled from the reachable speed and not from the sheet: the
                // needle of a built car sat on the end stop (2026-09-21).
                Check(car.ReachableTopSpeedMps > reach0 * 1.03f,
                      "a full build is FASTER than the sheet, and the speedometer's scale knows it",
                      reach0.ToString("0.0") + " -> " + car.ReachableTopSpeedMps.ToString("0.0") + " m/s");

                float massB = car.massKg, tqB = car.GetTorqueAtRPM(rpm), restB = car.restLength;
                float brakeB = car.brakeDemandG, stiffB = car.corneringStiffness;
                Push();
                Check(car.massKg == massB && car.GetTorqueAtRPM(rpm) == tqB && car.restLength == restB &&
                      car.brakeDemandG == brakeB && car.corneringStiffness == stiffB,
                      "applying the same build twice is applying it once — nothing compounds");

                DebugCarOps.StripEverything(owned);
                Push();
                Check(car.massKg == mass0 && car.GetTorqueAtRPM(rpm) == tq0 && car.brakeDemandG == brake0 &&
                      car.gripBonus == grip0 && car.restLength == rest0 && car.cgHeight == cg0 &&
                      car.corneringStiffness == stiff0 && TuneSameRatios(gears0, car.gearRatios) &&
                      !car.supercharged && !car.weldedDiff,
                      "and BACK TO STOCK is the stock car to the last decimal — a bench that leaves "
                      + "residue lies about every test after it",
                      "mass " + car.massKg + "/" + mass0 + " rest " + car.restLength + "/" + rest0);

                DebugCarOps.SetFault(owned, naSpec, "rotor_warp", true);
                DebugCarOps.SetFault(owned, naSpec, "spark_plugs", true);
                DebugCarOps.SetFault(owned, naSpec, "alignment", true);
                Push();
                var rotor = FaultCatalog.Effect("rotor_warp");
                var plugs = FaultCatalog.Effect("spark_plugs");
                Check(Mathf.Approximately(car.faultBrakeMult, rotor.brakeMult) && rotor.brakeMult < 1f,
                      "a warped rotor thrown on the bench is in the brakes before the menu closes",
                      car.faultBrakeMult);
                Check(Mathf.Approximately(car.faultAccelMult, plugs.accelMult) &&
                      Mathf.Approximately(tank.burnMult, plugs.fuelMult),
                      "fouled plugs cost power AND fuel, through the same aggregate a scene load uses",
                      car.faultAccelMult + " / " + tank.burnMult);
                // R0a re-pin: the alignment pulls in road-wheel degrees now
                // (faultSteerPullDeg); PSX_FAULT_CRASH=0 is the share of lock.
                Check(CrashStopGap.On ? Mathf.Abs(car.faultSteerPullDeg) > 0.001f : Mathf.Abs(car.faultSteerPull) > 0.01f,
                      "and a bad alignment pulls",
                      CrashStopGap.On ? car.faultSteerPullDeg + " deg" : car.faultSteerPull + " of lock");
                Check(DebugCarOps.HandicapLine(owned) != DebugCarOps.NoHandicap,
                      "the page's footer says so");

                DebugCarOps.ClearFaults(owned);
                Push();
                Check(car.faultBrakeMult == 1f && car.faultAccelMult == 1f && car.faultGripMult == 1f &&
                      car.faultShiftMult == 1f && car.faultSteerPull == 0f && car.faultSteerPullDeg == 0f &&
                      tank.burnMult == 1f,
                      "CLEAR ALL hands back a healthy car");
                Check(DebugCarOps.HandicapLine(owned) == DebugCarOps.NoHandicap,
                      "and the footer agrees");

                // A test drive is somebody else's car. Losing the viewing must
                // not quietly put the player's own car on the bench instead.
                RaceHandoff.TestDrive = true;
                RaceHandoff.TestDriveKey = "no-such-viewing";
                Check(DebugCarOps.TargetCar(s) == null,
                      "a test drive that cannot find its seller's car benches NO car, not yours");
                Check(DebugCarOps.SwapRefusal() != null, "and the CAR page will not swap the seller's car out");
                RaceHandoff.TestDrive = false;
                RaceHandoff.Delivery = true;
                Check(DebugCarOps.SwapRefusal() != null, "nor a car with an order standing on its seat");
                RaceHandoff.Delivery = false;
                Check(DebugCarOps.SwapRefusal() == null, "any other drive can change cars");

                // ---- A DIFFERENT CAR, mid-drive ------------------------
                // DriveCar minus its scene lookup (FindFirstObjectByType does
                // not see a DontSave applier): the loaner, the request, SwapCar.
                int garage = s.cars.Count;
                var loanA = DebugCarOps.Loan(s, turboSpec);
                Check(loanA != null && loanA.debugLoaner && s.cars.Count == garage + 1 &&
                      loanA.faults.Count == 0 && loanA.fuel == 100f && Upgrades.IsStock(loanA),
                      "a catalog car is borrowed factory-fresh into the garage's loaner slot");
                Check(s.activeCar == owned.id, "borrowing does not move the keys — getting in does");
                RaceHandoff.CarId = loanA.id;
                RaceHandoff.CarSpecId = loanA.specId;
                LifeHomeScreen.FillCarRequestFor(s, loanA);
                Check(applier.SwapCar(), "the applier builds the borrowed car under the player");
                Check(Mathf.Approximately(car.redlineRPM, turboSpec.redline) &&
                      Mathf.Approximately(car.massKg, turboSpec.kg) &&
                      Mathf.Approximately(car.topSpeedMps, turboSpec.topSpeedMps),
                      "and it IS that car — redline, mass, top speed off the new spec",
                      car.redlineRPM + " rpm, " + car.massKg + " kg");
                Check(DebugCarOps.TargetCar(s) == loanA,
                      "the FAULTS and PARTS pages now work on the car being driven");
                var loanB = DebugCarOps.Loan(s, raceSpec);
                Check(s.cars.Count == garage + 1 && !s.cars.Contains(loanA) && s.cars.Contains(loanB),
                      "borrowing another REPLACES the loaner — one slot, however long the session");
                RaceHandoff.CarSpecId = "";
                Check(!applier.SwapCar(), "a car with no catalog entry is refused mid-drive, not half-built");
                s.cars.Remove(loanB);
                s.activeCar = owned.id;
                RaceHandoff.CarId = owned.id;
                RaceHandoff.CarSpecId = naSpec.id;

                var benchMakes = DebugCarOps.Makes();
                int benchModels = 0;
                foreach (var mk in benchMakes) benchModels += DebugCarOps.ModelsOf(mk.Key).Count;
                Check(benchMakes.Count > 5 && benchModels == CarCatalog.All.Count,
                      "the CAR page's index of makes reaches every car in the catalog, once",
                      benchModels + " of " + CarCatalog.All.Count + " under " + benchMakes.Count + " makes");

                // ---- THE HOUR AND THE SKY, mid-drive --------------------
                int keepDay = RaceHandoff.CalendarDay;
                RaceHandoff.CalendarDay = 0;          // day 0 rolls CLEAR
                DebugWorldOps.SetWeather((int)Weather.Snow);
                Check(Seasons.CurrentWeather == Weather.Snow &&
                      Mathf.Approximately(Seasons.RoadGripMult, Seasons.GripMult(Weather.Snow, true)) &&
                      Seasons.CurrentDress == Seasons.DressSnow,
                      "a forced sky is THE weather: the tyres, the dress and the fog all read it");
                DebugWorldOps.SetWeather(-1);
                Check(Seasons.CurrentWeather == Weather.Clear, "and handing it back is the calendar's roll again");
                DebugWorldOps.SetHour(TimeOfDay.Night);
                Check(RaceHandoff.TimeOfDayIndex == TimeOfDay.Night,
                      "the hour is written to the request, so RESTART RACE comes back at it");
                DebugWorldOps.SetWeather((int)Weather.Rain);
                RaceHandoff.ClearAll();
                Check(RaceHandoff.WeatherOverride < 0, "the next launch starts under the calendar's sky");
                RaceHandoff.FromLifeSim = true;
                RaceHandoff.CarId = owned.id;
                RaceHandoff.CarSpecId = naSpec.id;
                RaceHandoff.CalendarDay = keepDay;
                // Back in the player's own car, request and all, for the page
                // tests below.
                Push();

                // ---- the page itself ---------------------------------
                bool hadEvents = Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() != null;
                var panelGO = new GameObject("BenchPanel") { hideFlags = HideFlags.HideAndDontSave };
                var panel = panelGO.AddComponent<DebugCarPanel>();
                panel.target = owned;
                MenuKit.ScreenSizeOverride = new Vector2(1998f, 891f);
                // THE MENU UNDERNEATH. No hide flags on this one: the bench
                // finds the other watchdogs with FindObjectsByType, which
                // skips DontSave objects, and a stand-in it cannot see proves
                // nothing.
                var under = new GameObject("BenchMenuUnderneath");
                var underWatch = under.AddComponent<MenuNavWatch>();
                try
                {
                    panel.Open();
                    Check(!underWatch.enabled,
                          "while the bench is up the menu under it stands its cursor watchdog down — "
                          + "two of them racing to restore a lost cursor put the pad on RESUME, unseen");
                    Check(panelGO.GetComponent<MenuNavWatch>() == null &&
                          panelGO.GetComponentInChildren<MenuNavWatch>() != null,
                          "and the bench's own watchdog lives on the bench's canvas, not on its host — "
                          + "the host is the pause menu, whose watchdog MenuNav.Watch would have re-pointed");
                    Check(BenchControls(panelGO, "dbg_fault_") == ids.Count,
                          "the FAULTS page carries one switch per fault",
                          BenchControls(panelGO, "dbg_fault_"));
                    panel.Show(DebugCarPanel.Page.Parts);
                    Check(BenchControls(panelGO, "dbg_fault_") == 0,
                          "turning the page takes the old one with it — no two pages stacked");
                    Check(BenchControls(panelGO, "dbg_stage_") == Upgrades.KindCount * (Upgrades.MaxStage + 1),
                          "the PARTS page has five stage buttons on each of six ladders",
                          BenchControls(panelGO, "dbg_stage_"));
                    Check(BenchControls(panelGO, "dbg_mod_") == Upgrades.AllMods.Length,
                          "and one cell per bolt-on, refused ones included",
                          BenchControls(panelGO, "dbg_mod_"));
                    var names = new HashSet<string>();
                    int clash = 0;
                    foreach (var b in panelGO.GetComponentsInChildren<UnityEngine.UI.Button>(false))
                        if (!names.Add(b.name)) clash++;
                    Check(clash == 0, "every control has a name of its own — the cursor is carried "
                          + "across a rebuild BY name", clash + " shared");
                }
                finally
                {
                    panel.Close();
                    Check(underWatch != null && underWatch.enabled,
                          "closing the bench wakes the other watchdog again");
                    Object.DestroyImmediate(under);
                    Object.DestroyImmediate(panelGO);
                    MenuKit.ScreenSizeOverride = Vector2.zero;
                    if (!hadEvents)
                    {
                        var es = Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>();
                        if (es != null) Object.DestroyImmediate(es.gameObject);
                    }
                }
            }
            finally
            {
                TuneDrop(car);
                Object.DestroyImmediate(host);
                RaceHandoff.ClearAll();
            }
        }

        /// <summary>
        /// SPEED BLUR: MOTION retuned (2026-10-16, the owner: "I only really
        /// notice it on other cars. It seems very subtle other than that").
        /// Bands on the shutter ladder, not its numbers (SpeedBlurPreview's
        /// smear table is the measurement); and EVERY car masked in MOTION
        /// while ZOOM still masks the player's alone.
        /// </summary>
        static void TestMotionLadderAndMask()
        {
            Check(SpeedBlur.ShutterForMph(29f) == 0f && SpeedBlur.ShutterForMph(40f) > 0f && SpeedBlur.ShutterForMph(40f) <= 0.5f,
                  "MOTION: nothing under 30 mph, very subtle at 40", SpeedBlur.ShutterForMph(40f).ToString("0.00"));
            Check(SpeedBlur.ShutterForMph(100f) >= 1.8f && SpeedBlur.ShutterForMph(100f) <= 2.8f,
                  "MOTION: 100 mph streaks the near roadside (a shutter of ~2x 1/60 s)", SpeedBlur.ShutterForMph(100f).ToString("0.00"));
            bool rises = true;
            for (int mph = 31; mph <= 200; mph++)
                if (SpeedBlur.ShutterForMph(mph) < SpeedBlur.ShutterForMph(mph - 1) - 1e-6f) rises = false;
            Check(rises, "MOTION: faster is never a shorter exposure");
            Check(MotionBlurFx.MaxSmear >= 0.10f && MotionBlurFx.MaxSmear <= 0.15f &&
                  MotionBlurFx.MinTaps >= 2 && MotionBlurFx.PhoneTaps <= MotionBlurFx.Taps,
                  "MOTION: the clamp is 10-15% of the width, the taps within budget",
                  MotionBlurFx.MaxSmear + " / " + MotionBlurFx.MinTaps + "-" + MotionBlurFx.PhoneTaps + "-" + MotionBlurFx.Taps);
            Check(SpeedBlur.OtherCarRenderingLayer != SpeedBlur.CarRenderingLayer &&
                  (SpeedBlur.MotionMaskLayers & SpeedBlur.CarRenderingLayer) != 0 &&
                  (SpeedBlur.MotionMaskLayers & SpeedBlur.OtherCarRenderingLayer) != 0,
                  "MOTION masks the player's car AND every other car; ZOOM's layer is the player's alone");
            // The number plate leaves the opaque queue (CarDots.PlateQueue): the mask has to reach it, and nothing transparent on a car.
            Check(CarDots.PlateQueue <= SpeedBlurFeature.CarMaskQueues.upperBound && CarDots.PlateAt <= SpeedBlurFeature.CarMaskQueues.upperBound &&
                  SpeedBlurFeature.CarMaskQueues.upperBound < 2900,
                  "the car mask reaches the number plate and stops before the shade under the car", CarDots.PlateAt + " / " + SpeedBlurFeature.CarMaskQueues.upperBound);

            // A traffic / town / lot car made by CarShell carries the layer.
            var def = CarModelLibrary.Load(CarModelLibrary.Default);
            if (def == null) { Check(false, "a car model to spawn a shell from"); return; }
            var host = new GameObject("MotionMaskProbe");
            try
            {
                var shell = OnFoot.CarShell.Spawn(host.transform, def, 0, out _, solid: false);
                int n = 0, tagged = 0;
                foreach (var r in shell.GetComponentsInChildren<Renderer>(true))
                {
                    n++;
                    if ((r.renderingLayerMask & SpeedBlur.OtherCarRenderingLayer) != 0 &&
                        (r.renderingLayerMask & SpeedBlur.CarRenderingLayer) == 0) tagged++;
                }
                Check(n > 0 && tagged == n, "every renderer of a spawned shell is on the other-cars layer (and not the player's)",
                      tagged + "/" + n);
            }
            finally { Object.DestroyImmediate(host); }
        }

        /// <summary>
        /// The halation's glow (2026-10-16, Halation.cs): a real blur built
        /// once a frame, so a small bright lamp gets a smooth round halo and
        /// no ring of copies. The shader is found, the glow is ~120 lines at
        /// every picture setting, and the display blit no longer samples the
        /// rings itself (it reads _GlowTex, and shows none unbuilt).
        /// </summary>
        static void TestHalationGlow()
        {
            Check(Shader.Find(Halation.ShaderName) != null, "Hidden/PSX/Halation compiles and is found");
            Check(Halation.Factor(240) == 2 && Halation.Factor(480) == 4 && Halation.Factor(120) == 1 && Halation.Factor(2160) == 4,
                  "the glow is built at ~120 lines (a block of 2 at 240, 4 at 480)");
            var blitShader = Shader.Find("PSX/Blit");
            var m = blitShader != null ? new Material(blitShader) : null;
            try
            {
                Check(m != null && m.HasProperty(Halation.GlowTexId) && m.HasProperty(Halation.GlowOnId) &&
                      m.GetFloat(Halation.GlowOnId) == 0f,
                      "PSX/Blit reads the built glow and starts with none (_GlowOn 0)");
                if (m != null)
                {
                    m.SetFloat("_Grade", 1f);
                    var src = new RenderTexture(426, 240, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
                    src.Create();
                    var glow = Halation.BuildNow(src);
                    Check(glow != null && glow.width == 213 && glow.height == 120 && Halation.Wanted(m),
                          "a 426x240 frame's glow is 213x120", glow != null ? glow.width + "x" + glow.height : "none");
                    Halation.Release(ref glow);
                    src.Release();
                    Object.DestroyImmediate(src);
                }
            }
            finally { if (m != null) Object.DestroyImmediate(m); }
        }

        /// <summary>
        /// The blur pass is on EVERY pipeline the project can run.
        ///
        /// The pass is a renderer feature, and a renderer feature lives on a
        /// renderer ASSET — of which there are two, and the one the editor
        /// renders with (PC) is not the one the WebGL player ships (Mobile).
        /// A feature added to one of them is a blur every preview shows and
        /// no phone gets, or the reverse. So this walks the quality levels
        /// rather than naming files: whatever pipeline a platform can land
        /// on, every renderer on it carries the feature, switched on, with
        /// its shader — that reference is also the only thing keeping
        /// PSX/SpeedBlur in a player build.
        /// </summary>
        static void TestSpeedBlurOnEveryPipeline()
        {
            int pipelines = 0;
            for (int q = 0; q < QualitySettings.count; q++)
            {
                var rp = QualitySettings.GetRenderPipelineAssetAt(q)
                         as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                if (rp == null) continue;
                pipelines++;
                var list = new SerializedObject(rp).FindProperty("m_RendererDataList");
                for (int i = 0; list != null && i < list.arraySize; i++)
                {
                    var data = list.GetArrayElementAtIndex(i).objectReferenceValue
                               as UnityEngine.Rendering.Universal.ScriptableRendererData;
                    if (data == null) continue;
                    SpeedBlurFeature found = null;
                    foreach (var f in data.rendererFeatures)
                        if (f is SpeedBlurFeature sb) found = sb;
                    string where = QualitySettings.names[q] + " / " + data.name;
                    Check(found != null && found.isActive,
                          where + " carries the speed-blur pass, switched on");
                    Check(found != null && found.shader != null && found.shader.name == SpeedBlur.ShaderName,
                          where + " points it at PSX/SpeedBlur",
                          found == null || found.shader == null ? "none" : found.shader.name);
                }
            }
            Check(pipelines >= 2, "both quality levels run URP (Mobile is what WebGL ships)", pipelines);
        }

        /// <summary>
        /// The HUD gets out of the blur's way, and comes back.
        ///
        /// The lap counter and the map are drawn by the PSX camera, in the
        /// corners of the frame, where a radial blur is strongest. SpeedBlur
        /// moves the HUD canvas onto a camera STACKED over that one — URP
        /// draws a stacked camera after every pass of its base — and SPEED
        /// BLUR: OFF has to undo exactly that, because it is the one switch a
        /// player has if any part of this misbehaves on their device.
        /// </summary>
        static void TestSpeedBlurHudSplit()
        {
            var camGO = new GameObject("BlurProbeCam") { hideFlags = HideFlags.HideAndDontSave };
            var hudGO = new GameObject("BlurProbeHud", typeof(RectTransform))
                { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = camGO.AddComponent<Camera>();
                var canvas = hudGO.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                var labelGO = new GameObject("Label", typeof(RectTransform));
                labelGO.transform.SetParent(hudGO.transform, false);
                labelGO.AddComponent<UnityEngine.UI.Text>();
                int mask = cam.cullingMask;

                var blur = camGO.AddComponent<SpeedBlur>();
                blur.hudCanvas = canvas;
                bool ok = blur.SetSplit(true);
                Check(ok && blur.IsSplit, "the HUD canvas can be handed to a stacked camera");
                if (!ok) return;

                var hudCam = blur.HudCamera;
                var stack = UnityEngine.Rendering.Universal.CameraExtensions
                    .GetUniversalAdditionalCameraData(cam).cameraStack;
                Check(hudCam != null && canvas.worldCamera == hudCam, "the canvas is the HUD camera's");
                Check(hudCam != null && UnityEngine.Rendering.Universal.CameraExtensions
                          .GetUniversalAdditionalCameraData(hudCam).renderType
                          == UnityEngine.Rendering.Universal.CameraRenderType.Overlay
                      && stack != null && stack.Contains(hudCam),
                      "which is an overlay stacked on the PSX camera — drawn after the blur, into the same 240 lines");
                Check(hudGO.layer == SpeedBlur.HudLayer && labelGO.layer == SpeedBlur.HudLayer,
                      "the HUD is on the UI layer, readouts and all");
                Check((cam.cullingMask & (1 << SpeedBlur.HudLayer)) == 0
                      && hudCam != null && hudCam.cullingMask == 1 << SpeedBlur.HudLayer,
                      "the world camera no longer draws that layer and the HUD camera draws nothing else");
                Check(hudCam != null && !hudCam.CompareTag("MainCamera"),
                      "and it is not a second MainCamera — Camera.main still finds the lens");

                blur.SetSplit(false);
                Check(!blur.IsSplit && canvas.worldCamera == cam && hudGO.layer == 0 && labelGO.layer == 0
                      && cam.cullingMask == mask && (stack == null || !stack.Contains(hudCam)),
                      "SPEED BLUR: OFF puts every piece of that back");
            }
            finally
            {
                Object.DestroyImmediate(hudGO);
                Object.DestroyImmediate(camGO);
            }
        }

        // ---------------------------------------------------------------
        //  The night look (2026-09-21, after Need for Speed 2015)
        // ---------------------------------------------------------------
        /// <summary>
        /// THE NIGHT LOOK'S MACHINERY, which fails silently in every one of
        /// its parts. The owner asked for NFS 2015's night — "how dark the
        /// night is, how much the skybox effects the color and mood of the
        /// world and cars, how street lights bathe the road ... the particle
        /// effects on screen for rain and light" — and the pass that answered
        /// it is a dozen mechanisms, none of which throws when it is wrong: a
        /// shader made only at runtime that a build strips, a night global
        /// declared as a material property (it then reads 0 forever), a lamp
        /// table that lets tail lamps crowd out the street, a lamp head
        /// registered twice by a tool, a lens left on with the switch off, a
        /// lamp post standing in a lane. The PICTURE is judged by
        /// NightLookShots and tools/night/night_stats.py; this pins the parts.
        ///
        /// Tolerant of a sandbox that has not been rebuilt since the pass: the
        /// wet materials and the window masks exist only in assets the scene
        /// builder writes, so those checks SKIP with a note when the scene is
        /// older than the builder that should have made it — never a FAIL for
        /// a build that has not happened. Each part runs in its own net.
        /// </summary>
        static void TestNightLook()
        {
            Line("night look:");
            Guard("NightLook.Shaders", NightLookShaders);
            Guard("NightLook.Hours", NightLookHours);
            Guard("NightLook.StreetLights", NightLookStreetLights);
            Guard("NightLook.Halos", NightLookHalos);
            Guard("NightLook.Lens", NightLookLens);
            Guard("NightLook.Gauges", NightLookGauges);
            Guard("Gauges.RedBands", GaugeRedBands);
            Guard("NightLook.BuiltMaterials", NightLookBuiltMaterials);
            Guard("NightLook.CityLamps", NightLookCityLamps);
        }

        /// <summary>A check that cannot be made here, and why — the run says
        /// what it did NOT look at instead of passing it in silence.</summary>
        static void Skip(string why) => Line("  skip " + why);

        // ==================================================================
        //  THE DAY LOOK (2026-09-21, the Forza daylight pass)
        // ==================================================================

        /// <summary>THE 16-BIT DECODE (the colour pass, C1b): the set is
        /// imported as linear data and decoded in the shaders, the release
        /// budget and the labels agree, no .mat stores the flag, every prefab
        /// leaves Resources through PSXTexDecode.LoadPrefab, and (with a GPU)
        /// the grey card matches. The play-mode half is
        /// tools\colour\texdecode-audit.ps1 (TexDecodeAudit.Run).</summary>
        static void TestTexDecode()
        {
            Line("16-bit texture decode:");
            foreach (var r in TexDecodeAudit.EditChecks(gpu: true))
                if (r.skip != null) Skip(r.what + " - " + r.skip); else Check(r.ok, r.what, r.got);
        }

        /// <summary>
        /// The owner, with five daylight frames of Forza Horizon: improved
        /// lighting "during morning, day, and afternoon ... when headlights
        /// and street lights are not the major driving factors". The PICTURE
        /// is judged by DayLookShots and tools/day/day_stats.py; this pins
        /// the parts that fail without a sound: a caster shader a build
        /// strips, a day global declared as a material property (it then
        /// reads 0 forever), shadows left on for the hours that belong to the
        /// lamps, a haze glow with no sun behind it, and a shadow map whose
        /// matrix puts the road somewhere other than where it is drawn.
        /// </summary>
        static void TestDayLook()
        {
            Line("day look:");
            Guard("DayLook.Shaders", DayLookShaders);
            Guard("DayLook.Hours", DayLookHours);
            Guard("DayLook.Map", DayLookMap);
            Guard("DayLook.CarMap", DayLookCarMap);
            Guard("DayLook.Dapple", () => DappleSelfTest(Check));
            Guard("DayLook.FarHaze", FarHazeSelfTest);
        }

        /// <summary>THE LEAF DAPPLE'S SHARE OF THE SUN (2026-10-15, the owner's
        /// "less sun through the leaves"): PSXSunShadow.cginc's dapple, worked
        /// out here on the CPU with the shader's own hash and noise over 40,000
        /// world points, lets through about a sixth of the sun, and its far
        /// fade (PSX_DAPPLE_MEAN) is that same share - the first cut's 0.33
        /// sat over a pattern that measured 0.38.</summary>
        internal static void DappleSelfTest(System.Action<bool, string, object> check)
        {
            string src = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "PSXRacing", "Shaders", "PSXSunShadow.cginc"));
            float Def(string name)
            {
                var m = System.Text.RegularExpressions.Regex.Match(src, @"#define\s+" + name + @"\s+([0-9.]+)");
                return m.Success ? float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : float.NaN;
            }
            float scale = Def("PSX_DAPPLE_SCALE"), lo = Def("PSX_DAPPLE_LO"), hi = Def("PSX_DAPPLE_HI"), mean = Def("PSX_DAPPLE_MEAN");
            if (float.IsNaN(scale) || float.IsNaN(lo) || float.IsNaN(hi) || float.IsNaN(mean)) { check(false, "the dapple's four numbers are read from PSXSunShadow.cginc", null); return; }
            float Frac(float x) => x - Mathf.Floor(x);
            float Hash(float px, float py)
            {
                float x = Frac(px * 0.1031f), y = Frac(py * 0.1031f), z = Frac(px * 0.1031f);
                float d = x * (y + 33.33f) + y * (z + 33.33f) + z * (x + 33.33f);
                x += d; y += d; z += d;
                return Frac((x + y) * z);
            }
            float Noise(float px, float py)
            {
                float cx = Mathf.Floor(px), cy = Mathf.Floor(py), fx = px - cx, fy = py - cy;
                float sx = fx * fx * (3f - 2f * fx), sy = fy * fy * (3f - 2f * fy);
                float a = Hash(cx, cy), b = Hash(cx + 1f, cy), c = Hash(cx, cy + 1f), e = Hash(cx + 1f, cy + 1f);
                float ab = a + (b - a) * sx, ce = c + (e - c) * sx;
                return ab + (ce - ab) * sy;
            }
            var rng = new System.Random(7);
            double sum = 0; int whole = 0; const int N = 40000;
            for (int i = 0; i < N; i++)
            {
                float qx = (float)(rng.NextDouble() * 4000.0 - 2000.0) * scale, qz = (float)(rng.NextDouble() * 4000.0 - 2000.0) * scale;
                float n = Noise(qx, qz) * 0.6f + Noise(qx * 2.37f + 11.3f, qz * 2.37f + 11.3f) * 0.4f;
                float t = Mathf.Clamp01((n - lo) / (hi - lo));
                float sm = t * t * (3f - 2f * t);
                sum += sm; if (sm > 0.9f) whole++;
            }
            float share = (float)(sum / N);
            check(share > 0.12f && share < 0.22f, "the leaf dapple lets about a sixth of the sun through (0.12-0.22)", share.ToString("0.000"));
            check(Mathf.Abs(share - mean) < 0.03f, "PSX_DAPPLE_MEAN (the far fade) is the pattern's own share", mean.ToString("0.00") + " vs " + share.ToString("0.000"));
            check(whole > N * 0.10f, "the coins stay whole: >= 10% of the ground gets > 90% of the sun", ((float)whole / N).ToString("0.000"));
        }

        static void DayLookShaders()
        {
            string gfx = System.IO.File.ReadAllText(
                System.IO.Path.Combine(Application.dataPath, "..", "ProjectSettings", "GraphicsSettings.asset"));
            const string casterPath = "Assets/PSXRacing/Shaders/PSXShadowCaster.shader";
            const string casterGuid = "176052e8c6e5414c941087c716b7eba1";
            var caster = Shader.Find("PSX/ShadowCaster");
            Check(caster != null && !ShaderUtil.ShaderHasError(caster), "PSX/ShadowCaster compiles and is found");
            string got = AssetDatabase.AssetPathToGUID(casterPath);
            Check(got == casterGuid, "PSX/ShadowCaster is imported under its committed GUID", got);
            // Nothing in any scene references it (SunShadows makes its
            // materials at runtime), so this list is the only reason a player
            // build has shadows at all.
            Check(gfx.Contains(casterGuid), "PSX/ShadowCaster is in GraphicsSettings' always-included shaders");
            got = AssetDatabase.AssetPathToGUID("Assets/PSXRacing/Shaders/PSXSunShadow.cginc");
            Check(got == "55b7b821cdfa44fdb123badc9c7c689c", "PSXSunShadow.cginc is imported under its committed GUID", got);

            string shadowed = "";
            foreach (var name in new[] { "PSX/Lit", "PSX/LitTransparent", "PSX/CarPaint", "PSX/Sky", "PSX/ShadowCaster" })
            {
                var sh = Shader.Find(name);
                if (sh == null) continue;
                Check(!ShaderUtil.ShaderHasError(sh), name + " still compiles with the day pass in it");
                foreach (var g in new[] { "_PSXSunModel", "_PSXShadowParams", "_PSXShadowMap", "_PSXShadowMatrix", "_PSXFogSun",
                                          "_PSXSkyParams", "_PSXSkyMap", "_PSXSkyMatrix", "_PSXCasterMatrix" })
                    if (sh.FindPropertyIndex(g) >= 0) shadowed += name + " " + g + "; ";
            }
            Check(shadowed.Length == 0,
                  "no shader declares a day global as a material property (it would shadow the global and read 0)",
                  shadowed.Length > 0 ? shadowed : null);
        }

        static void DayLookHours()
        {
            foreach (int h in new[] { TimeOfDay.Morning, TimeOfDay.Noon, TimeOfDay.Afternoon })
                Check(TimeOfDay.ShadowFor(h, Weather.Clear) >= 0.9f,
                      "a clear " + TimeOfDay.At(h).name.ToLowerInvariant() + " casts hard shadows",
                      TimeOfDay.ShadowFor(h, Weather.Clear));
            Check(TimeOfDay.ShadowFor(TimeOfDay.Sunset, Weather.Clear) > 0.5f, "and so does a sunset, a little softer",
                  TimeOfDay.ShadowFor(TimeOfDay.Sunset, Weather.Clear));
            // The hours the lamps own are untouched: no map is drawn, and the
            // night the owner signed off is the same night.
            foreach (int h in new[] { TimeOfDay.Dusk, TimeOfDay.Night })
            {
                bool off = true;
                foreach (Weather w in System.Enum.GetValues(typeof(Weather)))
                    if (TimeOfDay.ShadowFor(h, w) != 0f || TimeOfDay.FogSunFor(h, w).a != 0f) off = false;
                Check(off, TimeOfDay.At(h).name.ToLowerInvariant() + " draws no shadow map and no sun in the haze, whatever the weather");
            }
            foreach (int h in new[] { TimeOfDay.Dusk, TimeOfDay.Night })
                Check(TimeOfDay.SkyShadeFor(h) == 0f, TimeOfDay.At(h).name.ToLowerInvariant() + " draws no sky map either");
            Check(TimeOfDay.SkyShadeFor(TimeOfDay.Noon) > 0.9f, "by day a roof takes the sky's light away (in any weather: the sky map has no weather)");
            Check(TimeOfDay.ShadowFor(TimeOfDay.Noon, Weather.Rain) < 0.3f,
                  "an overcast noon all but switches the shadows off (the blob under the car is the shadow there)",
                  TimeOfDay.ShadowFor(TimeOfDay.Noon, Weather.Rain));
            bool sunless = true;
            for (int h = 0; h < TimeOfDay.Count; h++)
                foreach (var w in new[] { Weather.Rain, Weather.Fog, Weather.Snow })
                    if (TimeOfDay.FogSunFor(h, w).a != 0f) sunless = false;
            Check(sunless, "no glow toward a sun that is behind cloud");
            // The exponent doubles as the ON switch in the shaders (alpha
            // under 1 returns the plain fog before anything is normalised).
            bool tight = true;
            foreach (int h in new[] { TimeOfDay.Dawn, TimeOfDay.Morning, TimeOfDay.Noon, TimeOfDay.Afternoon, TimeOfDay.Sunset })
                if (TimeOfDay.FogSunFor(h, Weather.Clear).a < 1f) tight = false;
            Check(tight, "every sunlit hour's haze glow has an exponent of at least 1 (under 1 means OFF to the shaders)");
            Color lo = TimeOfDay.FogSunFor(TimeOfDay.Afternoon, Weather.Clear), hi = TimeOfDay.FogSunFor(TimeOfDay.Noon, Weather.Clear);
            Check(lo.r + lo.g + lo.b > hi.r + hi.g + hi.b, "a low sun lights more haze than a high one");
        }

        /// <summary>
        /// THE CARS' OWN MAP (SunShadows.Cars.cs): a car-sized Rigidbody in
        /// front of the camera goes into it, a pizza-box-sized one does not,
        /// and the map's matrix puts the car inside the map, toward the sun at
        /// a smaller depth. With the sun's strength at zero nothing is drawn.
        /// </summary>
        static void DayLookCarMap()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Skip("the car shadow map (no graphics device: sunshadow-play-check reads a real one)");
                return;
            }
            var lit = Shader.Find("PSX/Lit");
            if (lit == null) { Check(false, "PSX/Lit exists for the car map probe"); return; }
            var go = new GameObject("DayLookCarMapProbe");
            var mat = new Material(lit);
            var made = new List<GameObject> { go };
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.enabled = false;
                go.transform.SetPositionAndRotation(new Vector3(-340f, 30f, 410f), Quaternion.Euler(8f, 20f, 0f));
                Vector3 flat = go.transform.forward; flat.y = 0f; flat.Normalize();
                GameObject Body(string name, Vector3 at, Vector3 size)
                {
                    var root = new GameObject(name);
                    made.Add(root);
                    root.transform.position = at;
                    var rb = root.AddComponent<Rigidbody>();
                    rb.isKinematic = true;
                    var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(box.GetComponent<Collider>());
                    box.transform.SetParent(root.transform, false);
                    box.transform.localScale = size;
                    box.GetComponent<MeshRenderer>().sharedMaterial = mat;
                    return root;
                }
                Vector3 carAt = go.transform.position + flat * 9f + Vector3.down * 1.5f;
                Body("ProbeCar", carAt, new Vector3(1.9f, 1.3f, 4.4f));
                Body("ProbePizza", carAt + Vector3.Cross(Vector3.up, flat) * 4f, new Vector3(0.4f, 0.1f, 0.4f));
                Vector3 toSun = (Quaternion.Euler(30f, -60f, 0f) * Vector3.back).normalized;
                SunShadows.Configure(1f, 0f, toSun);
                SunShadows.RenderFor(cam);
                Check(SunShadows.CarMap != null && SunShadows.CarsLast == 1,
                      "the car-sized Rigidbody is in the car map and the pizza box is not", SunShadows.CarsLast + " cars");
                Check(SunShadows.CarCallsLast >= 1, "and drawing it is a draw call", SunShadows.CarCallsLast + " calls");
                Vector3 c = SunShadows.WorldToCarMap.MultiplyPoint(carAt);
                Vector3 up = SunShadows.WorldToCarMap.MultiplyPoint(carAt + toSun * 10f);
                Check(c.x > 0.05f && c.x < 0.95f && c.y > 0.05f && c.y < 0.95f && c.z > 0f && c.z < 1f,
                      "the car lands inside the car map", c.ToString("0.000"));
                Check(up.z < c.z - 0.02f && Mathf.Abs(up.x - c.x) < 1e-3f && Mathf.Abs(up.y - c.y) < 1e-3f,
                      "a point 10 m toward the sun is the same texel at a smaller depth");
                SunShadows.Configure(0f, 0f, toSun);
                SunShadows.RenderFor(cam);
                Check(Shader.GetGlobalVector("_PSXCarShadowParams").x == 0f, "with the sun's strength at zero the car map is off");
            }
            finally
            {
                SunShadows.Configure(0f, 0f, Vector3.up);
                foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
                Object.DestroyImmediate(mat);
            }
        }

        /// <summary>
        /// The map's own arithmetic, with a camera and no scene: the matrix
        /// SunShadows pushes must put the middle of its square at the middle
        /// of the map, move a point toward the sun to a SMALLER depth, and
        /// keep the whole column inside 0..1 - the three things a sign error
        /// in the light's frame gets wrong, none of which draws an error.
        /// </summary>
        static void DayLookMap()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Skip("the shadow map's matrix (no graphics device: DayLookShots checks it against a real map)");
                return;
            }
            var go = new GameObject("DayLookMapProbe");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.enabled = false;
                go.transform.SetPositionAndRotation(new Vector3(120f, 14f, -60f), Quaternion.Euler(10f, 35f, 0f));
                Vector3 toSun = (Quaternion.Euler(38f, 44f, 0f) * Vector3.back).normalized;
                SunShadows.Configure(1f, 1f, toSun);
                SunShadows.RenderFor(cam);
                Check(SunShadows.Map != null, "the map exists once something asks for it");
                Vector3 flat = go.transform.forward; flat.y = 0f; flat.Normalize();
                Vector3 mid = go.transform.position + flat * SunShadows.Ahead;
                Vector3 at = SunShadows.WorldToMap.MultiplyPoint(mid);
                float texel = 1f / (SunShadows.Map != null ? SunShadows.Map.width : 1024);
                Check(Mathf.Abs(at.x - 0.5f) <= texel * 1.01f && Mathf.Abs(at.y - 0.5f) <= texel * 1.01f,
                      "the square's centre lands mid-map, to the texel it was snapped by",
                      at.x.ToString("0.0000") + "," + at.y.ToString("0.0000"));
                Vector3 nearer = SunShadows.WorldToMap.MultiplyPoint(mid + toSun * 50f);
                Check(nearer.z < at.z - 0.05f && Mathf.Abs(nearer.x - at.x) < 1e-3f && Mathf.Abs(nearer.y - at.y) < 1e-3f,
                      "a point 50 m toward the sun is the same texel at a smaller depth",
                      nearer.z.ToString("0.000") + " < " + at.z.ToString("0.000"));
                float zTop = SunShadows.WorldToMap.MultiplyPoint(mid + toSun * (SunShadows.TowardSunM - 1f)).z;
                float zBottom = SunShadows.WorldToMap.MultiplyPoint(mid - toSun * (SunShadows.AwayM - 1f)).z;
                Check(zTop > 0f && zTop < 0.01f && zBottom < 1f && zBottom > 0.99f,
                      "the column runs from depth 0 at its sunward end to 1 at the other",
                      zTop.ToString("0.0000") + " .. " + zBottom.ToString("0.0000"));
                Vector3 edge = SunShadows.WorldToMap.MultiplyPoint(mid + Vector3.Cross(toSun, Vector3.up).normalized * SunShadows.HalfExtent);
                Check(Mathf.Max(Mathf.Abs(edge.x - 0.5f), Mathf.Abs(edge.y - 0.5f)) > 0.49f,
                      "and its half-width is the map's half-width");
                // The sky's map looks straight down: height is its depth, and
                // nothing else is.
                Vector3 low = SunShadows.WorldToSkyMap.MultiplyPoint(mid), high = SunShadows.WorldToSkyMap.MultiplyPoint(mid + Vector3.up * 40f);
                Check(SunShadows.SkyMap != null && high.z < low.z - 0.05f &&
                      Mathf.Abs(high.x - low.x) < 1e-3f && Mathf.Abs(high.y - low.y) < 1e-3f,
                      "in the sky's map a point 40 m up is the same texel at a smaller depth",
                      high.z.ToString("0.000") + " < " + low.z.ToString("0.000"));
            }
            finally
            {
                SunShadows.Configure(0f, 0f, Vector3.up);
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// The three shaders nothing in a scene references (the halo, rain
        /// and lens materials are all made at runtime by Shader.Find), so a
        /// player build keeps them ONLY because GraphicsSettings lists them —
        /// and it lists them by GUID, so the GUID in each .meta has to be the
        /// one written there. The same for the two new includes, whose GUIDs
        /// were fixed by hand so a mirror never re-mints them.
        /// </summary>
        static void NightLookShaders()
        {
            string gfx = System.IO.File.ReadAllText(
                System.IO.Path.Combine(Application.dataPath, "..", "ProjectSettings", "GraphicsSettings.asset"));
            foreach (var (name, path, guid) in new[]
            {
                ("PSX/Halo", "Assets/PSXRacing/Shaders/PSXHalo.shader", "c45054d8a68e418585222e5883dd00a3"),
                ("PSX/Rain", "Assets/PSXRacing/Shaders/PSXRain.shader", "6d4aaa0c635141339bc03c48f539a9cc"),
                ("PSX/Lens", "Assets/PSXRacing/Shaders/PSXLens.shader", "d20e150bc4684544b8222cba64cd2807"),
                ("PSX/LampCone", "Assets/PSXRacing/Shaders/PSXLampCone.shader", "13a03f5e98b544d1889db778c2484423"),
            })
            {
                var sh = Shader.Find(name);
                Check(sh != null && !ShaderUtil.ShaderHasError(sh), name + " compiles and is found");
                string got = AssetDatabase.AssetPathToGUID(path);
                Check(got == guid, name + " is imported under its committed GUID", got);
                Check(gfx.Contains(guid), name + " is in GraphicsSettings' always-included shaders");
            }
            foreach (var (path, guid) in new[]
            {
                ("Assets/PSXRacing/Shaders/PSXLamps.cginc", "77f456a4ae8f45eb9fa0533254f1b714"),
                ("Assets/PSXRacing/Shaders/PSXSkyReflect.cginc", "01d12d5f11214afebf416ec3a8896d74"),
            })
            {
                string got = AssetDatabase.AssetPathToGUID(path);
                Check(got == guid, System.IO.Path.GetFileName(path) + " is imported under its committed GUID", got);
            }

            var lit = Shader.Find("PSX/Lit");
            foreach (var prop in new[] { "_Wet", "_NightMask", "_NightWin" })
                Check(lit != null && lit.FindPropertyIndex(prop) >= 0, "PSX/Lit has " + prop);

            // UNIFORMS ONLY. A name in a Properties block takes the MATERIAL's
            // value over Shader.SetGlobal*, and every saved material holds 0
            // for it — a night that never falls, a road that never gets wet,
            // with nothing in any log.
            string[] globals =
            {
                "_PSXWetness", "_PSXNight", "_PSXGradeNight", "_PSXMood",
                "_PSXLampCount", "_PSXLampPos", "_PSXLampColor", "_PSXLampWide", "_PSXNightDark",
            };
            string shadowed = "";
            foreach (var name in new[] { "PSX/Lit", "PSX/LitTransparent", "PSX/CarPaint", "PSX/Blit",
                                         "PSX/Halo", "PSX/Rain", "PSX/Splash", "PSX/Lens", "PSX/Sky", "PSX/LampCone" })
            {
                var sh = Shader.Find(name);
                if (sh == null) continue;
                foreach (var g in globals)
                    if (sh.FindPropertyIndex(g) >= 0) shadowed += name + " " + g + "; ";
            }
            Check(shadowed.Length == 0,
                  "no shader declares a night global as a material property (it would shadow the global and read 0)",
                  shadowed.Length > 0 ? shadowed : null);

            // The table's length is locked by the first SetGlobalVectorArray
            // and the shader loops to its own #define: the two numbers must be
            // one number.
            const string lampsPath = "Assets/PSXRacing/Shaders/PSXLamps.cginc";
            string lamps = System.IO.File.Exists(lampsPath) ? System.IO.File.ReadAllText(lampsPath) : "";
            var m = System.Text.RegularExpressions.Regex.Match(lamps, @"#define\s+PSX_MAX_LAMPS\s+(\d+)");
            Check(m.Success && int.Parse(m.Groups[1].Value) == StreetLights.MaxLamps,
                  "PSXLamps.cginc and StreetLights agree on the size of the lamp table",
                  (m.Success ? m.Groups[1].Value : "no #define") + " vs " + StreetLights.MaxLamps);
        }

        /// <summary>
        /// The hour's new numbers. Days must come out of this pass exactly as
        /// the owner signed them off (no night grade, no mood tint, no damp);
        /// a clear night is MATTE since 2026-10-25 (TimeOfDay.ArtDampOn off:
        /// real dry asphalt has no sheen) and with the old art licence back on
        /// it is damp but not flooded; rain soaks every hour; and night is
        /// darker than dusk, dusk darker than sunset.
        /// </summary>
        static void NightLookHours()
        {
            Check(TimeOfDay.WetnessFor(TimeOfDay.Noon, Weather.Clear) == 0f, "a clear noon is dry",
                  TimeOfDay.WetnessFor(TimeOfDay.Noon, Weather.Clear));
            float damp = TimeOfDay.WetnessFor(TimeOfDay.Night, Weather.Clear);
            Check(TimeOfDay.ArtDampOn ? damp > 0.2f && damp < 0.6f : damp == 0f,
                  TimeOfDay.ArtDampOn ? "a clear night is damp, not flooded" : "a dry clear night is matte (no art-licence damp)",
                  damp.ToString("0.00"));
            bool soaked = true;
            for (int h = 0; h < TimeOfDay.Count; h++)
                if (!Mathf.Approximately(TimeOfDay.WetnessFor(h, Weather.Rain), 1f)) soaked = false;
            Check(soaked, "rain soaks the road at every hour");
            Check(Mathf.Approximately(TimeOfDay.NightFor(TimeOfDay.Night), 1f), "night is night (NightFor 1)",
                  TimeOfDay.NightFor(TimeOfDay.Night));
            Check(TimeOfDay.NightFor(TimeOfDay.Noon) == 0f, "noon is not (NightFor 0)", TimeOfDay.NightFor(TimeOfDay.Noon));

            string lit = "";
            foreach (int h in new[] { TimeOfDay.Morning, TimeOfDay.Noon, TimeOfDay.Afternoon })
            {
                if (TimeOfDay.NightFor(h) != 0f || TimeOfDay.GradeNightFor(h) != 0f ||
                    TimeOfDay.MoodFor(h, 0f).a != 0f || TimeOfDay.MoodFor(h, 1f).a != 0f ||
                    TimeOfDay.WetnessFor(h, Weather.Clear) != 0f)
                    lit += TimeOfDay.At(h).name + " ";
            }
            Check(lit.Length == 0,
                  "daylight carries no night grade, no mood tint and no damp: the day look is the one signed off",
                  lit.Length > 0 ? lit : null);

            float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            float night = Lum(TimeOfDay.At(TimeOfDay.Night).ambient);
            float dusk = Lum(TimeOfDay.At(TimeOfDay.Dusk).ambient);
            float sunset = Lum(TimeOfDay.At(TimeOfDay.Sunset).ambient);
            Check(night < dusk && dusk < sunset, "the ambient darkens sunset > dusk > night",
                  sunset.ToString("0.000") + " > " + dusk.ToString("0.000") + " > " + night.ToString("0.000"));
        }

        /// <summary>
        /// The street-lamp table: twelve slots, the nearest lamps first, the
        /// street's share FIXED at eight and tail lamps capped at four so a
        /// grid of cars cannot crowd the street out, dark by day, and a lamp
        /// whose owner is gone leaves the table. NO POPPING, as the review of
        /// 2026-09-21 found it broken: the first version recomputed every street
        /// lamp's fade from the rank cut on every push, so a tail lamp coming
        /// into view (or the frustum finding a lamp at forty metres) stepped
        /// several pools brighter or darker in one frame. Edit-mode pushes are
        /// taken at once, so the counting checks read one push; the play-mode
        /// hand-over is driven frame by frame through StreetLights.PushFrame
        /// and no street lamp may move more than one ease step in the frame a
        /// newcomer arrives. Built far from anything a loaded scene could have
        /// registered, and the table is pushed once first so lamps left by
        /// scenes that have since closed are pruned before anything is counted.
        /// </summary>
        static void NightLookStreetLights()
        {
            bool keepOn = StreetLights.StreetOn;
            var owner = new GameObject("LampProbeOwner") { hideFlags = HideFlags.HideAndDontSave };
            var gone = new GameObject("LampProbeGone") { hideFlags = HideFlags.HideAndDontSave };
            Vector3 eye = new Vector3(41000f, 500f, 41000f);
            Vector3 fwd = Vector3.forward;
            // The table as the shaders will read it after the last push: each
            // lamp's position and colour (w = kind, 1 for a tail lamp).
            List<(Vector3 at, Vector4 c)> Table()
            {
                var t = new List<(Vector3, Vector4)>();
                var tp = Shader.GetGlobalVectorArray("_PSXLampPos");
                var tc = Shader.GetGlobalVectorArray("_PSXLampColor");
                int tn = Mathf.Min(StreetLights.PushedCount, tp != null ? tp.Length : 0, tc != null ? tc.Length : 0);
                for (int i = 0; i < tn; i++) t.Add(((Vector3)tp[i], tc[i]));
                return t;
            }
            float Peak(Vector4 c) => Mathf.Max(c.x, Mathf.Max(c.y, c.z));
            // The largest change of any STREET lamp's pushed colour from one
            // table to the next, matched by position; a lamp in only one of
            // the two changed by all of its colour.
            float WorstStreetJump(List<(Vector3 at, Vector4 c)> a, List<(Vector3 at, Vector4 c)> b)
            {
                float worst = 0f;
                foreach (var x in a)
                {
                    if (x.c.w > 0.5f) continue;
                    float d = Peak(x.c);
                    foreach (var y in b)
                        if (y.c.w <= 0.5f && (y.at - x.at).sqrMagnitude < 1e-6f)
                            d = Mathf.Max(Mathf.Abs(y.c.x - x.c.x), Mathf.Max(Mathf.Abs(y.c.y - x.c.y), Mathf.Abs(y.c.z - x.c.z)));
                    worst = Mathf.Max(worst, d);
                }
                foreach (var y in b)
                {
                    if (y.c.w > 0.5f) continue;
                    bool seen = false;
                    foreach (var x in a) if (x.c.w <= 0.5f && (y.at - x.at).sqrMagnitude < 1e-6f) seen = true;
                    if (!seen) worst = Mathf.Max(worst, Peak(y.c));
                }
                return worst;
            }
            try
            {
                StreetLights.Push(eye, fwd);
                int baseline = StreetLights.Registered;
                StreetLights.StreetOn = true;

                for (int i = 0; i < 20; i++)
                {
                    var p = eye + fwd * (10f + 4f * i) + Vector3.up * 6.5f + Vector3.right * (i % 2 == 0 ? -5f : 5f);
                    StreetLights.Add(owner, p, StreetLights.StreetRadius, StreetLights.Bulb,
                                     StreetLights.StreetIntensity, StreetLights.Kind.Street);
                }
                Check(StreetLights.Registered == baseline + 20, "twenty street lamps register",
                      StreetLights.Registered - baseline);

                StreetLights.Push(eye, fwd);
                Check(StreetLights.PushedCount == (StreetLights.NoPop ? StreetLights.StreetCapNow : StreetLights.StreetCap),
                      "the eight street lamps that matter to the eye are pushed: the street's share is FIXED, " +
                      "not stretched into the tail lamps' four while no car is in view",
                      StreetLights.PushedCount);
                Check(Mathf.RoundToInt(Shader.GetGlobalFloat("_PSXLampCount")) == StreetLights.PushedCount,
                      "and the shaders' count says so", Shader.GetGlobalFloat("_PSXLampCount"));

                // TAKEN AT ONCE, NOTHING DIMMED FOR ITS RANK: the eighth-nearest
                // lamp is as bright as the nearest. The first version dimmed it
                // against the ninth, and that fade is what jumped whenever the
                // ranks moved; the only fade by place now is the edge of reach
                // (checked below, well past these 40 m).
                var pos = Shader.GetGlobalVectorArray("_PSXLampPos");
                var col = Shader.GetGlobalVectorArray("_PSXLampColor");
                float nearD = float.MaxValue, farD = -1f, nearL = 0f, farL = 0f;
                int n = Mathf.Min(StreetLights.PushedCount, pos != null ? pos.Length : 0, col != null ? col.Length : 0);
                for (int i = 0; i < n; i++)
                {
                    float d = Vector3.Distance(eye, pos[i]);
                    float l = col[i].x * 0.2126f + col[i].y * 0.7152f + col[i].z * 0.0722f;
                    if (d < nearD) { nearD = d; nearL = l; }
                    if (d > farD) { farD = d; farL = l; }
                }
                if (StreetLights.NoPop)
                    // NO LIGHT POPS (2026-11-22): the eighth is dimmed by how near it
                    // stands to the ninth's score (the cut) - a weight that moves
                    // only as the eye moves, never in a step
                    Check(n > 1 && nearL > 0f && farL < nearL && farL > 0f,
                          "an edit-mode push takes its lamps at once, the last one in faded by its distance to the cut",
                          "nearest " + nearL.ToString("0.000") + " at " + nearD.ToString("0") + " m, farthest " +
                          farL.ToString("0.000") + " at " + farD.ToString("0") + " m");
                else
                Check(n > 1 && nearL > 0f && farD < StreetLights.MaxReach - StreetLights.FadeBandM &&
                      Mathf.Abs(farL - nearL) <= nearL * 1e-3f,
                      "an edit-mode push takes its lamps at once, and the last one in is as bright as the first " +
                      "(no rank fade left to jump when the ranks move)",
                      "nearest " + nearL.ToString("0.000") + " at " + nearD.ToString("0") + " m, farthest " +
                      farL.ToString("0.000") + " at " + farD.ToString("0") + " m");

                // Eight tail lamps right in front of the eye: four get in.
                var tails = new List<int>();
                for (int i = 0; i < 8; i++)
                {
                    var p = eye + fwd * (3f + i) + Vector3.up * 0.6f;
                    int h = StreetLights.Add(owner, p, 4.5f, new Color(1f, 0.10f, 0.05f), 1.2f, StreetLights.Kind.Point);
                    StreetLights.Set(h, p, 1.2f, true);
                    tails.Add(h);
                }
                StreetLights.Push(eye, fwd);
                col = Shader.GetGlobalVectorArray("_PSXLampColor");
                int points = 0;
                for (int i = 0; i < StreetLights.PushedCount && col != null && i < col.Length; i++)
                    if (col[i].w > 0.5f) points++;
                Check(StreetLights.PushedCount == (StreetLights.NoPop ? StreetLights.StreetCapNow + StreetLights.PointCap : StreetLights.LegacyLamps) && points == 4,
                      "tail lamps take four slots at most, and the street keeps the rest",
                      points + " point lamps of " + StreetLights.PushedCount);
                foreach (int h in tails) StreetLights.Remove(h);
                Check(StreetLights.Registered == baseline + 20, "a removed lamp is gone", StreetLights.Registered - baseline);

                // PLAY-STYLE CONTINUITY - the review's pop, reproduced. Frames
                // of the game camera's own hand-over at 60 fps (PushFrame is
                // that frame's code; no frame loop runs here), with a tail lamp
                // arriving between two of them: an AI car coming round the
                // bend ahead. The first version handed it a street slot and moved
                // the street's cut and every street lamp's fade in that one
                // frame. Now no street lamp's pushed colour may change by more
                // than one ease step (EaseRate x dt, at full colour).
                const float frameDt = 1f / 60f;
                var lampLin0 = StreetLights.Bulb.linear;
                float streetFull0 = Mathf.Max(lampLin0.r, Mathf.Max(lampLin0.g, lampLin0.b)) * StreetLights.StreetIntensity;
                if (StreetLights.NoPop)
                {
                    // NO LIGHT POPS (2026-11-22): no held set and no clock. The eye
                    // drives through the twenty lamps at 30 m/s (0.5 m a frame) and
                    // turns 1.5 degrees a frame; no street lamp's pushed colour may
                    // change by more than a tenth of a full lamp between two frames
                    // (a lamp leaving the table has faded out, one coming in starts
                    // from nothing), and a cut is right at once: one push from a new
                    // eye is the table an edit-mode push gives it.
                    var prevT = Table(); float worstMove = 0f;
                    Vector3 e = eye, f = fwd;
                    StreetLights.PushFrame(e, f, frameDt);
                    prevT = Table();
                    for (int k = 0; k < 120; k++)
                    {
                        e += f * 0.5f;
                        f = Quaternion.Euler(0f, k < 60 ? 1.5f : -1.5f, 0f) * f;
                        StreetLights.PushFrame(e, f, frameDt);
                        var nowT = Table();
                        worstMove = Mathf.Max(worstMove, WorstStreetJump(prevT, nowT));
                        prevT = nowT;
                    }
                    Check(worstMove <= streetFull0 * 0.1f,
                          "driving and turning through a lit street moves no lamp's light by more than a tenth in a frame " +
                          "(no lamp switches in or out of the table)",
                          "worst change " + (worstMove / streetFull0).ToString("0.000") + " of a full lamp");
                    var cutEye = eye + fwd * 30f;
                    StreetLights.PushFrame(eye + Vector3.right * 400f, fwd, frameDt);
                    StreetLights.PushFrame(cutEye, -fwd, frameDt);
                    var afterCut = Table();
                    StreetLights.Push(cutEye, -fwd);
                    float cutDiff = WorstStreetJump(afterCut, Table());
                    Check(afterCut.Count > 0 && cutDiff <= 1e-4f,
                          "after a camera cut the first frame's table is already the new view's (nothing to ease in)",
                          afterCut.Count + " lamps, worst difference " + cutDiff.ToString("0.0000"));
                }
                else
                {
                float easeStep = StreetLights.EaseRate * frameDt;
                var lampLin = StreetLights.Bulb.linear;
                float streetFull = Mathf.Max(lampLin.r, Mathf.Max(lampLin.g, lampLin.b)) * StreetLights.StreetIntensity;
                float stepBound = streetFull * easeStep + 1e-4f;
                int easeFrames = Mathf.CeilToInt(1f / easeStep) + 1;
                // Settle: a full ease of frames, NOT one - the first frame from
                // a new eye is a cut and snaps, but a second run of the test in
                // the same editor session starts from this very eye and eases.
                for (int f = 0; f < easeFrames; f++) StreetLights.PushFrame(eye, fwd, frameDt);
                var frameA = Table();
                int settledStreets = 0;
                foreach (var x in frameA) if (x.c.w <= 0.5f && Mathf.Abs(Peak(x.c) - streetFull) <= 1e-3f) settledStreets++;
                var tailAt = eye + fwd * 6f + Vector3.up * 0.6f;
                var tailColour = new Color(1f, 0.10f, 0.05f);
                int tail = StreetLights.Add(owner, tailAt, 4.5f, tailColour, 1.2f, StreetLights.Kind.Point);
                StreetLights.Set(tail, tailAt, 1.2f, true);
                StreetLights.PushFrame(eye, fwd, frameDt);
                var frameB = Table();
                float jump = WorstStreetJump(frameA, frameB);
                Check(settledStreets == StreetLights.StreetCap && jump <= stepBound,
                      "a tail lamp coming into view moves no street lamp by more than one ease step in that frame " +
                      "(the pools and their wet streaks do not jump)",
                      "worst change " + jump.ToString("0.0000") + " against a step of " + (stepBound - 1e-4f).ToString("0.0000") +
                      ", " + settledStreets + " street lamps settled at full");
                var tailLin = tailColour.linear;
                float tailFull = Mathf.Max(tailLin.r, Mathf.Max(tailLin.g, tailLin.b)) * 1.2f;
                float tailShown = -1f;
                foreach (var x in frameB) if (x.c.w > 0.5f) tailShown = Peak(x.c);
                Check(tailShown > 0f && tailShown <= tailFull * easeStep + 1e-4f,
                      "and the tail lamp takes a free slot and eases in from dark rather than switching on",
                      tailShown < 0f ? "not in the table" : (tailShown / tailFull).ToString("0.000") + " of full");

                // THE HAND-OVER: the frustum swings onto a street lamp nearer
                // than the eighth. It must fade in WHILE the eighth fades out -
                // the tail lamps' spare slots lent for the swap, never the cut
                // moved - so again nothing steps in the frame it arrives, and a
                // quarter of a second later the swap is done.
                var swapAt = eye + fwd * 12f + Vector3.up * 6.5f;
                int swapIn = StreetLights.Add(owner, swapAt, StreetLights.StreetRadius, StreetLights.Bulb,
                                              StreetLights.StreetIntensity, StreetLights.Kind.Street);
                StreetLights.PushFrame(eye, fwd, frameDt);
                var frameC = Table();
                jump = WorstStreetJump(frameB, frameC);
                Check(jump <= stepBound,
                      "a street lamp nearer than the eighth cross-fades in: nothing moves more than one ease step " +
                      "in the frame it arrives",
                      "worst change " + jump.ToString("0.0000") + " against a step of " + (stepBound - 1e-4f).ToString("0.0000"));
                for (int f = 0; f < easeFrames; f++) StreetLights.PushFrame(eye, fwd, frameDt);
                var frameD = Table();
                int doneStreets = 0, doneFull = 0, donePoints = 0;
                bool swapLit = false;
                foreach (var x in frameD)
                {
                    if (x.c.w > 0.5f) { donePoints++; continue; }
                    doneStreets++;
                    if (Mathf.Abs(Peak(x.c) - streetFull) <= 1e-3f) doneFull++;
                    if ((x.at - swapAt).sqrMagnitude < 1e-6f) swapLit = true;
                }
                Check(doneStreets == StreetLights.StreetCap && doneFull == StreetLights.StreetCap && swapLit && donePoints == 1,
                      "a quarter of a second later the hand-over is done: eight street lamps at full, the newcomer " +
                      "among them, the one it replaced gone, the tail lamp still lit",
                      doneFull + " of " + doneStreets + " street lamps at full, newcomer " + (swapLit ? "in" : "missing") +
                      ", " + donePoints + " tail lamps");
                StreetLights.Remove(tail);
                StreetLights.Remove(swapIn);
                // Frees the held slots of the two removed lamps.
                StreetLights.PushFrame(eye, fwd, frameDt);
                }

                StreetLights.StreetOn = false;
                StreetLights.Push(eye, fwd);
                Check(StreetLights.PushedCount == 0, "by day the street lamps are out", StreetLights.PushedCount);
                StreetLights.StreetOn = true;

                StreetLights.RemoveAll(owner);
                StreetLights.Push(eye, fwd);
                Check(StreetLights.Registered == baseline && StreetLights.PushedCount == 0 &&
                      Mathf.RoundToInt(Shader.GetGlobalFloat("_PSXLampCount")) == 0,
                      "RemoveAll empties the table, and an empty table is PUSHED empty (a stale global is not an empty one)",
                      StreetLights.Registered - baseline);

                // THE EDGE OF REACH: the only fade by place. A lamp at 20 m and
                // one at 104 m, alone in the table: the far one is in it but
                // dim, so a lamp crossing 110 m rises out of the fog.
                var bandNear = eye + fwd * 20f + Vector3.up * 6.5f;
                var bandFar = eye + fwd * 104f + Vector3.up * 6.5f;
                StreetLights.Add(owner, bandNear, StreetLights.StreetRadius, StreetLights.Bulb,
                                 StreetLights.StreetIntensity, StreetLights.Kind.Street);
                StreetLights.Add(owner, bandFar, StreetLights.StreetRadius, StreetLights.Bulb,
                                 StreetLights.StreetIntensity, StreetLights.Kind.Street);
                StreetLights.Push(eye, fwd);
                float bandNearL = -1f, bandFarL = -1f;
                foreach (var x in Table())
                {
                    if ((x.at - bandNear).sqrMagnitude < 1e-4f) bandNearL = Peak(x.c);
                    else if ((x.at - bandFar).sqrMagnitude < 1e-4f) bandFarL = Peak(x.c);
                }
                Check(bandNearL > 0f && bandFarL > 0f && bandFarL <= bandNearL * 0.5f,
                      "a lamp at the edge of reach is in the table but dim: one crossing 110 m rises out of the fog " +
                      "instead of switching on",
                      "104 m at " + (bandNearL > 0f ? (bandFarL / bandNearL).ToString("0.000") : "?") + " of the 20 m lamp");
                StreetLights.RemoveAll(owner);
                StreetLights.Push(eye, fwd);

                for (int i = 0; i < 3; i++)
                    StreetLights.Add(gone, eye + fwd * (12f + 6f * i) + Vector3.up * 6.5f, StreetLights.StreetRadius,
                                     StreetLights.Bulb, StreetLights.StreetIntensity, StreetLights.Kind.Street);
                Object.DestroyImmediate(gone);
                StreetLights.Push(eye, fwd);
                Check(StreetLights.PushedCount == 0 && StreetLights.Registered == baseline,
                      "a lamp whose owner was destroyed (a dropped city tile) is pruned, not drawn",
                      StreetLights.Registered - baseline);

                var s = StreetLights.Bulb;
                // Warm, not orange: the owner asked for "natural yellow like
                // bulbs from the 90's" (2026-09-21) in place of sodium.
                Check(s.r > s.g && s.g > s.b, "street lamps are a warm bulb (r > g > b), 1999 not LED",
                      s.r.ToString("0.00") + "," + s.g.ToString("0.00") + "," + s.b.ToString("0.00"));
                Check(s.g / s.r > 0.8f, "and yellow rather than sodium orange (g/r above 0.8)",
                      s.r.ToString("0.00") + "," + s.g.ToString("0.00") + "," + s.b.ToString("0.00"));
            }
            finally
            {
                if (owner != null) StreetLights.RemoveAll(owner);
                StreetLights.StreetOn = keepOn;
                if (gone != null) Object.DestroyImmediate(gone);
                Object.DestroyImmediate(owner);
                // One more frame of the hand-over lets go of any probe lamp it
                // still holds (their handles are stale now), so nothing of this
                // test is carried into a play session that skips the domain
                // reload.
                StreetLights.PushFrame(eye, fwd, 1f / 60f);
                StreetLights.Push(eye, fwd);
            }
        }

        /// <summary>
        /// A lamp group, converted the way the edit-mode tools convert it
        /// (PreviewBuild; NightGlow's Awake never runs outside play mode): the
        /// old glow quads and the 16 m additive pool disc are RETIRED — set
        /// inactive, which the hour's toggle cannot turn back on — one merged
        /// halo mesh draws the heads, the heads register ONCE however often a
        /// tool asks, and the halo is DontSave so a tool that saves the scene
        /// never bakes it in.
        /// </summary>
        static void NightLookHalos()
        {
            var centres = new List<Vector3> { new Vector3(0f, 7f, 0f), new Vector3(30f, 7.5f, 0f), new Vector3(0f, 9f, 40f) };
            var mesh = NightGlow.BuildHaloMesh(centres, 1f);
            try
            {
                Check(mesh != null && mesh.vertexCount == 4 * centres.Count,
                      "the merged halo mesh is one quad per lamp head", mesh != null ? mesh.vertexCount : -1);
                if (mesh != null)
                {
                    bool atHeads = true;
                    foreach (var v in mesh.vertices)
                    {
                        bool any = false;
                        foreach (var c in centres) if ((v - c).sqrMagnitude < 1e-6f) any = true;
                        if (!any) atHeads = false;
                    }
                    Check(atHeads, "every corner sits AT its head: the shader spreads it to face the camera");
                    var cb = new Bounds(centres[0], Vector3.zero);
                    foreach (var c in centres) cb.Encapsulate(c);
                    var b = mesh.bounds;
                    Check(b.min.x <= cb.min.x - 0.6f && b.min.y <= cb.min.y - 0.6f && b.min.z <= cb.min.z - 0.6f &&
                          b.max.x >= cb.max.x + 0.6f && b.max.y >= cb.max.y + 0.6f && b.max.z >= cb.max.z + 0.6f,
                          "its bounds are grown past the heads, so a halo on screen is never culled by a zero-size box",
                          b.size.ToString("0.0"));
                }
            }
            finally
            {
                if (mesh != null && !AssetDatabase.Contains(mesh)) Object.DestroyImmediate(mesh);
            }

            bool keepOn = StreetLights.StreetOn;
            bool keepGlow = NightGlow.On;
            Vector3 at = new Vector3(-41000f, 0f, 41000f);
            var root = new GameObject("NightProbe") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                root.transform.position = at;
                var group = new GameObject("NightLights");
                group.hideFlags = HideFlags.HideAndDontSave;
                group.transform.SetParent(root.transform, false);
                var glows = new List<GameObject>();
                for (int i = 0; i < 3; i++)
                {
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Object.DestroyImmediate(q.GetComponent<Collider>());
                    q.name = "Glow";
                    q.hideFlags = HideFlags.HideAndDontSave;
                    q.transform.SetParent(group.transform, false);
                    q.transform.localPosition = new Vector3(i * 30f, 6.0f, 0f);
                    glows.Add(q);
                }
                var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(pool.GetComponent<Collider>());
                pool.name = "Pool";
                pool.hideFlags = HideFlags.HideAndDontSave;
                pool.transform.SetParent(group.transform, false);
                var ng = group.AddComponent<NightGlow>();

                StreetLights.Push(at, Vector3.forward);
                int before = StreetLights.Registered;
                ng.PreviewBuild(true);
                ng.PreviewBuild(true);
                Check(StreetLights.Registered == before + glows.Count,
                      "every lamp head registers once, however many times a tool converts the group",
                      StreetLights.Registered - before);
                bool retired = !pool.activeSelf;
                foreach (var g in glows) if (g.activeSelf) retired = false;
                Check(retired, "the glow quads and the pool disc are retired (inactive), not toggled back on at night");

                if (Shader.Find("PSX/Halo") == null) Skip("the Halos child: PSX/Halo is not found (see above)");
                else
                {
                    // Found afresh after every conversion: a conversion REBUILDS
                    // the halo (idempotence by replacement), so a renderer held
                    // across one is a destroyed object.
                    Transform Halos() => group.transform.Find("Halos");
                    bool Shows(Transform h)
                    {
                        var r = h != null ? h.GetComponent<Renderer>() : null;
                        return r != null && r.enabled && h.gameObject.activeInHierarchy;
                    }
                    var halos = Halos();
                    var mf = halos != null ? halos.GetComponent<MeshFilter>() : null;
                    var haloMesh = mf != null ? mf.sharedMesh : null;
                    Check(haloMesh != null && haloMesh.vertexCount == 4 * glows.Count,
                          "one merged Halos child draws the heads", haloMesh != null ? haloMesh.vertexCount : -1);
                    Check(halos != null && (halos.gameObject.hideFlags & HideFlags.DontSave) == HideFlags.DontSave,
                          "and it is DontSave: a tool that saves the scene never bakes it in",
                          halos != null ? halos.gameObject.hideFlags.ToString() : "none");
                    bool litOn = Shows(halos);
                    ng.PreviewBuild(false);
                    var dark = Halos();
                    bool litOff = Shows(dark);
                    // "Still there" is read NOW, before the next conversion.
                    // This check used to test dark != null AFTER the
                    // PreviewBuild(true) below - which rebuilds the halo by
                    // replacement and DestroyImmediate's the very object
                    // 'dark' points at, so Unity's overloaded != said null and
                    // the check FAILED on correct code (2026-09-21: every
                    // other NightGlow check passed; the comment above warns of
                    // exactly this). The code was right; the test held a
                    // renderer across a conversion.
                    bool darkThere = dark != null;
                    ng.PreviewBuild(true);
                    Check(litOn && darkThere && !litOff,
                          "the halo is the one thing the hour switches: lit at night, still there but dark by day",
                          "litOn " + litOn + ", dark!=null " + darkThere + ", litOff " + litOff);
                    retired = !pool.activeSelf;
                    foreach (var g in glows) if (g.activeSelf) retired = false;
                    Check(retired, "and switching it never brings the retired quads back");
                }
            }
            finally
            {
                // The halo mesh is the component's own, and edit mode calls no
                // OnDestroy to free it: take it with the probe.
                var last = root.transform.Find("NightLights/Halos");
                var lastFilter = last != null ? last.GetComponent<MeshFilter>() : null;
                var lastMesh = lastFilter != null ? lastFilter.sharedMesh : null;
                Object.DestroyImmediate(root);
                if (lastMesh != null && !AssetDatabase.Contains(lastMesh)) Object.DestroyImmediate(lastMesh);
                NightGlow.SetAll(keepGlow);
                StreetLights.StreetOn = keepOn;
            }
            StreetLights.Push(at, Vector3.forward);
        }

        /// <summary>
        /// LENS FX: the switch round-trips and is put back (it is the owner's
        /// own PlayerPref under this editor), there is no rain on the glass
        /// without rain in the scene, and with the switch OFF the lens pass
        /// has nothing to draw even on a night that would give it dirt.
        ///
        /// That last one drives SpeedBlur's own per-frame code by name on a
        /// throwaway camera, because LensFx is computed there and nowhere
        /// else. It is proved with a control: the same camera with the switch
        /// ON, on a scene whose PSXGlobals says night — and if the control
        /// could not light the lens in edit mode the log says the OFF check
        /// proves less than it looks.
        /// </summary>
        static void NightLookLens()
        {
            bool was = LensFxPrefs.Enabled;
            int stamp = LensFxPrefs.Changed;
            try
            {
                LensFxPrefs.Toggle();
                Check(LensFxPrefs.Enabled != was && LensFxPrefs.Changed == stamp + 1,
                      "LENS FX toggles, and says so");
                Check(LensFxPrefs.Enabled ? LensFxPrefs.Amount > 0f : LensFxPrefs.Amount == 0f,
                      "OFF is no lens at all", LensFxPrefs.Amount);
                Check(!string.IsNullOrEmpty(LensFxPrefs.Label), "and the menus have a label for it", LensFxPrefs.Label);
            }
            finally { LensFxPrefs.Enabled = was; }
            Check(LensFxPrefs.Enabled == was, "and the switch is left where it was found");

            if (Object.FindAnyObjectByType<WeatherFx>() == null)
                Check(WeatherFx.LensRain == 0f, "no rain on the lens without rain in the scene", WeatherFx.LensRain);

            var keepView = ChaseCamera.Current;
            var camGO = new GameObject("LensProbeCam") { hideFlags = HideFlags.HideAndDontSave };
            // NOT hidden: SpeedBlur finds the scene's PSXGlobals by a type
            // search, which is not promised to see DontSave objects. Destroyed
            // in the finally, so nothing is left in whatever scene is open.
            var envGO = new GameObject("LensProbeGlobals");
            try
            {
                LensFx.PreviewSet(null, 0f, 0f, 0f, 0f);
                var globals = envGO.AddComponent<PSXGlobals>();
                globals.night = 1f;
                var cam = camGO.AddComponent<Camera>();
                var blur = camGO.AddComponent<SpeedBlur>();
                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                CallMessage(blur, "OnEnable");
                // The lens takes its night from the SCENE's PSXGlobals, found
                // once by type — which, with a race scene still open from an
                // earlier test, may be that scene's rather than this night
                // one. Hand it this one so the control is a control.
                var sceneField = typeof(SpeedBlur).GetField("sceneGlobals",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Public);
                if (sceneField != null && sceneField.FieldType == typeof(PSXGlobals)) sceneField.SetValue(blur, globals);

                LensFxPrefs.Enabled = true;
                CallMessage(blur, "Update");
                CallMessage(blur, "LateUpdate");
                bool control = LensFx.Active && LensFx.Camera == cam;

                LensFxPrefs.Enabled = false;
                CallMessage(blur, "Update");
                CallMessage(blur, "LateUpdate");
                Check(!(LensFx.Active && LensFx.Camera == cam),
                      "LENS FX: OFF draws no lens, even at night",
                      "active " + LensFx.Active + ", rain " + LensFx.Rain.ToString("0.00") +
                      ", dirt " + LensFx.Dirt.ToString("0.00"));
                if (!control)
                    Line("  note the control (switch ON, a night scene) did not light the lens in edit mode, " +
                         "so the OFF check above proves less than it says");
            }
            finally
            {
                LensFxPrefs.Enabled = was;
                LensFx.PreviewSet(null, 0f, 0f, 0f, 0f);
                SpeedBlur.Preview(null, 0f);
                ChaseCamera.PreviewView(keepView);
                Object.DestroyImmediate(envGO);
                Object.DestroyImmediate(camGO);
            }
        }

        /// <summary>Call a MonoBehaviour message by name, as the player loop
        /// would. False when there is no such method or it threw (which edit
        /// mode is allowed to make it do; said in the log).</summary>
        static bool CallMessage(Object target, string method)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var mi = target.GetType().GetMethod(method, any, null, System.Type.EmptyTypes, null);
            if (mi == null) return false;
            try { mi.Invoke(target, null); return true; }
            catch (System.Reflection.TargetInvocationException e)
            {
                Line("  note " + target.GetType().Name + "." + method + " threw in edit mode: " +
                     (e.InnerException != null ? e.InnerException.Message : e.Message));
                return false;
            }
        }

        /// <summary>"The speedometers look a little too modern, but I like
        /// that they are transparent": the HUD pair is smoked glass, see-
        /// through but dark enough to read on; the cockpit's binnacle is an
        /// instrument in a dashboard and stays opaque.</summary>
        static void NightLookGauges()
        {
            float hud = GaugeCluster.HudFaceAlpha, cockpit = GaugeCluster.CockpitFaceAlpha;
            Check(hud > 0.2f && hud < 0.7f, "the HUD dials are smoked glass: translucent, but a face to read on", hud);
            Check(Mathf.Approximately(cockpit, 1f), "the cockpit binnacle stays opaque", cockpit);
        }

        /// <summary>
        /// "The RPM redline should not extend past RPM max, especially not
        /// extending into temp gauge" (the owner, 2026-09-21). It was the
        /// COOLANT band doing it: drawn from the damage line with no end, it
        /// followed the ring past H round the dead wedge to the end of the rev
        /// scale, where it met the redline and read as one arc. Then, the same
        /// day: "there should not be a circumferential red line in the temp
        /// gauge. Just the red tick mark." So the band is gone. Bakes a HUD
        /// tach face the way a race does and scans the ring, by bearing from
        /// straight down, for red: none along the coolant scale but H's own
        /// mark, none between H and the end of the rev scale — and the H mark
        /// and the redline both present, so the scan cannot pass by finding no
        /// red anywhere.
        /// </summary>
        static void GaugeRedBands()
        {
            const int radius = 108;
            const float redFrac = 0.8f;
            GaugeRedBandsOf(GaugeCluster.BakeTachFaceForCheck(radius, redFrac), redFrac);
            Line("    the same rules on the new dials' print (GaugeLook):");
            GaugeRedBandsOf(GaugeCluster.NewTachFaceForCheck(radius, redFrac), redFrac);
        }

        /// <summary>The new gauges (GaugeLook, 2026-12-24): their shaders are there, every character they print is drawn, no
        /// warning lamp stands on another, every gear is its own figure on the LCD, and the print is there and only at its
        /// place: the redline starts at the redline.</summary>
        static void GaugeLookChecks()
        {
            Check(Shader.Find("PSX/CabinGauge2") != null && Shader.Find("PSX/HudGauge") != null, "new gauges: PSX/CabinGauge2 and PSX/HudGauge exist", null);
            string lost = "";
            foreach (var s in new[] { "0123456789", "x1000 r/min", "x1000", "MPH", "km/h", "KM/H", SpeedUnits.Label, "CHEF", "MT", "AT", "ABS" })
                if (!GaugeLook.Has(s)) lost += " " + s;
            Check(lost.Length == 0, "new gauges: every character on a face is drawn", lost);
            float a = GaugeLook.LampsClear(GaugeLook.CabinLamp, GaugeLook.CabinLampSize), b = GaugeLook.LampsClear(GaugeLook.PlateLamp, GaugeLook.PlateLampSize);
            Check(a > 0f && b > 0f, "new gauges: no warning lamp stands on another", "cockpit " + a.ToString("0.000") + ", over the road " + b.ToString("0.000"));
            var seen = new System.Collections.Generic.HashSet<float>();
            for (int g = -1; g <= 6; g++) seen.Add(GaugeLook.GearBits(g));
            Check(seen.Count == 8 && !seen.Contains(0f), "new gauges: R, N and 1 to 6 are eight different figures on the LCD", seen.Count);
            var ink = new GaugeLook.FaceInk(256);
            GaugeLook.Tach(ink, 9000f, 7000f / 9000f, false);
            int Red(float deg) { float q = deg * Mathf.Deg2Rad, r = 0.462f * 0.962f; return ink.Pixels[(int)((0.5f + Mathf.Cos(q) * r) * 256) * 256 + (int)((0.5f + Mathf.Sin(q) * r) * 256)].g; }
            float at = Mathf.Lerp(GaugeLook.From, GaugeLook.To, 7f / 9f);
            Check(Red(at + 3f) > 200 && Red(GaugeLook.To - 3f) > 200 && Red(at - 4f) == 0 && Red(0f) == 0, "new gauges: the cockpit's red band starts at the redline and ends with the scale",
                  Red(at - 4f) + " " + Red(at + 3f) + " " + Red(GaugeLook.To - 3f));
        }

        static void GaugeRedBandsOf(Texture2D tex, float redFrac)
        {
            try
            {
                int size = tex.width;
                float half = size * 0.5f;
                var px = tex.GetPixels32();
                // Red: ClusterBulbs.Red (D8 22 18) and nothing the bulbs or the
                // halos make. Orange (FF 85 33) has too much green to count.
                int RedBetween(float fromDeg, float toDeg)
                {
                    int n = 0;
                    for (float b = fromDeg; b <= toDeg; b += 0.25f)
                    {
                        float a = b * Mathf.Deg2Rad;
                        for (float r = 0.84f; r <= 0.97f; r += 0.004f)
                        {
                            int x = Mathf.FloorToInt(half + r * half * Mathf.Sin(a));
                            int y = Mathf.FloorToInt(half - r * half * Mathf.Cos(a));
                            if (x < 0 || y < 0 || x >= size || y >= size) continue;
                            var c = px[y * size + x];
                            if (c.a > 128 && c.r > 150 && c.g < 90 && c.b < 90) n++;
                        }
                    }
                    return n;
                }

                float hot = GaugeCluster.SubRingBearing(1f);
                float sweepEnd = GaugeCluster.SweepEndBearing;
                Check(sweepEnd > hot + 10f, "the rev scale ends well clear of H on the ring",
                      sweepEnd.ToString("0.0") + " vs " + hot.ToString("0.0"));
                // H's own end mark is red and leans in along its ray, so the
                // clear stretch starts a couple of degrees past it.
                int stray = RedBetween(hot + 2.5f, sweepEnd - 1.5f);
                Check(stray == 0, "no red on the ring between H and the end of the rev scale", stray + " px");
                // H's mark leans in along its ray from the pin to ~15.6
                // degrees of bearing and is a degree either side of that wide,
                // so everything short of hot - 5 is ring with no mark on it.
                int band = RedBetween(-(sweepEnd - 1.5f), hot - 5f);
                Check(band == 0, "no red line along the coolant scale: just the red H mark", band + " px");
                Check(RedBetween(hot - 3f, hot + 1f) > 0, "and that H mark IS red");
                // The redline runs from redFrac of the sweep to its end. In
                // bearing from straight down that is sweepEnd up to
                // sweepEnd + (1 - redFrac) of the sweep.
                float redSpan = (1f - redFrac) * (360f - 2f * sweepEnd);
                Check(RedBetween(sweepEnd + 1.5f, sweepEnd + redSpan - 1.5f) > 0,
                      "and the redline is on the rev scale, ending at its max");
            }
            finally { Object.DestroyImmediate(tex); }
        }

        /// <summary>
        /// What the scene build writes: the road material wet-capable, the
        /// scenery dry, the tower facade lighting its windows through a mask
        /// imported under its committed GUID. Only meaningful for a scene built
        /// by the builder as it is now — so each part SKIPS, with a note, when
        /// the scene is older than the builder file that makes it.
        /// </summary>
        static void NightLookBuiltMaterials()
        {
            const string matDir = "Assets/PSXRacing/Materials/";
            const string builder = "Assets/PSXRacing/Editor/PSXRacingBuilder.cs";
            const string cityBuilder = "Assets/PSXRacing/Editor/PSXRacingBuilder.City.cs";
            const string nightDir = "Assets/PSXRacing/Art/City/Night";
            const string towerMask = nightDir + "/city_facade_tower_night.png";
            string circuit = TrackCatalog.At(TrackCatalog.CheckVenue).id;

            if (!BuiltSince("Assets/PSXRacing/Scenes/" + circuit + ".unity", out string why, builder))
                Skip("wet road materials: " + why);
            else
            {
                var road = AssetDatabase.LoadAssetAtPath<Material>(matDir + circuit + "_Road.mat");
                if (road == null) Skip(circuit + "_Road.mat is not in this project");
                else if (!road.HasProperty("_Wet")) Skip(circuit + "_Road.mat's shader has no _Wet here (shaders not copied?)");
                else Check(Mathf.Approximately(road.GetFloat("_Wet"), 1f),
                           circuit + "_Road takes the wet (_Wet 1): rain and the damp night reach the tarmac",
                           road.GetFloat("_Wet"));

                Material scenery = null;
                foreach (var guid in AssetDatabase.FindAssets("scenery_ t:Material", new[] { "Assets/PSXRacing/Materials" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!System.IO.Path.GetFileName(path).StartsWith("scenery_")) continue;
                    var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (m != null && m.shader != null && m.shader.name == "PSX/Lit" && m.HasProperty("_Wet")) { scenery = m; break; }
                }
                if (scenery == null) Skip("no PSX/Lit scenery_*.mat with _Wet in this project");
                else Check(scenery.GetFloat("_Wet") == 0f, scenery.name + " stays dry (_Wet 0): a wall is not a puddle",
                           scenery.GetFloat("_Wet"));
            }

            // The mask is one of the build's INPUTS: a Charlotte built before
            // the masks reached this project baked its towers dark, correctly.
            if (!System.IO.File.Exists(towerMask))
                Skip("night windows: " + towerMask + " is not in this project");
            else if (!BuiltSince("Assets/PSXRacing/Scenes/Charlotte.unity", out why, builder, cityBuilder, towerMask))
                Skip("night windows: " + why);
            else
            {
                var tower = AssetDatabase.LoadAssetAtPath<Material>(matDir + "CityFacadeTower.mat");
                if (tower == null) Skip("CityFacadeTower.mat is not in this project");
                else if (!tower.HasProperty("_NightWin")) Skip("CityFacadeTower's shader has no _NightWin here (shaders not copied?)");
                else
                {
                    Check(tower.GetFloat("_NightWin") > 0.5f, "CityFacadeTower lights its windows at night (_NightWin 1)",
                          tower.GetFloat("_NightWin"));
                    Check(tower.GetTexture("_NightMask") != null, "through its window mask");
                }
                var brick = AssetDatabase.LoadAssetAtPath<Material>(matDir + "CityFacadeBrick.mat");
                if (brick != null && brick.HasProperty("_NightWin"))
                    Check(brick.GetFloat("_NightWin") < 0.5f, "plain brick has no windows to light (_NightWin 0)",
                          brick.GetFloat("_NightWin"));
            }

            if (!AssetDatabase.IsValidFolder(nightDir)) Skip("window masks: " + nightDir + " is not in this project");
            else
            {
                string lost = "";
                foreach (var (name, guid) in new[]
                {
                    ("tower", "aad215abb9184a449b7120045a9c4780"), ("mid", "0a93143a3daf41b2b0f6f04762864cdb"),
                    ("shops", "91ec4354231c428196dc8ac00f1f2124"),
                    ("house", "cd8e0e01e5fe4b6f9b06826bbfb4b038"),
                    // the code-drawn glass front and its mask left on 10-04 (24bc41dd): the towers wear the facade atlas
                    ("facade atlas", "bad0ce1c829248618042ac4d16e15c30"),
                })
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    string dir = name == "facade atlas" ? "Assets/PSXRacing/Art/City/Facade" : nightDir;
                    if (string.IsNullOrEmpty(path) || !path.StartsWith(dir + "/")) lost += name + " ";
                }
                Check(lost.Length == 0,
                      "every window mask is imported under its committed GUID (a sandbox-minted one dies on the next mirror)",
                      lost.Length > 0 ? lost : null);
            }
        }

        /// <summary>Was <paramref name="scene"/> written after every one of
        /// <paramref name="sources"/> last changed? A scene older than its
        /// builder was built by a different builder, and what it baked says
        /// nothing about this one.</summary>
        static bool BuiltSince(string scene, out string why, params string[] sources)
        {
            if (!System.IO.File.Exists(scene))
            {
                why = System.IO.Path.GetFileName(scene) + " is not built here (run the scene build)";
                return false;
            }
            var built = System.IO.File.GetLastWriteTimeUtc(scene);
            foreach (var src in sources)
            {
                if (!System.IO.File.Exists(src)) continue;
                var changed = System.IO.File.GetLastWriteTimeUtc(src);
                if (changed > built)
                {
                    why = System.IO.Path.GetFileName(scene) + " (" + built.ToLocalTime().ToString("MM-dd HH:mm") +
                          ") predates " + System.IO.Path.GetFileName(src) + " (" +
                          changed.ToLocalTime().ToString("MM-dd HH:mm") + "): run the full scene build";
                    return false;
                }
            }
            why = "";
            return true;
        }

        /// <summary>
        /// The height bands a lamp's clearance is judged in, measured from the
        /// GROUND it stands on (its foot plus the sink). A road whose surface
        /// is more than <see cref="LampBelowM"/> under that ground is below a
        /// bank — a trench, a road in a cut — and a post at the top of the bank
        /// is not standing in it. Up to <see cref="LampOverM"/> (a car's
        /// height) above the ground it is the SAME level, a carriageway the
        /// post must stand clear of; anything higher is overhead, a deck the
        /// post would stand under. One metre down is the band the placement
        /// itself always clears (its own reference is the drawn edge, which a
        /// verge may fall up to 1.5 m from, and it refuses anything within a
        /// metre from 2.55 m under that edge upward), so a lamp that fails
        /// here is a lamp the placement let through, never one it had no
        /// reason to refuse.
        /// </summary>
        const float LampBelowM = 1.0f, LampOverM = RoadsideRules.CarBandM;
        /// <summary>Plan clearance every post keeps from every road in those
        /// bands (the placement asks for 1.0).</summary>
        const float LampClearM = 0.8f;

        /// <summary>The city's lamp posts and nothing else.</summary>
        public static void RunCityLamps()   // only this, also without Unity: tools\citysim.ps1 -Method PSXRacing.EditorTools.LifeSimSelfTest.RunCityLamps
        {
            log = new StringBuilder();
            failures = 0;
            NightLookCityLamps();
            Debug.Log(log + (failures == 0 ? "CITY LAMPS OK" : "CITY LAMPS FAILED (" + failures + ")"));
        }

        /// <summary>
        /// Charlotte's street lamps, straight off the tile builder for the four
        /// tiles round uptown: there are some, and every post stands at least
        /// 0.8 m outside every carriageway at its level — the owner's DOT rule
        /// is that a rigid object stays off the road and out of the recoverable
        /// foreslope, and a post in a lane is a wall nobody can see at night —
        /// and none stands under a road passing over it.
        /// </summary>
        static void NightLookCityLamps()
        {
            var map = PSXRacing.City.CityMap.Get();
            if (map == null) { Skip("city lamps: charlotte_city.bytes is not in this project"); return; }
            var trims = PSXRacing.City.CityMeshes.NodeTrims(map);
            var buildings = PSXRacing.City.CityBuildings.Precompute(map);
            float size = PSXRacing.City.CityMeshes.TileSize;
            // The 2x2 block round the tile corner nearest uptown.
            int tx0 = Mathf.RoundToInt(map.uptown.x / size) - 1;
            int tz0 = Mathf.RoundToInt(map.uptown.y / size) - 1;

            int lamps = 0, inLane = 0, under = 0, noPost = 0;
            float tightest = float.MaxValue;
            string tightWhere = "", firstBad = "", firstUnder = "";
            var scratch = new HashSet<int>();
            for (int dz = 0; dz <= 1; dz++)
                for (int dx = 0; dx <= 1; dx++)
                {
                    var tm = PSXRacing.City.CityMeshes.Build(map, trims, buildings, tx0 + dx, tz0 + dz);
                    int here = 0;
                    foreach (var lamp in tm.lamps)
                    {
                        // A LIGHT WITHOUT A POST - under a canopy or a deck (LampDeck), on a wall (LampWall) - has no
                        // foot to stand anywhere: nothing is drawn or solid there (CityPoles skips the same two kinds).
                        if (lamp.kind == PSXRacing.City.CityMeshes.LampDeck || lamp.kind == PSXRacing.City.CityMeshes.LampWall) { noPost++; continue; }
                        here++;
                        Vector3 foot = tm.origin + lamp.foot;
                        string where = " at (" + foot.x.ToString("0") + ", " + foot.z.ToString("0") + "), kind " + lamp.kind;
                        LampClearance(map, trims, foot, scratch, out float level, out string levelRoad,
                                      out float over, out string overRoad);
                        if (level < tightest) { tightest = level; tightWhere = levelRoad + where; }
                        if (level < LampClearM && inLane++ == 0)
                            firstBad = level.ToString("0.00") + " m from " + levelRoad + where;
                        if (over < LampClearM && under++ == 0)
                            firstUnder = overRoad + where;
                    }
                    lamps += here;
                    Line("       tile " + (tx0 + dx) + "," + (tz0 + dz) + ": " + here + " lamps");
                }
            Check(lamps >= 100, "uptown's four tiles have street lamps on posts", lamps + " on posts, " + noPost + " under canopies and on walls");
            Check(inLane == 0, "every lamp foot stands at least 0.8 m outside every carriageway at its level",
                  inLane > 0 ? inLane + " too close, first " + firstBad
                             : (lamps > 0 ? "tightest " + tightest.ToString("0.00") + " m, " + tightWhere : null));
            Check(under == 0, "no lamp post stands under a road passing over it",
                  under > 0 ? under + ", first under " + firstUnder : null);
        }

        /// <summary>How far a lamp's foot stands, in plan, outside the nearest
        /// road at its own level and the nearest road overhead (negative:
        /// inside its pavement; float.MaxValue: none within 40 m). Pavement is
        /// the ribbon's nominal half width about the OSM centreline, which a
        /// squeeze or a clip only ever narrows.</summary>
        static void LampClearance(PSXRacing.City.CityMap map, PSXRacing.City.CityMeshes.Trims trims, Vector3 foot,
                                  HashSet<int> scratch, out float level, out string levelRoad,
                                  out float over, out string overRoad)
        {
            level = float.MaxValue; over = float.MaxValue;
            levelRoad = ""; overRoad = "";
            float ground = foot.y + PSXRacing.City.CityMeshes.LampSinkM;
            var p = new Vector2(foot.x, foot.z);
            scratch.Clear();
            map.EdgeSegsInRect(p - new Vector2(40f, 40f), p + new Vector2(40f, 40f), scratch);
            foreach (int packed in scratch)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                var e = map.edges[ei];
                if (si + 1 >= e.pts.Length) continue;
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                float len2 = d.sqrMagnitude;
                float t = len2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / len2) : 0f;
                float at = e.s[si] + Mathf.Sqrt(len2) * t;
                float c = Vector2.Distance(p, a + d * t) - trims.ReachAt(e, at);
                float dy = e.YAt(at) - ground;
                if (dy <= -LampBelowM) continue;
                string name = "e" + e.index + " '" + e.name + "' cls " + e.cls;
                if (dy <= LampOverM) { if (c < level) { level = c; levelRoad = name; } }
                else if (c < over) { over = c; overRoad = name + " " + dy.ToString("0.0") + " m up"; }
            }
        }

        static int BenchControls(GameObject root, string prefix)
        {
            int n = 0;
            foreach (var b in root.GetComponentsInChildren<UnityEngine.UI.Button>(false))
                if (b.name.StartsWith(prefix)) n++;
            return n;
        }

        static float StatOf(OwnedCar car, string stat) => stat switch
        {
            "engine" => car.engine,
            "tires" => car.tires,
            "paint" => car.paint,
            _ => car.carHP,
        };
    }
}
