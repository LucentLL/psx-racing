using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Drives the global shader uniforms for the PSX/Lit shader:
    /// sun direction/color, ambient, fog range, and the vertex-snap toggle -
    /// and, since the night pass, wetness / night / grade-night / mood, plus
    /// the hook that pushes the street-lamp table per camera.
    /// </summary>
    [ExecuteAlways]
    public class PSXGlobals : MonoBehaviour
    {
        public Light sun;
        public Color ambient = new Color(0.42f, 0.40f, 0.50f);
        public Color fogColor = new Color(0.87f, 0.56f, 0.44f);
        public float fogNear = 60f;
        public float fogFar = 240f;
        /// <summary>
        /// Per-SCENE multiplier on the hour presets' fog band, baked by the
        /// scene builder. The circuits live inside 500 m; a mountain stage is
        /// about the ridge two valleys over, so its scene bakes ~3x that again
        /// and TimeOfDay.Apply multiplies the preset through this. The preset
        /// table itself stays one table — a second table of seven hours per
        /// venue would drift apart the first time one of them was tuned.
        /// </summary>
        public float fogScale = 1f;
        /// <summary>
        /// THE SHAPE OF THE BAND, not its length.
        ///
        /// The fog was a straight ramp from <see cref="fogNear"/> to
        /// <see cref="fogFar"/>, which puts HALF the fog colour over anything
        /// standing in the middle of it — 250 m on a circuit — and the whole of
        /// it over everything past the end. That is the "objects in the
        /// distance are white" picture: a hill at 300 m is not hazy, it is
        /// erased and repainted in sky colour.
        ///
        /// Raising the exponent bends the ramp so the band starts slowly and
        /// only closes near the end: at 2.2, halfway through is 22% fog rather
        /// than 50%, and three quarters of the way is 53% rather than 75%. What
        /// it does NOT change is either end — the fog is still nothing at
        /// fogNear and still total at fogFar, so the far plane stays hidden
        /// behind a full-strength wall and no geometry pops through it. It is
        /// also free: one pow() per vertex, no extra draw distance, which
        /// matters because this game is played on a phone.
        ///
        /// Written every race by TimeOfDay.Apply from the one constant there,
        /// so a scene baked before this existed cannot disagree with a scene
        /// baked after it. An unset shader global reads 0 and the shaders floor
        /// it at 1, which is the old straight ramp.
        /// </summary>
        public float fogCurve = TimeOfDay.FogCurve;
        /// <summary>
        /// THE AMBIENT FROM ABOVE. PSX/Lit used to light every unlit face the
        /// same colour whichever way it pointed, so a roof and a floor sat
        /// under the same grey, and the sky above it, once it became a real
        /// photograph, had a colour the world beneath it never picked up.
        /// Faces that look UP now take this instead of <see cref="ambient"/>,
        /// blended by the normal's upness, so a bonnet under a noon sky is a
        /// touch blue and one under a sunset a touch orange. TimeOfDay writes
        /// it from the hour's own sky stops (see TimeOfDay.SkyAmbientFor); a
        /// scene that never applies an hour keeps it equal to the ambient,
        /// which is exactly the old picture. Left alpha-zero here so Apply
        /// can tell "never set" from "set to black".
        /// </summary>
        public Color skyAmbient = new Color(0f, 0f, 0f, 0f);

        /// <summary>
        /// PS1 vertex jitter: quantise every vertex to the framebuffer grid.
        ///
        /// DEFAULTS TO OFF, on the owner's instruction: "many textures are
        /// interfering when moving. this should never happen in buildings or
        /// when driving." The snap moves a vertex in SCREEN space and leaves
        /// its depth alone, so the depth rasterised across a polygon no longer
        /// describes where that polygon actually is — and two surfaces sitting
        /// on each other (a table top and its trim, a road and its painted
        /// line, a wall and its poster) disagree about which is in front, per
        /// pixel, differently every frame. That is the flicker. The error is
        /// ANGULAR, so it grows with distance without bound, and it is worst on
        /// exactly the surfaces you look at most: floors and roads at a grazing
        /// angle, where half a pixel sideways is a long way forward.
        ///
        /// The same call the affine warping got, for the same reason and from
        /// the same person — see the _Affine note in PSXLit.shader. Both are
        /// only ever right on small triangles, and almost nothing in this game
        /// is made of small triangles.
        ///
        /// Worth writing down: EVERY preview tool in this project
        /// (CityPreview, TownPreview, PizzeriaPreview, TireFxPreview,
        /// HoistPreview) has always set _PSXSnap to 0 before shooting. So every
        /// screenshot this look was signed off from was rendered WITHOUT the
        /// snap, while the game shipped WITH it — the tools and the game were
        /// never showing the same picture. They agree now.
        ///
        /// The flag stays so the jitter can be turned back on deliberately (one
        /// bool and a scene rebuild), but nothing sets it today.
        /// </summary>
        public bool vertexSnap;

        // ------------------------------------------------------------------
        //  THE NIGHT LOOK (2026-09-21, the Need for Speed 2015 pass). Four
        //  more globals, all written by TimeOfDay.Apply from the hour and the
        //  weather, and all ZERO by default (a scene saved before they
        //  existed deserialises them as zero too) - so a scene that never
        //  applies an hour pushes zeros, and every shader that reads them
        //  draws exactly what it drew before they existed. Never Shader.SetGlobal these anywhere else: this
        //  component rewrites every global it owns every frame, so a value
        //  written around it lasts one frame. Set the FIELD.
        // ------------------------------------------------------------------

        /// <summary>
        /// HOW WET THE WORLD IS, 0..1 (_PSXWetness). Written by
        /// TimeOfDay.Apply from TimeOfDay.WetnessFor(hour, weather): rain 1,
        /// fog and snow partway, and clear nights DAMP - the owner's reference
        /// is a city that is always wet after dark. PSX/Lit multiplies it by
        /// each material's own _Wet mask (a road is wet, a wall is not), and
        /// PSX/Halo grows the lamp halos with it (mist).
        /// </summary>
        public float wetness;
        /// <summary>
        /// THE WEATHER LAYERS' ROAD (2026-10-25; PSXWet.cginc): 1 once the
        /// layered weather drives the road, then the open road's water, the
        /// hour's art-licence damp, the snow lying on it and the slush (matte,
        /// never water) - all through the world-fixed patch mask the tyres
        /// read too (RoadSurface). 0 (a scene or tool that never set them)
        /// keeps wetness one uniform film.
        /// </summary>
        public float wetPatchOn, wetWater, wetDamp, roadSnow, roadSlush;
        /// <summary>1 while snow is falling on the road's snow (FRESH: cool
        /// white-grey), 0 once it lies under traffic (PACKED: grey-white,
        /// darker compacted grain). Runtime only - TimeOfDay sets it.</summary>
        [System.NonSerialized] public float roadSnowFresh;

        /// <summary>
        /// THE ROAD COVER'S SHEET (2026-10-26; PSXWet.cginc "THE COVER,
        /// TEXTURED"): Resources/RoadCover.png, the owner's pack snow and slush
        /// (tools/roadcover/make_cover.py), loaded once and bound as a global
        /// with its switch - without it the cover is flat colour, never noise.
        /// </summary>
        static Texture2D roadCover;
        static bool roadCoverTried;

        static void BindRoadCover()
        {
            if (!roadCoverTried)
            {
                roadCoverTried = true;
                roadCover = Resources.Load<Texture2D>("RoadCover");
            }
            if (roadCover != null) Shader.SetGlobalTexture("_PSXRoadCoverTex", roadCover);
            Shader.SetGlobalFloat("_PSXRoadCoverOn", roadCover != null ? 1f : 0f);
        }

        // ==== NIGHT-LOOK PASS 5 (2026-10-28) ====================================
        /// <summary>
        /// THE ROOMS BEHIND THE GLASS (PSX/Lit, PSX_FACADE: "FacRoom"):
        /// Resources/CityRooms.png, the owner's pack interiors as luminance
        /// (tools/night/room_atlas.py: R wallpaper wall, G ceiling tile, B
        /// carpet, A wood floor), bound once as a global with its switch. A
        /// near lit window shows a room in its own yellow; without the sheet
        /// (or PSX_ROOMS=0, the tools' A/B) every lit window is the flat glow.
        /// </summary>
        static Texture2D rooms;
        static bool roomsTried;
        public static bool RoomsOn = System.Environment.GetEnvironmentVariable("PSX_ROOMS") != "0";

        /// <summary>Also called by TextureTier.ApplyAll: ENHANCED binds the
        /// Uptown Tier 2 sheet (512 px) once the bundle is in, and
        /// _PSXRoomTexPx follows the bound sheet's size (FacRoom's mip pick).</summary>
        internal static void BindRooms()
        {
            if (!roomsTried)
            {
                roomsTried = true;
                rooms = Resources.Load<Texture2D>("CityRooms");
            }
            var bound = TextureTier.ForTier(rooms);
            if (bound != null)
            {
                Shader.SetGlobalTexture("_PSXRoomTex", bound);
                Shader.SetGlobalFloat("_PSXRoomTexPx", bound.width);
            }
            Shader.SetGlobalFloat("_PSXRoomsOn", rooms != null && RoomsOn ? 1f : 0f);
            // BUILDING PASS (2026-10-28): punched windows set into the wall by day
            Shader.SetGlobalFloat("_PSXFacInset", FacInsetOn ? 1f : 0f);
        }

        /// <summary>BUILDING PASS: PSX/Lit sets a punched window's glass back
        /// into its wall (FAC_INSET_*); PSX_FAC_INSET=0 is the flat wall (the A/B).</summary>
        public static bool FacInsetOn = System.Environment.GetEnvironmentVariable("PSX_FAC_INSET") != "0";

        /// <summary>THE DISTANT HAZE (LookChoices.DistantHaze, OFF until the
        /// owner's A/B): how much of the sky's horizon colour the farthest city
        /// takes, 0..1 (TimeOfDay.Apply: the lit city at dusk and night only,
        /// never in Fog). It starts past <see cref="DistHazeStartM"/> and
        /// gathers as 1 - exp(-(d - start) / <see cref="DistHazeScaleM"/>).</summary>
        [System.NonSerialized] public float distHaze;
        public const float DistHazeStartM = 1000f, DistHazeScaleM = 3000f;
        // ==== END NIGHT-LOOK PASS 5 =============================================

        /// <summary>THE CLOCK'S WINDOWS (the 1990s city, 2026-10-29): WHICH
        /// windows are lit, by the hour (TimeOfDay.OccupancyFor) - x the mean
        /// share of OFFICE windows lit, y the HOME factor and z the SHOP factor
        /// (x their late-night shares). How brightly a lit window glows stays
        /// on <see cref="night"/>. Runtime only; the default is the late night
        /// (the look before the clock), so a scene TimeOfDay never sets is as
        /// it was. PSX/Lit and PSX/Halo (CityFar's far windows) read
        /// _PSXWinOccupancy.</summary>
        [System.NonSerialized] public Vector4 winOccupancy = new Vector4(WinOccNight, 1f, 1f, 0f);
        /// <summary>The late night's mean office share (NIGHT-LOOK PASS 5's
        /// tower: PSX/Lit WIN_OCC_NIGHT).</summary>
        public const float WinOccNight = 0.12f;

        /// <summary>
        /// HOW NIGHT-TIME IT IS, 0..1 (_PSXNight): night 1, dusk 0.75, dawn
        /// 0.5, sunset 0.3, day 0. Written by TimeOfDay.Apply from
        /// TimeOfDay.NightFor(hour). Lights the city's windows (PSX/Lit) and
        /// dirties the lens (LensFx).
        /// </summary>
        public float night;
        /// <summary>
        /// How far the FILM GRADE takes its night form, 0..1 (_PSXGradeNight):
        /// the matte lift fading out, a heavier vignette, cooler saturation.
        /// Written by TimeOfDay.Apply from TimeOfDay.GradeNightFor(hour);
        /// read by PSX/Blit only. 0 is the daytime grade the owner signed off,
        /// bit for bit.
        /// </summary>
        public float gradeNight;
        /// <summary>
        /// THE HOUR'S MOOD in the shadows (_PSXMood): rgb = the hue the grade
        /// split-tones the darks toward (any luminance - the grade takes the
        /// hue only), a = how much, 0..1. Written by TimeOfDay.Apply from
        /// TimeOfDay.MoodFor(hour, urban): sodium murk in a city at night,
        /// blue on a mountain, violet at dawn. Pushed with SetGlobalVector,
        /// NOT SetGlobalColor: it is a hue to be used as it is, and the sRGB
        /// conversion SetGlobalColor applies would bend it. Alpha zero (the
        /// default) is no split-tone at all.
        /// </summary>
        public Color mood = new Color(0f, 0f, 0f, 0f);

        // ------------------------------------------------------------------
        //  THE DAY LOOK (2026-09-21, the Forza daylight pass). Three more,
        //  under the same rule as the night's four: written by
        //  TimeOfDay.Apply, ZERO by default and in every scene saved before
        //  they existed, and at zero every shader draws what it always drew.
        // ------------------------------------------------------------------

        /// <summary>
        /// 1 once an hour has been applied (_PSXSunModel): PSX/Lit hands the
        /// sun on per pixel, unclamped, and rolls the light off with a
        /// shoulder instead of clipping it at 1. 0 = the old vertex clamp,
        /// which is what every interior keeps.
        /// </summary>
        public float sunModel;
        /// <summary>
        /// HOW HARD THE SUN'S SHADOWS ARE, 0..1 (SunShadows.Strength, and
        /// _PSXShadowParams.x). TimeOfDay.ShadowFor(hour, weather): full by
        /// day, off from dusk, faint under cloud. 0 = no shadow map is drawn
        /// or read at all.
        /// </summary>
        public float sunShadow;
        /// <summary>
        /// HOW MUCH OF ITS AMBIENT A PLACE WITH A ROOF OVER IT LOSES, 0..1
        /// (SunShadows.SkyStrength, _PSXSkyParams.x): the second, top-down map
        /// that makes a tunnel dark and an underpass dim whatever the sun is
        /// doing. TimeOfDay.SkyShadeFor(hour): on by day in any weather, off
        /// from dusk.
        /// </summary>
        public float skyShade;
        /// <summary>
        /// THE SUN IN THE HAZE (_PSXFogSun): rgb = what the fog gains looking
        /// straight at the sun, a = how tight that glow is. Authored sRGB like
        /// every colour here and pushed LINEAR by hand (it is an amount of
        /// light to ADD, and its alpha is an exponent, so neither
        /// SetGlobalColor's treatment of alpha nor a gamma-space add is
        /// right). TimeOfDay.FogSunFor(hour, weather).
        /// </summary>
        public Color fogSun = new Color(0f, 0f, 0f, 0f);

        // ------------------------------------------------------------------
        //  THE COLOUR PASS (2026-09-29; Shaders/PSXTone.cginc). One exposure
        //  and one tone curve for the whole picture, and the halation and
        //  lens dirt keyed on light sources. Written by TimeOfDay.Apply, and
        //  NEVER serialized: a scene saved with a value would freeze it (the
        //  stale-serialized-values trap), and a scene that never applies an
        //  hour - every interior - must push the defaults below, under which
        //  every shader draws exactly what it drew before the pass.
        // ------------------------------------------------------------------

        /// <summary>1 = the one tone curve and the exposure are on
        /// (_PSXToneOn); 0 = the old per-surface roll-offs, bit for bit.
        /// TimeOfDay.Apply: 1 with an hour applied (PSX_TONE=0 in a tool's
        /// environment is the before-picture).</summary>
        [System.NonSerialized] public float tone;
        /// <summary>THE HOUR'S EXPOSURE (_PSXExposure): what every light a
        /// surface receives is multiplied by (TimeOfDay.ExposureFor; 0.55 at a
        /// clear noon, 1 at every hour that never passed the old shoulder).
        /// Read only while <see cref="tone"/> is 1.</summary>
        [System.NonSerialized] public float exposure = 1f;
        /// <summary>THE EYE'S ADAPTATION (_PSXAdapt): multiplies the exposure
        /// and the sky, fog and emitters. Driven in play mode by the roof
        /// probe (<see cref="ExposureAdapt"/>, C10): 1 under an open sky and
        /// at night, up to 2.4 in a tunnel by day. Read only while
        /// <see cref="tone"/> is 1.</summary>
        [System.NonSerialized] public float adapt = 1f;
        /// <summary>1 = PSX/Blit's halation and PSX/Lens's dirt glow by the
        /// framebuffer's emitter mask (_PSXEmitKey); 0 = by brightness, the
        /// old rule. TimeOfDay.Apply: 1 with an hour applied (PSX_EMITKEY=0 in
        /// a tool's environment turns it off).</summary>
        [System.NonSerialized] public float emitKey;
        /// <summary>THE OWNER'S C11 CHOICE, "G1" (_PSXGradeSun, PSX/Blit): how
        /// much of the grade's sun-keyed lift fade to take, 0..1 - 1 at a
        /// clear morning, noon or afternoon WHEN <see cref="LookChoices.SunLift"/>
        /// is on, 0 otherwise. It ships off: 0 is the signed-off grade bit
        /// for bit. TimeOfDay.Apply writes it.</summary>
        [System.NonSerialized] public float gradeSun;
        /// <summary>THE SKYLINE PASS's sky A/B (<see cref="LookChoices.ClearDay"/>,
        /// ships OFF; _PSXGradeClear, PSX/Blit): 1 at a clear morning, noon or
        /// afternoon with the switch on - the grade lets the day's blues keep
        /// their colour. 0 is the signed-off grade bit for bit.</summary>
        [System.NonSerialized] public float gradeClear;
        /// <summary>THE SKYLINE PASS: 1 turns the facades' day light back to
        /// what it was (_PSXFacDayOff, PSX/Lit: no city bounce, the old glass;
        /// PSX_FACDAY=0 in a tool, the before shot). 0 in a build.</summary>
        [System.NonSerialized] public float facDayOff;
        /// <summary>THE HOUR'S SKY FILL (TimeOfDay.DayFillFor, the harsh
        /// sun, review 2026-09-29): the share of its sky light a sunlit hour
        /// keeps - 1 at every hour but a clear or snowy morning, noon or
        /// afternoon. Not a shader global: the eye (<see cref="ExposureAdapt"/>)
        /// opens by its inverse under a roof, so a tunnel is as readable as it
        /// was while the open shade outside got darker. 0 (a scene that never
        /// applied an hour) reads as 1.</summary>
        [System.NonSerialized] public float dayFill = 1f;
        /// <summary>THE WORLD IN THE PAINT (_PSXPaintWorld.x, PSX/CarPaint,
        /// 2026-10-01): 1 at a morning, noon or afternoon - the paint reflects
        /// a dark, lit, exposed road and treeline below the sky instead of the
        /// hour's pale haze colour, and the sky in it takes half the hour's
        /// exposure. 0 is the paint as it was (every other hour, and any
        /// scene that never applied one). TimeOfDay.Apply writes it.</summary>
        [System.NonSerialized] public float paintDay;
        /// <summary>_PSXPaintWorld.y: 1 while it is snowing (the snow dress),
        /// so the ground in the paint is white.</summary>
        [System.NonSerialized] public float paintSnow;

        void OnEnable()
        {
            // The street-lamp table is pushed per camera, from the render
            // pipeline's own callback (StreetLights says why). This is the
            // one component every drivable scene has, and it runs in edit
            // mode too - so the scene view and the tools' render requests get
            // lamps chosen for their own eye with nobody asking.
            StreetLights.EnsureHook();
            // And the sun's shadow map, for the same reason in the same place.
            SunShadows.EnsureHook();
            // And which camera's frame carries the emitter mask (the colour
            // pass): per camera, from the same callback.
            EmitterMask.EnsureHook();
            // A new scene: the eye starts adapted to the open sky (C10).
            if (Application.isPlaying) ExposureAdapt.Reset();
            // And the dark-night measure snaps to this scene's first eye.
            NightDark.Reset();
            Apply();
        }

        /// <summary>The scene is going: no stale dark night on whatever draws
        /// next (a menu's grade reads _PSXNightDark).</summary>
        void OnDisable()
        {
            NightDark.Clear();
        }

        void Update()
        {
            // THE EYE (the colour pass, C10): stepped here, in play mode,
            // from the roof probe (ExposureAdapt). The tools set the field
            // themselves (a settled value for the frame's pose).
            if (Application.isPlaying) adapt = ExposureAdapt.Tick(this, Time.deltaTime);
            Apply();
            // (pack parity 12-03) THE LAB ROW "snowhaze", a trial (default OFF: the owner's rule is fog only in Fog weather):
            // in the snow dress the stage fog comes in to a snowfall's visibility, in the stage fog's own (sky) colour
            if (SnowHazeLive && SeasonDress.AppliedDress == Seasons.DressSnow)
            {
                Shader.SetGlobalFloat("_PSXFogNear", Mathf.Min(fogNear, SnowHazeM * 0.08f));
                Shader.SetGlobalFloat("_PSXFogFar", Mathf.Min(fogFar, SnowHazeM));
                if (SnowHazeColor.a > 0f) Shader.SetGlobalColor("_PSXFogColor", SnowHazeColor);
            }
        }

        /// <summary>(pack parity 12-03) LAB "snowhaze": OFF by default; PSX_SNOW_HAZE = the visibility in metres (on).</summary>
        public static bool SnowHazeLive = System.Environment.GetEnvironmentVariable("PSX_SNOW_HAZE") is string shE && shE.Length > 0 && shE != "0";
        public static readonly bool SnowHazeDefault = false;
        /// <summary>(pack parity 12-03) a = 0: the stage fog's own colour. The tools put the pack winter demo's fog colour
        /// (0.663, 0.729, 0.820; linear to 5,000 m) here for the third trial frame.</summary>
        public static Color SnowHazeColor = new Color(0f, 0f, 0f, 0f);
        public static float SnowHazeM = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_SNOW_HAZE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float shm) && shm > 10f ? shm : 1500f;

        public void Apply()
        {
            Vector3 dir = sun != null ? -sun.transform.forward : new Vector3(0.3f, 0.8f, 0.2f).normalized;
            Color lightCol = sun != null ? sun.color * sun.intensity : Color.white;
            Shader.SetGlobalVector("_PSXLightDir", dir);
            Shader.SetGlobalColor("_PSXLightColor", lightCol);
            Shader.SetGlobalColor("_PSXAmbient", ambient);
            Shader.SetGlobalColor("_PSXSkyAmbient", skyAmbient.a > 0f ? skyAmbient : ambient);
            Shader.SetGlobalColor("_PSXFogColor", fogColor);
            Shader.SetGlobalFloat("_PSXFogNear", fogNear);
            Shader.SetGlobalFloat("_PSXFogFar", fogFar);
            Shader.SetGlobalFloat("_PSXFogCurve", fogCurve);
            Shader.SetGlobalFloat("_PSXSnap", vertexSnap ? 1f : 0f);
            Shader.SetGlobalFloat("_PSXWetness", Mathf.Clamp01(wetness));
            Shader.SetGlobalFloat("_PSXWetPatchOn", wetPatchOn > 0.5f ? 1f : 0f);
            Shader.SetGlobalFloat("_PSXWetWater", Mathf.Clamp01(wetWater));
            Shader.SetGlobalFloat("_PSXWetDamp", Mathf.Clamp01(wetDamp));
            Shader.SetGlobalFloat("_PSXRoadSnow", Mathf.Clamp01(roadSnow));
            Shader.SetGlobalFloat("_PSXRoadSlush", Mathf.Clamp01(roadSlush));
            Shader.SetGlobalFloat("_PSXRoadSnowFresh", Mathf.Clamp01(roadSnowFresh));
            BindRoadCover();
            // NIGHT-LOOK PASS 5: the rooms, the distant haze
            BindRooms();
            Shader.SetGlobalVector("_PSXDistHaze", new Vector4(Mathf.Clamp01(distHaze), DistHazeStartM, 1f / DistHazeScaleM, 0f));
            Shader.SetGlobalVector("_PSXWinOccupancy", winOccupancy);
            Shader.SetGlobalFloat("_PSXNight", Mathf.Clamp01(night));
            Shader.SetGlobalFloat("_PSXGradeNight", Mathf.Clamp01(gradeNight));
            Shader.SetGlobalVector("_PSXMood", new Vector4(mood.r, mood.g, mood.b, Mathf.Clamp01(mood.a)));
            Shader.SetGlobalFloat("_PSXSunModel", sunModel > 0.5f ? 1f : 0f);
            Color fs = fogSun.linear;
            Shader.SetGlobalVector("_PSXFogSun", new Vector4(fs.r, fs.g, fs.b, fogSun.a));
            // The colour pass. Floats pushed as they are: an exposure is a
            // multiplier on linear light, not a colour to convert.
            Shader.SetGlobalFloat("_PSXToneOn", tone > 0.5f ? 1f : 0f);
            Shader.SetGlobalFloat("_PSXExposure", Mathf.Max(0.01f, exposure));
            Shader.SetGlobalFloat("_PSXAdapt", Mathf.Max(0.01f, adapt));
            Shader.SetGlobalFloat("_PSXGradeSun", Mathf.Clamp01(gradeSun));
            Shader.SetGlobalFloat("_PSXGradeClear", Mathf.Clamp01(gradeClear));
            Shader.SetGlobalFloat("_PSXFacDayOff", facDayOff > 0.5f ? 1f : 0f);
            Shader.SetGlobalFloat("_PSXEmitKey", emitKey > 0.5f ? 1f : 0f);
            Shader.SetGlobalVector("_PSXPaintWorld", new Vector4(Mathf.Clamp01(paintDay), Mathf.Clamp01(paintSnow), 0f, 0f));
            // THE DARK WHERE NOTHING IS LIT (NightDark): the light just pushed is
            // the base it scales; it re-pushes the ambient, the sky ambient, the
            // moon and the fog colour scaled by how unlit the eye's surroundings
            // are, and _PSXNightDark. 0 at every hour but NIGHT: unchanged.
            NightDark.FromGlobals(ambient, skyAmbient.a > 0f ? skyAmbient : ambient, lightCol, fogColor, night);
            // The map itself is drawn per camera at render time (the hook in
            // OnEnable); this only says how strong and from where.
            // Times the player's own switch (OPTIONS, SUN SHADOWS): the hour
            // says how strong, the player says whether at all.
            float maps = sun != null ? SunShadowPrefs.Amount : 0f;
            SunShadows.Configure(sunShadow * maps, skyShade * maps, dir);
            // NOT StreetLights.Push() here: this runs in Update, before the
            // cars and the chase camera move in LateUpdate, and a table chosen
            // here would light the road for where the camera was last frame.
            // The push is per camera, at render time (see OnEnable).
        }
    }
}
