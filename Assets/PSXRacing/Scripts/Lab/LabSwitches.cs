using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>When a LAB row's flip shows: on the next frame, on the next level load, or never at run time
    /// (baked into the scenes or the city tiles by the build).</summary>
    public enum LabWhen { Now, NextLoad, BuiltIn }

    /// <summary>The LAB page's tabs, in strip order.</summary>
    public enum LabGroup { Keep, Rain, Lights, World, Cars, Traffic, Tapes }

    /// <summary>
    /// One DECISION the owner has to make (not one environment variable): a plain name, one line saying what to
    /// look at, and the statics it writes. NEW = every member at its <see cref="newValues"/> value (true unless
    /// said), OLD = the opposite. The game's own code keeps reading its own static; the lab only writes it.
    /// </summary>
    public sealed class LabRow
    {
        public string id;
        public LabGroup group;
        public string name;
        /// <summary>What to look at, one short line (the page's help line).</summary>
        public string look;
        public LabWhen when;
        /// <summary>The variables: one set in the environment holds the row (the test tools depend on it).</summary>
        public string[] env = new string[0];
        /// <summary>"Type.Member" (namespace PSXRacing or PSXRacing.City may be left off): static bool fields or
        /// writable properties. A member that does not exist hides the row (a switch from an unmerged branch).</summary>
        public string[] members = new string[0];
        /// <summary>Per member, its value for NEW (null: true for all).</summary>
        public bool[] newValues;
        /// <summary>The default state, true = NEW (or ON). Null: NEW.</summary>
        public Func<bool> def;
        /// <summary>ON / OFF wording (a player option such as the tunnel lamps) instead of NEW / OLD.</summary>
        public bool option;
        /// <summary>Hidden off the PC profile (the feature is a PC one).</summary>
        public bool pcOnly;
        /// <summary>For a BUILT IN row with no members: a member that must exist for the row to show.</summary>
        public string requires;
        /// <summary>Run after the members are written (a shader global push, a material re-mark...).</summary>
        public Action apply;
        /// <summary>For a BUILT IN row: what this build has, in place of "BUILT IN" (null: "BUILT IN").</summary>
        public Func<string> builtValue;

        // ---- resolved at boot --------------------------------------------
        internal MemberInfo[] resolved;
        internal bool present;
        internal bool envHeld;
        /// <summary>What the page shows and what is saved: live for a NOW row, pending for a NEXT LOAD row.</summary>
        internal bool chosen;

        public bool Default => def == null || def();
        public bool Chosen => chosen;
        public bool EnvHeld => envHeld;
        public bool Present => present;
        public bool Changed => present && when != LabWhen.BuiltIn && chosen != Default;
        public string StateWord(bool v) => option ? (v ? "ON" : "OFF") : (v ? "NEW" : "OLD");
        public bool NewValue(int i) => newValues == null || i >= newValues.Length || newValues[i];
    }

    /// <summary>
    /// THE LAB (owner, 2026-11-23, PC64, over the build folder's eight PSXRacing_*.cmd files: "I really don't
    /// like all these being individual builds that I have to load up separately to test each. Why can't they be
    /// toggles in the main build and I can approve to keep as option or make default?").
    ///
    /// Every rendering / behaviour switch that was a launcher is a row here (<see cref="Register"/>), flipped
    /// in the settings menu's LAB page (<see cref="LabCatalog"/>), live where that is honest, remembered in
    /// PlayerPrefs (psx.lab.&lt;id&gt;).
    ///
    /// PRECEDENCE: a set environment variable wins (the tools set them), then the saved choice, then the default.
    /// TEST RUNS (a perf tour, -batchmode, the editor, -titleshots, PSX_LAB_IGNORE=1) neither read nor write the
    /// saved choices: a Windows player's PlayerPrefs are the owner's, and every measurement would silently follow
    /// his toggles. COST: nothing per frame - the switches stay plain statics read by their own code; this class
    /// runs at boot, on a flip and at a level load.
    ///
    /// RETIRING A ROW (his verdict per row):
    ///  - MAKE IT THE DEFAULT and delete the old path: delete the row's Register line, then the old branch of the
    ///    code and the switch (keep the environment variable only if a tool still sets it).
    ///  - KEEP IT AS AN OPTION: move the row to a normal settings tab as a Step row (SettingsCatalog) over a
    ///    *Prefs class, and delete its Register line here (its saved key can be read once as the option's first
    ///    value: <see cref="SavedChoice"/>).
    ///  - DROP THE NEW PATH: set the row's default to OLD for one build if wanted, then delete the row and the new
    ///    branch of the code.
    /// A retired row's saved key is simply never read again.
    /// </summary>
    public static class LabSwitches
    {
        /// <summary>The saved keys' prefix (the self-test uses its own).</summary>
        public static string KeyPrefix = "psx.lab.";
        static readonly List<LabRow> all = new List<LabRow>();
        static bool booted;

        /// <summary>A test run: saved choices are neither read nor written.</summary>
        public static bool TestRun { get; private set; }

        /// <summary>"LAB: NIGHT 3 old, FAR HAZE old" while any row is off its default; null when none.</summary>
        public static string ChangedLine { get; private set; }
        /// <summary>Bumped on every change (the pause screen re-reads the line by it).</summary>
        public static int Version { get; private set; }

        // =====================================================================
        //  THE ROWS. One Register call per decision; a row is retired by deleting its line.
        // =====================================================================
        static bool uptownOff;
        static void RegisterAll()
        {
            all.Clear();
            // ---- RAIN -----------------------------------------------------------
            Register(new LabRow
            {
                id = "rain2", group = LabGroup.Rain, name = "RAIN 2", when = LabWhen.NextLoad, pcOnly = true,
                look = "Pools, rings and splashes on the road, wipers, tire spray, the rain's sound.",
                env = new[] { "PSX_RAIN2" }, members = new[] { "Rain2.On" },
                def = () => PlatformProfile.PC,
            });
            Register(new LabRow
            {
                id = "rainglass1", group = LabGroup.Rain, name = "RAIN ON GLASS: ROUND 1", when = LabWhen.Now, pcOnly = true,
                look = "Cockpit: the beads and the wipe. Chase: rain on your car, finer streaks in the air.",
                env = new[] { "PSX_RAIN2_STREAKS", "PSX_RAIN2_BEADS2", "PSX_RAIN2_WIPERMAP", "PSX_RAIN2_CARGLASS" },
                members = new[] { "Rain2.Streaks", "Rain2.Beads2", "Rain2.WiperMap", "Rain2.CarGlass" },
                apply = () => Rain2.PushGlass2(),
            });
            Register(new LabRow
            {
                id = "rainglass2", group = LabGroup.Rain, name = "RAIN ON GLASS: ROUND 2", when = LabWhen.Now, pcOnly = true,
                look = "Cockpit: water pushed by the wiper, a covered screen parked. Chase: smaller lens drops.",
                env = new[] { "PSX_RAIN2_BANK2", "PSX_RAIN2_COVER", "PSX_RAIN2_CLEAR", "PSX_RAIN2_LENSDROPS", "PSX_RAIN2_CARBEADS" },
                members = new[] { "Rain2.Bank2", "Rain2.Cover", "Rain2.Clear", "Rain2.LensDrops", "Rain2.CarBeads" },
                apply = () => Rain2.PushGlass2(),
            });
            // rainlook (11-27): the owner's PC82 rain faults (RainLook.cs says what each one changes)
            Register(new LabRow
            {
                id = "softruns", group = LabGroup.Rain, name = "RAIN RUNS ON CAR GLASS", when = LabWhen.Now,
                look = "Chase view in rain: water runs down the glass as thin soft trails, no sliding dark rectangles. Beads unchanged.",
                env = new[] { "PSX_RAINLOOK_RUNS" }, members = new[] { "RainLook.SoftRuns" },
            });
            // rain-1214 (12-14): the owner's PC122 rain faults (RainRule.cs)
            Register(new LabRow
            {
                id = "rainrule", group = LabGroup.Rain, name = "RAIN: WATER BY STRENGTH", when = LabWhen.Now,
                def = () => RainRule.Default,
                look = "Cockpit: light rain leaves scattered small drops the wipers clear; the film and pushed water only in heavy rain. Chase: no drops or streaks sliding over the car; thin runs on doors only.",
                env = new[] { "PSX_RAINRULE" }, members = new[] { "RainRule.On" },
            });
            Register(new LabRow
            {
                id = "wiperglow", group = LabGroup.Rain, name = "WIPER GLOW: TRUE COLORS", when = LabWhen.Now, pcOnly = true,
                look = "Cockpit in rain at night: no red smear on lane lines, blades or windows; lamps glow in their own color.",
                env = new[] { "PSX_RAINLOOK_WIPERGLOW" }, members = new[] { "RainLook.TrueGlow" },
            });
            Register(new LabRow
            {
                id = "cabinmask", group = LabGroup.Rain, name = "CABIN OUT OF REFLECTIONS", when = LabWhen.Now, pcOnly = true,
                look = "Wet roads: no pillar or mirror in the road's reflection; no torn pillar or mirror outlines in the drops.",
                env = new[] { "PSX_RAINLOOK_CABIN" }, members = new[] { "RainLook.CabinMask" },
            });
            Register(new LabRow
            {
                id = "spray2", group = LabGroup.Rain, name = "SPRAY FROM TIRES", when = LabWhen.NextLoad, pcOnly = true,
                look = "Rain spray from the rear tires, low and tire-sized, not out of the tail lamps.",
                env = new[] { "PSX_SPRAY2" }, members = new[] { "TireSpray.Spray2" },
                // the traffic's shared mist lives for the session: built again with the new look
                apply = () => Rain2Traffic.Discard(),
            });
            // wet-look-1217 (12-17): the owner's PC128 slides 11, 13, 16 (WetLook.cs)
            Register(new LabRow
            {
                id = "dampeven", group = LabGroup.Rain, name = "DAMP ROAD EVEN", when = LabWhen.Now,
                look = "Damp or light-rain road: evenly darker with soft 2-18 m variation, no long wet / dry / wet stretches.",
                env = new[] { "PSX_DAMPEVEN" }, members = new[] { "WetLook.DampEven" }, apply = () => WetLook.Push(),
            });
            Register(new LabRow
            {
                id = "paintcoat", group = LabGroup.Cars, name = "PAINT KEEPS ITS COAT", when = LabWhen.Now,
                look = "A clean car in forest shade, under cloud, at dusk: the hood still mirrors trees and sky gaps, never matte.",
                env = new[] { "PSX_PAINTALWAYS" }, members = new[] { "WetLook.PaintAlways" }, apply = () => WetLook.Push(),
            });
            Register(new LabRow
            {
                id = "reflbudget", group = LabGroup.Cars, name = "REFLECTIONS: FRAME FIRST", when = LabWhen.Now,
                look = "CAR REFLECT at 10 to 60 FPS: the game runs faster in the city; the world in the paint updates a little less often when frames are slow. No change at AUTO or FULL.",
                env = new[] { "PSX_REFLBUDGET" }, members = new[] { "ViewRatePrefs.FrameFirst" },
            });
            // srpbatch-1221: Unity's SRP batcher (SrpBatching). OFF is the shipped game to the last property block.
            Register(new LabRow
            {
                // (its key was "srpbatch" in PC138B; a new one, so that the ON of 12-23 is not taken over: one of the four rows that stay
                // OFF until the graphics-card freezes in Charlotte are explained)
                id = "fasterdraw", group = LabGroup.World, name = "FASTER DRAWING", when = LabWhen.Now,
                look = "The same picture, drawn with far less work for the processor: watch the FPS counter in uptown Charlotte. OLD: every material handed over again for every draw.",
                env = new[] { "PSX_SRPBATCH" }, members = new[] { "SrpBatching.On" }, def = () => false,
            });
            // perf-1221 (12-21; CarReflections.Direct.cs): the panorama's faces without a camera each
            Register(new LabRow
            {
                // (its key was "refldirect" up to PC138 and "facesdirect" in PC138B; a new one again, so that a saved ON is not
                // taken over: the first suspect in the graphics-card freezes of 12-23, not proven)
                id = "facesfast", group = LabGroup.Cars, name = "FAST FACES: MAY FREEZE", when = LabWhen.Now, option = true,
                look = "MAY FREEZE THE GAME (December 23; the cause is not proven). Keep it OFF to play. It only draws the world in the paint and the windows with less work; the picture is the same.",
                env = new[] { "PSX_REFLDIRECT" }, members = new[] { "CarReflections.Direct" }, def = () => false,
            });
            // rearglass-1223 (owner 12-23: "Reflections on rear windshield only seem to show on the center")
            Register(new LabRow
            {
                id = "facepose", group = LabGroup.Cars, name = "REFLECTIONS: WHOLE WINDOWS", when = LabWhen.Now,
                look = "With REFLECTIONS: FAST FACES on, from behind the car: the rear window mirrors the sky and the city from edge to edge. OLD: the road in the middle of the glass, black beside it.",
                env = new[] { "PSX_FACEPOSE" }, members = new[] { "FaceDrawer.OwnPose" },
            });
            // (12-23) a window's film of dust and damp: PSXLamps.cginc PSXLampStreaks
            Register(new LabRow
            {
                id = "lampstreak", group = LabGroup.Cars, name = "STREET LAMPS STREAK IN CAR GLASS", when = LabWhen.Now,
                look = "Night in the city, from behind the car: each street lamp you pass runs along the rear window as a soft streak in the lamp's own color; rivals and traffic too, never on the paint. OLD: dry glass shows no lamp.",
                env = new[] { "PSX_LAMPSTREAK" }, members = new[] { "LampStreak.On" }, def = () => false,
            });
            Register(new LabRow
            {
                id = "glasssky", group = LabGroup.Cars, name = "CAR GLASS: DAY SKY EDGE TO EDGE", when = LabWhen.Now,
                look = "By day, from behind the car: the blue sky stands in the whole rear window and a cloud is a pale shape in it. OLD: a dark pane with a small cloud cut out white in the middle. Night is the same in both.",
                env = new[] { "PSX_GLASSSKY" }, members = new[] { "GlassSky.On" }, def = () => true,
            });
            Register(new LabRow
            {
                id = "glasssun", group = LabGroup.Cars, name = "CAR GLASS: THE SUN SMALL AND BRIGHT", when = LabWhen.Now,
                look = "By day with the sun behind you, at the rear window of the car in front or your own: a small bright sun with a faint glow round it. OLD: a wide white patch over part of the window. The paint and the night are the same in both.",
                env = new[] { "PSX_GLASSSUN" }, members = new[] { "GlassSun.On" }, def = () => false,
            });
            Register(new LabRow
            {
                id = "paintedge", group = LabGroup.Cars, name = "PAINT: SOFT EDGES IN THE MIRROR", when = LabWhen.Now,
                look = "By day on a red, orange or blue car, and on any car in the shade of trees: clouds and trees in the roof and trunk fade into the color. OLD: patches with a hard edge. Black cars and the night are the same in both.",
                env = new[] { "PSX_PAINTEDGE" }, members = new[] { "PaintEdge.On" }, def = () => false,
            });
            // envpacks-1224 (owner 12-24: "Added some new modular environments that will be important")
            Register(new LabRow
            {
                id = "carrooms", group = LabGroup.Cars, name = "CARS IN ROOMS", when = LabWhen.Now, pcOnly = true,
                look = "Open MY CARS: your car stands in your garage at home, lit by the hour and the weather. At CRESTLINE MOTORS and in the shop it stands there. OLD: the black stage.",
                env = new[] { "PSX_ROOMS" }, members = new[] { "EnvRoom.On" },
                builtValue = () => EnvRoom.InBuild ? null : "NOT IN THIS BUILD",
            });
            // (12-23, owner: "hud jiggles" in a pause)
            Register(new LabRow
            {
                id = "hudsteady", group = LabGroup.World, name = "HUD: STEADY", when = LabWhen.Now,
                look = "In Charlotte, driving and paused: the speedo, the map and the times stand still on the screen. OLD: they may tremble a little.",
                env = new[] { "PSX_HUDSTEADY" }, members = new[] { "SpeedBlur.HudSteady" },
            });
            Register(new LabRow
            {
                // (its key was "mirrordirect" up to PC138 and "mirrorsdirect" in PC138B; the same reason as FAST FACES: it draws the same way)
                id = "mirrorsfast", group = LabGroup.Cars, name = "FAST MIRRORS: MAY FREEZE", when = LabWhen.Now, option = true,
                look = "MAY FREEZE THE GAME (December 23; the cause is not proven). Keep it OFF to play. It only draws the rear-view and door mirrors with less work; the picture is the same.",
                env = new[] { "PSX_MIRRORDIRECT" }, members = new[] { "CockpitInterior.MirrorsDirect" }, def = () => false,
            });
            Register(new LabRow
            {
                id = "forestreach", group = LabGroup.World, name = "CITY TREES: NO EMPTY DRAWS", when = LabWhen.Now, pcOnly = true,
                look = "Charlotte's trees must look the same; the game no longer asks for tree lists that hold no tree.",
                env = new[] { "PSX_FOREST_FINEREACH" }, members = new[] { "MeshForest.FineReach" }, def = () => false,
            });
            // perfbox-1224: each view its own list of parked cars and building pieces (CityPropKit.View)
            Register(new LabRow
            {
                id = "propview", group = LabGroup.World, name = "PARKED CARS: FEWER DRAWS", when = LabWhen.Now,
                look = "Charlotte's parking lots, porches, signs and steeples must look the same, in the paint and in the mirrors too; the game no longer draws the ones behind you.",
                env = new[] { "PSX_PROPVIEW" }, members = new[] { "City.CityPropKit.PerView" }, def = () => false,
            });
            // perf3-1225 (owner 12-24: "Charlotte FPS bogged occasionally", "it ran very poorly"): the long frames, written down and cured
            Register(new LabRow
            {
                id = "longframes", group = LabGroup.World, name = "WRITE LONG FRAMES DOWN", when = LabWhen.Now, option = true,
                look = "Nothing to see. The game notes each stutter in its log: when, where on the map, how long, and what it was doing.",
                env = new[] { "PSX_LONGFRAMES" }, members = new[] { "LongFrames.On" }, def = () => false, apply = () => LongFrames.Apply(),
            });
            Register(new LabRow
            {
                id = "mapworker", group = LabGroup.World, name = "MINIMAP: SMOOTHER FRAMES", when = LabWhen.Now,
                look = "Charlotte's round map must look and turn the same, at speed and in sharp bends; the game no longer waits for its streets to be drawn.",
                env = new[] { "PSX_MAPWORKER" }, members = new[] { "HudMinimap.Worker" }, def = () => false,
            });
            Register(new LabRow
            {
                id = "framepace", group = LabGroup.World, name = "CHARLOTTE: ONE JOB A FRAME", when = LabWhen.Now,
                look = "Drive fast into Uptown: fewer stutters as new blocks come in. The skyline, the far buildings and the red roof lights must look the same.",
                env = new[] { "PSX_FRAMEPACE" }, members = new[] { "CityFramePace.On" }, def = () => false,
            });
            // srpbatch-1221: where a tree list begins stands in its draw command, no property block a draw (MeshForest.BaseFromArgs)
            Register(new LabRow
            {
                // (its key was "foreststart" in PC138B; a new one, so that the ON of 12-23 is not taken over: one of the four rows that stay
                // OFF until the graphics-card freezes in Charlotte are explained)
                id = "treeslight", group = LabGroup.World, name = "TREES: LIGHTER DRAWS", when = LabWhen.Now, pcOnly = true,
                look = "Every tree and plant must look the same, in Charlotte and on the stages; each of their draws asks less of the processor.",
                env = new[] { "PSX_FOREST_ARGSBASE" }, members = new[] { "MeshForest.BaseFromArgs" }, def = () => false,
            });
            // water-1221 (owner 12-21: "the new water assets are only used on Lake Lure ... New water assets/physics not
            // used in Charlotte or beach maps")
            Register(new LabRow
            {
                id = "waterphys", group = LabGroup.World, name = "WATER: ONE PHYSICS", when = LabWhen.Now,
                look = "Drive into Lake Lure, the Rocky Broad, a Charlotte creek or pond, or the Bogue sea: the tires wade and drag, deep water lifts and slows the car and throws spray, running water pushes it downstream; a race puts you back a second after you go under; IN THE WATER everywhere. OLD: only the coast's sea counted.",
                env = new[] { "PSX_WATERPHYS" }, members = new[] { "WaterBodies.PhysicsOn" }, def = () => false,
            });
            Register(new LabRow
            {
                id = "seahd", group = LabGroup.World, name = "BEACH: HD WATER", when = LabWhen.Now, pcOnly = true,
                look = "Bogue Banks (Emerald Isle, the bridges): the ocean and the sound drawn with the HD water of Lake Lure - surf line, wet sand, mirrored sky. OLD: the classic sea.",
                env = new[] { "PSX_WATER_HD_SEA" }, members = new[] { "WaterLook.SeaOn" }, def = () => WaterLook.SeaDefault,
                apply = () => WaterLook.Refresh(false),
            });
            // light-1231 (his PC152, slide 3): CityTileFixes.Gates.cs. A tile is read once, so a change shows in the next free roam
            Register(new LabRow
            {
                id = "deckgates", group = LabGroup.World, name = "PARKING DECKS: SHUT OR OPEN", when = LabWhen.NextLoad, pcOnly = true,
                look = "Uptown, a parking deck you cannot drive into: its entrance has a steel shutter. OLD: you see floors and cars behind three posts and cannot get in. The decks you can drive into stay as they are.",
                env = new[] { CityTileFixes.GatesEnv }, members = new[] { "CityTileFixes.Gates" }, def = () => true,
            });
            Register(new LabRow
            {
                id = "cityflow", group = LabGroup.World, name = "CHARLOTTE: RUNNING WATER", when = LabWhen.NextLoad,
                look = "Charlotte's creeks and rivers (Sugar Creek, the Catawba from the Wilkinson Blvd bridge): the water runs downstream, deeper mid-channel, and carries a car. OLD: still, like a pond.",
                env = new[] { "PSX_WATER_CITYFLOW" }, members = new[] { "WaterBodies.CityFlow" }, def = () => false,
            });
            // water3-1221
            Register(new LabRow
            {
                // (its key was "rapids" up to PC137; a new one, so that a choice saved for the old foam is not taken for this)
                id = "riverwhite", group = LabGroup.World, name = "RIVER: WHITE WATER AT ITS ROCKS", when = LabWhen.Now, pcOnly = true, option = true,
                look = "Chimney Rock to Bat Cave beside US 64/74A: a little white water against the upstream side of the boulders that stand in the Rocky Broad, where it falls, and a short tail behind them. Everywhere else smooth running water. OFF: no white water at all.",
                env = new[] { "PSX_WATER_RAPIDS" }, members = new[] { "WaterLook.Rapids" }, def = () => WaterLook.RapidsDefault,
            });
            Register(new LabRow   // water4-1222
            {
                id = "watermirror", group = LabGroup.World, name = "WATER: NO SKY DOTS IN THE TREES", when = LabWhen.Now, pcOnly = true, option = true,
                look = "Any calm water with trees behind it (Lake Lure, the Rocky Broad, a Charlotte pond), with REFLECTIONS on: the mirrored trees are whole. OFF: they are full of small blue dots of sky.",
                env = new[] { "PSX_WATER_MIRRORPAST" }, members = new[] { "WaterLook.MirrorPast" }, def = () => WaterLook.MirrorPastDefault,
            });
            Register(new LabRow
            {
                id = "farcut", group = LabGroup.World, name = "BEACH: NO GROUND OVER THE SAND", when = LabWhen.Now, pcOnly = true, option = true,
                look = "The ocean beach at Emerald Isle, and the shores at the coast bridges: no brown slabs of far ground hanging over the sand and the water's edge. OFF: the slabs are back. If you see a hole in the ground at a shore, switch this OFF and look again.",
                env = new[] { "PSX_FARCUT" }, members = new[] { "FarGroundCut.On" },
            });
            if (Resources.Load<TextAsset>("beachshore") != null) Register(new LabRow   // (only in a build whose scene has it: the stage builder leaves the mark)
            {
                id = "beachshore", group = LabGroup.World, name = "EMERALD ISLE: SURF + WET SAND", when = LabWhen.BuiltIn,
                look = "Drive onto the ocean beach: a sloping shore, rollers that break and run in, a sheet of foam running up the sand, wet sand that mirrors the sky. OLD: a flat sheet meeting dry sand at a step.",
                env = new[] { "PSX_BEACH_SHORE" }, members = new string[0], requires = "WaterLook.SeaOn",
                builtValue = () => "NEW (BUILD)",
            });
            // round LIFE-1219 (owner's slides 5, 11 and 7 of 2026-12-19)
            Register(new LabRow
            {
                id = "freeroamkeeps", group = LabGroup.Cars, name = "FREE ROAM: NO WARP", when = LabWhen.Now,
                look = "Free roam: drive down a bank off the street (Beatties Ford Road to the railway) or get stuck - the car stays; only your reset moves it. OLD: warped back to the road.",
                env = new[] { "PSX_FREEROAM_KEEPS" }, members = new[] { "StuckRecovery.FreeRoamKeepsCar" },
            });
            Register(new LabRow
            {
                id = "dashlamps", group = LabGroup.Cars, name = "WARNING LAMPS, NOT TEXT", when = LabWhen.Now,
                look = "Lamps between the dials (and on the cockpit's rev counter): temp, oil, battery, brake, fuel, check engine, ABS. OLD: the red '! TEMP' line.",
                env = new[] { "PSX_DASHLAMPS" }, members = new[] { "WarningLamps.On" },
            });
            Register(new LabRow
            {
                id = "gauges", group = LabGroup.Cars, name = "NEW GAUGES", when = LabWhen.Now,
                look = "Speedometer and tachometer, in the cockpit and over the road: printed faces with depth, a needle with a shadow, the gear on an LCD, warning lamps as lit symbols, sharp at 4K. OLD: the flat ones.",
                env = new[] { "PSX_GAUGES" }, members = new[] { "GaugeLook.On" },
            });
            Register(new LabRow
            {
                id = "cockpitblur", group = LabGroup.Cars, name = "COCKPIT SPEED BLUR", when = LabWhen.Now,
                look = "Cockpit view past 60 mph: the road and roadside through the glass smear like the other views; dash, wheel and hands sharp. OLD: no blur through the glass.",
                env = new[] { "PSX_COCKPIT_BLUR" }, members = new[] { "SpeedBlur.CockpitThroughGlass" },
            });
            Register(new LabRow
            {
                id = "cockpithud", group = LabGroup.Cars, name = "COCKPIT: CLEAN HUD", when = LabWhen.Now,
                look = "Cockpit view: no FUEL %, road name, FREE ROAM, destination line or MENU button (touch keeps MENU). Race position, lap and time stay. OLD: all shown.",
                env = new[] { "PSX_COCKPIT_CLEANHUD" }, members = new[] { "RaceHUD.CleanCockpitHud" },
            });
            Register(new LabRow
            {
                id = "replaydamage", group = LabGroup.Tapes, name = "REPLAY: DAMAGE IN TIME", when = LabWhen.Now,
                look = "Crash in a race, watch the replay: the car starts as it came out and each dent, pane and lamp appears at the moment of the hit. OLD: the finished damage from the first second.",
                env = new[] { "PSX_REPLAY_DAMAGE" }, members = new[] { "DamageLook.ReplayInTime" },
            });
            Register(new LabRow
            {
                id = "pizzacamfoot", group = LabGroup.Cars, name = "PIZZA CAM OFF ON FOOT", when = LabWhen.Now,
                look = "Walk a pizza to a door: no pizza cam picture while you are out of the car.",
                env = new[] { "PSX_PIZZACAM_FOOT" }, members = new[] { "PizzaCam.PizzaCamOffFoot" },
            });
            Register(new LabRow
            {
                id = "farkeep", group = LabGroup.Rain, name = "FAR WET KEEPS ITS LIGHT", when = LabWhen.Now,
                look = "Damp road, dusk or night: rails, manhole lids and damp patches 60-150 m off stay their near brightness, no sky-blue glow.",
                env = new[] { "PSX_FARKEEP" }, members = new[] { "WetLook.FarKeep" }, apply = () => WetLook.Push(),
            });
            // ---- LIGHTS ---------------------------------------------------------
            Register(new LabRow
            {
                id = "lightlook", group = LabGroup.Lights, name = "LIGHT LOOK", when = LabWhen.Now,
                look = "Lamp heads as points to the horizon, far road pools, car lamps far off, the glow on wet glass.",
                env = new[] { "PSX_LIGHT_LOOK", "PSX_RAIN2_LAMPGLOW" }, members = new[] { "LightLook.On", "Rain2.LampGlow" },
                apply = () => { LightLook.CarPointsAtStart = LightLook.On && LightLook.CarPoints; Rain2.PushGlass2(); },
            });
            Register(new LabRow
            {
                id = "nopop", group = LabGroup.Lights, name = "LIGHTS: NO POP-IN", when = LabWhen.Now,
                look = "Street lamps and their pools fade in as you drive up; none switch on in front of you.",
                env = new[] { "PSX_LIGHT_NOPOP" }, members = new[] { "StreetLights.NoPop" },
            });
            Register(new LabRow
            {
                id = "night3", group = LabGroup.Lights, name = "NIGHT 3", when = LabWhen.Now,
                look = "The city at night: how dark it is between lamps, the lamp pools, the sky glow.",
                env = new[] { "PSX_NIGHT3" }, members = new[] { "StreetLights.Night3" },
            });
            // NIGHT 4 (city-night4): flips live - the static field is gathered and splatted again (each lamp's
            // view is kept, found once), the sky, the albedo cap and the car reach follow the static every frame
            Register(new LabRow
            {
                id = "night4", group = LabGroup.Lights, name = "NIGHT 4", when = LabWhen.Now,
                look = "Lamps and headlights blocked by walls, buildings, medians and rock; one smooth night sky; pale pavements no brighter than the road.",
                env = new[] { "PSX_NIGHT4" }, members = new[] { "StreetLights.Night4" },
                def = () => false,   // (PC67) OLD until the lane paint keeps its white under NIGHT 4
                apply = () => StreetLights.N4TouchNow(),
            });
            // LIGHTS (12-21): the light-blocking half of NIGHT 4 alone, reworked (StreetLights.LightWalls)
            Register(new LabRow
            {
                id = "lightwalls", group = LabGroup.Lights, name = "LIGHTS STOP AT WALLS", when = LabWhen.Now,
                look = "Night: your beam ends at a median barrier, a wall, a building or rock, and the ground behind stays dark; a street lamp lights nothing behind a building or under a bridge. OLD: light goes through.",
                env = new[] { "PSX_LIGHTWALLS" }, members = new[] { "StreetLights.LightWalls" },
                def = () => StreetLights.LightWallsDefault,
                apply = () => StreetLights.N4TouchNow(),
            });
            // lampstill-1230 (his PC150 replay video, 12-30): CarLights.PoolMap.cs
            Register(new LabRow
            {
                id = "poolonce", group = LabGroup.Lights, name = "FAR HEADLIGHTS: STEADY MAP", when = LabWhen.Now,
                look = "Night, a race or a replay: the light the far cars throw on the road stays put; it is never wiped while the screen may still need it. The picture looks the same; this only closes one way that light could blink. OLD: wiped and drawn anew twice in every picture, even in a pause.",
                env = new[] { "PSX_POOLONCE" }, members = new[] { "CarLights.PoolOnce" },
                def = () => CarLights.PoolOnceDefault,
            });
            // light-1231 (his PC152, slide 16): CarLights.BeamCap.cs, PSXHeadlights.cginc PSXBeamSum
            Register(new LabRow
            {
                id = "beamcap", group = LabGroup.Lights, name = "NIGHT LIGHT: NO WASHOUT", when = LabWhen.Now,
                look = "Night, a race, cars close together with their lights on you: the road stays asphalt gray, and the paint shows lamps and sky. In the city: walls beside the low black post lamps keep their own gray. OLD: all lights add up until road, grass, walls and cars are one pale tone.",
                env = new[] { CarLights.BeamCapEnv }, members = new[] { "CarLights.BeamCap" },
                def = () => CarLights.BeamCapDefault,
            });
            // carshade-1223 (his PC138B, 12-23): the edge of what a beam sees (CarLights.OccView.cs, PSXHeadlights.cginc)
            Register(new LabRow
            {
                id = "beamedges", group = LabGroup.Lights, name = "HEADLIGHT SHADOWS: NO STEPS", when = LabWhen.Now,
                look = "Night, with LIGHTS STOP AT WALLS or NIGHT 4 on, beside a wall, a guard rail or rock: your light ends in one straight line that lies still while you drive. OLD: teeth and steps of shadow that slide along with the car.",
                env = new[] { CarLights.OccEdgesEnv }, members = new[] { "CarLights.OccEdges" },
                def = () => CarLights.OccEdgesDefault,
            });
            // LIGHTS (12-21): his signal heads on the baked signals (SignalHeads.cs)
            Register(new LabRow
            {
                id = "signalheads", group = LabGroup.Lights, name = "TRAFFIC SIGNALS: YOUR MODELS", when = LabWhen.Now, pcOnly = true,
                look = "Any signal in Charlotte: your three-lens head with round visors and bulb-lit lenses, and your pedestrian head on the poles at the crosswalks. OLD: black boxes with three flat squares.",
                env = new[] { "PSX_SIGNALHEADS" }, members = new[] { "SignalHeads.On" },
                def = () => SignalHeads.Default,
                apply = () => SignalHeads.Apply(),
            });
            // pause-1223: concrete decks and asphalt under the city night's unlit light (NightDark.RoadEven, PSX/Lit ROAD_EVEN_*)
            Register(new LabRow
            {
                id = "roadeven", group = LabGroup.Lights, name = "NIGHT ROADS: NO BLACK HOLES", when = LabWhen.Now,
                look = "Charlotte at night, at the end of a bridge, between the street lamps: the asphalt after the concrete stays a road you can see. The Uptown Loop's start shows it. OLD: it turns black at a straight edge.",
                env = new[] { NightDark.RoadEvenEnv }, members = new[] { "NightDark.RoadEven" },
                def = () => NightDark.RoadEvenDefault,
            });
            // night-r1 (12-07, the Afterdark lessons; NightR1.cs): three live shader rows
            Register(new LabRow
            {
                id = "wetspecocc", group = LabGroup.Lights, name = "WET ROAD: NO SKY UNDER COVER", when = LabWhen.Now,
                look = "Rain, day or night: the wet road under a bridge, in a tunnel or under a tree no longer mirrors the open sky's glow; open road unchanged. OLD: the sky in the water everywhere.",
                env = new[] { "PSX_WETSPECOCC" }, members = new[] { "NightR1.WetSpecOcc" },
                def = () => NightR1.DefWetSpecOcc,
            });
            Register(new LabRow
            {
                id = "retroreflect", group = LabGroup.Lights, name = "HEADLIGHTS: PAINT AND SIGNS SHINE BACK", when = LabWhen.Now,
                look = "Night, your own headlights on: lane lines and the green freeway signs ahead light up in your beam (they return it as real road paint and sign sheeting do); the road beside them does not. OLD: paint and signs lit like any surface.",
                env = new[] { "PSX_RETROREFLECT" }, members = new[] { "NightR1.RetroReflect" },
                def = () => NightR1.DefRetroReflect,
            });
            // leafbeam (12-23): "trees and foliage seems too bright when headlights illuminate them ... radioactive" (LeafBeam.cs, PSX/Lit)
            Register(new LabRow
            {
                id = "leafbeam", group = LabGroup.Lights, name = "LEAVES IN THE HEADLIGHTS", when = LabWhen.Now,
                look = "Night: leaves, plants and grass in headlights or under a street lamp are a dull olive, some lit and some in the shade of others, no brighter than the road. Unlit woods, dusk and day unchanged. OLD: neon.",
                env = new[] { "PSX_LEAFBEAM" }, members = new[] { "LeafBeam.On" },
                def = () => LeafBeam.Default,
            });
            Register(new LabRow
            {
                id = "groundbeam", group = LabGroup.Lights, name = "GROUND IN THE HEADLIGHTS", when = LabWhen.Now,
                look = "Night, forest roads and gravel in the headlights: leaves, stones and rock keep a soft grain, no black dots, and no black band where the ground falls away at the road's edge. OLD: both.",
                env = new[] { "PSX_GROUNDBEAM" }, members = new[] { "GroundBeam.On" },
                def = () => GroundBeam.Default,
            });
            Register(new LabRow
            {
                id = "lampglints", group = LabGroup.Lights, name = "STREET LAMPS GLINT IN WINDOWS", when = LabWhen.Now,
                look = "Night in the city: shop windows, office glass and metal trim show small bright glints of the street lamps near them; the roads stay matte. OLD: dry glass shows no lamp.",
                env = new[] { "PSX_LAMPGLINTS" }, members = new[] { "NightR1.LampGlints" },
                def = () => NightR1.DefLampGlints,
            });
            // wet-ssr2 (12-07, Afterdark round 2; WetSSR2.cs): the wet road's mirror rough and streaked (a shader
            // variant and a mip chain only while on: OFF costs nothing)
            Register(new LabRow
            {
                id = "wetssr2", group = LabGroup.Lights, name = "WET ROAD: ROUGH, STREAKED REFLECTIONS", when = LabWhen.Now, pcOnly = true,
                look = "Rain, REFLECTIONS on: street lamps, tail lights and lit shop windows lie in the wet road as long soft vertical streaks, and buildings blur the further up they are (sharp only where they meet the road). OLD: a sharp mirror.",
                env = new[] { "PSX_WETSSR2" }, members = new[] { "WetSSR2.On" },
                def = () => WetSSR2.Default,
            });
            // round J (12-07, city-junctions): the junction logic - the halos live, the paint built into the tiles
            Register(new LabRow
            {
                id = "jhalos", group = LabGroup.Lights, name = "SIGNALS LIT ONLY TOWARD THEIR LANES", when = LabWhen.Now,
                look = "Night at a signal: each head glows only toward the lanes it faces (none past 46 deg off its axis); the cross street's green no longer glows at you beside your red. OLD: lit to 87 deg off its axis.",
                env = new[] { "PSX_CITY_JFIX_HALOS" }, members = new[] { "JunctionFix.Halos" },
                apply = () => PSXRacing.City.CitySignals.ApplyHaloCut(),
            });
            Register(new LabRow
            {
                id = "jpaint", group = LabGroup.World, name = "JUNCTION PAINT (ROUND J)", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: stop bars end at the center line; no lines or arrows between the two halves of a split junction. Changed by a city bake only.",
                env = new[] { "PSX_CITY_JFIX" }, requires = "JunctionFix.On",
            });
            // round J2 (12-07, city-junctions2): the centre line and lane lines run on across the junction box
            Register(new LabRow
            {
                id = "jthru", group = LabGroup.World, name = "LINES RUN ON ACROSS THE JUNCTION (ROUND J2)", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: where a road goes straight through a junction its double yellow and lane lines start on the far side where they end on the near side; the road shifts beyond the box on a long taper. OLD: the far double yellow starts a lane to the side. Changed by a city bake only.",
                env = new[] { "PSX_CITY_JTHRU" }, requires = "JunctionFix.Thru",
            });
            // round A (12-08, city-merges3): merges and splits of one-way roads run as one road
            Register(new LabRow
            {
                id = "mergefix", group = LabGroup.World, name = "MERGES AND SPLITS RUN AS ONE ROAD (ROUND A)", when = LabWhen.BuiltIn,
                look = (City.MergeFix.Default ? "DEFAULT ON. " : "DEFAULT OFF (round A, 12-09: the bend is gone, but the line gate still reads a 3 m piece at the gore's point and the wall's end against US 74's edge line). ") + "Built into the city tiles, at eight places on the Uptown Loop so far. (1) I-277 where US 74 joins it: the yellow left edge line and the barrier beside it run in one sweep onto the bridge, US 74 turns in beside I-277 on one curve, four lanes run on (OLD: the edge line and barrier bend twice before the bridge). (2) The on-ramp onto I-277 at node 2296, 12-13: it runs in beside the freeway on one curve behind a painted gore (OLD: it met the freeway at 13 degrees and the edge line turned at a point). (3) Where two ramps meet at node 3651 and part at node 266, 12-13: the outer edge line and its pavement edge run to the nose in one curve (OLD: a corner at the nose, then an S); at 3651 the ramp also has its host's tone of asphalt to the merge (OLD: a darker lane ending in a point). (4) Two on-ramps onto I-77 at nodes 267 and 4134, 12-13: each arrives beside the freeway on one curve (OLD: at its own angle, a corner at the nose). (5) Where I-277 splits for US 74 East at node 932, 12-14: the right edge line and pavement run straight to the split and the two exit lanes keep their lane lines (OLD: the edge line swung in and out and the exit lanes ran unmarked). (6) The ramp before the split at node 318, 12-14: its dashes and right edge line run straight (OLD: they wobbled). Changed by a city bake only.",
                env = new[] { "PSX_CITY_MERGEFIX" }, requires = "MergeFix.On",
            });
            Register(new LabRow
            {
                id = "citylamps3", group = LabGroup.Lights, name = "CITY LAMP ROWS 3", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: the light poles' spacing. Changed by a city bake only.",
                env = new[] { "PSX_CITY_LAMPS3" }, requires = "CityMeshes.Lamps3",
            });
            // round D (12-08, city-joints3): a one-way carriageway keeps its lanes through its short pieces
            Register(new LabRow
            {
                id = "jointfix", group = LabGroup.World, name = "LANES RUN THROUGH THE JOINTS (ROUND D)", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: on a freeway or ramp, a lane no longer ends and opens again inside a few car lengths where one map piece meets the next (a bridge deck, a short piece before an exit); the edge line and lane lines run straight through. OLD: the edge line swings a lane in and out at the joint. Changed by a city bake only.",
                env = new[] { "PSX_CITY_JOINTFIX" }, requires = "LineModel.JointFix",
            });
            // INTEG-1221 (TRUTH-1220): walks and kerbs from the county survey's walk plan (Resources/charlotte_walkplan.bytes)
            Register(new LabRow
            {
                id = "surveywalks", group = LabGroup.World, name = "SURVEYED WALKS", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: a street has a sidewalk only where the county's survey has one; where it has none the curb runs on alone, and a country road with no walk on either side has grass to its edge (no curb, no walk, no pads). OLD: walks by the street's class. Changed by a city bake only.",
                env = new[] { "PSX_CITY_SURVEYWALKS" }, requires = "CityMeshes.SurveyWalksOn",
            });
            // DRIVES-1221: driveways and commercial paving from the county survey (CityPlan/charlotte_lotplan.bytes, bake only)
            Register(new LabRow
            {
                id = "surveylots", group = LabGroup.World, name = "SURVEYED DRIVEWAYS AND LOTS", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: driveways and parking lots where the county's survey has them, at their real size and shape, each joined to its street by a curb cut and apron; the paving is the ground itself (flush, nothing to see under). Where the survey covers the ground no driveway is invented. OLD: a driveway to every house by rule, lots from the map only. Changed by a city bake only.",
                env = new[] { "PSX_CITY_SURVEYLOTS" }, requires = "CityMeshes.SurveyLotsOn",
            });
            // INTEG-1221 (ROADS-2D): the through lanes' surface runs on across the junction fan
            Register(new LabRow
            {
                id = "fanthru", group = LabGroup.World, name = "LANES THROUGH THE FAN", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: the through road's asphalt runs on across the junction fan (surface only). Changed by a city bake only.",
                env = new[] { "PSX_CITY_FANTHRU" }, requires = "CityMeshes.FanThruOn",
            });
            // LINEFIX-1221: road lines, seams and asphalt along Charlotte's roads (CityMeshes.LineFix.cs)
            Register(new LabRow
            {
                id = "linefix", group = LabGroup.World, name = "CLEAN ROAD LINES", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: no pale ghost line beside a curb or a cut dash (PC), no hairline cracks or doubled pieces where road pieces meet, the asphalt changes color only at a junction, a road's markings run from junction to junction, no smeared strip where two lines open apart. Changed by a city bake only.",
                env = new[] { "PSX_CITY_LINEFIX" }, requires = "CityMeshes.LineFixOn",
            });
            // ---- WORLD ----------------------------------------------------------
            Register(new LabRow
            {
                id = "farhaze2", group = LabGroup.World, name = "FAR HAZE", when = LabWhen.Now,
                look = "Far ridges in haze, rain or fog: never brighter than the sky behind them.",
                env = new[] { "PSX_FARHAZE2" }, members = new[] { "TimeOfDay.FarHaze2" },
                apply = () => TimeOfDay.RefreshSky(),
            });
            // snowcar-1222 (the owner 12-22, slide 2: the snow bank reads cream)
            Register(new LabRow
            {
                id = "snowsun", group = LabGroup.World, name = "SNOWFALL: GRAY LIGHT", when = LabWhen.Now,
                look = "While snow falls by day the light is the cloud's: snow, road lines and pale cars white to cool gray, no cream or orange cast. OLD: the hour's amber sun through the snow cloud. Nothing changes in clear weather.",
                env = new[] { "PSX_SNOWSUN" }, members = new[] { "TimeOfDay.SnowSunGrey" },
                apply = () => TimeOfDay.Reapply(),
            });
            // snowcar2-1222: the snow in the air (SnowFall.cs, PSX/SnowFall)
            Register(new LabRow
            {
                id = "flakes", group = LabGroup.World, name = "FALLING SNOW: REAL SIZE", when = LabWhen.Now,
                def = () => SnowFall.Default,
                look = "In falling snow: many small irregular flakes, 4 to 14 mm, smaller with distance, lit by the sky, the street lamps and the headlights; at speed the near ones are short soft streaks. OLD: a few round discs 10 cm wide whose pixels show close up.",
                env = new[] { "PSX_FLAKES" }, members = new[] { "SnowFall.On" },
            });
            // moon-1221: the real moon for the game's date (MoonSky.cs, PSXMoon.cginc)
            Register(new LabRow
            {
                id = "moon2", group = LabGroup.World, name = "MOON: REAL PHASES", when = LabWhen.Now,
                look = "Night sky: the moon's real face and phase for the date, amber when low, white when high, never larger than 1.8 degrees across. OLD: the same blank white disc every night.",
                env = new[] { "PSX_MOON2" }, members = new[] { "MoonSky.On" },
                apply = () => TimeOfDay.Reapply(),
            });
            Register(new LabRow
            {
                id = "tunnellamps", group = LabGroup.World, name = "TUNNEL WALL LAMPS", when = LabWhen.NextLoad, option = true,
                look = "The amber lamp row along the Parkway tunnels' walls. OFF: unlit, as the real bores.",
                env = new[] { "PSX_TUNNEL_LAMPS" }, members = new[] { "TunnelLamps.WallLampsOn" },
                def = () => false,
            });
            Register(new LabRow
            {
                id = "maparrow", group = LabGroup.World, name = "MAP ARROWS", when = LabWhen.Now,
                look = "The race map's arrows: a slender notched head that points one way only.",
                env = new[] { "PSX_MAP_ARROW_OLD" }, members = new[] { "RouteMapGraphic.OldArrow" },
                newValues = new[] { false },
                apply = () => { foreach (var g in UnityEngine.Object.FindObjectsByType<RouteMapGraphic>(FindObjectsInactive.Exclude)) g.SetVerticesDirty(); },
            });
            // roadevents (11-26): the start gates' fade
            Register(new LabRow
            {
                id = "gatefade", group = LabGroup.World, name = "RACE GATES FADE IN", when = LabWhen.Now,
                look = "Start gates in Charlotte grow out of the distance instead of switching on at 450 m.",
                env = new[] { "PSX_GATEFADE" }, members = new[] { "CityRaceStarts.FadeIn" },
            });
            // race-flow (12-13): "races show the cars on road while city is still loading" (RaceFlow.cs)
            Register(new LabRow
            {
                id = "raceflow", group = LabGroup.World, name = "RACE START LOADING SCREEN", when = LabWhen.NextLoad,
                look = "A race or a tape: a loading screen until the course, the roadside and the rivals' route are all built, then a few seconds over the cars on the grid (any button skips), then the racing camera and the countdown. OLD: the cars on the road while the city builds round them.",
                env = new[] { "PSX_RACEFLOW" }, members = new[] { "RaceFlow.On" },
            });
            // racestart (12-24): his Uptown Loop stood 25.8 s behind that screen (RaceStart.cs)
            Register(new LabRow
            {
                id = "racestartfar", group = LabGroup.World, name = "RACE START: FAR BUILDINGS READY", when = LabWhen.NextLoad, pcOnly = true,
                def = () => RaceStart.FinishFarStandard,
                look = "A race in Charlotte: the far buildings are finished while the loading screen is up, so it lifts sooner and none arrive afterwards. OLD: the screen waits for them several seconds longer, and some still come once it has lifted.",
                env = new[] { "PSX_RACECOVER" }, members = new[] { "RaceStart.FinishFar" },
            });
            Register(new LabRow
            {
                id = "racestartcook", group = LabGroup.World, name = "RACE START: COURSE ON MORE CORES", when = LabWhen.NextLoad, pcOnly = true,
                def = () => RaceStart.CookStandard,
                look = "A race in Charlotte: how long BUILDING THE COURSE takes on the loading screen. Several pieces of the course are made at once on more processor cores. OLD: one piece after another.",
                env = new[] { "PSX_RACECOOK" }, members = new[] { "RaceStart.CookOnWorkers" },
            });
            // perf3-1225: what the frame of a tile coming in does not have to do (Scripts/CityStandUp.cs); the picture is the same either way
            Register(new LabRow
            {
                id = "cookonce", group = LabGroup.World, name = "CHARLOTTE: SMOOTHER TILES", when = LabWhen.Now, pcOnly = true,
                def = () => CityStandUp.CookOnceStandard,
                look = "Nothing to see but the frame rate: driving through Charlotte, fewer short bogs as new blocks come in ahead. Counts for the blocks that come in from now on. OLD: each block prepares its buildings' shape twice.",
                env = new[] { "PSX_COOKONCE" }, members = new[] { "CityStandUp.CookOnce" },
            });
            Register(new LabRow
            {
                id = "roofreadonce", group = LabGroup.World, name = "UPTOWN: SMOOTHER TOWERS", when = LabWhen.Now, pcOnly = true,
                def = () => CityStandUp.ReadOnceStandard,
                look = "Nothing to see but the frame rate: driving into Uptown, fewer short bogs as the towers come in. The red lights on the roofs stay where they are. OLD: each tower looks through the whole block for its lights.",
                env = new[] { "PSX_ROOFREADONCE" }, members = new[] { "CityStandUp.ReadOnce" },
            });
            Register(new LabRow
            {
                id = "smallsteps", group = LabGroup.World, name = "CHARLOTTE: SMALLER STEPS", when = LabWhen.Now, pcOnly = true,
                def = () => CityStandUp.SmallStepsStandard,
                look = "Nothing to see but the frame rate: driving through Charlotte, a new block ahead is put together over a few frames instead of one, and the far buildings wait while it is. OLD: all of it in the same frame.",
                env = new[] { "PSX_SMALLSTEPS" }, members = new[] { "CityStandUp.SmallSteps" },
            });
            Register(new LabRow
            {
                id = "farroom", group = LabGroup.World, name = "CHARLOTTE: FAR CITY READY", when = LabWhen.NextLoad, pcOnly = true,
                def = () => CityStandUp.FarRoomStandard,
                look = "Nothing to see but the frame rate: the memory for the far buildings is set aside on the loading screen. OLD: it is made larger during the drive, a short bog each time.",
                env = new[] { "PSX_FARROOM" }, members = new[] { "CityStandUp.FarRoom" },
            });
            Register(new LabRow
            {
                id = "farstream", group = LabGroup.World, name = "CHARLOTTE: FAR CITY IN PARTS", when = LabWhen.NextLoad, pcOnly = true,
                def = () => CityStandUp.FarStreamStandard,
                look = "Drive fast through Uptown and feel for short bogs about every two seconds. NEW: the far buildings reach the graphics card a part each frame. OLD: all of them in one frame.",
                env = new[] { "PSX_FARSTREAM" }, members = new[] { "CityStandUp.FarStream" },
            });
            Register(new LabRow
            {
                id = "fall2", group = LabGroup.World, name = "FALL COLORS 2", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: the fall leaves, roadsides and leaves on the road. A scene build.",
                env = new[] { "PSX_FALL2" }, requires = "Seasons.Fall2Live",
            });
            // rainlook (11-27)
            Register(new LabRow
            {
                id = "roadleaves", group = LabGroup.World, name = "LEAVES ON ROAD: SQUARE", when = LabWhen.Now,
                look = "Mountain stages in fall: the leaves on the road are leaf-sized, never stretched into dashes.",
                env = new[] { "PSX_RAINLOOK_LEAVES" }, members = new[] { "RainLook.RoadLeaves" },
            });
            // eyes 12-21: the woods a camera stop too dark by a clear day (ExposureAdapt.Woods)
            Register(new LabRow
            {
                id = "woodseye", group = LabGroup.World, name = "MOUNTAIN WOODS: BRIGHTER DAY", when = LabWhen.Now, pcOnly = true,
                def = () => false,
                look = "A mountain stage on a clear morning, noon or afternoon: the shade under the trees opens up, as in a photograph. The road is lighter too. OLD: near-black woods beside a sunlit road.",
                env = new[] { "PSX_WOODSEYE" }, members = new[] { "ExposureAdapt.Woods" },
            });
            // eyes 12-21: the coins on the road in fall (RainLook.LeafCut, PSX/Lit "A LEAF, NOT A COIN")
            Register(new LabRow
            {
                id = "leafcut", group = LabGroup.World, name = "LEAVES ON ROAD: REAL SHAPE", when = LabWhen.Now, pcOnly = true,
                def = () => false,
                look = "Mountain stages in fall, near the car: small lobed leaves, more of them. OLD: flat ovals as long as a shoe.",
                env = new[] { "PSX_LEAFCUT" }, members = new[] { "RainLook.LeafCut" },
            });
            Register(new LabRow
            {
                id = "duskleaves", group = LabGroup.World, name = "NO TREE GLOW BY DAY", when = LabWhen.Now,
                look = "Trees at dusk and by day lit as the sun and sky allow, no blacklight glow. Night unchanged.",
                env = new[] { "PSX_RAINLOOK_DUSK" }, members = new[] { "RainLook.DuskLeaves" },
            });
            Register(new LabRow
            {
                id = "treecalm", group = LabGroup.World, name = "TREE COLOR: CALMER BY DAY", when = LabWhen.Now,
                look = "Leaves by day and at dusk a little less bright, the fall's reds, oranges and golds kept. Night unchanged.",
                env = new[] { "PSX_RAINLOOK_CALM" }, members = new[] { "RainLook.TreeCalm" },
            });
            // trunkline (12-24): a ruler-straight line between shade and sun on the mountain stages' trunks (FoliageLook.TrunkLine, PSX/Lit)
            Register(new LabRow
            {
                id = "trunkline", group = LabGroup.World, name = "SHADE ON TRUNKS ENDS UNEVENLY", when = LabWhen.Now,
                look = "Mountain stages by day, thick trunks beside the road (Lake Lure): where the shade of the leaves ends on the bark, 5 to 12 m up, the edge is blotchy like leaves. OLD: one straight line across the trunk, dark below, light above.",
                env = new[] { "PSX_TRUNKLINE" }, members = new[] { "FoliageLook.TrunkLine" },
                def = () => FoliageLook.TrunkLineDefault,
            });
            // foliage-look (12-17): the owner's slides 7, 9, 10, 14, 17 (FoliageLook.cs, PSX/Lit _PSXFol)
            Register(new LabRow
            {
                id = "foliagelook", group = LabGroup.World, name = "TREES: ONE LIGHT, TO RIDGE", pcOnly = true, when = LabWhen.Now,
                def = () => FoliageLook.Default,
                look = "Mountain stages, spring to fall: every tree takes the same sun and shade (no neon tree beside a dull one), October colors muted gold, russet, burgundy and some green, the same near, far and on the mountains, and the far mountains stand full of trees to the skyline. OLD: each pack its own brightness, the mountains smooth.",
                env = new[] { "PSX_FOLIAGELOOK" }, members = new[] { "FoliageLook.On" },
            });
            // street5-1225 (Codex's Charlotte_Street_R5): the shared walls and roofs of Charlotte's buildings (TextureHD.BuildingsHD)
            Register(new LabRow
            {
                id = "bldgmat", group = LabGroup.World, name = "BUILDINGS: NEW MATERIALS", when = LabWhen.Now, pcOnly = true,
                def = () => TextureHD.BuildingsHDDefault,
                look = "Charlotte. Brick apartments and shops: real brick courses, light window frames and sills, ground floors of cut stone. Houses: a small change, best seen within 60 feet - a shadow line under every board, single tabs in the roof shingles, curtains behind the glass. The tan brick offices stay as they are. OLD: the walls and roofs of before. Look at North Davidson Street and East 7th Street.",
                env = new[] { "PSX_BLDGMAT" }, members = new[] { "TextureHD.BuildingsHD" },
                builtValue = () => TextureHD.BuildingsBuilt,
            });
            // relief 12-25 (HDRelief.cs): the HD normal maps' frame, mirrored since the HD tier was made
            Register(new LabRow
            {
                id = "hdrelief", group = LabGroup.World, name = "SURFACE RELIEF THE RIGHT WAY ROUND", when = LabWhen.Now, pcOnly = true,
                def = () => HDRelief.Default,
                look = "Everywhere, best under a low sun: stones stand out of the road and joints lie in the wall, lit from the side the sun is on. OLD: the other way round, stones like pits and joints like ridges."
                     + (HDRelief.Default ? "" : " Oaks, poplars, willows and the old brick houses are only half right until this is the default."),
                env = new[] { "PSX_HDRELIEF" }, members = new[] { "HDRelief.On" },
            });
            // eyes 12-21 (owner PC128 slides 2 and 13): the city's HD asphalt on every other road (TextureHD.TrackRoads)
            Register(new LabRow
            {
                id = "trackroadhd", group = LabGroup.World, name = "MOUNTAIN ROADS: HD ASPHALT", pcOnly = true, when = LabWhen.Now,
                def = () => false,
                look = "Lake Lure, Bat Cave, The Chimney, the Parkway, the beach, the circuits: the road has real asphalt grain under your car, as Charlotte's streets have. OLD: a camouflage of small square blocks.",
                env = new[] { "PSX_TRACKROADHD" }, members = new[] { "TextureHD.TrackRoads" },
            });
            // eyes 12-21: the white blobs over the road ahead (VolumetricClouds.FineEdges, PSXVolClouds.cginc VolFine)
            Register(new LabRow
            {
                id = "cloudedge", group = LabGroup.World, name = "CLOUDS: REAL EDGES", when = LabWhen.Now, pcOnly = true,
                def = () => false,
                look = "Clear or partly cloudy, low over the road ahead: the heaps have a cauliflower edge and shaded billows. OLD: smooth white blobs with a soft rim. Changes nothing while CLOUDS: SLOW DRIFT and CLOUDS: WHITE, THIN EDGES are both on: they bring the edge themselves.",
                env = new[] { "PSX_CLOUDEDGE" }, members = new[] { "VolumetricClouds.FineEdges" },
            });
            // clouds-1224: his PC140 slide 8 (VolumetricClouds.Calm, PSXVolClouds.cginc VOL_CALM)
            Register(new LabRow
            {
                id = "cloudcalm", group = LabGroup.World, name = "CLOUDS: SLOW DRIFT", when = LabWhen.Now, pcOnly = true,
                def = () => VolumetricClouds.CalmDefault,
                look = "Partly cloudy, at 70 mph or more: watch one cloud. It passes slowly and in one piece, as if far off; standing still it barely changes. OLD: near clouds roll past and their lumps come and go.",
                env = new[] { "PSX_CLOUDCALM" }, members = new[] { "VolumetricClouds.Calm" },
            });
            Register(new LabRow
            {
                id = "cloudwhite", group = LabGroup.World, name = "CLOUDS: WHITE, THIN EDGES", when = LabWhen.Now, pcOnly = true,
                def = () => VolumetricClouds.WhiteDefault,
                look = "Partly cloudy, by day (CLOUDS: SLOW DRIFT must be on): the clouds are white nearly all over, an even gray at the base only, and thin out into the blue at their edges. OLD: gray clouds with dark patches inside and a cut outline.",
                env = new[] { "PSX_CLOUDWHITE" }, members = new[] { "VolumetricClouds.White" },
            });
            // clouds-1224: the square round the moon in PC143 (Halation.Round: the lens' grime and the lamps' glow)
            Register(new LabRow
            {
                id = "glowround", group = LabGroup.Lights, name = "GLOW: NO SQUARE EDGES", when = LabWhen.Now, pcOnly = true,
                def = () => Halation.RoundDefault,
                look = "Night, looking at the moon or at a lamp: the smeared light around it is round and fades out. OLD: in a large picture (from about 1400 lines up, plain at 4K) it ends in a faint square box. In a smaller picture this row changes nothing.",
                env = new[] { "PSX_GLOWROUND" }, members = new[] { "Halation.Round" },
            });
            // eyes 12-21: the same rule in Charlotte (FoliageLook.InCity)
            Register(new LabRow
            {
                id = "foliagecity", group = LabGroup.World, name = "CITY TREES: ONE LIGHT", pcOnly = true, when = LabWhen.Now,
                def = () => FoliageLook.InCityDefault,
                look = "Charlotte, spring and summer, by day: no black pine beside a neon beech; every street tree takes the same sun and shade, as on the mountain stages. Fall, winter, snow and night unchanged. OLD: each tree sheet its own brightness.",
                env = new[] { "PSX_FOLIAGECITY" }, members = new[] { "FoliageLook.InCity" },
            });
            // far-1219 (12-19 slide 1): "Strange artifacts stretching across mountains in the distance" (FoliageLook.cs FarCrowns, PSX/Lit)
            Register(new LabRow
            {
                id = "farcrownwhole", group = LabGroup.World, name = "FAR RIDGES: NO SHEETS", pcOnly = true, when = LabWhen.Now,
                def = () => FarCrowns.WholeDefault,
                look = "Mountain stages and the title: the far ridges' treeline stands clean; no flat gray sheets with streaks stretched across the distant mountains, no striped walls on the land's edge. OLD: the sheets.",
                env = new[] { "PSX_FARCROWN_WHOLE" }, members = new[] { "FarCrowns.Whole" },
            });
            // leaflight (11-27): "The tree leaves are the same color top to bottom" (PSX/Lit PSXLeafLight)
            Register(new LabRow
            {
                id = "leaflight", group = LabGroup.World, name = "TREES: SUN AND SHADE", when = LabWhen.Now,
                option = true, def = () => false,
                look = "Charlotte, the coast and winter: every crown has a sun side and a shade side, the shade a real wood's (a third to a half of the light), never black. Mountain stages in leaf have it always. Night unchanged.",
                env = new[] { "PSX_LEAFLIGHT" }, members = new[] { "RainLook.LeafLight" },
            });
            // conifers (11-27): the Codex conifer models in place of the crossed cards, per species (PSXRacingBuilder.Conifers)
            Register(new LabRow
            {
                // (trees 12-01: LIVE - models | the stage's hidden A/B card chunks; a stage built without models shows CARDS)
                id = "conifers", group = LabGroup.World, name = "CONIFERS AS MODELS", when = LabWhen.Now, pcOnly = true,
                look = "Hemlock, white pine, red spruce, Fraser fir and snags as 3D trees (snow on what faces the sky in snow) instead of crossed cards. A stage built without models shows CARDS.",
                env = new[] { "PSX_CONIFER_CARDS" }, members = new[] { "MeshForest.ConiferModelsLive" },
                builtValue = () => MeshForest.ConiferModelsBuilt == "CARDS" ? "CARDS (BUILD)" : null,
            });
            // trees 12-01: Forest 2's painted autumn / winter beech atlases (PSXRacingBuilder.MeshTrees PaintedBeech)
            // knock-1226 (owner 12-26: "I'm not a fan of these wooden post fences in the mountains")
            Register(new LabRow
            {
                id = "nofences", group = LabGroup.World, name = "NO WOOD FENCES IN THE MOUNTAINS", when = LabWhen.Now, option = true, def = () => true,
                look = "The wooden post fences beside the mountain roads are gone. The guardrails stay where they are.",
                env = new[] { "PSX_NOFENCES" }, members = new[] { "MeshForest.FencesGone" },
            });
            Register(new LabRow
            {
                // (winter 12-03: LIVE; default = MeshForest.BeechPaintedDefault)
                id = "beechpainted", group = LabGroup.World, name = "BEECH LEAVES: PAINTED", when = LabWhen.Now, pcOnly = true,
                def = () => MeshForest.BeechPaintedDefault,
                look = "The beech and yellow-bronze share of the broadleaves wear the pack's painted dry brown leaves held through winter and snow, and its gold-bronze fall leaves; the reds and oranges stay as they are. A stage built without them shows TINT.",
                env = new[] { "PSX_BEECH_PAINTED" }, members = new[] { "MeshForest.BeechPaintedLive" },
                builtValue = () => MeshForest.BeechPaintedBuilt == "TINT" ? "TINT (BUILD)" : null,
            });
            // winter145 (12-26): PC144 on the career's February 9 (WinterLook.cs)
            Register(new LabRow
            {
                id = "winterlook", group = LabGroup.World, name = "WINTER: BARE TREES, TRUE GREEN", when = LabWhen.Now, pcOnly = true,
                def = () => WinterLook.Default,
                look = "December to February, mountain stages and Charlotte. Pines, laurel and ferns in the green they have in fall, not neon. Beeches, maples and dogwoods bare in light gray twigs, near and far, pale leaves on small beeches only. The yellow tufts along the pavement dull and few. No snow on the ground unless the GROUND row says snow. OLD: neon plants, orange crowns, white torn patches.",
                env = new[] { "PSX_WINTERLOOK" }, members = new[] { "WinterLook.On" },
                builtValue = () => WinterLook.Built,
            });
            // trees 12-01 (the owner 12-01: "I don't see the winter snow/ground/trees updated ... nor covered in snow")
            Register(new LabRow
            {
                id = "snowcover", group = LabGroup.World, name = "SNOW ON THE CONIFERS", when = LabWhen.Now, pcOnly = true,
                look = "In snow: the conifer models and their far cards white on what faces the sky (the tiers and tops). Other seasons unchanged.",
                env = new[] { "PSX_SNOW_COVER" }, members = new[] { "SeasonDress.SnowCover" },
            });
            Register(new LabRow
            {
                // (winter 12-03: LIVE; default = SeasonDress.WinterGroundDefault)
                id = "snowfloor", group = LabGroup.World, name = "SNOW FLOOR: PATCHY", when = LabWhen.Now, pcOnly = true,
                def = () => SeasonDress.WinterGroundDefault,
                look = "High mountain stages on a clear winter day: snow lies in patches on the litter. In snow the ground is SNOW GROUND: PACK HD either way.",
                env = new[] { "PSX_WINTER_GROUND" }, members = new[] { "SeasonDress.WinterGroundLive" },
                builtValue = () => SeasonDress.WinterGroundBuilt,
            });
            Register(new LabRow
            {
                // (winter 12-03) the owner 12-01: "I don't see the winter snow/ground/trees updated ... nor covered in snow"
                id = "snowall", group = LabGroup.World, name = "SNOW ON EVERY PLANT AND ROCK", when = LabWhen.Now, pcOnly = true,
                def = () => SeasonDress.SnowAllDefault,
                look = "In snow: the beeches' limbs and held leaves, the barks, logs, stumps, stones, rails and the road cuts' ledges white on what faces the sky, as the conifers. OLD: the conifers only.",
                env = new[] { "PSX_SNOW_ALL" }, members = new[] { "SeasonDress.SnowAll" },
            });
            // (rockshade-1223) THE ROAD CUTS' LIGHT: smoothed over the relief, the sky's share the right way round
            Register(new LabRow
            {
                id = "rockshade", group = LabGroup.World, name = "ROCK CUTS: LIGHT WITHOUT SQUARES", when = LabWhen.Now, pcOnly = true,
                def = () => RockShade.Default,
                look = "On every mountain road, the rock beside it: light and shade run over the stone in one piece. OLD: hard squares and triangles on the face, some nearly black beside light ones. The shape of the rock is the same.",
                env = new[] { "PSX_ROCKSHADE" }, members = new[] { "RockShade.On" }, builtValue = () => RockShade.Built,
            });
            // (skybake-1223) THE GROUND'S SHARE OF THE SKY: baked in every stage up to PC129, lost from PC130 on by accident
            Register(new LabRow
            {
                id = "groundsky", group = LabGroup.World, name = "GROUND: DARKER UNDER TREES AND ROCK", when = LabWhen.Now, pcOnly = true,
                def = () => GroundSky.Default,
                look = "On every mountain road, the roadside and the forest floor: darker under the trees and at the foot of the rock, unchanged in the open. Best seen in shade, at dusk and under cloud. OLD: the ground in the wood as light as an open field.",
                env = new[] { "PSX_GROUNDSKY" }, members = new[] { "GroundSky.On" }, builtValue = () => GroundSky.Built,
            });
            // (leafsize-1223) THE LEAVES ON THE MOUNTAIN ROADS' GROUND: one size on steep and flat; their true size
            Register(new LabRow
            {
                id = "leafsteep", group = LabGroup.World, name = "LEAVES: SAME SIZE ON STEEP GROUND", when = LabWhen.Now, pcOnly = true,
                def = () => LeafSize.SteepDefault,
                look = "On every mountain road, the steep ground above the rock and beside the Little Switzerland tunnel: leaves as large as on the flat. OLD: three times as large there, half a meter long, in smears.",
                env = new[] { "PSX_LEAFSTEEP" }, members = new[] { "LeafSize.Steep" },
            });
            Register(new LabRow
            {
                id = "leafsize", group = LabGroup.World, name = "LEAVES: TRUE SIZE", when = LabWhen.Now, pcOnly = true,
                def = () => LeafSize.SmallDefault,
                look = "On every mountain road, the leaves on the ground right beside the guard rail: an oak leaf 11 cm long. OLD: 20 cm. Slopes far off look plainer with it.",
                env = new[] { "PSX_LEAFSIZE" }, members = new[] { "LeafSize.Small" },
            });
            // (rocktile-1222) THE ROAD CUTS' ROCK: a real tile in place of a scan's unwrapped sheet
            Register(new LabRow
            {
                id = "rocktile", group = LabGroup.World, name = "ROCK CUTS: REAL ROCK TILE", when = LabWhen.Now, pcOnly = true,
                def = () => RockTile.Default,
                look = "On every mountain road, the rock beside it and the Little Switzerland tunnel (bore, portal, boulders): layered gray-brown stone whose layers dip one way, no repeat to be seen. OLD: hatched fans of green, white and gray, stretched color from the edges of a scan, come round every 7.5 m.",
                env = new[] { "PSX_ROCKTILE" }, members = new[] { "RockTile.On" }, builtValue = () => RockTile.Built,
            });
            Register(new LabRow
            {
                // (snow 12-21) the owner: "Snow still looks extremely low res, like PSX, even though I bought the high res snowy terrain assets"
                id = "snowhd", group = LabGroup.World, name = "SNOW GROUND: PACK HD", when = LabWhen.Now,
                def = () => SnowHD.Default,
                look = "In snow: every snowy lawn, roadside, median, field and bank (Charlotte, the coast, the circuits, every stage) wears the pack's high-resolution terrain snow at its real 2 m size, with deeper drifts in patches, instead of the 128-pixel snow texture; Charlotte's roofs carry snow. OLD: the 128-pixel snow, bare roofs.",
                env = new[] { "PSX_SNOW_HD" }, members = new[] { "SnowHD.Live" },
                builtValue = () => SnowHD.Built,
            });
            // (fleet 5.6) THE SNOW'S LATER PARTS, one row each: each is judged, and paid for, alone
            Register(new LabRow
            {
                id = "snownear", group = LabGroup.World, name = "SNOW CLOSE UP: CRUST", when = LabWhen.Now, pcOnly = true,
                def = () => SnowHD.NearDefault,
                look = "In snow, within 15 m: the snow's crust and wind ripples at real size, a few ice grains glinting in the sun, the snow and slush on a road sharper. Needs SNOW GROUND: PACK HD.",
                env = new[] { "PSX_SNOW_NEAR" }, members = new[] { "SnowHD.Near" }, builtValue = () => SnowHD.Built,
            });
            Register(new LabRow
            {
                // (weatherlayers-1223) the owner, 12-23: "there should be a separation between weather. season, sky, ambient, road, ground/terrain"
                id = "weatherlayers", group = LabGroup.World, name = "WEATHER: SEPARATE LAYERS", when = LabWhen.Now,
                def = () => WeatherLayers.SeparateDefault,
                look = "Season, sky, air, road and ground each as chosen, none pulling another along: light rain in the sun of a partly cloudy sky, green or red trees over snow, a dry road between snowy roadsides, snow left in patches on the grass. The tires read the damp, the pools and the snow patches that are drawn. OLD: one weather for all of it; any rain closes the sky, any snow undresses the trees.",
                env = new[] { "PSX_WLAYERS" }, members = new[] { "WeatherLayers.Separate" }, apply = () => RaceHandoffApplier.RefreshWorld(),
            });
            Register(new LabRow
            {
                // (weatherlayers-1223) the owner, 12-23: "sometime rain just lasts a few minutes, or a single cloud rains"
                id = "showers", group = LabGroup.World, name = "WEATHER: PASSING SHOWERS", when = LabWhen.Now,
                def = () => Showers.Default,
                look = "Rain from a broken sky, and a summer afternoon's storm, comes in showers: one cloud's rain drifts over the road for a few minutes and goes. You see its gray shaft from far off, its shadow on the land, rain starting on the glass, the road wet where it has been and drying behind it. The tires, the rivals and the spray go by the same water. Steady rain under a gray sky stays as it is. OLD: every rain is the same everywhere and never stops.",
                env = new[] { "PSX_SHOWERS" }, members = new[] { "Showers.On" }, apply = () => RaceHandoffApplier.RefreshWorld(),
            });
            Register(new LabRow
            {
                id = "snowroad", group = LabGroup.World, name = "ROAD IN SNOWFALL: WET, NOT STONE", when = LabWhen.Now,
                def = () => Seasons.SnowRoadDefault,
                look = "While it snows (the debug page's SNOW too): the tarmac clear, dark and wet, with a little slush along the edges, the lane lines and between the wheel tracks. At night slush or snow on a road is no brighter than the road's own light. OLD: the whole road under gray lumps like stone, as bright by night as by day. The tires have a wet road's grip on it, not slush's.",
                env = new[] { "PSX_SNOWROAD" }, members = new[] { "Seasons.SnowRoad" },
            });
            Register(new LabRow
            {
                id = "snowsteep", group = LabGroup.World, name = "SNOW ON STEEP BANKS", when = LabWhen.Now,
                def = () => SnowHD.SteepDefault,
                look = "In snow: cut banks and the lip above a rock wall wear snow of the same grain as the flat ground, and where they are too steep to hold it the bare winter ground shows through between level ledges of snow. OLD: gray faces with dark streaks drawn down them, striped rock ledges.",
                env = new[] { "PSX_SNOW_STEEP" }, members = new[] { "SnowHD.Steep" }, builtValue = () => SnowHD.Built,
            });
            Register(new LabRow
            {
                id = "snowbank", group = LabGroup.World, name = "SNOW: PLOWED BANKS", when = LabWhen.Now, pcOnly = true,
                def = () => SnowHD.BankDefault,
                look = "In snow, on mountain and coast stages: the snow the plow threw lies in a loose, broken ridge along both edges of the road, with gaps at side roads. Nothing to hit. Needs SNOW GROUND: PACK HD.",
                env = new[] { "PSX_SNOW_BANK" }, members = new[] { "SnowHD.Bank" }, builtValue = () => SnowHD.Built,
            });
            Register(new LabRow
            {
                id = "snowtrees", group = LabGroup.World, name = "SNOW ON CITY TREES", when = LabWhen.Now, pcOnly = true,
                def = () => SnowHD.TreesDefault,
                look = "In snow, in Charlotte: snow lies along the upper side of the street trees' limbs and on held leaves, as it does on the mountain trees.",
                env = new[] { "PSX_SNOW_TREES" }, members = new[] { "SnowHD.Trees" },
            });
            Register(new LabRow
            {
                id = "snowtown", group = LabGroup.World, name = "SNOW ON MOUNTAIN TOWNS", when = LabWhen.Now,
                def = () => SnowHD.TownDefault,
                look = "In snow, in Lake Lure, Chimney Rock and Bat Cave: white roofs, and snow on the lawns, flower beds and beach that stayed green or bare.",
                env = new[] { "PSX_SNOW_TOWN" }, members = new[] { "SnowHD.Town" },
            });
            Register(new LabRow
            {
                // (asphalt-1221) the road surface, off the owner's own road photographs (AsphaltLook.cs, PSXAsphalt.cginc)
                id = "asphalt", group = LabGroup.World, name = "ROAD SURFACE: REAL ASPHALT", when = LabWhen.Now, pcOnly = true,
                def = () => AsphaltLook.Default,
                look = "Every asphalt road and lot by day: gray as real worn asphalt, with stones of a real size, paler wheel paths, a darker oil line in the lanes, tar-sealed cracks, utility cuts and a tone per paving job. OLD: one flat, nearly black sheet.",
                env = new[] { AsphaltLook.EnvName }, members = new[] { "AsphaltLook.On" },
            });
            Register(new LabRow
            {
                id = "asphalt_ages", group = LabGroup.World, name = "ROAD AGES: NEW, MIDDLE, OLD", when = LabWhen.Now, pcOnly = true,
                def = () => true,
                look = "With ROAD SURFACE on. New roads are dark, even and whole; old ones pale, with cracks, tar seals and patches; most lie in between. An age starts and ends at a straight joint or a junction. OLD: nearly every road as pale and cracked as the next.",
                env = new[] { AsphaltLook.AgesEnv }, members = new[] { "AsphaltLook.Ages" },
            });
            Register(new LabRow
            {
                id = "asphalt_vary", group = LabGroup.World, name = "ROAD SURFACE: NO REPEATS", when = LabWhen.Now, pcOnly = true,
                def = () => true,
                look = "With ROAD SURFACE on, in the city. Cracks, patches and stains run on along a whole street. OLD: every block starts with the same ones.",
                env = new[] { AsphaltLook.VaryEnv }, members = new[] { "AsphaltLook.Vary" },
            });
            Register(new LabRow
            {
                id = "tunnel2", group = LabGroup.World, name = "PARKWAY TUNNELS", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: the tunnels' bore, walls and fixtures. A scene build.",
                env = new[] { "PSX_TUNNEL2" }, requires = "TunnelLamps.Tunnel2",
            });
            // parkway-tunnel2 (not merged yet): both build-time, so listed as built in; they show by themselves
            // once TunnelHeadlights exists.
            Register(new LabRow
            {
                id = "tunnel3", group = LabGroup.World, name = "TUNNELS: ROUND 3", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: the real portals, hillside and signs. A scene build.",
                env = new[] { "PSX_TUNNEL3" }, requires = "TunnelHeadlights.On",
            });
            Register(new LabRow
            {
                id = "roaduv2", group = LabGroup.World, name = "ROAD TEXTURE LENGTH", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: the road texture's joints at their real spacing. A scene build.",
                env = new[] { "PSX_ROADUV2" }, requires = "TunnelHeadlights.On",
            });
            // lure3c 12-03: Lake Lure round 3, matched to the owner's 2022 dash-cam video (all build-time, the Lake Lure stage only)
            // dragstrip-1225 (owner 12-25: a sanctioned drag strip to drive to): DragStrip.cs
            Register(new LabRow
            {
                id = "dragstrip", group = LabGroup.World, name = "DRAG STRIP IN CONCORD", when = LabWhen.NextLoad, pcOnly = true, option = true,
                def = () => true,
                look = "Charlotte, northeast: a quarter-mile strip off the boulevard, with its pits, stands, line and tree, and its entry in the track lists and on the city map. Changes with the next load of the city.",
                env = new[] { "PSX_DRAGSTRIP" }, members = new[] { "DragStrip.On" },
            });
            // dyno-1226 (owner 12-26: "The game needs a Dyno"): LifeSim/Dyno.cs, LifeHomeScreen.Dyno.cs
            Register(new LabRow
            {
                id = "dyno", group = LabGroup.World, name = "DYNO SHOP", when = LabWhen.Now, option = true,
                def = () => true,
                look = "Your car on the rollers: horsepower and torque at the wheels, over the revs. The runs go into DYNO RUNS on the home computer: two over each other, on paper, on a CD.",
                env = new[] { "PSX_DYNO" }, members = new[] { "LifeSim.Dyno.On" },
            });
            // shops154 (owner 12-31, slide 15): LifeSim/PlaceShops.cs
            Register(new LabRow
            {
                id = "clothesshop", group = LabGroup.World, name = "CLOTHING SHOP", when = LabWhen.Now, option = true,
                def = () => true,
                look = "SECOND GEAR in town: clothes and shoes on the racks, a mirror, paid at the counter. A person you made dresses from his closet then. OFF: no shop, and every piece is free where you make yourself.",
                env = new[] { "PSX_CLOTHESSHOP" }, members = new[] { "LifeSim.PlaceShops.ClothesOn" },
            });
            Register(new LabRow
            {
                id = "wheelshop", group = LabGroup.World, name = "WHEEL SHOP", when = LabWhen.Now, option = true,
                def = () => LifeSim.PlaceShops.WheelsDefault,
                look = "ROLLING STOCK in town: wheels on the wall, seen on your own car before you pay. OFF: no shop; the dealer keeps selling factory wheels.",
                env = new[] { "PSX_WHEELSHOP" }, members = new[] { "LifeSim.PlaceShops.WheelsOn" },
            });
            Register(new LabRow
            {
                id = "wheeldesign", group = LabGroup.World, name = "WHEELS ON TRIAL", when = LabWhen.Now, option = true,
                def = () => false,
                look = "ROLLING STOCK also hangs up new wheels whose shape and name are not decided yet, in every size. OFF: only what is sold.",
                env = new[] { "PSX_WHEELDESIGN" }, members = new[] { "LifeSim.WheelKinds.NewOnes" },
            });
            // (12-30) Tony's had no lamp of its own: almost black on a NIGHT shift
            Register(new LabRow
            {
                id = "tonyslights", group = LabGroup.World, name = "TONY'S: CEILING LIGHTS AT NIGHT", when = LabWhen.Now, option = true,
                def = () => true,
                look = "Inside Tony's at dusk and at night the ceiling lights burn, a warm white. By day nothing changes. OFF: the dark room of before.",
                env = new[] { "PSX_TONYSLIGHTS" }, members = new[] { "Town.ShopLamps.On" },
            });
            Register(new LabRow
            {
                id = "tonyswindow", group = LabGroup.World, name = "TONY'S: OPEN FROM THE STREET", when = LabWhen.Now, option = true,
                def = () => true,
                look = "Tony's from the street at dusk and at night: a lit room behind the glass and a warm patch on the sidewalk. By day nothing changes. OFF: dark windows.",
                env = new[] { "PSX_TONYSWINDOW" }, members = new[] { "Town.ShopWindow.On" },
            });
            Register(new LabRow
            {
                id = "dragtree", group = LabGroup.World, name = "DRAG STRIP: THE TREE AND A RUN", when = LabWhen.NextLoad, pcOnly = true, option = true,
                def = () => true, requires = "DragStrip.On",
                look = "With the drag strip on: drive into a lane, warm the tires, roll into the beams, hold the brake; the tree comes down and the car in the other lane goes. Time slip at the booth.",
                env = new[] { "PSX_DRAGTREE" }, members = new[] { "DragRun.On" },
            });
            Register(new LabRow
            {
                id = "dragstage", group = LabGroup.World, name = "DRAG STRIP: STAGE THE CAR YOURSELF", when = LabWhen.Now, pcOnly = true, option = true,
                def = () => false, requires = "DragRun.On",
                look = "At the tree, ON: nobody stops the car for you. Roll in on a light throttle, watch the two top lamps, brake in the beam; past it, back up. OFF: the car creeps into the beam by itself.",
                env = new[] { "PSX_DRAGSTAGE" }, members = new[] { "DragRun.ByHand" },
            });
            Register(new LabRow
            {
                id = "dragline", group = LabGroup.World, name = "DRAG STRIP: THE LINE", when = LabWhen.NextLoad, pcOnly = true, option = true,
                def = () => true, requires = "DragRun.On",
                look = "With the tree on: four pairs of cars go round, up the line, down the track, home by the return road. Line up behind them (never more than three pairs), or skip the line with one press.",
                env = new[] { "PSX_DRAGLINE" }, members = new[] { "DragLine.On" },
            });
            Register(new LabRow
            {
                id = "lurevideo", group = LabGroup.World, name = "LAKE LURE: THE 2022 VIDEO", when = LabWhen.BuiltIn,
                look = "Built into the Lake Lure scene: the pale sun-bleached road, the inn's open lawn, the shops at street level, the video's signs and lake views. =0 on a switch at the scene build = round 2's look. A scene build.",
                env = new[] { "PSX_LURE_PALEROAD", "PSX_LURE_VIDEOLOOK", "PSX_LURE_VIDEOSIGNS", "PSX_LURE_VIDEOVIEWS" }, requires = "TunnelHeadlights.On",
            });
            // lure-town 12-06: the Lake Lure / Chimney Rock town round 2 (build-time, the Lake Lure stage)
            Register(new LabRow
            {
                id = "stagetown2", group = LabGroup.World, name = "LAKE LURE: TOWN + LAMPS 2", when = LabWhen.BuiltIn,
                look = "Default NEW since PC104 (PSX_STAGETOWN2=0 = the old town, a scene build). Built into the Lake Lure scene: modeled cast lantern posts lit at night, facades with recessed windows, shopfronts and trim in new 64 px/m art (Classic; Enhanced 128, HD 256), the buildings in the sky bake, round poles, pixel-safe wires, the sign sheet at 1024. PSX_STAGETOWN2=1 NEW / =0 OLD at the scene build. A scene build.",
                env = new[] { "PSX_STAGETOWN2" }, requires = "TunnelHeadlights.On",
                builtValue = () => UnityEngine.GameObject.Find("TownLampLights") != null ? "NEW (BUILD)" : null,
            });
            // bldgmtn 12-21: Lake Lure / Chimney Rock / Bat Cave building forms (build-time, needs TOWN 2)
            Register(new LabRow
            {
                id = "stagetown3", group = LabGroup.World, name = "LAKE LURE: BUILDING FORMS 3", when = LabWhen.BuiltIn,
                look = "Built into the Lake Lure scene (and the start of the Chimney Rock stage), on top of TOWN 2. Your mountain building models stand on the map's footprints: village shopfronts in rows with real window displays, doors, awnings and signs; log, board, A-frame and ranch cabins; the lakeside inn; the two churches; their sash windows and doors in every other building. The shaded walls keep the sky's light (they went nearly black under every eave). Long rows are single shops with their own heights and roofs. Without your models in the build: the generated forms. PSX_STAGETOWN3=1 NEW / =0 OLD (the town as shipped to PC136) at the scene build; PSX_TOWNKIT=0 leaves the models out.",
                env = new[] { "PSX_STAGETOWN3" },
                builtValue = () => UnityEngine.GameObject.Find("TownForms3") != null ? "NEW (BUILD)" : null,
            });
            // beach-dunes 12-03: the Bogue Banks foredune, the Coast & Dunes sand floors and plants (build-time, the three beach venues)
            Register(new LabRow
            {
                id = "beachdunes", group = LabGroup.World, name = "BOGUE BANKS: DUNES + COAST PACK", when = LabWhen.BuiltIn,
                look = "Built into the three beach scenes: Emerald Isle's foredune, the Coast & Dunes sand floors, no dark shoulder band. PSX_BEACH_PLANTS=1 adds dune grass, scrub, beach pines and the wrack line (off by default: they fail the dusk light match). PSX_BEACH_DUNES=0 = the old grass island. A scene build.",
                env = new[] { "PSX_BEACH_DUNES", "PSX_BEACH_PLANTS" }, requires = "TunnelHeadlights.On",
                builtValue = () => UnityEngine.GameObject.Find("BeachPlants") != null ? "NEW + PLANTS (BUILD)"
                                 : UnityEngine.GameObject.Find("BeachDress") != null ? "NEW, PLANTS OFF (BUILD)" : null,
            });
            // tunnel round 2b (merged 11-25): build-time switches of the stage scenes, listed so a screenshot's build is known
            Register(new LabRow
            {
                id = "tunnel3b", group = LabGroup.World, name = "TUNNELS: PORTAL SLOPES", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: leaf-litter slopes with trees down to the portal wall, a darker bore. A scene build.",
                env = new[] { "PSX_TUNNEL3B" }, requires = "TunnelHeadlights.On",
            });
            Register(new LabRow
            {
                id = "roadsideuv2", group = LabGroup.World, name = "ROADSIDE WITHOUT STRETCH", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: gravel strips, shoulders, cut rock and rails with square texels. A scene build.",
                env = new[] { "PSX_ROADSIDEUV2" }, requires = "TunnelHeadlights.On",
            });
            // c7roads (11-25): build-time switches of the city tiles, listed so a screenshot's build is known
            Register(new LabRow
            {
                id = "islandsolid", group = LabGroup.World, name = "JUNCTION ISLANDS AS SOLIDS", when = LabWhen.BuiltIn,
                look = "Opt-in, built into the city tiles (PSX_CITY_ISLANDSOLID=1): a junction's islands are closed curbed solids standing in one paved surface. Off by default: worse than the base on the line gate (round 2). A city bake.",
                env = new[] { "PSX_CITY_ISLANDSOLID" }, requires = "CityMeshes.IslandSolidsOn",
            });
            // road-surface stage 1 (11-26): a measured junction as one paved surface (CityMeshes.RoadSurface.cs)
            Register(new LabRow
            {
                id = "roadsurface", group = LabGroup.World, name = "JUNCTIONS AS ONE SURFACE", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: a measured junction is one paved surface inside one smooth outline, with real curbs, islands as solids and its own paint. Two junctions are measured so far (W T Harris at McCullough, the Harris to UC Blvd split). A city bake",
                env = new[] { "PSX_CITY_ROADSURFACE" }, requires = "CityMeshes.RoadSurfaceOn",
            });
            Register(new LabRow
            {
                id = "medianruns", group = LabGroup.World, name = "MEDIANS IN ONE PIECE", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: a median is one run (no fragments or concrete slabs). A city bake.",
                env = new[] { "PSX_CITY_MEDIANRUNS" }, requires = "CityMeshes.MedianRunsOn",
            });
            // JUNCTION-1217: CityElevation.JunctionLevel.cs
            Register(new LabRow
            {
                id = "jlevel", group = LabGroup.World, name = "ROADS MEET AT ONE HEIGHT", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: the two halves of a divided road at a median opening, a short slip between two roads and a side street beside its main road stand at one height. A city bake.",
                env = new[] { "PSX_CITY_JLEVEL" }, requires = "CityElevation.JunctionLevelOn",
            });
            // JUNCTION-1219: two pavements side by side change asphalt / concrete on one line (CityMeshes.SurfaceJoin.cs)
            Register(new LabRow
            {
                id = "surfjoin", group = LabGroup.World, name = "SPLITS: ONE CONCRETE LINE", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: where two roads part or join before a bridge, the asphalt ends and the concrete begins on one straight line across both, and across the strip between them. A city bake.",
                env = new[] { "PSX_CITY_SURFJOIN" }, requires = "CityMeshes.SurfaceJoinOn",
            });
            // JUNCTION-1219 round 2: the painted gore at a split of two roads that are not ramps (CityMeshes.ForkGore.cs)
            Register(new LabRow
            {
                id = "forkgore", group = LabGroup.World, name = "SPLITS: PAINTED GORE", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: where two roads part with no ramp between them, a wide dotted line to where the lanes part, then two solid white lines with chevrons to the nose; each road's own edge line starts at the nose. A city bake.",
                env = new[] { "PSX_CITY_FORKGORE" }, requires = "CityMeshes.ForkGoreOn",
            });
            // road-forks (12-05): the lines where roads merge and split, painted once by the zone
            Register(new LabRow
            {
                id = "forklines", group = LabGroup.World, name = "LINES AT MERGES AND SPLITS", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: where a road or ramp splits or two join, the lines are painted once: two solid whites from one gore point, nothing inside the gore, one line per lane boundary, a yellow left edge on each one-way branch. A city bake.",
                env = new[] { "PSX_CITY_FORKLINES" }, requires = "LineModel.ForkLinesOn",
            });
            // ramp forks round 2 (12-06): no turn arrows where ramps split, the outer edge curves into the ramp at the nose
            Register(new LabRow
            {
                id = "forks2", group = LabGroup.World, name = "RAMP FORKS: ARROWS AND NOSE", when = LabWhen.BuiltIn,
                look = "Default NEW = the arrows rule (PSX_CITY_FORKS2=0 = as before; =1 also the nose fillet, opt-in: it raises the line gate). Built into the city tiles: a ramp that splits into two ramps, or a freeway lane that exits, has no turn arrow and no ONLY (they stay where a lane turns at a street junction), and the outer pavement edge and its edge line curve smoothly from the exit lane into the ramp instead of turning a corner at the nose. Off by default (the line gate reads the curved edge as a short taper); PSX_CITY_FORKS2=1 bakes both, =arrows the arrows alone. A city bake.",
                env = new[] { "PSX_CITY_FORKS2" }, requires = "LineModel.Forks2On",
            });
            // city-ground (12-03): the ground's classes along real outlines instead of 8 m cells
            Register(new LabRow
            {
                id = "cityground", group = LabGroup.World, name = "GROUND ALONG REAL OUTLINES", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: a concrete apron along each shop's, school's, church's and works' own walls, asphalt yards round shops, works and offices, Uptown paved by its streets and buildings (no 1 km disc), parks and interchange infields green - no 8 m grass/concrete squares. On by default since PC96; a build made with PSX_CITY_GROUND=0 has the old 8 m cells. Asphalt yards are bare (no bays or islands yet); parking the map does not have stays grass. A city bake.",
                env = new[] { "PSX_CITY_GROUND" }, requires = "CityMeshes.Ground2On",
            });
            // city faults 12-07 (round L): lots that meet a street get a way in; one ground surface
            Register(new LabRow
            {
                id = "lotfix", group = LabGroup.World, name = "LOTS: A WAY IN FROM THE STREET", when = LabWhen.BuiltIn,
                look = "DEFAULT OFF (round L2, 12-08: lots with no drivable way in 773 -> 754 only - 613 of the rest have no street of the map within 160 m: outside the core box the map holds only arterials). Built into the city tiles: a lot within 60 m of a street that had no way in gets a REAL driveway where a place exists - a cut in the street's curb, the walk crossed, an apron and paving to the lot; 3.6 m single lane, 7.3 m, or 9.1 m for a big lot; 1.5 m clear of the junction's curb return and 3 m of other driveways; a lot curb a throat cuts ends in a curved return; no long-reach curb gaps; a lot's curb judged from the street's drawn edge. PSX_CITY_LOTFIX=1 = on. Bake-time, not live: an in-game A/B needs two city bakes (charlotte_lotent3.bytes v5).",
                env = new[] { "PSX_CITY_LOTFIX" }, requires = "CityMeshes.LotFixOn",
            });
            Register(new LabRow
            {
                id = "groundfix", group = LabGroup.World, name = "ONE GROUND (NONE UNDER ROADS)", when = LabWhen.BuiltIn,
                look = "DEFAULT OFF on every platform (round L2 fix round 2, 12-08): with it ON, sky-colored dots show along some seams between the walk, the road, the curb and the grass (32 pixels at one entrance in a 4K frame), where OLD shows grass through the same hairline seams; they open by a fraction of a millimeter at the city's distance from the world origin. Judge it in game. Built into the city tiles: the grass and concrete ground is no longer drawn where a road, junction, lot, walk or plain building covers ALL of it (it lay 10 cm under them, never seen, drawn every frame); a lattice triangle goes only when its whole plan is covered, cut exactly against the covering triangles, and stays under every seam 1 um or wider (the review found 0.5 m samples opening a 7 cm slot and 3-5 mm cracks). Sub-switches, off: PSX_CITY_GROUNDFIX_CORNERS=1 a lot's curb turns its corners; PSX_CITY_GROUNDFIX_LOTGAPS=1 paves strips under 2 m between lots (KINK +1). PSX_CITY_GROUNDFIX=0 = off, =1 on anywhere; =roads keeps the ground under buildings. Bake-time, not live: an in-game A/B needs two city bakes.",
                env = new[] { "PSX_CITY_GROUNDFIX" }, requires = "CityMeshes.GroundFixOn",
            });
            Register(new LabRow
            {
                id = "baylanes", group = LabGroup.World, name = "TURN BAYS AS LANES", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: a turn bay the map draws as its own road is a lane of its host (the host widens, the bay's own road starts where it turns across). A city bake.",
                env = new[] { "PSX_CITY_BAYLANES" }, requires = "CityMeshes.BayLanesOn",
            });
            Register(new LabRow
            {
                id = "baymedian", group = LabGroup.World, name = "CONCRETE MEDIAN AT BAYS", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: the raised median beside a turn bay is concrete over its whole run (no grass and concrete patches). A city bake.",
                env = new[] { "PSX_CITY_BAYMEDIAN" }, requires = "CityMeshes.BayMedianOn",
            });
            // city faults B (12-07, "store entrances are halfway underground"): building floors at the frontage
            Register(new LabRow
            {
                id = "cityfloors", group = LabGroup.World, name = "BUILDING FLOORS AT THE STREET", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: a building that is not a house stands on the ground in front of its entrance - a shopfront's bays step with the walk or lot, a stone plinth where the ground falls away - not on its lowest corner (OLD: on a slope the lot or walk climbs the shop glass). Default NEW from PC108 (whole city: storefronts sunk more than 15 cm 12,441 -> 1,824; 54 more strip-center bays sit a step high, round B2's); PSX_CITY_FLOORFIX=0 = the old floors. A city bake.",
                env = new[] { "PSX_CITY_FLOORFIX" }, requires = "CityMeshes.FloorFixOn",
            });
            // city roads round 3 C (12-08, "seeing through gaps in bridges while driving under them")
            Register(new LabRow
            {
                id = "bridgefix", group = LabGroup.World, name = "BRIDGES CLOSED (NOTHING SEEN THROUGH)", when = LabWhen.BuiltIn,
                look = "DEFAULT ON. Built into the city tiles: a bridge's underside and side faces are no longer cut away over the lanes below, its abutments get a backwall and return walls, its parapet ends are closed - no sky, far rail or building through the bridge from the road under it (some stretches at merges and bridge ends are still open). PSX_CITY_BRIDGEFIX=0 = the bridges as PC108 drew them. A city bake.",
                env = new[] { "PSX_CITY_BRIDGEFIX" }, requires = "CityMeshes.BridgeFixOn",
            });
            // city faults B2 (12-07 night): the shop fronts' floors read off the tile's drawn walk / lot / ground
            Register(new LabRow
            {
                id = "cityfloorsdrawn", group = LabGroup.World, name = "SHOP FLOORS FROM THE DRAWN SURFACE", when = LabWhen.BuiltIn,
                look = "Built into the city tiles (with BUILDING FLOORS AT THE STREET): each shop front's door, its buried high end and its stone plinth read off the walk, lot or ground the tile actually draws in front of it, not PC108's model of it (OLD: doors up to half a meter under a walk's level backing, or a step over a lot); a steep front (its door at the walk would leave its uphill end buried more than 15 cm) where PC108 stood it higher takes a balanced floor, its door and its uphill end off the surface by the same, between those two floors (PSX_CITY_FLOORFIX_STEEP=0: its door at the walk). Default OLD = PC108's floors (round B2 fix round: OFF until its whole-city numbers and pictures pass on this code); PSX_CITY_FLOORFIX_DRAWN=1 = NEW. (The strip centers' raised walks are NOT in any build: they fail the floors check at every step between bays.) A city bake.",
                env = new[] { "PSX_CITY_FLOORFIX_DRAWN" }, requires = "CityMeshes.FloorDrawnOn",
            });
            // city roads 12-08 (round B, "a random 1ft chunk of median missing"): barrier lines welded at their joints
            Register(new LabRow
            {
                id = "barfix", group = LabGroup.World, name = "BARRIERS: ONE LINE, NO GAPS", when = LabWhen.BuiltIn,
                look = "DEFAULT ON. Built into the city tiles: where two pieces of one barrier, wall or parapet line met a hand's width apart, a step aside or a step in height, the two ends are welded to one cross-section (the line bends where it stepped); two ends up to 2.5 m apart with no pavement between them are joined by a piece; an end turned down toward the next piece stands at full height; a gore's nose is one sloped wedge of concrete, not two walls that cross; no overhead sign stands just past an overpass. PSX_CITY_BARFIX=0 = as before. A city bake.",
                env = new[] { "PSX_CITY_BARFIX" }, requires = "CityMeshes.BarFixOn",
            });
            Register(new LabRow
            {
                id = "barfixbeams", group = LabGroup.World, name = "BARRIERS: STEEL RAIL JOINTS", when = LabWhen.BuiltIn,
                look = "DEFAULT OFF: its picture was worse. Built into the city tiles, under BARRIERS: ONE LINE: two steel guardrails that end up to 3 m apart are joined. Where both ends are turned-down terminals the joined rail dives to the ground and comes up again. PSX_CITY_BARFIX_BEAMS=1 = on. A city bake.",
                env = new[] { "PSX_CITY_BARFIX_BEAMS" }, requires = "CityMeshes.BarBeamsOn",
            });
            // STEPS-1215 (12-15, PC125 University City Circuit: "some intersections look like they were involved in an earthquake")
            Register(new LabRow
            {
                id = "stepfix", group = LabGroup.World, name = "RAMPS LEVEL WITH THE ROAD", when = LabWhen.BuiltIn,
                look = "DEFAULT ON. Built into the city tiles: a slip road, ramp or branch that leaves or joins a road is drawn at that road's height for as long as their pavements touch (OLD: some lay up to 40 cm under or over it - a sunk or raised wedge of pavement with a step along it at the junction). PSX_CITY_STEPFIX=0 = as PC125. A city bake.",
                env = new[] { "PSX_CITY_STEPFIX" }, requires = "CityMeshes.StepFixOn",
            });
            Register(new LabRow
            {
                id = "baymarks", group = LabGroup.World, name = "TURN BAY MARKINGS", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: a turn bay has a solid white line beside the through lanes, a left arrow every 40 m and a stop line at its nose. A city bake.",
                env = new[] { "PSX_CITY_BAYMARKS" }, requires = "CityMeshes.BayMarksOn",
            });
            Register(new LabRow
            {
                id = "smoothcurb", group = LabGroup.World, name = "SMOOTH CURB RETURNS", when = LabWhen.BuiltIn,
                look = "Opt-in (PSX_CITY_SMOOTHCURB=1), built into the city tiles: curb returns within 1 cm of their arc. Off by default: +69 % tile build time. A city bake.",
                env = new[] { "PSX_CITY_SMOOTHCURB" }, requires = "CityMeshes.SmoothCurbOn",
            });
            Register(new LabRow
            {
                id = "goresplit", group = LabGroup.World, name = "SPLITS SHARE ONE EDGE", when = LabWhen.BuiltIn,
                look = "Opt-in (PSX_CITY_GORESPLIT=1), built into the city tiles: two roads leaving a node on the same side no longer overlap. Off by default: worse than the base on the line gate. A city bake.",
                env = new[] { "PSX_CITY_GORESPLIT" }, requires = "LineModel.GoreSplitOn",
            });
            Register(new LabRow
            {
                id = "laneclip", group = LabGroup.World, name = "NOTHING IN A LANE", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: no roadside, curb, face, slab or ground piece stands inside a lane; each is cut back at the lane's edge. A city bake.",
                env = new[] { "PSX_CITY_LANECLIP" }, requires = "CityMeshes.LaneClipOn",
            });
            // noise walls (12-01): the mapped highway sound walls (CityNoiseWalls.cs)
            Register(new LabRow
            {
                id = "noisewalls", group = LabGroup.World, name = "HIGHWAY NOISE WALLS", when = LabWhen.BuiltIn,
                look = "Built into the city tiles: the mapped highway sound walls (I-77, I-485, I-277, US 74), gray concrete on a barrier at the shoulder, brick red set back, posts every 4.5 m, broken at every road and bridge. Default NEW; PSX_CITY_NOISEWALLS=0: none. A city bake.",
                env = new[] { "PSX_CITY_NOISEWALLS" }, requires = "CityNoiseWalls.On",
                builtValue = () => PSXRacing.City.CityNoiseWalls.On ? "ON" : "OFF",
            });
            // trees-1214 (12-14): the woods behind the freeways' verges and on the wooded land (CityTrees.cs, THE WOODS)
            Register(new LabRow
            {
                id = "citywoods", group = LabGroup.World, name = "WOODS ALONG THE FREEWAYS", when = LabWhen.BuiltIn,
                look = "DEFAULT EDGES since trees-1214 round 3 (12-14). Built into the city tiles (PSX_CITY_WOODS=0 OLD, 1 EDGES, 2 EDGES ON EVERY ROAD): behind a freeway's mown roadside, and behind its ramps, a wood's edge as it is seen from the road - laurel bushes and dark evergreen saplings from the grass up on a dark forest floor, a tall row of level height behind them (hardwoods and dark pines, the kit's models), and behind those a backdrop of trees drawn as their two cards at every distance; more than half pine by the land cover's forest class; only where the canopy survey has trees there. Trees deep in a wood, which no road sees but through its own edge, are drawn as their cards too. The median, the ground between two roadways, the ramps' gores and every guide sign's line from its driver stay clear. EVERY ROAD: the same edge where forest stands behind any road, a row of street trees along streets under canopy. OLD: two thin rows, and only where the canopy map's 60 m cell at the road's edge read 20 % or more. Round 4 (PSX_CITY_WOODS_STYLE=4, NOT the default: its light match is not met - HANDOFF, TREES-1214 round 4): the land cover's share of the tall row's pines (evergreen forest 75 %, mixed 40 %, else 10 %) drawn as the owned pine's own lit card. Round 2's look: =2; round 1's wall: =1. A city bake.",
                env = new[] { "PSX_CITY_WOODS" }, requires = "CityTrees.WoodsOn",
                builtValue = () => PSXRacing.City.CityTrees.WoodsLevel == 2 ? "EDGES ON EVERY ROAD" : PSXRacing.City.CityTrees.WoodsLevel == 1 ? "EDGES" : "OFF",
            });
            // trees-1217 ("Why am I still seeing 2D tree cards in game on PC?"): CityMeshTrees.Models.cs
            Register(new LabRow
            {
                id = "citycardtrees", group = LabGroup.World, name = "NO 2D TREES IN THE CITY", when = LabWhen.Now, pcOnly = true,
                look = "NEW: the rows behind a wood's edge, the trees deep in a wood, and the brush and shrubs beside the road are 3D models, and every pine is the loblolly, with red cedar and magnolia along the edges. OLD: they are two crossed pictures each.",
                env = new[] { "PSX_CITY_CARD_TREES" }, members = new[] { "CityMeshTrees.ModelsForCards" },
                builtValue = () => PSXRacing.City.CityMeshTrees.ModelsForCardsBuilt ? null : "CARDS (BUILD)",
            });
            // verge-1217: Codex's grass at the understory's grass cards' feet (CityMeshTrees.Models.cs, RealVerge)
            Register(new LabRow
            {
                id = "realverge", group = LabGroup.World, name = "REAL GRASS", when = LabWhen.Now, pcOnly = true,
                look = "NEW: the tall grass along the freeways and ramps (the roadside bands and the fescue and switchgrass clumps) is Codex's 3D tall roadside, fescue and broomsedge, thinning out from about 50 m and gone by 120 m. OLD: flat grass pictures at every distance.",
                env = new[] { "PSX_CITY_REALVERGE" }, members = new[] { "CityMeshTrees.RealVerge" },
                builtValue = () => PSXRacing.City.CityMeshTrees.RealVergeBuilt ? null : "CARDS (BUILD)",
            });
            // grass 5.6: the planted medians' ornamental grass (needs REAL GRASS on)
            Register(new LabRow
            {
                id = "mediangrass", group = LabGroup.World, name = "3D GRASS IN THE MEDIANS", when = LabWhen.Now, pcOnly = true,
                def = () => PSXRacing.City.CityMeshTrees.VergeMediansDefault,
                look = "The planted medians of the big divided streets (Johnston Road, South Tryon, Albemarle Road). NEW: the grass clumps are Codex's 3D fescue and broomsedge, half a meter to a meter tall. OLD: crossed pictures 1.05 to 1.6 m tall. Needs REAL GRASS on.",
                env = new[] { "PSX_CITY_REALVERGE_MED" }, members = new[] { "CityMeshTrees.VergeMedians" },
                builtValue = () => PSXRacing.City.CityMeshTrees.RealVergeBuilt ? null : "CARDS (BUILD)",
            });
            // grass-1221 ("blades of grass are feet long and inches wide"): the city lawn at real size (CityLawnSet.cs)
            Register(new LabRow
            {
                id = "citylawn", group = LabGroup.World, name = "REAL-SIZE LAWN", when = LabWhen.Now, pcOnly = true,
                look = "NEW: the city's grass ground is a photographed lawn at 4 m a repeat (blades about 5 mm wide and 8 cm long), with the same lawn at another size in broad patches so it does not repeat in rows. OLD: the old grass picture stretched over 24 m (each blade a stroke 5 cm wide and 30-50 cm long).",
                env = new[] { "PSX_CITY_LAWNHD" }, members = new[] { "CityLawnSet.HD" },
                builtValue = () => CityLawnSet.Built,
            });
            // grass 5.6: live on any mountain stage as it is built (StageGrass.cs); the scene-build switch of 12-21 stays for its own test
            Register(new LabRow
            {
                id = "stagegrass", group = LabGroup.World, name = "REAL-SIZE STAGE GRASS", when = LabWhen.Now, pcOnly = true,
                def = () => StageGrass.Default,
                look = "Mountain stages, beside the road, spring and summer above all. NEW: the forest grass stands 0.2 to 0.6 m tall, several tufts where one big one stood, and the mown strip's blades are 5 mm wide. OLD: single tufts up to 1.1 m tall with blades 1 to 2.4 cm wide, on a mown strip whose blades are 12 mm wide and 20 cm long.",
                env = new[] { "PSX_STAGE_GRASSLIVE" }, members = new[] { "StageGrass.Real" },
            });
            Register(new LabRow
            {
                id = "lawnlow", group = LabGroup.World, name = "LAWN SEEN FROM LOW DOWN", when = LabWhen.Now, pcOnly = true,
                def = () => CityLawnSet.LowDefault,
                look = "Lawns that fall away from the road (Lombardy Circle) and any lawn more than about 6 m away. NEW: seen that low the lawn shows its blades standing, its patches soft. OLD: the dark patches of the lawn's picture drawn out into streaks along the road.",
                env = new[] { "PSX_LAWN_LOW" }, members = new[] { "CityLawnSet.Low" },
                builtValue = () => CityLawnSet.Built,
            });
            // ground-1224: the owner's slide 6 of 12-24 (WoodFloor.cs)
            Register(new LabRow
            {
                id = "woodfloor", group = LabGroup.World, name = "WOODS FLOOR: SOFT EDGE", when = LabWhen.Now, pcOnly = true,
                def = () => WoodFloor.Default,
                look = "Any wood beside a road in Charlotte. NEW: leaf litter under the trees that thins out into the grass, no straight sides and no patches. OLD: a brown square under every tree.",
                env = new[] { "PSX_WOODFLOOR" }, members = new[] { "WoodFloor.On" },
            });
            // grass 12-22: real blades on the mown lawn near the car (LawnBlades.cs)
            Register(new LabRow
            {
                id = "lawnblades", group = LabGroup.World, name = "REAL GRASS BLADES", when = LabWhen.Now, pcOnly = true,
                def = () => LawnBlades.Default,
                look = "Any lawn beside the road in Charlotte, and the mown strip of a mountain stage in spring and summer, up to 25 m away. NEW: real blades stand on it, 4 to 8 cm tall and 4 mm wide, the lawn ends ragged at the curb, and its picture has lost the long dark strokes at every distance. LAWN SEEN FROM LOW DOWN does nothing while this is on. OLD: a flat picture of grass.",
                env = new[] { "PSX_LAWN_BLADES" }, members = new[] { "LawnBlades.On" },
            });
            // city rail (12-04): the mapped railroad track (CityRail.cs)
            Register(new LabRow
            {
                id = "cityrail", group = LabGroup.World, name = "RAILROAD TRACK", when = LabWhen.BuiltIn,
                look = "ON by default since the coordinator's merge of 12-04 (PSX_CITY_RAIL=0 = off), built into the city tiles: the mapped railroad and light-rail track (ballast bed, ties, two rails at standard gauge) on smoothed grades, rails flush across level crossings; no trains, no railroad names. PSX_CITY_RAIL_LIGHT=0 leaves the light rail out. A city bake.",
                env = new[] { "PSX_CITY_RAIL", "PSX_CITY_RAIL_LIGHT" }, requires = "CityRail.On",
                builtValue = () => PSXRacing.City.CityRail.On ? "ON" : "OFF",
            });
            // RAIL-1215 (12-15, "railroad tracks floating in the air all over town")
            Register(new LabRow
            {
                id = "railfix", group = LabGroup.World, name = "TRACK STANDS ON THE GROUND", when = LabWhen.BuiltIn,
                look = "DEFAULT ON. Built into the city tiles: the track always stands on something drawn. Crossing panels and bare rail heads lie only where the drawn road is under them; from the pavement's edge on the rails sit on ties on a ballast bed, the bed's shoulders run down into the ground drawn under them (an embankment where the ground falls away), a median bed's curbs reach the ground, and where the track ends the bed slopes down to the ground. PSX_CITY_RAILFIX=0 = the track as PC125 drew it (bare rails in the air beside crossings, shoulders ending above the ground). A city bake.",
                env = new[] { "PSX_CITY_RAILFIX" }, requires = "CityRail.FixOn",
                builtValue = () => PSXRacing.City.CityRail.FixOn ? "ON" : "OFF",
            });
            // RAIL-1215 round 4 (12-15, the owner: "This is not how railroad tracks are built. They don't dramatically move up and down to meet a surface.")
            Register(new LabRow
            {
                id = "railgrade", group = LabGroup.World, name = "TRACK KEEPS ITS OWN GRADE", when = LabWhen.BuiltIn,
                look = "ON by default since RAIL-1217 (PSX_CITY_RAILGRADE=0 = the track as PC128 drew it), built into the city tiles. ON: every track is one line from end to end: its grade is held (2 % heavy rail, 4 % light rail), the ground is cut or filled to it, it goes over a road on a rail bridge with its bank rising far enough back, under a road bridge in a cut, and through a level crossing and its islands on panels at the road's height. The streetcar lies in one lane of its street. Gaps in the map are closed; a track that truly ends has a bumping post. Look at West Trade Street, Brookshire Freeway under Beatties Ford Road, University City. Needs TRACK STANDS ON THE GROUND on. A city bake.",
                env = new[] { "PSX_CITY_RAILGRADE" }, requires = "CityRail.GradeOn",
                builtValue = () => PSXRacing.City.CityRail.GradeOn ? "ON" : "OFF",
            });
            // road decks (12-05): bridge walls, guardrail and the walls where two decks meet (CityMeshes.DeckRules.cs)
            Register(new LabRow
            {
                id = "decks", group = LabGroup.World, name = "BRIDGE WALLS IN ONE PIECE", when = LabWhen.BuiltIn,
                look = "ON by default since the coordinator's merge of 12-05 (PSX_CITY_DECKS=0 = as before), built into the city tiles: the wall carries on between two bridges that stand close together (no few meters of guardrail between two sloped blocks), each bridge keeps its wall up to the point where two bridges meet or part (no block standing alone on the deck), a bridge wears one concrete from end to end, and the guardrail wears its steel along the rail. Still open: the owner's picture of a deck changing under another bridge is not reproduced, and blocks standing alone in junctions on bridges remain. A city bake.",
                env = new[] { "PSX_CITY_DECKS" }, requires = "CityMeshes.DecksOn",
                builtValue = () => PSXRacing.City.CityMeshes.DecksOn ? "ON" : "OFF",
            });
            // bridgeshade (12-06): under another bridge the deck is the same surface with a shadow on it
            Register(new LabRow
            {
                id = "bridgeshade", group = LabGroup.World, name = "UNDER A BRIDGE: SAME SURFACE, SHADED", when = LabWhen.Now,
                def = () => BridgeShade.Default,
                look = "A deck, road or wall under another bridge is lit as the rest of it, with the bridge's shadow where the sun puts it: no lighter gray zone with a straight edge, no near-black wall at noon, and every shadow by day the lit color made darker (not bluer). Tunnels stay dark. OLD: as before.",
                env = new[] { "PSX_BRIDGESHADE" }, members = new[] { "BridgeShade.On" },
            });
            // far forest 2 (lure-far 12-06): the mountains past the trees' reach as forest, not paint (FarForest2.cs)
            Register(new LabRow
            {
                id = "farforest2", group = LabGroup.World, name = "FAR MOUNTAINS: FOREST, NOT PAINT", when = LabWhen.Now, pcOnly = true,
                def = () => FarForest2.Default,
                look = "Mountain stages, past the trees' reach (2.2 km): the far slopes keep a forest's grain at every distance (groups of crowns, dark evergreen specks), colored like the tree cards in front (winter a gray-brown leafless wood, not tan earth); the trees' far edge ends unevenly, stand by stand, instead of on a line. No haze. Default OLD (12-06: not all its gates held). OLD: the smooth painted canopy.",
                env = new[] { "PSX_FARFOREST2" }, members = new[] { "FarForest2.On" },
            });
            // the mountain stages' three looks of 12-31 (MountainLook.cs): OFF until the owner has seen them
            Register(new LabRow
            {
                id = "fartrees", group = LabGroup.World, name = "FAR TREES: ALWAYS THERE", when = LabWhen.NextLoad, pcOnly = true, def = () => PlatformProfile.PC,
                look = "Mountain stages: no tree on a far ridge is see-through or fades in; every one stands there from the start. OLD: they come in as a haze of dots between 0.8 and 1.4 miles.",
                env = new[] { "PSX_FARTREES" }, members = new[] { "MountainLook.FarTrees" },
            });
            Register(new LabRow
            {
                id = "farfloor", group = LabGroup.World, name = "FAR GROUND: A WOOD'S FLOOR", when = LabWhen.Now, pcOnly = true, def = () => PlatformProfile.PC,
                look = "Mountain stages, past 230 feet: undergrowth, stones, drifts of leaves and the trees' shade on the ground under far trees. OLD: one plain brown.",
                env = new[] { "PSX_FARFLOOR" }, members = new[] { "MountainLook.FarFloor" },
            });
            Register(new LabRow
            {
                id = "woodshade", group = LabGroup.World, name = "LEAVES IN THE SHADE: DARK", when = LabWhen.Now, pcOnly = true, def = () => PlatformProfile.PC,
                look = "Mountain stages by day, noon most of all: leaves in the shade are dark, only those the sun reaches are bright. OLD: both nearly the same.",
                env = new[] { "PSX_WOODSHADE" }, members = new[] { "MountainLook.WoodShade" },
            });
            Register(new LabRow
            {
                id = "shoulders", group = LabGroup.World, name = "MOUNTAIN SHOULDERS: DROP-OFF", when = LabWhen.NextLoad, pcOnly = true, def = () => false,
                look = "Mountain stages: the asphalt breaks off unevenly 4 to 18 inches past the line, dirt, gravel and grass lie 2 to 5 inches lower. Two wheels off feel it. OLD: an even gravel band, level with the road.",
                env = new[] { "PSX_SHOULDERS" }, members = new[] { "StageShoulders.On" },
            });
            // noise walls round 2 (12-03): the red wall's surface, live on every standing tile
            Register(new LabRow
            {
                id = "noisewallpanels", group = LabGroup.World, name = "RED NOISE WALL: PRECAST PANELS", when = LabWhen.Now,
                look = "The set-back (red) highway sound walls: plain red-brown precast panels with a fine finish and weathering streaks between the posts, as on I-77. OLD: the big brick courses. Flips at once on every tile standing (the walls' UVs come with the 12-03 city bake).",
                env = new[] { "PSX_CITY_NOISEWALL_PANELS" }, members = new[] { "CityNoiseWalls.PanelLook" },
                apply = () => PSXRacing.City.CityWorld.SetNoiseWallLook(PSXRacing.City.CityNoiseWalls.PanelLook),
            });
            // stage round 3 (merged 11-25): build-time switches of the stage scenes; they show once its play-time code is in
            Register(new LabRow
            {
                id = "bankfit", group = LabGroup.World, name = "ROCK CUTS: SOLID ON ROCK", when = LabWhen.BuiltIn,
                look = "OFF from PC75 by your ruling of 11-26 (in PC72-PC74): a car stops on the rock it sees, but the lowest 2 m of a cut is flat. The blocky rock is back until the solid is shaped to the blocks. A scene build.",
                env = new[] { "PSX_BANKFIT" }, requires = "TunnelHeadlights.EaseHandBack",
            });
            Register(new LabRow
            {
                id = "banksolid", group = LabGroup.World, name = "ROCK CUTS: SOLID IS ROCK", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: the rock cuts look as in PC71, and a car now stops on the rock blocks it sees, not on a flat wall in front of them; the soil at a cut's low end is solid too. OLD = the flat wall. A scene build.",
                env = new[] { "PSX_BANKSOLID" }, requires = "TunnelHeadlights.EaseHandBack",
            });
            Register(new LabRow
            {
                id = "timberuv", group = LabGroup.World, name = "TIMBER RAIL UNSTRETCHED", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: the timber rail's boards and posts with square texels. A scene build.",
                env = new[] { "PSX_TIMBERUV" }, requires = "TunnelHeadlights.EaseHandBack",
            });
            Register(new LabRow
            {
                id = "portalgaps", group = LabGroup.World, name = "TUNNELS: PORTAL GAPS", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: the portal wall's end and the arch's edge closed to the stones. A scene build.",
                env = new[] { "PSX_PORTALEND", "PSX_PORTALARRIS" }, requires = "TunnelHeadlights.EaseHandBack",
            });
            Register(new LabRow
            {
                id = "tunnelexact", group = LabGroup.World, name = "TUNNELS: EXACT MESHES", when = LabWhen.BuiltIn,
                look = "Built into the stage scenes: tunnel and near-ground meshes saved exact, no hairline see-through. A scene build.",
                env = new[] { "PSX_TUNNELEXACT" }, requires = "TunnelHeadlights.EaseHandBack",
            });
            // tunnel round 2 (merged 11-23): the cars' lights come on by day through a tunnel; read every frame, so live.
            Register(new LabRow
            {
                id = "tunnellights", group = LabGroup.World, name = "HEADLIGHTS IN TUNNELS", when = LabWhen.Now,
                look = "By day the cars' lights come on from 50 m before a tunnel mouth to 50 m past it. OLD: lights follow the hour.",
                env = new[] { "PSX_TUNNEL3" }, members = new[] { "TunnelHeadlights.On" },
            });
            // stage round 3 (merged 11-25): read where the tunnel hands the lights back, so live
            Register(new LabRow
            {
                id = "easehandback", group = LabGroup.World, name = "TUNNEL EXIT: LAMPS EASE", when = LabWhen.Now,
                look = "Leaving a tunnel by day the headlights go out with no one-frame flash of the lenses.",
                env = new[] { "PSX_EASEHANDBACK" }, members = new[] { "TunnelHeadlights.EaseHandBack" },
            });
            // decks2 (12-24): the parking decks' insides, traced behind their openings (CityDeckLook.cs; the decks themselves are baked)
            Register(new LabRow
            {
                id = "deckrooms", group = LabGroup.World, name = "DECK INTERIORS", when = LabWhen.Now, pcOnly = true,
                look = "Parking decks from the street: floors, columns, tube lights and parked cars behind the openings. OLD: a dark band.",
                env = new[] { "PSX_DECKROOMS" }, members = new[] { "CityDeckLook.Rooms" }, apply = () => City.CityDeckLook.Push(),
            });
            // UPTOWN LOOK (uptown-1224) IS GONE (12-31, slide 3: he had it on and finds it awful, blurry and dark at the top). No row, so a
            // saved ON is never read, and the look stays off for everybody. Said here and not in City/UptownFacades.cs, whose own default is
            // ON: one changed letter in Scripts/City makes every baked tile stale. Its wall arrays (188 MB) no longer ship: Editor/UptownKitGuard.cs.
            if (!uptownOff) { uptownOff = true; if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(City.UptownFacades.Env))) City.UptownFacades.Look = false; }
            // ---- CARS -----------------------------------------------------------
            Register(new LabRow
            {
                id = "cardots", group = LabGroup.Cars, name = "NO DOTS ON PAINT IN SHADE", when = LabWhen.Now, pcOnly = true,
                look = "A car's paint in shade, indoors and in the menus: no dark speckle.",
                env = new[] { "PSX_CARDOTS" }, members = new[] { "CarDots.On" },
                apply = RemarkCarPaint,
            });
            // eyes 12-21: a car with no sun on it hung over lit asphalt (SunShadows.ContactShade, PSX/Shadow)
            Register(new LabRow
            {
                id = "carcontact", group = LabGroup.Cars, name = "CARS: STAND ON THE ROAD", when = LabWhen.Now,
                def = () => false,
                look = "In shade, at dusk, in rain and at night, from behind: dark road under the car, soft at its edges, as in sun. OLD: lit asphalt under the bumper, the car hangs in the air.",
                env = new[] { "PSX_CARCONTACT" }, members = new[] { "SunShadows.ContactShade" },
            });
            // carshade-1223 (his PC138B, 12-23): that shade let down on the ground, under every car (CarContactShade.cs)
            Register(new LabRow
            {
                id = "contactground", group = LabGroup.Cars, name = "CARS: SHADE LIES ON THE GROUND", when = LabWhen.Now,
                def = () => CarContactShade.GroundDefault,
                look = "With CARS: STAND ON THE ROAD on, on a slope, over a curb or with a wheel in the air: the dark under the car lies on the ground and is lighter where the car is higher; traffic has it too. OLD: a flat dark board fixed to the car, cut off by the ground.",
                env = new[] { CarContactShade.GroundEnv }, members = new[] { "CarContactShade.Ground" },
            });
            // eyes 12-21 (owner PC132 slide 15, cockpit at noon): the static on the mirrors, the visor, the arms, the door
            Register(new LabRow
            {
                id = "cabindots", group = LabGroup.Cars, name = "COCKPIT: NO STATIC", when = LabWhen.Now, pcOnly = true,
                look = "Cockpit view: mirror glass, sun visor, arms, doors and dials are clean. OLD: black and gray dots on them, a dark wedge in the door mirror.",
                env = new[] { "PSX_CABINDOTS" }, members = new[] { "CarDots.Cabin" },
            });
            Register(new LabRow
            {
                id = "platedots", group = LabGroup.Cars, name = "LICENSE PLATE: NO STATIC", when = LabWhen.Now, pcOnly = true,
                look = "Any car from behind: the plate is white and clean. OLD: black dots on it, and less than half as light.",
                env = new[] { "PSX_PLATEDOTS" }, members = new[] { "CarDots.Plate" },
            });
            Register(new LabRow
            {
                id = "aosmooth", group = LabGroup.World, name = "AMBIENT SHADE: NO GRAIN", when = LabWhen.Now, pcOnly = true,
                def = () => false,
                look = "The road and the curb close to the car: smooth shade. OLD: fine black dots in it, plainest at dusk and on crosswalk paint.",
                env = new[] { "PSX_AOSMOOTH" }, members = new[] { "PerfSwitches.AOSmooth" },
            });
            // dots-1225: the cause of the dots in shade (PerfSwitches.AOTrue, AOVariantKeep.cs)
            Register(new LabRow
            {
                id = "aotrue", group = LabGroup.World, name = "SHADE WITHOUT DOTS", when = LabWhen.Now, pcOnly = true,
                def = () => PerfSwitches.AOTrueDefault,
                look = "Any car, the road and walls close by, in shade: no black dots anywhere, soft dark only in corners and under things. OLD: fine dots, and everything close to the camera darker than it should be.",
                env = new[] { "PSX_AOTRUE" }, members = new[] { "PerfSwitches.AOTrue" },
            });
            Register(new LabRow
            {
                id = "mirrorsharp", group = LabGroup.Cars, name = "MIRRORS: SHARP", when = LabWhen.Now, pcOnly = true,
                def = () => false,
                look = "Cockpit view: the rear-view and door mirrors show the road behind in full detail. OLD: a third of the pixels, leaves as square blocks.",
                env = new[] { "PSX_MIRRORSHARP" }, members = new[] { "DoorMirrors.Sharp" },
            });
            // cockpit-1219 (owner PC132 slide 15): an RHD cabin's knob icons and radio read right
            Register(new LabRow
            {
                id = "cabprint", group = LabGroup.Cars, name = "RHD COCKPIT: PRINTS READ", when = LabWhen.Now,
                look = "Cockpit view in a right-hand-drive car: knob icons, fan numbers, A/C and the radio read as on a LHD car, not mirrored.",
                env = new[] { "PSX_CABPRINT" }, members = new[] { "CockpitModel.PrintsReadRight" }, apply = CockpitModel.PushPrints,
            });
            // DAMAGE-1219 (owner, slide 13): the damage shows where the car was struck
            Register(new LabRow
            {
                id = "dmgsides", group = LabGroup.Cars, name = "DAMAGE WHERE IT WAS HIT", when = LabWhen.Now,
                look = "Hit a fender or a wheel: that fender dents and that rim scrapes. Glass breaks on the side struck.",
                env = new[] { "PSX_DMG_SIDES" }, members = new[] { "DamageSides.On" },
                apply = DamageSides.PushGlobal,
            });
            // DAMAGE-1224 (owner, 12-24: damage "including getting crushed"): a prototype on two bodies, default OFF
            // knock-1226 (owner 12-26: "street signs, stop signs, mailboxes should be able to hit and drive through/over ... it slowed you down ... slide across the road")
            Register(new LabRow
            {
                id = "knockover", group = LabGroup.Cars, name = "SIGNS AND MAILBOXES GIVE WAY", when = LabWhen.Now, option = true, def = () => true,
                look = "Drive into a stop sign, a road sign, a mailbox: it breaks off and slides down the road, you lose a little speed and some paint. Signals, lamp posts and trees stay solid.",
                env = new[] { "PSX_KNOCKOVER" }, members = new[] { "KnockWorld.On" },
            });
            Register(new LabRow
            {
                id = "crashbody", group = LabGroup.Cars, name = "BODY BENDS WHERE HIT", when = LabWhen.Now, option = true, def = () => true,
                look = "Hit or scrape a wall, a pole, a car: the metal gives way there. Repair straightens it. 25 of the 35 car bodies you can own, and one sedan in traffic. A hit into the door alone still shows the old dents. These ten keep the old dents for now: S14, S2000, A70, FC, first roadster, NSX, Z16A, SN95, Hatch 83, Coupe 99.",
                env = new[] { "PSX_CRASHBODY" }, members = new[] { "CrashShape.On" }, apply = CrashShape.Flip,
            });
            // damage148-1228 (owner, 12-28: "Unrealistic damage stretching, especially of lights"): lamps, plate and tips keep their shape without a row; this one is how the tail comes apart, one car first
            Register(new LabRow
            {
                id = "tailtear", group = LabGroup.Cars, name = "REAR HIT: TRUNK AND BUMPER TEAR", when = LabWhen.Now, option = true, def = () => true,
                look = "The '99 coupe with four round tail lamps, hit from behind: at 20 mph the trunk lid lifts, at 35 it folds and stands up and one end of the bumper hangs, at 45 the tail is a foot shorter. OFF: the tail goes in as one piece.",
                env = new[] { "PSX_TAILTEAR" }, members = new[] { "CrashShape.Tear" },
            });
            Register(new LabRow
            {
                id = "frontpush", group = LabGroup.Cars, name = "FRONT HIT: BUMPER TEARS, WHEEL BACK", when = LabWhen.Now, option = true, def = () => false,
                look = "Into a wall or a tree: from 30 mph one end of the '99 coupe's bumper comes off and hangs, from 40 any car's nose goes in further and the front wheel behind it stands back in its arch, turned out. The car drives as before. OFF: 35, 45 and 55 mph leave the same nose.",
                env = new[] { "PSX_FRONTPUSH" }, members = new[] { "CrashShape.Front" },
            });
            // engines147-1228 (owner, 12-28: "incorporate ... the new engines"; the stand-ins "look like Legos"): Codex's finished engines
            Register(new LabRow
            {
                id = "realengines", group = LabGroup.Cars, name = "ENGINES: REAL MODELS", when = LabWhen.Now, option = true, pcOnly = true, def = () => PlatformProfile.PC,
                look = "Open the hood of a car whose hood opens: a modeled engine, radiator, battery and hoses in place of the plain blocks. Inline fours and inline sixes; V6, V8, flat and rotary engines keep the blocks for now.",
                env = new[] { "PSX_REALENGINES" }, members = new[] { "EngineReal.On" }, apply = EngineReal.Flip,
            });
            // gear-1228: the running gear of the owner's 180SX, on the hoist, on stands, with a wheel off, on its roof; default OFF
            Register(new LabRow
            {
                id = "undercar", group = LabGroup.Cars, name = "UNDER THE CAR: REAL PARTS", when = LabWhen.Now, option = true, pcOnly = true, def = () => false,
                look = "The '94 240SX (your 180SX shape) on the lift, on stands, with its wheels off or on its roof: springs, arms, brakes, shafts, exhaust and a real floor, and they move. Driving is the same. OFF: the painted floor.",
                env = new[] { "PSX_UNDERCAR" }, members = new[] { "InspectionGear.On" },
            });
            // pc149 (owner 12-30: the engine models and the running gear "displayed when inspecting the car")
            Register(new LabRow
            {
                id = "inspectpicture", group = LabGroup.Cars, name = "INSPECT: THE REAL PARTS", when = LabWhen.Now, option = true, pcOnly = true, def = () => PlatformProfile.PC,
                look = "INSPECT a car: the open hood over its own engine, the brakes behind a wheel that is off, the car from below, the picked part in amber. Drag or right stick turns, wheel or triggers zoom. OFF, or no model yet: the drawing.",
                env = new[] { "PSX_INSPECT_PICTURE" }, members = new[] { "LifeSim.BenchPicture.On" },
            });
            Register(new LabRow
            {
                id = "standinengine", group = LabGroup.Cars, name = "INSPECT: STAND-IN ENGINES TOO", when = LabWhen.Now, option = true, pcOnly = true, def = () => false,
                look = "INSPECT the engine of a car whose own engine is not modeled yet: a general engine with the same number of cylinders in the same row, and words that say so. OFF: that car keeps the drawing.",
                env = new[] { "PSX_STANDINENGINE" }, members = new[] { "EngineReal.ShowLayout" },
            });
            // 12-25: the race ends on the speed the car really lost, not on the speed it closed at
            Register(new LabRow
            {
                id = "realstop", group = LabGroup.Cars, name = "ONLY SPEED REALLY LOST ENDS A RACE", when = LabWhen.Now, def = () => true,
                look = "Your car is wrecked only when a hit really takes 38 mph off it. OLD: also when it closed in at 38 mph and lost less.",
                env = new[] { "PSX_REALSTOP" }, members = new[] { "DamageRules.RealStopOn" },
            });
            // replayfx (2026-11-26): the paint's keep only where the paint is SEEN; nothing else changes
            Register(new LabRow
            {
                id = "carseen", group = LabGroup.Cars, name = "NO CAR SHAPE ON POLES", when = LabWhen.Now, pcOnly = true,
                look = "No lighter car-shaped patch on a pole, tree, fence or sign standing in front of a car (replays, night).",
                env = new[] { "PSX_CARSEEN" }, members = new[] { "CarDots.Seen" },
            });
            Register(new LabRow
            {
                id = "cardrops2", group = LabGroup.Cars, name = "SMALL BEADS ON CARS", when = LabWhen.Now,
                look = "Rain on the paint at real size (2-6 mm beads, thin runs); cars stay wet in the menus.",
                env = new[] { "PSX_CARDROPS2" }, members = new[] { "TireSpray.CarDrops2" },
                apply = TireSpray.PushCarDrops2,
            });
            // paintrefl (12-05): paint of every colour a clear coat; glass / metal / trim / paint from the shell's mask
            Register(new LabRow
            {
                id = "paintrefl", group = LabGroup.Cars, name = "PAINT REFLECTS ON EVERY COLOR", when = LabWhen.Now,
                def = () => PaintRefl.Default,
                look = "A clean white, red, yellow or blue car mirrors the sky and the street like the black one, never grayer; a black car is glossy paint (not a window) on the road and in the car viewer.",
                env = new[] { "PSX_PAINTREFL" }, members = new[] { "PaintRefl.On" },
            });
            // paint-1224 (12-24, the owner's slide 4): any colour from hue / saturation / brightness, one sheet a car
            Register(new LabRow
            {
                id = "paintmix", group = LabGroup.Cars, name = "PAINT SLIDERS", when = LabWhen.Now, option = true,
                def = () => PaintMix.Default,
                look = "The paint shop: three sliders (hue, saturation, brightness) mix any color on the car beside the page.",
                env = new[] { "PSX_PAINTMIX" }, members = new[] { "PaintMix.On" },
            });
            // carbeads (12-07, afterdark round 1): beads on the sky-facing paint, sparks of the lamps and the sky
            Register(new LabRow
            {
                id = "carbeads", group = LabGroup.Cars, name = "RAIN BEADS ON HOOD AND ROOF", when = LabWhen.Now,
                def = () => CarBeads.Default,
                look = "In rain and for a while after, beads on the hood, roof and trunk lid: sparks of the street lamps and the sky on dark paint, dark rims on white, silver and yellow seen close, never single dots; steady as the car moves; on the road and in the car viewer; none on a dry car.",
                env = new[] { "PSX_CARBEADS" }, members = new[] { "CarBeads.On" },
            });
            // snowcar-1222 (the owner 12-22, slide 2: "Snow on car and snow sliding over car both look very bad")
            Register(new LabRow
            {
                id = "carsnow", group = LabGroup.Cars, name = "SNOW ON CARS: REAL SIZE", when = LabWhen.Now,
                def = () => CarSnow.Default,
                look = "In snow: single flakes that land and melt, a thin broken film on roof, hood and trunk that builds while you stand and blows off as you drive, drifts at the foot of the glass, a warm hood clearing, the wipers' arcs clear - from outside and from the seat. OLD: white discs and long white lines.",
                env = new[] { "PSX_CARSNOW" }, members = new[] { "CarSnow.On" },
            });
            Register(new LabRow
            {
                id = "carsnowlamp", group = LabGroup.Cars, name = "SNOW ON CARS: LAMP COLOR", when = LabWhen.Now,
                def = () => CarSnow.LampTintDefault,
                look = "At night under street lamps the snow on a car is the lamps' amber, as the snow beside the road is. OLD: gray. Needs SNOW ON CARS: REAL SIZE.",
                env = new[] { "PSX_CARSNOW_LAMP" }, members = new[] { "CarSnow.LampTint" },
            });
            // stage round 3 (merged 11-25): the lamp switch is read every frame, so live
            Register(new LabRow
            {
                id = "brakelamphold", group = LabGroup.Cars, name = "BRAKE LAMPS: NO FLICKER", when = LabWhen.Now,
                look = "Brake lamps stay lit through light braking instead of flickering every frame or two.",
                env = new[] { "PSX_BRAKELAMPHOLD" }, members = new[] { "CarLights.BrakeLampHold" },
            });
            // CARS-1219 (owner 12-19, slide 2): pushed every frame, so live
            Register(new LabRow
            {
                id = "lampmapmip0", group = LabGroup.Cars, name = "NO BRAKE GLOW ON POP-UPS", when = LabWhen.Now,
                look = "Hood view, lights on, braking: the raised pop-up lamps stay their paint; only the tail lamps glow red.",
                env = new[] { "PSX_LAMPMAP_MIP0" }, members = new[] { "CarLights.LampMapMip0" },
                def = () => false,   // as the game starts it (431abb5c): without it LAB called an untouched row changed
            });
            // the dash behind an open door (148): read every frame a door is open, so live
            Register(new LabRow
            {
                id = "cabindash", group = LabGroup.Cars, name = "DASH BEHIND AN OPEN DOOR", when = LabWhen.Now,
                look = "A door open, on MY CARS, in the garage or on foot: the dash, the console, the gauges and the wheel stand in front of the seats.",
                env = new[] { "PSX_CABINDASH" }, members = new[] { "CarParts.Dash" },
                def = () => true,    // ON since PC148
            });
            // CARS-1219 (owner 12-19, slide 2): read at every table push, so live
            Register(new LabRow
            {
                id = "taillampaim", group = LabGroup.Cars, name = "TAIL LAMPS LIGHT BEHIND", when = LabWhen.Now,
                look = "Night, a door open or the hood view, braking: seats, sills, hood and the ground beside the car no longer glow red from the car's own tail lamps.",
                env = new[] { "PSX_TAILLAMP_AIM" }, members = new[] { "StreetLights.AimedTailLamps" },
                def = () => true,    // ON since PC148
            });
            // taillamps-1225: read at every table push, so live
            Register(new LabRow
            {
                id = "twotaillamps", group = LabGroup.Cars, name = "TWO TAIL LAMPS IN THE PAINT", when = LabWhen.Now,
                look = "Night, hood view, close behind another car: your hood mirrors its two tail lamps where they are, not one red spot between them.",
                env = new[] { "PSX_TAILLAMPS_TWO" }, members = new[] { "StreetLights.TwoTailLamps" },
                def = () => false,   // OFF until the owner has seen it
            });
            // CARS-1219 (owner 12-19, slide 10): read every frame by CarLights, so live
            Register(new LabRow
            {
                id = "platelamps", group = LabGroup.Cars, name = "PLATE LAMPS", when = LabWhen.Now,
                look = "Every car wears one rear plate where its plate goes (NC style, his own text on his car), lit at night by two small bulbs. Off: no plates.",
                env = new[] { "PSX_PLATELAMPS" }, members = new[] { "PlateLamps.On" },
            });
            // FEEL-1220 (owner 12-20, slide 11): read every frame by TireAudio / TireSmoke / CarBodyLean, so live
            Register(new LabRow
            {
                id = "tyresqueal", group = LabGroup.Cars, name = "TIRE SQUEAL AT THE LIMIT", when = LabWhen.Now,
                look = "Tires are quiet in ordinary corners and lane changes; the squeal builds from 85% of the tires' grip (slicks 92%).",
                env = new[] { "PSX_TYRESQUEAL" }, members = new[] { "TireAudio.AtLimit" },
            });
            Register(new LabRow
            {
                id = "tyresmoke", group = LabGroup.Cars, name = "TIRE SMOKE HELD SLIDES", when = LabWhen.Now,
                look = "Smoke from a locked or spinning wheel, or a slide held for a moment; a caught twitch throws no cloud.",
                env = new[] { "PSX_TYRESMOKE" }, members = new[] { "TireSmoke.Held" },
            });
            Register(new LabRow
            {
                id = "launchrevs", group = LabGroup.Cars, name = "REV AND BURNOUT BEFORE GO", when = LabWhen.Now,
                def = () => LaunchGrid.OnByDefault,
                look = "The gas works while you wait for GO, and the car stays on its mark. Needle in the green at GO = best start; gas and brake together = burnout, warm tires grip better. OLD: pedals dead until GO.",
                env = new[] { "PSX_LAUNCHREVS" }, members = new[] { "LaunchGrid.On" },
            });
            Register(new LabRow
            {
                id = "creep", group = LabGroup.Cars, name = "AUTOMATIC CREEPS", when = LabWhen.Now,
                look = "Automatic only: at a walk the car rolls on by itself with both feet off, and a light foot no longer rolls backward on a hill. Stopped on the brake, it stays.",
                env = new[] { "PSX_CREEP" }, members = new[] { "CarController.ConverterOn" },
            });
            Register(new LabRow
            {
                id = "bodyweight", group = LabGroup.Cars, name = "BODY WEIGHT TRANSFER", when = LabWhen.Now,
                look = "Bodies lean by their own springs, bars, dampers and height: soft sedans most, race cars barely.",
                env = new[] { "PSX_BODYWEIGHT" }, members = new[] { "CarBodyLean.Weight" },
            });
            // carparts (stage 1): live - switched off, every part on every car shuts at once
            Register(new LabRow
            {
                id = "carparts", group = LabGroup.Cars, name = "OPEN HOOD, TRUNK AND DOORS", when = LabWhen.Now,
                option = true, def = () => PlatformProfile.PC,
                look = "Parked: O, D-pad down or OPEN. The 1996 pop-up fastback opens its hood; the early-90s hatchback its hood, doors and rear glass. A hard crash can tear them open too.",
                env = new[] { "PSX_CARPARTS" }, members = new[] { "CarParts.On" },
                apply = CarParts.ApplyLab,
            });
            // carparts (stage 3, coordinator 11-26): the stand-in, so a build can open something before a pilot car exists
            Register(new LabRow
            {
                id = "carpartspreview", group = LabGroup.Cars, name = "OPENING: STAND-IN PREVIEW", when = LabWhen.Now,
                option = true, def = () => false,
                look = "Striped placeholder panels on one car (the late-80s coupe) until real car art arrives. Only with OPEN HOOD, TRUNK AND DOORS on.",
                env = new[] { "PSX_PARTS_STANDIN" }, members = new[] { "CarPartsStandIn.Preview" },
                apply = CarPartsStandIn.ApplyLab,
            });
            // carsown (owner, 2026-12-05): every catalog car wears one of his current models; next load (a
            // car already on screen keeps the body it was fitted with)
            Register(new LabRow
            {
                id = "carsown", group = LabGroup.Cars, name = "EVERY CAR ON YOUR MODELS", when = LabWhen.NextLoad,
                look = "Dealer, garage and every race: no pack or first-build bodies, only your current car models.",
                env = new[] { "PSX_CARS_OWN" }, members = new[] { "CarModelLibrary.CarsOwnOn" },
            });
            Register(new LabRow
            {
                // (music 12-22) every sound stood still in a city's load and in long frames of a drive: AudioToneChain's note
                id = "soundnative", group = LabGroup.Cars, name = "SOUND: NO DROPOUTS", when = LabWhen.Now,
                def = () => AudioToneChain.NativeDefault,
                look = "The engines must sound the same with both. NEW, once the game was started with it: music and engines no longer drop out in a load or a long frame. A full grid with music no longer crackles. The camcorder records in stereo.",
                env = new[] { "PSX_SOUND_NATIVE" }, members = new[] { "AudioToneChain.Native" },
            });
            // SOUNDS-1224: the owner's sound packs (tools/sound-packs.py stages the clips; a build without them has no difference to hear)
            Register(new LabRow
            {
                id = "packsounds", group = LabGroup.Cars, name = "SOUND: TIRES, DOORS, LEVER", when = LabWhen.Now,
                look = "Lift off the throttle at 50 mph: the tires roll on the road, louder with speed and from the driver's seat. Drive on the grass: earth and stones, and no squeal there. Hit a curb or land a jump: a knock. Traffic is heard going by. Get out, open the hood and trunk: an old car, a light one and a heavy one sound different. From the seat: the e-brake lever and the wipers. OLD: as before.",
                env = new[] { "PSX_PACKSOUNDS" }, members = new[] { "PackSounds.On" },
            });
            Register(new LabRow
            {
                id = "soundmix2", group = LabGroup.Cars, name = "SOUND MIX 2", when = LabWhen.Now,
                look = "Drive hard into a corner: the tires begin softly near their limit and rise as they slide; front and rear, a spinning wheel, a locked brake and the handbrake each have their own recording. With the foot down the engine and exhaust stay over the road and the grass. Change the camera: exhaust loudest right behind the car, intake on the hood, lever and glass in the seat; a gutted car is loud inside. OLD: PC141's mix.",
                env = new[] { "PSX_SOUNDMIX2" }, members = new[] { "SoundTable.On" },
            });
            Register(new LabRow
            {
                id = "menusounds", group = LabGroup.Cars, name = "SOUND: MENUS", when = LabWhen.Now,
                look = "Every menu, with mouse, keys, controller or touch: a tick as the cursor moves, a click, a lower click for BACK, coins when money changes hands, a low buzz on a button that is off. OLD: silent menus.",
                env = new[] { "PSX_MENUSOUNDS" }, members = new[] { "UiSounds.On" },
            });
            // ---- TRAFFIC --------------------------------------------------------
            Register(new LabRow
            {
                id = "onewayhold", group = LabGroup.Traffic, name = "ONE-WAY STREETS", when = LabWhen.Now,
                look = "Oncoming cars wait short of a one-way street and turn off out of view.",
                env = new[] { "PSX_TRAFFIC_ONEWAY_HOLD" }, members = new[] { "TrafficSystem.OneWayHoldOn" },
            });
            Register(new LabRow
            {
                id = "aishutbrake", group = LabGroup.Traffic, name = "RIVALS SHUT IN: BRAKE", when = LabWhen.Now,
                look = "A rival boxed in on its right brakes fully and drops back, instead of a head-on.",
                env = new[] { "PSX_AI_SHUT_BRAKE" }, members = new[] { "AIDriver.ShutBrakeOn" },
            });
            Register(new LabRow
            {
                id = "airacingturns", group = LabGroup.Traffic, name = "AI RACING TURNS", when = LabWhen.NextLoad,
                look = "City races: rivals take junction turns on a smooth arc on the pavement, not a 90 degree pivot.",
                env = new[] { "PSX_CP_TURNS" }, members = new[] { "RacingTurns.On" },
            });
            Register(new LabRow
            {
                id = "rulerhold", group = LabGroup.Traffic, name = "RACE DISTANCE: LANE HOLD", when = LabWhen.Now,
                look = "City races: your distance to the gate and your place do not jump in a slip lane or turn bay.",
                env = new[] { "PSX_CP_RULER_HOLD" }, members = new[] { "CheckpointRace.RulerHoldOn" },
            });
            Register(new LabRow
            {
                id = "finishrunout", group = LabGroup.Traffic, name = "FINISHERS BRAKE FOR ROAD", when = LabWhen.Now,
                look = "After the flag, rivals brake for the bends and the end of their run-out instead of coasting on.",
                env = new[] { "PSX_AI_FINISH_RUNOUT" }, members = new[] { "AIDriver.FinishRunOutOn" },
            });
            Register(new LabRow
            {
                id = "junctionwait", group = LabGroup.Traffic, name = "RIVALS WAIT IN JUNCTIONS", when = LabWhen.Now,
                look = "City races: in a junction a rival keeps behind turning traffic and waits, not knocking it or reversing.",
                env = new[] { "PSX_AI_JUNCTION_WAIT", "PSX_AI_JUNCTION_TRAFFIC" }, members = new[] { "AIDriver.JunctionWaitOn", "AIDriver.JunctionTrafficOn" },
            });
            // cityai round 3: the traffic side and the finishers
            Register(new LabRow
            {
                id = "trafficlanesfit", group = LabGroup.Traffic, name = "TRAFFIC KEEPS TO PAVEMENT", when = LabWhen.NextLoad,
                look = "City races: where the road narrows (a ramp, a merge) traffic moves in a lane instead of into the barrier.",
                env = new[] { "PSX_TRAFFIC_LANES_FIT" }, members = new[] { "TrafficSystem.LanesFitOn" },
            });
            Register(new LabRow
            {
                id = "trafficgapstanding", group = LabGroup.Traffic, name = "TRAFFIC SEES STOPPED CARS", when = LabWhen.Now,
                look = "City races: traffic changes lane or edges out only into a gap clear of every car, stopped ones included.",
                env = new[] { "PSX_TRAFFIC_GAP_STANDING" }, members = new[] { "TrafficSystem.GapCountsStandingOn" },
            });
            Register(new LabRow
            {
                id = "trafficlanedrop", group = LabGroup.Traffic, name = "TRAFFIC MERGES AT LANE END", when = LabWhen.Now,
                look = "City races: where four lanes become three (a bridge), traffic merges early and waits short of the end, not into the parapet.",
                env = new[] { "PSX_TRAFFIC_LANE_DROP" }, members = new[] { "TrafficSystem.LaneDropOn" },
            });
            Register(new LabRow
            {
                id = "rivalsroundstopped", group = LabGroup.Traffic, name = "RIVALS ROUND STOPPED CARS", when = LabWhen.Now,
                look = "City races: a rival behind a stopped car or wreck goes round it at a crawl when nothing is coming; none stands longer than 8 s.",
                env = new[] { "PSX_AI_ROUND_STANDING" }, members = new[] { "AIDriver.RoundStandingOn" },
            });
            Register(new LabRow
            {
                id = "trafficnosein", group = LabGroup.Traffic, name = "TRAFFIC NOSES IN, LANE END", when = LabWhen.Now,
                look = "City races: a car waiting where its lane ends takes a shorter gap the longer it waits, and creeps a half-made lane change out.",
                env = new[] { "PSX_TRAFFIC_LANE_END_NOSE" }, members = new[] { "TrafficSystem.LaneEndNoseOn" },
            });
            Register(new LabRow
            {
                id = "trafficknockbytouch", group = LabGroup.Traffic, name = "TRAFFIC KNOCK: WHO TOUCHES", when = LabWhen.Now,
                look = "City races: a traffic car knocked while a racer presses on it shrugs it off and, pushed from behind, drives on.",
                env = new[] { "PSX_TRAFFIC_KNOCK_BY_TOUCH" }, members = new[] { "TrafficSystem.KnockByTouchOn" },
            });
            Register(new LabRow
            {
                id = "rivalsofftails", group = LabGroup.Traffic, name = "RIVALS OFF TRAFFIC TAILS", when = LabWhen.Now,
                look = "City races: a rival nose to tail with a traffic car at its speed lifts and drops back; it does not push it along.",
                env = new[] { "PSX_AI_NO_TAIL_PUSH" }, members = new[] { "AIDriver.NoTailPushOn" },
            });
            // (traffic faults 11-30)
            Register(new LabRow
            {
                id = "trafficservocap", group = LabGroup.Traffic, name = "TRAFFIC SERVO: REAL SPEED", when = LabWhen.Now,
                look = "City races: a traffic car pushed off its lane goes back at walking pace; no racer reads a hit at a speed no car had.",
                env = new[] { "PSX_TRAFFIC_SERVO_CAP" }, members = new[] { "TrafficSystem.ServoCapOn" },
            });
            Register(new LabRow
            {
                id = "traffickerb", group = LabGroup.Traffic, name = "TRAFFIC OFF THE CURB", when = LabWhen.Now, def = () => false,
                look = "City races: traffic letting you by stays off the curb; behind a stopped car it waits a moment, then goes round, instead of waiting there for the whole race.",
                env = new[] { "PSX_TRAFFIC_KERB_CLAMP" }, members = new[] { "TrafficSystem.KerbClampOn" },
            });
            Register(new LabRow
            {
                id = "trafficbends", group = LabGroup.Traffic, name = "TRAFFIC BENDS, NOT KINKS", when = LabWhen.Now, def = () => false,
                look = "City races: traffic turns a street corner on a curve inside the curbs, slowing first, and runs straight where the race line steps sideways. OLD: a pivot at the corner.",
                env = new[] { "PSX_TRAFFIC_SMOOTH_BEND" }, members = new[] { "TrafficSystem.SmoothBendOn" },
            });
            Register(new LabRow
            {
                id = "hitsunderroad", group = LabGroup.Traffic, name = "HITS: NOT UNDER THE ROAD", when = LabWhen.Now,
                look = "Races: a touch of the ground under the tarmac is no crash; no rival slows or retires on a clear straight.",
                env = new[] { "PSX_RESP_UNDER_ROAD" }, members = new[] { "CollisionResponder.UnderRoadOn" },
            });
            Register(new LabRow
            {
                id = "turnsahead", group = LabGroup.Traffic, name = "RIVAL TURNS LAID AHEAD", when = LabWhen.NextLoad,
                look = "City races: every junction turn near the route is laid at load; a new one mid-race costs a slice a frame.",
                env = new[] { "PSX_CP_TURNS_WARMALL", "PSX_CP_TURNS_DEFER" }, members = new[] { "RacingTurns.WarmAllTurns", "RacingTurns.DeferOn" },
            });
            Register(new LabRow
            {
                id = "packfilein", group = LabGroup.Traffic, name = "RIVALS FILE IN, NO SQUEEZE", when = LabWhen.Now,
                look = "With oncoming traffic, a rival squeezed toward the center line lifts and drops in behind, never over it.",
                env = new[] { "PSX_AI_PACK_FILEIN" }, members = new[] { "AIDriver.PackFileInOn" },
            });
            Register(new LabRow
            {
                id = "finishdriveon", group = LabGroup.Traffic, name = "FINISHERS CLEAR THE LANE", when = LabWhen.Now,
                look = "After the flag a rival drives on at traffic speed and stops on the shoulder, never parked in the lane.",
                env = new[] { "PSX_AI_FINISH_DRIVEON" }, members = new[] { "AIDriver.FinishDriveOnOn" },
            });
            Register(new LabRow
            {
                id = "trafficsoftknock", group = LabGroup.Traffic, name = "TRAFFIC SHRUGS OFF KNOCKS", when = LabWhen.Now,
                look = "A traffic car touched under 6 m/s stops a moment and drives on, instead of standing wrecked all race.",
                env = new[] { "PSX_TRAFFIC_SOFTKNOCK" }, members = new[] { "TrafficSystem.SoftKnockOn" },
            });
            Register(new LabRow
            {
                id = "trafficroundwreck", group = LabGroup.Traffic, name = "TRAFFIC GOES ROUND WRECKS", when = LabWhen.Now,
                look = "Traffic eases out round a wrecked car in its lane where there is room, instead of waiting behind it.",
                env = new[] { "PSX_TRAFFIC_ROUND_WRECK" }, members = new[] { "TrafficSystem.RoundWreckOn" },
            });
            Register(new LabRow
            {
                id = "trafficseestanding", group = LabGroup.Traffic, name = "TRAFFIC STOPS FOR CARS", when = LabWhen.Now,
                look = "Traffic brakes for a car standing or crawling in its lane, slewed or coming its way, not into it.",
                env = new[] { "PSX_TRAFFIC_SEE_STANDING" }, members = new[] { "TrafficSystem.SeeStandingOn" },
            });
            Register(new LabRow
            {
                id = "trafficlanecorners", group = LabGroup.Traffic, name = "TRAFFIC LANES ON CORNERS", when = LabWhen.Now,
                look = "Traffic in the outer lane turns a sharp junction corner on its own curve, not sweeping across.",
                env = new[] { "PSX_TRAFFIC_LANE_CORNERS" }, members = new[] { "TrafficSystem.LaneCornersOn" },
            });
            Register(new LabRow
            {
                id = "trafficstance", group = LabGroup.Traffic, name = "TRAFFIC: FOUR WHEELS DOWN", when = LabWhen.Now,
                look = "Traffic stands on the road with all four wheels, banked bends and climbs too. OLD: level, two wheels up.",
                env = new[] { "PSX_TRAFFIC_STANCE" }, members = new[] { "TrafficStance.On" },
            });
            // stage round 3 (merged 11-25): the planner reads it every tick, so live; every car, the autopilot too
            Register(new LabRow
            {
                id = "aiplancap", group = LabGroup.Traffic, name = "RIVALS: BEND SPEED CAP", when = LabWhen.Now,
                look = "Rivals plan fast bends by measured grip, so they stop running wide into trees. OLD: faster, wider.",
                env = new[] { "PSX_AI_PLANCAP" }, members = new[] { "AIDriver.PlanAeroCap" },
            });
            // airace2 (12-25): off until tools/race-street-check.ps1 has raced old against new
            Register(new LabRow
            {
                id = "streetracers", group = LabGroup.Traffic, name = "STREET RACERS", when = LabWhen.Now, def = () => true,
                look = "Street races with traffic: rivals tuck in close, flash, and take the first fair gap; one careful, one keen, one wild.",
                env = new[] { "PSX_AI_STREET" }, members = new[] { "AIDriver.StreetOn" },
            });
            Register(new LabRow
            {
                id = "rivalsonroad", group = LabGroup.Traffic, name = "RIVALS STAY ON THE ROAD", when = LabWhen.Now, def = () => true,
                look = "Rivals see a bend that tightens and a brow in time, and lift when they run wide, before the edge and not after it.",
                env = new[] { "PSX_AI_EDGE" }, members = new[] { "AIDriver.EdgeOn" },
            });
            Register(new LabRow
            {
                id = "rivalscity", group = LabGroup.Traffic, name = "NEW RIVALS IN CHARLOTTE TOO", when = LabWhen.Now, def = () => true,
                look = "Off: street racers, stay on the road and leave room count on the mountain and coast stages. On: in the city as well.",
                env = new[] { "PSX_AI_CITY" }, members = new[] { "AIDriver.CityToo" },
            });
            Register(new LabRow
            {
                id = "lineease", group = LabGroup.Traffic, name = "STRAIGHT RACE LINES", when = LabWhen.NextLoad, def = () => true,
                look = "City races: rivals and traffic no longer brake or twitch where a road's lane count changes. From the next race.",
                env = new[] { "PSX_LINE_EASE" }, members = new[] { "City.LineEase.On" },
            });
            // the owner's wish of 09-27 (about half the races one rival drops out): he decides which of the two he wants
            Register(new LabRow
            {
                id = "rivalerrors", group = LabGroup.Traffic, name = "RIVAL ERRORS: BRAKES TOO LATE", when = LabWhen.Now, def = () => true,
                look = "The race's one planned error: the rival brakes too late, slides wide, loses 2 to 5 s and drives on; out only after a hard hit.",
                env = new[] { "PSX_AI_ERRLOOK" }, members = new[] { "AIDriver.ErrorLookOn" },
            });
            Register(new LabRow
            {
                id = "rivalrejoin", group = LabGroup.Traffic, name = "PUT BACK WHEN THE ROAD IS CLEAR", when = LabWhen.Now, def = () => true,
                look = "A rival that spun goes back on the road only when nobody is coming. It waits up to 12 s for a gap.",
                env = new[] { "PSX_AI_REJOIN" }, members = new[] { "AIDriver.RejoinOn" },
            });
            Register(new LabRow
            {
                id = "playerrejoin", group = LabGroup.Traffic, name = "RESET: CARS PASS THROUGH YOU", when = LabWhen.Now, def = () => true,
                look = "ON: for up to 5 seconds after a reset in a race no other car can hit you. OFF: as before.",
                env = new[] { "PSX_PLAYER_REJOIN" }, members = new[] { "AIDriver.PlayerRejoinOn" },
            });
            Register(new LabRow
            {
                id = "rivalcarry", group = LabGroup.Traffic, name = "RIVALS CROSS MISSING GROUND", when = LabWhen.Now, def = () => false,
                look = "In the city a rival whose road is not built yet is carried along it until it is, instead of falling through.",
                env = new[] { "PSX_AI_CARRY" }, members = new[] { "AIDriver.CarryOn" },
            });
            Register(new LabRow
            {
                id = "rivalssidebyside", group = LabGroup.Traffic, name = "RIVALS LEAVE ROOM", when = LabWhen.Now, def = () => true,
                look = "Two rivals level with each other keep both cars' width; where the road has no room for two, the one behind files in.",
                env = new[] { "PSX_AI_SIDE" }, members = new[] { "AIDriver.SideBySideOn" },
            });
            Register(new LabRow
            {
                id = "rivalsweep", group = LabGroup.Traffic, name = "RIVALS: NO GHOST BUMPS", when = LabWhen.Now, def = () => true,
                look = "Rivals are no longer stopped, thrown up or turned over on open road by an edge or a car they never touched.",
                env = new[] { "PSX_RIVAL_SWEEP" }, members = new[] { "CarController.RivalSweepOn" },
            });
            Register(new LabRow
            {
                id = "trafficsweep", group = LabGroup.Traffic, name = "TRAFFIC: NO GHOST BUMPS", when = LabWhen.NextLoad, def = () => true,
                look = "Traffic no longer shoves a car that only passes close by. From the next race.",
                env = new[] { "PSX_TRAFFIC_SWEEP" }, members = new[] { "CarController.TrafficSweepOn" },
            });
            Register(new LabRow
            {
                id = "nolaunch", group = LabGroup.Cars, name = "MY CAR: NO LAUNCH OFF CURBS", when = LabWhen.Now, def = () => true,
                look = "A curb or the sloped foot of a concrete barrier bumps the car and scrapes along it; it no longer throws it into the air.",
                env = new[] { "PSX_NO_LAUNCH" }, members = new[] { "CarController.NoLaunchOn" },
            });
            Register(new LabRow
            {
                id = "nocatapult", group = LabGroup.Cars, name = "CRASHES: NO CATAPULT", when = LabWhen.Now, def = () => true,
                look = "A car that comes down in front of another car or a barrier crashes into it, or scrapes over it; it is no longer thrown 40 feet up.",
                env = new[] { "PSX_NO_CATAPULT" }, members = new[] { "CarController.NoCatapultOn" },
            });
            Register(new LabRow
            {
                id = "lowpush", group = LabGroup.Cars, name = "CRASHES: PUSHED AT BUMPER HEIGHT", when = LabWhen.Now, def = () => true,
                look = "A car that hits a wall or another car with its brakes on stops there; it no longer rears up or climbs it. Only together with NO CATAPULT.",
                env = new[] { "PSX_LOW_PUSH" }, members = new[] { "CarController.LowPushOn" },
            });
            Register(new LabRow
            {
                id = "carrub", group = LabGroup.Traffic, name = "DOOR TO DOOR IS NO CRASH", when = LabWhen.Now, def = () => true,
                look = "Leaning on another car at the same speed costs what the two slide on each other, not what a wall would at that speed.",
                env = new[] { "PSX_CAR_RUB" }, members = new[] { "CollisionResponder.RubOn" },
            });
            // ---- TAPES (the replayfx round, 2026-11-26: the camcorder's switches were environment-only) ----
            Register(new LabRow
            {
                id = "steadyhands", group = LabGroup.Tapes, name = "CAMCORDER: STEADIER HANDS", when = LabWhen.Now,
                look = "Replay cameras shake far less, each bystander their own way: most steady, a few shakier, some rock steady.",
                env = new[] { "PSX_STEADYHANDS" }, members = new[] { "CamcorderCam.SteadyHands" },
            });
            Register(new LabRow
            {
                id = "camcorder", group = LabGroup.Tapes, name = "CAMCORDER REPLAYS", when = LabWhen.Now,
                look = "From the next replay: bystanders' tapes from the start, each checkpoint and the finish. OLD: trackside replay.",
                env = new[] { "PSX_CAMCORDER" }, members = new[] { "Camcorder.Enabled" },
            });
            Register(new LabRow
            {
                id = "cammic", group = LabGroup.Tapes, name = "CAMCORDER: TAPE SOUND", when = LabWhen.Now, option = true,
                look = "From the next replay: the camcorder's own mic - mono, wind, hiss. OFF: the game's own sound.",
                env = new[] { "PSX_CAM_MIC" }, members = new[] { "Camcorder.MicOn" },
            });
            Register(new LabRow
            {
                id = "camgain", group = LabGroup.Tapes, name = "CAMCORDER: NIGHT GAIN", when = LabWhen.Now,
                look = "Night tapes brightened up to 3.2 times, as a camcorder's gain does. OLD: 1.7 times, darker nights.",
                env = new[] { "PSX_CAM_GAIN" }, members = new[] { "Camcorder.GainRound2" },
            });
            Register(new LabRow
            {
                id = "camclearview", group = LabGroup.Tapes, name = "CAMERAS: CLEAR VIEW", when = LabWhen.Now,
                look = "From the next replay: no bystander films with a pole or trunk right in front of the lens. Not yet played.",
                env = new[] { "PSX_CAM_CLEARVIEW" }, members = new[] { "RacePlan.ClearViewOn" },
                def = () => false,
            });
            Register(new LabRow
            {
                id = "tapes", group = LabGroup.Tapes, name = "TAPES ON THE SHELF", when = LabWhen.Now, option = true,
                look = "SAVE TAPE after a race, the tape shelf at home and the VIDEO counter. OFF hides them; saved tapes stay.",
                env = new[] { "PSX_TAPES" }, members = new[] { "Tapes.Enabled" },
            });
            Register(new LabRow
            {
                id = "footage", group = LabGroup.Tapes, name = "RACE FOOTAGE ON THE COMPUTER", when = LabWhen.Now,
                look = "Saved races are files in a folder on the home computer. Each goes one way, once: to CD for the video store, or to a magazine for rep. OLD: the tape shelf and the video counter.",
                env = new[] { "PSX_FOOTAGE" }, members = new[] { "LifeSim.RaceFootage.On" },
                def = () => LifeSim.RaceFootage.StartsOn,
            });
            Register(new LabRow
            {
                id = "raceresults", group = LabGroup.Tapes, name = "RESULTS AFTER A RACE", when = LabWhen.Now,
                look = "Finish, then the choice about the replay, then a page with the finishing order, the standings and the payout line by line. The next press goes home. OLD: straight home.",
                env = new[] { "PSX_RACERESULTS" }, members = new[] { "RaceResults.On" },
                def = () => RaceResults.StartsOn,
            });
            Register(new LabRow
            {
                id = "profile", group = LabGroup.Tapes, name = "THE PLAYER'S OWN PAGE", when = LabWhen.Now,
                look = "MAIN has PROFILE, so do the pause menu and the computer: the person, the car, races, clubs, records, trophies and what kind of driver he is. OLD: no such page.",
                env = new[] { "PSX_PROFILEPAGE" }, members = new[] { "LifeSim.LifeHomeScreen.ProfileOn" },
                def = () => LifeSim.LifeHomeScreen.ProfileStartsOn,
            });
            Register(new LabRow
            {
                id = "deskicons", group = LabGroup.Tapes, name = "DESKTOP ICONS CAN BE MOVED", when = LabWhen.Now,
                look = "On the home computer the icons go where you drag them (SHIFT and arrows, X and d-pad) and stay there. Line Up Icons is in the start menu. OLD: one fixed row.",
                env = new[] { "PSX_DESKICONS" }, members = new[] { "LifeSim.LifeHomeScreen.DeskIconsOn" },
                def = () => LifeSim.LifeHomeScreen.DeskIconsStartOn,
            });
            Register(new LabRow
            {
                id = "magletters", group = LabGroup.Tapes, name = "MAGAZINES WRITE BACK", when = LabWhen.Now,
                look = "Footage sent to a magazine: they answer in 2 to 4 days, may say no, and the rep comes with the answer. It plays on their site for the month. OLD: in print the same minute.",
                env = new[] { "PSX_MAGLETTERS" }, members = new[] { "LifeSim.RaceFootage.Letters" },
                def = () => LifeSim.RaceFootage.LettersStartOn,
            });
            // THE HOUSE MENU (owner, 2026-12-13): on the TAPES tab for want of a menus tab.
            Register(new LabRow
            {
                id = "homemenu", group = LabGroup.Tapes, name = "HOUSE MENU: PC + PHONE", when = LabWhen.Now,
                look = "At home: GARAGE, COMPUTER (city map, web pages) and PHONE. OLD: STORED WHEELS and NEWS tabs.",
                env = new[] { "PSX_HOMEMENU" }, members = new[] { "LifeSim.HomeMenu.On" },
            });
            // MENUS-1222: his window (3840 x 2054) was laid out as a phone; read whenever a page is built, so live
            Register(new LabRow
            {
                id = "deskmenus", group = LabGroup.Tapes, name = "MENUS: PC SIZE IN A WINDOW", when = LabWhen.Now,
                look = "On a PC every menu uses the PC layout, also in a window a little wider than 16:9: more on a page, fewer pages. OLD: such a window got the phone's big type.",
                env = new[] { "PSX_DESKMENUS" }, members = new[] { "LifeSim.MenuKit.DesktopColumn" },
            });
            // INSPECT-1220 (owner 12-20, slides 7-10): one inspection screen, skill rolls shown openly; live (read at every page build)
            Register(new LabRow
            {
                id = "inspectbench", group = LabGroup.Tapes, name = "INSPECT: ONE SCREEN + ODDS", when = LabWhen.Now,
                look = "INSPECT a car: the car stays on screen with the 8 systems beside it; a part shows skill, chance, time and risk; after a look: the time it took and what you make of it. OLD: two pages and a pager.",
                env = new[] { "PSX_INSPECT_BENCH" }, members = new[] { "LifeSim.Workbench.On" },
            });
            // THE DEALER'S SITE WITH PICTURES (owner, 2026-12-14; round MENUS-1214 part B).
            Register(new LabRow
            {
                id = "dealerpics", group = LabGroup.Tapes, name = "DEALER SITE: CAR PICTURES", when = LabWhen.Now,
                look = "The dealer's web page: a line-up of cards with a picture of each car, and a page for one car. OLD: a text table.",
                env = new[] { "PSX_DEALERPICS" }, members = new[] { "LifeSim.DealerPics.On" },
            });
            // THE COMPUTER ON THE OWNER'S MODELLED PC (owner, 2026-12-15; round PCMODEL-1215). NEW off a handheld:
            // measured on a phone-sized window the CRT's buttons are under a finger's width (LifeSim.PcModel.DefaultOn).
            Register(new LabRow
            {
                id = "pcmodel", group = LabGroup.Tapes, name = "COMPUTER: ON THE MODEL", when = LabWhen.Now,
                look = "At home, COMPUTER: the desktop PC on a desk, the computer live on its CRT. OLD: the computer fills the window.",
                env = new[] { "PSX_PCMODEL" }, members = new[] { "LifeSim.PcModel.On" },
                def = () => LifeSim.PcModel.DefaultOn,
            });
            // THE COMPUTER WHERE THINGS HAPPEN (owner, 2026-12-17, PC128 slides 4 and 6; round MENUS-1217).
            Register(new LabRow
            {
                id = "pcsites", group = LabGroup.Tapes, name = "COMPUTER: RANKINGS + ICONS", when = LabWhen.Now,
                look = "Desktop: pixel icons, a new logo, one home per job; the RANKINGS site with PRINT. OLD: tiles, RIVALS tab.",
                env = new[] { "PSX_PCSITES" }, members = new[] { "LifeSim.PcSites.On" },
            });
            // THE DESKTOP WITH WINDOWS (owner, 2026-12-24, slides 1 and 2; desktop-1224).
            Register(new LabRow
            {
                id = "pcdesk", group = LabGroup.Tapes, name = "COMPUTER: SEVERAL WINDOWS", when = LabWhen.Now,
                look = "Several windows at once, dragged; task bar with the clock; My Machine, Scrap Bin; BOOK A RACE in Track Files. OLD: one page.",
                env = new[] { "PSX_PCDESK" }, members = new[] { "LifeSim.PcWindows.On" },
            });
            // THE COMPUTER'S OWN SOUNDS (desktop2-1224, after the owner's slides 1 and 2 of 12-24): OFF until he has heard them.
            Register(new LabRow
            {
                id = "pcsounds", group = LabGroup.Tapes, name = "COMPUTER: ITS OWN SOUNDS", when = LabWhen.Now, option = true,
                look = "Sit down at the computer: monitor, start-up, fan, disk, the modem dialing, notices, the printer. OFF: the menu's clicks only.",
                env = new[] { "PSX_PCSOUNDS" }, members = new[] { "PcSounds.On" }, def = () => false,
            });
            // THE DESK AROUND THE COMPUTER (desktop2-1224, after the same two slides): ON from PC143.
            Register(new LabRow
            {
                id = "pcroom", group = LabGroup.Tapes, name = "COMPUTER: DESK AND NOTES", when = LabWhen.Now, option = true,
                look = "Around the monitor: paneling, a poster, speakers, a wall calendar, and notes on the monitor with your own bills, races and repairs. OFF: dark.",
                env = new[] { "PSX_PCROOM" }, members = new[] { "Devices.PcRoom.On" },
            });
            // MY COMPUTER, KOL, THE BOOT SCREEN (owner, 2026-12-25; desk144-1225): ON since PC144.
            Register(new LabRow
            {
                id = "deskset", group = LabGroup.Tapes, name = "COMPUTER: ONE WEB PROGRAM", when = LabWhen.Now, option = true,
                look = "My Computer, Recycle Bin; every site in KOL's address bar, last used first; boot screen once a day; no skip on the dial-up. OFF: an icon a site.",
                env = new[] { "PSX_DESKSET" }, members = new[] { "LifeSim.DeskSet.On" },
            });
            // THE GARAGE ON ONE SCREEN (owner, 2026-12-31, PC152, slides 10 and 11; garage153): what he asked for, so ON. In a build with the older room it does nothing.
            Register(new LabRow
            {
                id = "garageroom", group = LabGroup.Tapes, name = "GARAGE: EVERYTHING IN ONE ROOM", when = LabWhen.Now, option = true,
                look = "The tab GARAGE is the garage itself: press the car, tire rack, pile of parts, tool chest, jack or gas can. OFF: MY CARS with the turning car, its buttons and the INVENTORY tab.",
                env = new[] { "PSX_GARAGEROOM" }, members = new[] { "LifeSim.GarageRoom.On" },
            });
            // THE COMPUTER AT TONY'S (owner, 2026-12-25; shop145-1225): ON since PC145.
            Register(new LabRow
            {
                id = "shoppc", group = LabGroup.Tapes, name = "WORK: TONY'S COMPUTER", when = LabWhen.Now, option = true,
                look = "At Tony's the orders are on a computer: today's list, a map with the way, PRINT, then take it out. OFF: the counter hands it over.",
                env = new[] { "PSX_SHOPPC" }, members = new[] { "Town.ShopScreen.On" },
            });
            // PEOPLE (owner, 2026-12-30: "Yes, add them to the drag strip, car meets and Tony's"; people151-1230): ON at Tony's and the meets; the strip comes later and its name then goes in here.
            Register(new LabRow
            {
                id = "people", group = LabGroup.World, name = "PEOPLE AT THE STRIP, TONY'S AND THE MEETS", when = LabWhen.Now, option = true, pcOnly = true,
                look = "The cook and the counter at Tony's, groups by the cars at a meet, the crews, drivers and fans at the drag strip. OFF: nobody there.",
                env = new[] { "PSX_PEOPLE" }, members = new[] { "People.PeopleLife.On" }, def = () => PlatformProfile.PC,
            });
            // THE PEOPLE OF A RACE (owner, 2026-12-31, PC151, slides 21 to 23; people152-1231): he asked for each of them, so both rows are ON.
            Register(new LabRow
            {
                id = "racepeople", group = LabGroup.World, name = "RACES: STARTER, FLAGGER AND FRIENDS", when = LabWhen.NextLoad, option = true, pcOnly = true,
                look = "Street race: somebody gives the start between the first cars, friends cheer at the finish. Closed road: a flagger behind the barrier. OFF: nobody.",
                env = new[] { "PSX_RACEPEOPLE" }, members = new[] { "People.PeopleLife.AtRaces" }, def = () => PlatformProfile.PC,
            });
            Register(new LabRow
            {
                id = "filmers", group = LabGroup.World, name = "REPLAYS: SOMEBODY FILMS, LONGER SHOTS", when = LabWhen.NextLoad, option = true, pcOnly = true,
                look = "A person with a camcorder at every place a replay is filmed from; each shot holds the car until it is well past, and its engine is heard all the way. OFF: as before.",
                env = new[] { "PSX_FILMERS" }, members = new[] { "FilmSpots.On" }, def = () => PlatformProfile.PC,
            });
            // ... and their look (owner, 2026-12-30: "slightly more realistic and less cartoonish with improved lighting"): from light and surface, the figures stay. ON: one person looks the same on NEW GAME's page, at Tony's and at a meet.
            Register(new LabRow
            {
                id = "peoplelook", group = LabGroup.World, name = "PEOPLE: LIGHT AND SURFACE", when = LabWhen.Now, pcOnly = true,
                look = "Sleeves, legs and faces lit round, calmer colors, shade under chin and arms, a soft sheen on leather, skin and shoes. OLD: as painted.",
                env = new[] { "PSX_PEOPLELOOK" }, members = new[] { "People.PeopleLife.Look" }, def = () => PlatformProfile.PC,
            });
            // TOO BRIGHT, STIFF (owner, 2026-12-31, PC152 slide 14; people153-1231): he asked for both, so both are ON.
            Register(new LabRow
            {
                id = "peoplelight", group = LabGroup.World, name = "PEOPLE: AS DARK AS WHERE THEY ARE", when = LabWhen.Now, pcOnly = true,
                look = "Drivers and seats have the light of a cabin, people outside that of the ground and the cars beside them. OLD: as in PC152, too bright.",
                env = new[] { "PSX_PEOPLELIGHT" }, members = new[] { "People.PeopleLife.Light" }, def = () => PlatformProfile.PC,
            });
            Register(new LabRow
            {
                id = "peoplemove", group = LabGroup.World, name = "PEOPLE: SMOOTH, WITH STEPS OF THEIR OWN", when = LabWhen.Now, pcOnly = true,
                look = "Every frame instead of every third, real steps when they move, breath and looks, a flag of cloth; drivers sway, shift and pull the hand brake. OLD: as in PC152.",
                env = new[] { "PSX_PEOPLEMOVE" }, members = new[] { "People.PeopleLife.Smooth" }, def = () => PlatformProfile.PC,
            });
            // HIS OWN BODY IN THE COCKPIT (owner, 2026-12-31, PC152 slide 2: "More than just arms, I don't see the character model in the car", pedals, clutch, heel-and-toe; people153-1231).
            Register(new LabRow
            {
                id = "cockpitbody", group = LabGroup.Cars, name = "COCKPIT: YOUR PERSON'S BODY AND FEET", when = LabWhen.Now, option = true, pcOnly = true,
                look = "Look down: your person's clothes, sleeves, skin and shoes. The feet work the clutch, brake and gas as you do, and roll over both for heel-and-toe. OFF: bare arms alone.",
                env = new[] { "PSX_COCKPITBODY" }, members = new[] { "People.CockpitBody.On" }, def = () => PlatformProfile.PC,
            });
            // WHO ARE YOU? (owner, 2026-12-30: "add to New Game character select"; people151-1230). ON: he saw the page beside the car pick and said "I think it looks great".
            Register(new LabRow
            {
                id = "personpick", group = LabGroup.Tapes, name = "NEW GAME: PICK YOUR PERSON", when = LabWhen.Now, option = true, pcOnly = true,
                look = "A page after the name: 36 figures, one at a time on a stage, turned by hand. The career keeps your pick. OFF: straight to the license question.",
                env = new[] { "PSX_PERSONPICK" }, members = new[] { "People.PersonLook.On" }, def = () => PlatformProfile.PC,
            });
            // DRIVERS (owner, 2026-12-30: "driving cars (not traffic)"; people151-1230): ON in PC152, every shell with a trusted glass mask.
            Register(new LabRow
            {
                id = "drivers", group = LabGroup.Cars, name = "DRIVERS IN THE CARS", when = LabWhen.Now, option = true, pcOnly = true,
                look = "You at your own wheel and a person at every rival's, seen through the glass from outside. Traffic and parked cars stay empty.",
                env = new[] { "PSX_DRIVERS" }, members = new[] { "People.Drivers.On" }, def = () => PlatformProfile.PC,
            });
            // THE DRIVER'S HEAD (owner, 2026-12-31: "full freedom to look around"; cockpit153-1231): ON. Shifting by the right stick is gone either way.
            Register(new LabRow
            {
                id = "cockpitlook", group = LabGroup.Cars, name = "COCKPIT: LOOK ANYWHERE", when = LabWhen.Now, option = true,
                look = "Cockpit view: right stick, mouse or a finger looks left, right, up and down; far round, the driver leans and looks back past the seat. OLD: left and right only.",
                env = new[] { "PSX_COCKPITLOOK" }, members = new[] { "CockpitLook.Free" },
            });
            Register(new LabRow
            {
                id = "boxlight", group = LabGroup.Cars, name = "COCKPIT: PIZZA IN CABIN LIGHT", when = LabWhen.Now, option = true,
                look = "Pizzas on the seat, cockpit view: the boxes and bottles are as dark as the cabin round them. OLD: they glow a little beside it.",
                env = new[] { "PSX_BOXLIGHT" }, members = new[] { "CockpitCargoMirror.CabinLight" },
            });
            // GO AND SEE A CAR IN CHARLOTTE (owner, 2026-12-26; cltlife145-1226): OFF until he has seen it.
            Register(new LabRow
            {
                id = "cityvisit", group = LabGroup.Tapes, name = "CARS FOR SALE IN CHARLOTTE", when = LabWhen.Now, option = true,
                look = "An advert names an address in Charlotte: drive there, park, get out, look at the car, drive it, buy it. OFF: the seller's own lot.",
                env = new[] { "PSX_CITYVISIT" }, members = new[] { "Town.CityVisit.On" }, def = () => false,
            });
            // BETWEEN THE RACES OF AN EVENT (owner, 2026-12-27; life148-1228): OFF until he has seen the pictures.
            Register(new LabRow
            {
                id = "eventgap", group = LabGroup.Tapes, name = "EVENT TIMELINE", when = LabWhen.Now, option = true,
                look = "After a race of a cup with one more to run: the hours to the next start as a bar, what you know is wrong, and what of it you can do at the track or at home. OFF: straight home.",
                env = new[] { "PSX_EVENTGAP" }, members = new[] { "LifeSim.EventGap.On" }, def = () => false,
            });
            // A WEAK ENGINE'S DRAG (12-26, cltlife145-1226; for PHYSICS): every car whose faults or heat take power away, his own too. ON.
            Register(new LabRow
            {
                id = "weakdrag", group = LabGroup.Cars, name = "A TIRED CAR PULLS AWAY", when = LabWhen.Now, option = true,
                look = "A car with a slipping clutch or a worn engine, half throttle from a stop: it gathers speed. OFF: its own engine holds it at a walking pace.",
                env = new[] { "PSX_WEAKDRAG" }, members = new[] { "CarController.WeakEngineDragOn" },
            });
            // THE ENGINE HOIST (the coordinator, 2026-12-26; desk145-1226): ON since PC145, its pictures were looked at.
            Register(new LabRow
            {
                id = "hoistlook", group = LabGroup.Tapes, name = "GARAGE: HOIST AND DOOR", when = LabWhen.Now, option = true,
                look = "At home: the red hoist as a shop crane (worn paint, ram, chain, hook, plates), the black door sharp close up. OFF: plain red boxes.",
                env = new[] { "PSX_HOISTLOOK" }, members = new[] { "OnFoot.HoistLook.On" },
            });
            // DELIVERIES AND THE TOWN'S BUSINESSES (owner, 2026-12-13; round RELATIONS).
            Register(new LabRow
            {
                id = "relations", group = LabGroup.Tapes, name = "STANDING WITH BUSINESSES", when = LabWhen.Now,
                look = "Orders for businesses, a standing with each (prices, map colors), special deliveries, two hidden shops. OLD: none.",
                env = new[] { "PSX_RELATIONS" }, members = new[] { "LifeSim.Relations.On" },
            });
            Register(new LabRow
            {
                id = "phonetalk", group = LabGroup.Tapes, name = "PHONE: CONVERSATIONS", when = LabWhen.Now,
                look = "The shop knows your car is there, looks at it, calls back, takes orders by phone. OLD: the option list.",
                env = new[] { "PSX_PHONETALK" }, members = new[] { "LifeSim.ShopTalk.On" },
            });
            Register(new LabRow
            {
                id = "phoneover", group = LabGroup.Tapes, name = "PHONE: OVER THE SCREEN", when = LabWhen.Now,
                look = "Calls stand over the page you are on, phone in hand. P or the pad's VIEW takes it out. OLD: the PHONE page.",
                env = new[] { "PSX_PHONEOVER" }, members = new[] { "LifeSim.PhoneLine.On" },
            });
            Register(new LabRow
            {
                id = "tapeflex", group = LabGroup.Tapes, name = "TAPES: PRICE BY CLIPS", when = LabWhen.Now,
                look = "A tape is worth what its clips show plus the result. OLD: round 1's price, by the result alone.",
                env = new[] { "PSX_TAPE_FLEX" }, members = new[] { "Tapes.FlexOn" },
            });
            Register(new LabRow
            {
                id = "montage", group = LabGroup.Tapes, name = "TAPES: THE MONTAGE", when = LabWhen.Now, option = true,
                look = "A MONTAGE button on the tape shelf: mark clips in and out to cut your own tape. Not yet played through.",
                env = new[] { "PSX_MONTAGE" }, members = new[] { "Tapes.MontageOn" },
                def = () => false,
            });
        }

        /// <summary>Add a row (at boot, in RegisterAll). Resolves its members by name; a row whose member is missing
        /// (a branch not merged) is kept but not <see cref="LabRow.Present"/>, so it never shows.</summary>
        public static void Register(LabRow r)
        {
            if (r == null || string.IsNullOrEmpty(r.id)) return;
            all.RemoveAll(x => x.id == r.id);
            r.resolved = new MemberInfo[r.members.Length];
            bool ok = true;
            for (int i = 0; i < r.members.Length; i++)
            {
                r.resolved[i] = Resolve(r.members[i], r.when != LabWhen.BuiltIn);
                if (r.resolved[i] == null) ok = false;
            }
            if (ok && !string.IsNullOrEmpty(r.requires)) ok = Resolve(r.requires, false) != null;
            if (ok && r.members.Length == 0 && r.when != LabWhen.BuiltIn) ok = false;
            r.present = ok;
            all.Add(r);
        }

        const BindingFlags SF = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static MemberInfo Resolve(string path, bool writable)
        {
            int dot = path.LastIndexOf('.');
            if (dot <= 0) return null;
            string tn = path.Substring(0, dot), mn = path.Substring(dot + 1);
            var asm = typeof(LabSwitches).Assembly;
            var t = asm.GetType(tn) ?? asm.GetType("PSXRacing." + tn) ?? asm.GetType("PSXRacing.City." + tn);
            if (t == null) return null;
            var f = t.GetField(mn, SF);
            if (f != null) return f.FieldType == typeof(bool) && (!writable || (!f.IsInitOnly && !f.IsLiteral)) ? f : null;
            var p = t.GetProperty(mn, SF);
            if (p != null && p.PropertyType == typeof(bool) && p.CanRead && (!writable || p.CanWrite)) return p;
            return null;
        }

        static bool Read(MemberInfo m)
        {
            try
            {
                if (m is FieldInfo f) return (bool)f.GetValue(null);
                if (m is PropertyInfo p) return (bool)p.GetValue(null);
            }
            catch (Exception e) { Debug.LogWarning("[Lab] read " + m.Name + ": " + e.Message); }
            return false;
        }

        static void Write(MemberInfo m, bool v)
        {
            if (m is FieldInfo f) { if ((bool)f.GetValue(null) != v) f.SetValue(null, v); }
            else if (m is PropertyInfo p) { if ((bool)p.GetValue(null) != v) p.SetValue(null, v); }
        }

        // =====================================================================
        //  Boot, load, persistence
        // =====================================================================
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BootHook() => Boot();

        /// <summary>Resolve every row; unless this is a test run, put each row's saved choice into its statics.
        /// Before the first scene, so a NEXT LOAD row's choice is in place for the first load too.</summary>
        public static void Boot() => Boot(DetectTestRun());

        /// <summary>The boot with a given test-run verdict (the self-test's way in).</summary>
        public static void Boot(bool testRun)
        {
            TestRun = testRun;
            RegisterAll();
            foreach (var r in all)
            {
                if (!r.present) continue;
                r.envHeld = false;
                foreach (var e in r.env)
                    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(e))) { r.envHeld = true; break; }
                if (r.when == LabWhen.BuiltIn) { r.chosen = r.Default; continue; }
                r.chosen = Live(r);
                if (r.envHeld || TestRun) continue;
                int saved = PlayerPrefs.GetInt(KeyPrefix + r.id, -1);
                if (saved < 0) continue;
                r.chosen = saved == 1;
                if (r.chosen != Live(r)) WriteRow(r, r.chosen);
            }
            if (!booted)
            {
                booted = true;
                SceneManager.sceneUnloaded += _ => ApplyPending();
                SceneManager.sceneLoaded += (s, how) =>
                {
                    ApplyPending();
                    if (how == LoadSceneMode.Single && s.buildIndex != 0) LogRows(s.name);   // (0: the menus)
                };
            }
            Rebuild();
        }

        /// <summary>A level load: every NEXT LOAD row's pending choice goes into its statics now (on the way out of
        /// the old scene and again as the new one arrives: whichever comes first, nothing of the new level is built
        /// with the old value).</summary>
        public static void ApplyPending()
        {
            bool any = false;
            foreach (var r in all)
                if (r.present && r.when == LabWhen.NextLoad && r.chosen != Live(r)) { WriteRow(r, r.chosen); any = true; }
            if (any) Rebuild();
        }

        /// <summary>Every member's value now (tests: a snapshot to compare and restore).</summary>
        public static bool[] MemberValues(LabRow r)
        {
            var v = new bool[r.resolved != null ? r.resolved.Length : 0];
            for (int i = 0; i < v.Length; i++) v[i] = r.resolved[i] != null && Read(r.resolved[i]);
            return v;
        }

        /// <summary>Put a snapshot back as it was (tests), without the row's apply.</summary>
        public static void RestoreMembers(LabRow r, bool[] v)
        {
            for (int i = 0; i < v.Length && i < r.resolved.Length; i++) if (r.resolved[i] != null) Write(r.resolved[i], v[i]);
        }

        /// <summary>The members' names as resolved (the hand-back table, the self-test).</summary>
        public static string MemberList(LabRow r) => string.Join(", ", r.members);

        /// <summary>The state the statics hold right now (the first member).</summary>
        public static bool Live(LabRow r)
        {
            if (r == null || r.resolved == null || r.resolved.Length == 0 || r.resolved[0] == null) return r != null && r.Default;
            return Read(r.resolved[0]) == r.NewValue(0);
        }

        /// <summary>True when a NEXT LOAD row waits for a load.</summary>
        public static bool Pending(LabRow r) => r != null && r.present && r.when == LabWhen.NextLoad && r.chosen != Live(r);
        public static bool AnyPending { get { foreach (var r in all) if (Pending(r)) return true; return false; } }

        static void WriteRow(LabRow r, bool v)
        {
            for (int i = 0; i < r.resolved.Length; i++) Write(r.resolved[i], r.NewValue(i) ? v : !v);
            try { r.apply?.Invoke(); }
            catch (Exception e) { Debug.LogWarning("[Lab] " + r.id + " apply: " + e.Message); }
        }

        /// <summary>The page's press: NEW &lt;-&gt; OLD. False when the row cannot change (built in, held by a variable).</summary>
        public static bool Flip(LabRow r) => Set(r, !r.chosen, !TestRun && !PerfTour.Active);

        /// <summary>Choose a state. <paramref name="persist"/>: remember it (never in a test run). A NOW row is
        /// written at once, a NEXT LOAD row at the next load.</summary>
        public static bool Set(LabRow r, bool v, bool persist)
        {
            if (r == null || !r.present || r.when == LabWhen.BuiltIn || r.envHeld) return false;
            if (r.chosen != v)
                Debug.Log($"[Lab] {Clock()} {r.id} ({r.name}): {r.StateWord(!v)} -> {r.StateWord(v)}{(r.when == LabWhen.Now ? "" : ", from the next load")}");
            r.chosen = v;
            if (persist && !TestRun)
            {
                if (v == r.Default) PlayerPrefs.DeleteKey(KeyPrefix + r.id);
                else PlayerPrefs.SetInt(KeyPrefix + r.id, v ? 1 : 0);
                PlayerPrefs.Save();
            }
            if (r.when == LabWhen.Now && v != Live(r)) WriteRow(r, v);
            Rebuild();
            return true;
        }

        /// <summary>The time of day for a line of the player log, which has none of its own ("22:30:49.9").</summary>
        public static string Clock() => DateTime.Now.ToString("HH:mm:ss.f", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// THE ROWS OF A LOAD, in the player log (12-23: the card froze on the second load of one race, after new rows were
        /// switched on, and the log could not say which or when). One line a level load, before anything of the level draws:
        /// every row whose switch is not at its default NOW, by its id. "=": held by a variable. A row whose switch does not
        /// say what was chosen (its own code put it back) is named again at the end.
        /// </summary>
        static void LogRows(string scene)
        {
            StringBuilder list = new StringBuilder(), odd = new StringBuilder();
            int rows = 0, off = 0;
            foreach (var r in Rows())
            {
                if (r.when == LabWhen.BuiltIn) continue;
                rows++;
                bool live = Live(r);
                if (live != r.chosen) odd.Append(' ').Append(r.id);
                if (live == r.Default) continue;
                off++;
                list.Append(off == 1 ? ": " : ", ").Append(r.id).Append(' ').Append(r.StateWord(live)).Append(r.envHeld ? "=" : "");
            }
            Debug.Log($"[Lab] {Clock()} load of {scene}: {off} of {rows} rows are not at their default{list}" +
                      (odd.Length > 0 ? " | not as chosen:" + odd : "") + (TestRun ? " | a test run: saved choices not read" : ""));
        }

        /// <summary>RESET ALL TO DEFAULT (rows held by a variable stay as the variable says).</summary>
        public static void ResetAll(bool persist)
        {
            foreach (var r in all) if (r.present && r.when != LabWhen.BuiltIn && !r.envHeld) Set(r, r.Default, persist);
        }

        /// <summary>A row's saved choice (-1 none, 0 OLD/OFF, 1 NEW/ON): for a row retired into a player option.</summary>
        public static int SavedChoice(string id) => PlayerPrefs.GetInt(KeyPrefix + id, -1);

        /// <summary>Every row that shows on this platform.</summary>
        public static List<LabRow> Rows(LabGroup? g = null)
        {
            if (!booted) Boot();
            if (g == LabGroup.Keep) return LabKeep.Rows();   // (the other tabs' rows, picked out)
            var list = new List<LabRow>();
            foreach (var r in all)
                if (r.present && (!r.pcOnly || PlatformProfile.PC) && (g == null || r.group == g.Value)) list.Add(r);
            return list;
        }

        public static LabRow Find(string id)
        {
            if (!booted) Boot();
            foreach (var r in all) if (r.id == id) return r;
            return null;
        }

        public static int ChangedCount { get { int n = 0; foreach (var r in Rows()) if (r.Changed) n++; return n; } }

        static void Rebuild()
        {
            Version++;
            StringBuilder sb = null;
            foreach (var r in all)
            {
                if (!r.Changed || (r.pcOnly && !PlatformProfile.PC)) continue;
                if (sb == null) sb = new StringBuilder("LAB: "); else sb.Append(", ");
                sb.Append(r.name).Append(' ').Append(r.option ? r.StateWord(r.chosen) : r.chosen ? "new" : "old");
                if (Pending(r)) sb.Append(" (next load)");
                if (r.envHeld) sb.Append(" (env)");
            }
            ChangedLine = sb?.ToString();
        }

        // =====================================================================
        //  Test runs
        // =====================================================================
        static readonly string[] TestArgs = { "-perftour", "-titleshots", "-psx-title-hour", "-psx-lab-ignore", "-batchmode", "-nographics" };

        /// <summary>A run whose numbers or pictures must not follow the owner's toggles.</summary>
        static bool DetectTestRun()
        {
            if (Environment.GetEnvironmentVariable("PSX_LAB_IGNORE") == "1") return true;
            if (Application.isBatchMode) return true;
#if UNITY_EDITOR
            // the editor's PlayerPrefs are not the owner's, and every agent's play check runs here:
            // saved choices only when asked for (PSX_LAB_PREFS=1)
            return Environment.GetEnvironmentVariable("PSX_LAB_PREFS") != "1";
#elif UNITY_WEBGL
            string url = Application.absoluteURL ?? "";
            return url.Contains("perftour=") || url.Contains("shot=");
#else
            foreach (var a in Environment.GetCommandLineArgs())
                foreach (var t in TestArgs)
                    if (string.Equals(a, t, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
#endif
        }

        /// <summary>Every PSX/CarPaint material in the scene marked (or unmarked) as CarDots.On now says.</summary>
        static void RemarkCarPaint()
        {
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) CarDots.Mark(mats[i]);
            }
        }
    }
}
