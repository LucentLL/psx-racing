using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// STEERING SENSITIVITY (owner, 2026-10-04: "There needs to be a steering
    /// sensitivity adjustment slider").
    ///
    /// A multiplier on the player's steer COMMAND - the stick, the keys and
    /// the touch wheel alike - applied in <see cref="PlayerCarInput"/> as the
    /// last thing before the command reaches the car, and clamped to full lock.
    /// The car is not touched: its lock, its speed-sensitive lock, its actuator
    /// rate and the drift layer are the same at every setting, so 100% is
    /// exactly the feel the car had before this existed. Below 100% a full
    /// push asks for less lock (a calmer car at speed, at the price of a wider
    /// hairpin); above it, less push reaches full lock (quicker hands on a
    /// short stick or a small phone wheel).
    ///
    /// The AI never reads this: it writes the car's steerInput directly.
    /// </summary>
    public static class SteerPrefs
    {
        const string PrefKey = "psx.steerSens";
        public const int MinPercent = 50, MaxPercent = 150, DefaultPercent = 100, StepPercent = 5;

        static int cached = -1;

        public static int Percent
        {
            get
            {
                if (cached < 0) cached = Clamp(PlayerPrefs.GetInt(PrefKey, DefaultPercent));
                return cached;
            }
            set
            {
                int v = Clamp(value);
                if (cached == v) return;
                cached = v;
                PlayerPrefs.SetInt(PrefKey, v);
                // Flushed: on Web, PlayerPrefs live in IndexedDB and a closed
                // tab is not a clean quit (the same reason ChaseCamera flushes).
                PlayerPrefs.Save();
            }
        }

        static int Clamp(int v)
        {
            v = Mathf.Clamp(v, MinPercent, MaxPercent);
            return Mathf.RoundToInt(v / (float)StepPercent) * StepPercent;
        }

        public static float Multiplier => Percent / 100f;

        /// <summary>The car's steer command for a control at <paramref name="axis"/>
        /// (-1..1): scaled by the setting and clamped to full lock.</summary>
        public static float Apply(float axis) => Mathf.Clamp(axis * Multiplier, -1f, 1f);

        public static string Label => Percent + "%";

        /// <summary>Drop the cached value so the next read comes from
        /// PlayerPrefs - what a fresh page load does. For the play check's
        /// persistence test.</summary>
        public static void ForgetCache() => cached = -1;
    }

    /// <summary>
    /// CHASE FOV (owner, 2026-10-25: "going 100mph feels like 50mph ... the
    /// chase view feels the slowest"). The CHASE lens's vertical field at
    /// 16:9, in degrees; CLOSE gets the same number of degrees on its own 54.
    /// The road crosses the screen faster through a wider lens at the same
    /// speed (screen speed goes with tan(fov/2)), so this is the setting that
    /// trades the NFS lens for more speed. The rig re-solves the car into the
    /// same share of the frame at any setting - the lens comes closer as it
    /// widens - so the composition is the same and only the perspective is not.
    /// 58 is the measured MW05 lens and exactly the rig as it was.
    /// </summary>
    public static class ChaseFovPrefs
    {
        const string PrefKey = "psx.chaseFov";
        public const int MinDeg = 50, MaxDeg = 80, DefaultDeg = 58, StepDeg = 2;

        static int cached = -1;

        public static int Degrees
        {
            get
            {
                if (cached < 0) cached = Clamp(PlayerPrefs.GetInt(PrefKey, DefaultDeg));
                return cached;
            }
            set
            {
                int v = Clamp(value);
                if (cached == v) return;
                cached = v;
                PlayerPrefs.SetInt(PrefKey, v);
                PlayerPrefs.Save();
            }
        }

        static int Clamp(int v)
        {
            v = Mathf.Clamp(v, MinDeg, MaxDeg);
            return Mathf.RoundToInt(v / (float)StepDeg) * StepDeg;
        }

        /// <summary>Degrees added to both chase rigs' rest lens.</summary>
        public static float ExtraDeg => Degrees - DefaultDeg;

        public static string Label => Degrees.ToString();

        public static void ForgetCache() => cached = -1;
    }

    /// <summary>
    /// The three volumes the game's own sound can honestly be split into
    /// (2026-10-04): every sound is the car or the world it touches, and it
    /// falls into two groups (the MUSIC has its own: MusicPrefs) -
    ///   ENGINE  : the engine voices of every car (EngineAudio), with the
    ///             turbo, the blow-off and the blower (TurboAudio), and the
    ///             start-up and shut-down samples;
    ///   EFFECTS : tyres (TireAudio), wind (WindAudio), impacts and scrapes
    ///             (CollisionAudio), bridge joints (BridgeJoints), and the
    ///             doors and nozzle of the forecourt (ForecourtMode).
    /// MASTER rides on AudioListener.volume through <see cref="AudioFader"/>,
    /// the one hand on that global, so a zone-line fade and the player's level
    /// multiply rather than fight. Each is 0..100% in 5% steps, default 100%.
    /// </summary>
    public static class AudioPrefs
    {
        public enum Channel { Master, Engine, Effects }

        static readonly string[] Keys = { "psx.volMaster", "psx.volEngine", "psx.volEffects" };
        static readonly int[] cached = { -1, -1, -1 };
        static readonly float[] gain = { 1f, 1f, 1f };
        public const int StepPercent = 5;

        public static int Percent(Channel c)
        {
            int i = (int)c;
            if (cached[i] < 0)
            {
                cached[i] = Mathf.Clamp(PlayerPrefs.GetInt(Keys[i], 100), 0, 100);
                gain[i] = cached[i] / 100f;
            }
            return cached[i];
        }

        public static void SetPercent(Channel c, int v)
        {
            int i = (int)c;
            v = Mathf.Clamp(Mathf.RoundToInt(v / (float)StepPercent) * StepPercent, 0, 100);
            if (Percent(c) == v) return;
            cached[i] = v;
            gain[i] = v / 100f;
            PlayerPrefs.SetInt(Keys[i], v);
            PlayerPrefs.Save();
            if (c == Channel.Master) AudioFader.ApplyMaster();
        }

        static float Gain(Channel c) { Percent(c); return gain[(int)c]; }

        /// <summary>Read every frame by the sound components; cached.</summary>
        public static float Master => Gain(Channel.Master);
        public static float Engine => Gain(Channel.Engine);
        public static float Effects => Gain(Channel.Effects);

        public static string Label(Channel c) => Percent(c) + "%";

        public static void ForgetCache()
        {
            for (int i = 0; i < cached.Length; i++) cached[i] = -1;
        }
    }

    /// <summary>The pages of the settings menu, in strip order. CONTROLS
    /// (2026-10-26: rumble and the wheel) sits beside GAMEPLAY.</summary>
    public enum SettingsTab { Gameplay, Controls, Visuals, Audio, System }

    /// <summary>
    /// One row of the settings menu. Either a STEP row (<see cref="value"/>
    /// says what it is now, <see cref="apply"/> moves it on - a cycle, a
    /// toggle, or an action that opens a page) or a SLIDER (<see cref="get"/>
    /// and <see cref="set"/> in whole steps from <see cref="min"/> to
    /// <see cref="max"/>, <see cref="show"/> captioning a step).
    /// </summary>
    public sealed class SettingItem
    {
        public string name;
        public string blurb;
        public SettingsTab tab;
        public System.Func<string> value;
        public System.Action apply;
        public int min, max;
        public System.Func<int> get;
        public System.Action<int> set;
        public System.Func<int, string> show;
        /// <summary>Drawn greyed: a row that only reports (the LAB's built-in and locked rows).</summary>
        public bool dim;
        /// <summary>The title of the page this row stands on when its tab needs more than one (SettingsPaging).</summary>
        public string page;
        /// <summary>Off its default: it also stands on the tab's first page, CHANGED.</summary>
        public System.Func<bool> changed;
        /// <summary>A row about the whole tab (RESET ALL): at the end, and on CHANGED.</summary>
        public bool foot;
        public bool IsSlider => get != null;
    }

    /// <summary>
    /// What a drive adds to the menu: the camera, the physics readout and the
    /// debug bench only exist with a car under the player. Null (the front
    /// end's OPTIONS page) leaves those rows out.
    /// </summary>
    public sealed class SettingsHost
    {
        public System.Func<bool> debugInfo;
        public System.Action toggleDebugInfo;
        /// <summary>Null where there is no bench (not a debug career).</summary>
        public System.Action openBench;
    }

    /// <summary>
    /// THE settings, as one list (2026-10-04, the owner: "The game needs a
    /// proper menu with tabs for Gameplay, Visuals, Audio, Settings"). The
    /// pause menu and both front ends' OPTIONS pages open the same
    /// <see cref="SettingsPanel"/> over this list, so a setting is added once
    /// and appears everywhere; every row drives a PlayerPrefs-backed static.
    /// </summary>
    public static class SettingsCatalog
    {
        public static readonly string[] TabNames = { "GAMEPLAY", "CONTROLS", "VISUALS", "AUDIO", "SETTINGS" };

        /// <summary>The sentence the help line shows while a TAB is under the cursor.</summary>
        public static readonly string[] TabBlurbs =
        {
            "The camera, the steering and the instruments.",
            "The buttons, rumble, the mouse, and a steering wheel with pedals and force feedback.",
            "How the picture looks: resolution, textures, sky, lens and grade.",
            "How loud the game is: everything, the engines, and the rest.",
            "The screen, the frame rate, the debug tools and the credits.",
        };

        public static List<SettingItem> Items(SettingsHost host, SettingsTab tab,
                                              System.Action openCredits = null)
        {
            var all = Items(host, openCredits);
            all.RemoveAll(i => i.tab != tab);
            return all;
        }

        /// <summary>How much damage does, as GAMEPLAY has it and the LAB's KEEP OR CUT shows it again: an arcade race's
        /// (ArcadeDamage, a preference) or the career's (VisualOnly, in its save). Null: neither is there.</summary>
        public static SettingItem DamageItem() =>
            ArcadeDamage.On && ArcadeMode.Active
                ? new SettingItem
                {
                    tab = SettingsTab.Gameplay, name = "DAMAGE", value = () => ArcadeDamage.Label,
                    blurb = "FULL: crashes break the car, and a wreck is a DNF. VISUAL ONLY: it looks damaged but drives as before. Next race.",
                    apply = () => ArcadeDamage.Cycle(),
                }
            : VisualOnly.Offered
                ? new SettingItem { tab = SettingsTab.Gameplay, name = "DAMAGE", value = () => VisualOnly.Label, blurb = VisualOnly.Blurb, apply = VisualOnly.Toggle }
                : null;

        public static List<SettingItem> Items(SettingsHost host, System.Action openCredits = null)
        {
            var list = new List<SettingItem>();
            string page = null;   // VISUALS needs two pages: the title the next rows go under
            void Step(SettingsTab t, string name, System.Func<string> value, string blurb, System.Action apply) =>
                list.Add(new SettingItem { tab = t, name = name, value = value, blurb = blurb, apply = apply, page = page });
            void Slide(SettingsTab t, string name, int min, int max, System.Func<int> get,
                       System.Action<int> set, System.Func<int, string> show, string blurb) =>
                list.Add(new SettingItem { tab = t, name = name, min = min, max = max, get = get, set = set,
                                           show = show, blurb = blurb });

            // ---- GAMEPLAY ---------------------------------------------------
            // The camera is a drive's: ChaseCamera reads the saved view on its
            // own Start, and the front end has no camera to show it on.
            if (host != null)
                Step(SettingsTab.Gameplay, "CAMERA",
                     () => ChaseCamera.ViewNames[(int)ChaseCamera.Current],
                     "Which view you drive from. C, Y or Triangle changes it on the road as well.",
                     () => ChaseCamera.CycleView(1));
            // Both chase views; the mounted views and the cockpit keep their own lenses.
            Slide(SettingsTab.Gameplay, "CHASE FOV",
                  ChaseFovPrefs.MinDeg / ChaseFovPrefs.StepDeg, ChaseFovPrefs.MaxDeg / ChaseFovPrefs.StepDeg,
                  () => ChaseFovPrefs.Degrees / ChaseFovPrefs.StepDeg,
                  v => ChaseFovPrefs.Degrees = v * ChaseFovPrefs.StepDeg,
                  v => (v * ChaseFovPrefs.StepDeg).ToString(),
                  "How wide the chase cameras see. Wider feels faster; the car keeps its size. 58 is the standard lens.");
            // In whole steps of 5%, so a pad or the arrow keys walk it a notch
            // at a time and the 100% notch is always on it.
            Slide(SettingsTab.Gameplay, "STEERING",
                  SteerPrefs.MinPercent / SteerPrefs.StepPercent, SteerPrefs.MaxPercent / SteerPrefs.StepPercent,
                  () => SteerPrefs.Percent / SteerPrefs.StepPercent,
                  v => SteerPrefs.Percent = v * SteerPrefs.StepPercent,
                  v => (v * SteerPrefs.StepPercent) + "%",
                  "How much lock a push of the stick, the keys or the touch wheel asks for. 100% is the standard feel.");
            Step(SettingsTab.Gameplay, "SPEED", () => SpeedUnits.Label,
                 "What the speedometer counts in. MPH by default - it is 199X in North Carolina.",
                 () => SpeedUnits.Toggle());
            Step(SettingsTab.Gameplay, "CLUSTER BULB", () => ClusterBulbs.Name,
                 "The color behind the dials after dark.",
                 () => ClusterBulbs.Cycle(1));
            // Crash damage: the arcade's (ArcadeDamage, a preference) and the
            // career's (VisualOnly, in its save).
            var damage = DamageItem();
            if (damage != null) list.Add(damage);
            // On foot only - and the CITY edition has no feet: nobody gets out
            // of a car there, so the row would be a switch for nothing.
            if (Edition.HasCareer)
                Step(SettingsTab.Gameplay, "LOOK Y", () => LookPrefs.Label,
                     "Which way the view pitches, on foot and from the driver's seat. NORMAL unless you fly.",
                     () => LookPrefs.Toggle());

            // ---- CONTROLS ---------------------------------------------------
            // A pad's rumble, and the WHEEL SETUP page (WheelSetupCatalog),
            // which the panel opens over itself.
            Step(SettingsTab.Controls, "RUMBLE", () => RumblePrefs.Label,
                 "The pad shakes with the engine, the curbs, slides, hits and gear changes.",
                 () => RumblePrefs.Toggle());
            Slide(SettingsTab.Controls, "RUMBLE LEVEL", 0, 100 / RumblePrefs.StepPercent,
                  () => RumblePrefs.Level / RumblePrefs.StepPercent,
                  v => RumblePrefs.Level = v * RumblePrefs.StepPercent,
                  v => (v * RumblePrefs.StepPercent) + "%",
                  "How hard the pad shakes. 70% is the standard.");
            Step(SettingsTab.Controls, "WHEEL", WheelSetupCatalog.WheelStateLabel,
                 "Drive with a steering wheel and pedals. Set them up first, in WHEEL SETUP.",
                 WheelSetupCatalog.ToggleWheel);
            Step(SettingsTab.Controls, "WHEEL SETUP", () => "OPEN",
                 "Steering, pedals, buttons and force feedback for a steering wheel.",
                 () => WheelSetupCatalog.OpenFromSettings());
            if (!Application.isMobilePlatform)
                Step(SettingsTab.Controls, "MOUSE LOOK", () => MouseLookPrefs.Label,
                     "Cockpit view. MOVE: the mouse turns your head, the pointer waits for the menus. DRAG: only with the left button held.",
                     () => MouseLookPrefs.Toggle());
            if (Edition.HasCareer)
                Step(SettingsTab.Controls, "HOLD PIZZA", () => PizzaHold.Label,
                     "On a delivery a button keeps your free hand on the boxes: they slide less, but that hand cannot shift or pull the e-brake.",
                     () => PizzaHold.Toggle());
            Step(SettingsTab.Controls, "BUTTONS", () => "SHOW",
                 "What every button does while you drive.",
                 () => ButtonsCatalog.OpenFromSettings());

            // ---- VISUALS ----------------------------------------------------
            page = "DETAIL";
            Step(SettingsTab.Visuals, "PICTURE", () => PSXQuality.Name,
                 "HD: your screen's lines (up to 1440). SHARP: 480. RETRO: a 1999 console.",
                 () => PSXQuality.Cycle(1));
            // The PC tier's picture only (the perf round, 2026-11-16): GRAPHICS sets the rows that trade
            // picture for frame rate together (GraphicsPresetPrefs); RENDER SCALE and AMBIENT SHADE are its
            // two own rows (RenderScalePrefs, AOQualityPrefs).
            if (PlatformProfile.PCPicture)
            {
                Step(SettingsTab.Visuals, "GRAPHICS", () => GraphicsPresetPrefs.Label,
                     "One press sets render scale, shade, forest and mirrors together.",
                     () => GraphicsPresetPrefs.Cycle());
                Step(SettingsTab.Visuals, "RENDER SCALE", () => RenderScalePrefs.Label,
                     "HD drawn at this share of your screen and scaled up. Lower is faster.",
                     () => RenderScalePrefs.Cycle());
                Step(SettingsTab.Visuals, "AMBIENT SHADE", () => AOQualityPrefs.Label,
                     "Soft shade where things meet. HALF is faster, a touch softer.",
                     () => AOQualityPrefs.Cycle());
            }
            Step(SettingsTab.Visuals, "SUN SHADOWS", () => SunShadowPrefs.Label,
                 "Daylight casts shadows; tunnels go dark. Off if the game runs slowly by day.",
                 () => SunShadowPrefs.Toggle());
            Step(SettingsTab.Visuals, "TEXTURES", () => TexturePrefs.Label,
                 "ENHANCED: the remastered surfaces, twice the detail. CLASSIC: the original textures.",
                 () => TexturePrefs.Toggle());
            Step(SettingsTab.Visuals, "REFLECTIONS", () => ReflectionPrefs.Label,
                 "The world in car paint and glass, and in wet roads on PC. OFF saves a little speed.",
                 () => ReflectionPrefs.Toggle());
            // THE WATER (part B, 2026-11-17): HD = the PS3-PS4 water, CLASSIC = as it was. A PC only
            // (WaterPrefs.Offered): a phone's pipeline cannot draw the HD water.
            if (WaterPrefs.Offered)
                Step(SettingsTab.Visuals, "WATER", () => WaterPrefs.Label,
                     "HD: lakes and rivers mirror their banks, run and take the rain. CLASSIC: the water as it was.",
                     () => WaterPrefs.Toggle());
            Step(SettingsTab.Visuals, "FOREST DETAIL", () => ForestDetailPrefs.Label,
                 "How far the mountain forest keeps full detail. LOW for speed, HIGH for less pop-in. Next race.",
                 () => ForestDetailPrefs.Cycle());
            page = "MIRRORS, LOOK";
            Step(SettingsTab.Visuals, "REAR MIRROR", () => ViewRatePrefs.Label(ViewRatePrefs.View.RearMirror),
                 "How often the rear-view mirror redraws. AUTO shares one extra view a frame (fastest).",
                 () => ViewRatePrefs.Cycle(ViewRatePrefs.View.RearMirror));
            Step(SettingsTab.Visuals, "DRIVER MIRROR", () => ViewRatePrefs.Label(ViewRatePrefs.View.DriverMirror),
                 "How often the driver's door mirror redraws. Match the others for steady mirrors.",
                 () => ViewRatePrefs.Cycle(ViewRatePrefs.View.DriverMirror));
            Step(SettingsTab.Visuals, "PASS. MIRROR", () => ViewRatePrefs.Label(ViewRatePrefs.View.PassengerMirror),
                 "How often the passenger door mirror redraws.",
                 () => ViewRatePrefs.Cycle(ViewRatePrefs.View.PassengerMirror));
            Step(SettingsTab.Visuals, "CAR REFLECT", () => ViewRatePrefs.Label(ViewRatePrefs.View.CarReflections),
                 "How often the world in every car's paint updates - yours, rivals and traffic share it.",
                 () => ViewRatePrefs.Cycle(ViewRatePrefs.View.CarReflections));
            Step(SettingsTab.Visuals, "SKY", () => SkyModePrefs.Label,
                 "PHOTO: the photographed skies. DYNAMIC: a computed sky - real sunsets, drifting clouds.",
                 () => SkyModePrefs.Toggle());
            Step(SettingsTab.Visuals, "LENS FX", () => LensFxPrefs.Label,
                 "Rain drops, light bokeh and sun glare on the lens. Off for a clean lens.",
                 () => LensFxPrefs.Toggle());
            Step(SettingsTab.Visuals, "FILM GRADE", () => FilmGradePrefs.Label,
                 "A faded 90s print: soft blacks, cream whites, light that bleeds. Off for the plain picture.",
                 () => FilmGradePrefs.Toggle());
            // OFF / ZOOM / MOTION, one press a step (SpeedBlurPrefs.Cycle).
            Step(SettingsTab.Visuals, "SPEED BLUR", () => SpeedBlurPrefs.Label,
                 "ZOOM: a tunnel that closes with speed. MOTION: the roadside streaks past like film.",
                 () => SpeedBlurPrefs.Cycle(1));
            page = null;

            // ---- AUDIO ------------------------------------------------------
            // Only what the sound really splits into - see AudioPrefs - and
            // the soundtrack (2026-12-22: MusicPlayer). Seven rows: the page
            // holds no more without scrolling.
            int top = 100 / AudioPrefs.StepPercent;
            void Volume(AudioPrefs.Channel c, string name, string blurb) =>
                Slide(SettingsTab.Audio, name, 0, top,
                      () => AudioPrefs.Percent(c) / AudioPrefs.StepPercent,
                      v => AudioPrefs.SetPercent(c, v * AudioPrefs.StepPercent),
                      v => (v * AudioPrefs.StepPercent) + "%", blurb);
            Volume(AudioPrefs.Channel.Master, "MASTER", "Everything the game plays.");
            Volume(AudioPrefs.Channel.Engine, "ENGINE", "Every engine on the road, with its turbo or blower.");
            Volume(AudioPrefs.Channel.Effects, "EFFECTS", "Tires, wind, impacts, bridge joints, doors and the fuel nozzle.");
            if (MusicPlayer.Enabled)
            {
                Slide(SettingsTab.Audio, "MUSIC", 0, 100 / MusicPrefs.StepPercent,
                      () => MusicPrefs.Percent / MusicPrefs.StepPercent,
                      v => MusicPrefs.Percent = v * MusicPrefs.StepPercent,
                      v => (v * MusicPrefs.StepPercent) + "%", "How loud the soundtrack is.");
                Step(SettingsTab.Audio, "SOUNDTRACK", () => MusicPrefs.On ? "ON" : "OFF",
                     "The game's music. OFF: the engine is the music.",
                     () => MusicPrefs.On = !MusicPrefs.On);
                Step(SettingsTab.Audio, "DRUM & BASS", () => MusicPrefs.DnbInRaces ? "IN RACES" : "OFF",
                     MusicPlayer.DrumsHelp(),
                     () => MusicPrefs.DnbInRaces = !MusicPrefs.DnbInRaces);
                Step(SettingsTab.Audio, "TRACK", MusicPlayer.TrackLabel,
                     MusicPlayer.TrackHelp(),
                     MusicPlayer.Skip);
            }

            // ---- SETTINGS ---------------------------------------------------
            // FIRST: the one row the browser can undo behind the player's back
            // (a tab switch, the notification shade, Back, Escape) and may not
            // restore by itself. Left out where the platform cannot do it at
            // all - a row guaranteed to do nothing is worse than no row.
            if (FullscreenPrefs.Supported)
                Step(SettingsTab.System, "FULLSCREEN", () => FullscreenPrefs.Label,
                     "Fills the screen and puts the browser's bars away. Say it again if they come back.",
                     () => FullscreenPrefs.Toggle());
            Step(SettingsTab.System, "FRAME RATE", () => FrameRatePrefs.Label,
                 "MAX runs as fast as the screen refreshes (up to 120). 60 saves battery.",
                 () => FrameRatePrefs.Toggle());
            Step(SettingsTab.System, "SHOW FPS", () => FpsOverlayPrefs.Label,
                 "Frame rate, frame time and the worst frame, up the left edge of the screen.",
                 () => FpsOverlayPrefs.Toggle());
            if (host != null && host.debugInfo != null && host.toggleDebugInfo != null)
            {
                var h = host;
                Step(SettingsTab.System, "DEBUG INFO", () => h.debugInfo() ? "ON" : "OFF",
                     "The live physics readout, top left, while you drive.",
                     () => h.toggleDebugInfo());
            }
            if (host != null && host.openBench != null)
            {
                var open = host.openBench;
                Step(SettingsTab.System, "DEBUG BENCH", () => "OPEN",
                     "Faults, parts, the hour and the weather, and another car - onto this drive.",
                     open);
            }
            // THE LAB (owner, 2026-11-23: the test launchers as toggles in the game): its own page over this one.
            Step(SettingsTab.System, "LAB", LabCatalog.Summary,
                 "New features beside the old ones, switched live: try each, then keep it or not.",
                 LabCatalog.OpenFromSettings);
            if (openCredits != null)
                Step(SettingsTab.System, "CREDITS", () => "OPEN",
                     "The map, terrain and model credits, in full.",
                     openCredits);
            return list;
        }
    }
}
