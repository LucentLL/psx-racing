using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// RAIN 2 (2026-11-16; the owner: "I'd like to see the rain effects be
    /// improved. This means while sitting idle, cruising, and racing. Splashing
    /// on the ground, how it pools on the road. I say this, meanwhile we need
    /// to start focusing HEAVILY on performance.").
    ///
    /// The switches, the quality tier and the two numbers every part reads -
    /// how hard it is raining right now and how much water stands on the road.
    /// The parts:
    /// <list type="bullet">
    /// <item>THE GROUND: pools where a road can hold water and the rings the
    /// rain throws on it, per wet pixel (PSXRain2.cginc, in PSX/Lit's two wet
    /// passes); the crowns and rings of drops landing round the camera, on
    /// ground that was probed (<see cref="Rain2Driver"/>), none under a deck
    /// or a roof.</item>
    /// <item>THE GLASS: wipers on the cockpit's windscreen, the beads building
    /// up again behind each sweep (PSX/CabinGlass, CockpitInterior).</item>
    /// <item>THE CARS: a tyre through a pool throws a sheet and a burst; the
    /// spray grows into a rooster tail at racing speed (TireSpray); each tyre
    /// leaves a damp strip that closes over again (<see cref="WetTrail"/>).</item>
    /// <item>THE SOUND: rain on the road and on the roof, tyre hiss on wet
    /// tarmac, the hit of a puddle (<see cref="Rain2Audio"/>, all made in
    /// code: there is no rain recording in the game).</item>
    /// </list>
    ///
    /// PSX_RAIN2=0 is the rain as it was (every part off; the shaders evaluate
    /// nothing new). Each part has its own switch as well, a public static so
    /// the perf tour's A/B can flip it (ab=Rain2.Rings:0). Everything is
    /// pooled or in a shader: no object per drop, nothing allocated per frame.
    /// </summary>
    public static class Rain2
    {
        public enum Tier { Mobile = 0, Low = 1, High = 2 }

        /// <summary>The whole package. DEFAULT ON on PC (the PC profile) since 2026-11-22: the owner,
        /// after trying it in PC52, asked for it to be merged into the main game like the HD water.
        /// PSX_RAIN2=0: the rain as it was. Phones and WebGL keep the old rain unless PSX_RAIN2=1
        /// (their tiers are unverified). Cost measured 2026-11-17 at 3832 x 2054: about +0.2 to
        /// +0.5 ms for the whole package (noisy: his game ran beside it).</summary>
        public static bool On = Env("PSX_RAIN2", PlatformProfile.PC);
        /// <summary>Standing water by slope + the gutter pans (PSX_RAIN2_POOLS).</summary>
        public static bool Pools = Env("PSX_RAIN2_POOLS", true);
        /// <summary>The drops' rings in the water (PSX_RAIN2_RINGS).</summary>
        public static bool Rings = Env("PSX_RAIN2_RINGS", true);
        /// <summary>The crowns and lit rings of drops landing near the camera (PSX_RAIN2_SPLASH).</summary>
        public static bool Splashes = Env("PSX_RAIN2_SPLASH", true);
        /// <summary>The cockpit's wipers (PSX_RAIN2_WIPERS).</summary>
        public static bool Wipers = Env("PSX_RAIN2_WIPERS", true);
        /// <summary>The glass's heavier beading and its lamps-in-the-drops (PSX_RAIN2_GLASS).</summary>
        public static bool Glass = Env("PSX_RAIN2_GLASS", true);
        /// <summary>A tyre through a pool, and the rooster tail (PSX_RAIN2_SPRAY).</summary>
        public static bool Spray = Env("PSX_RAIN2_SPRAY", true);
        /// <summary>The damp strip a tyre leaves behind it on a wet road (PSX_RAIN2_TRAILS).</summary>
        public static bool Trails = Env("PSX_RAIN2_TRAILS", true);
        /// <summary>The rain's own sound (PSX_RAIN2_AUDIO).</summary>
        public static bool Audio = Env("PSX_RAIN2_AUDIO", true);
        // ---- rainglass (2026-11-22; owner after PC52: "the rain on the car windows could be improved,
        //      as well as the windshield wiper models and animation") ----
        /// <summary>The wipe read from the two phase maps in the windscreen's UV0 (the modeller's v10
        /// maps when the cockpit carries them, else placeholders made from the drawn arcs), the
        /// stroke as one eased value s with a dwell at park, and the bank of water pushed ahead of
        /// the blade (PSX_RAIN2_WIPERMAP). Off: the 11-17 analytic arcs, linear stroke.</summary>
        public static bool WiperMap = Env("PSX_RAIN2_WIPERMAP", true);
        /// <summary>Modelled wipers: the cockpit's Wiper_* nodes as rotating parts driven by s, the
        /// drawn blades off (PSX_RAIN2_WIPERMODEL). Nothing changes while the model has none.</summary>
        public static bool WiperModel = Env("PSX_RAIN2_WIPERMODEL", true);
        /// <summary>The cockpit glass's new beads: cool and clear (the scene's light, not its warm
        /// tint), irregular sagging shapes, a dark lower rim and a bright upper one, smaller on the
        /// side glass (PSX_RAIN2_BEADS2).</summary>
        public static bool Beads2 = Env("PSX_RAIN2_BEADS2", true);
        /// <summary>The car's own glass and paint from outside: beads that read at chase distance,
        /// streaks back along the air with speed, the glass's beads lit by the lamps
        /// (PSX_RAIN2_CARGLASS).</summary>
        public static bool CarGlass = Env("PSX_RAIN2_CARGLASS", true);
        /// <summary>The rain in the AIR and the tyres' droplets as a camera sees them (owner 11-22,
        /// of the chase view: "the water streaks are very large and move in straight lines. Very
        /// unrealistic"): falling streaks a third as long and thinner, every drop its own speed,
        /// size and drift, stirred by turbulence instead of one parallel sheet; tyre droplets a
        /// third the size, slowed by the air so they arc and scatter instead of flying as long
        /// straight bars beside the car (PSX_RAIN2_STREAKS).</summary>
        public static bool Streaks = Env("PSX_RAIN2_STREAKS", true);
        // ---- rainglass2 (2026-11-22, round 2; owner: "I've seen rain water "pool" when moved by
        //      wipers") - each =0 is fe3ce8a6's picture ----
        /// <summary>The wiper's water bank as his clips show it: a thick refracting ridge carried ahead
        /// of the blade, dropped as a heavy lump at the arc's end, then running off (down the screen
        /// parked, back along the air at speed) (PSX_RAIN2_BANK2).</summary>
        public static bool Bank2 = Env("PSX_RAIN2_BANK2", true);
        /// <summary>The parked windscreen covered edge to edge: irregular beads, merged blobs and
        /// smears, rivulets that start, run and stop (PSX_RAIN2_COVER).</summary>
        public static bool Cover = Env("PSX_RAIN2_COVER", true);
        /// <summary>At speed the wiped arcs stay clear: no milky film where the blade has been, only
        /// new beads and a smear that lasts a moment (PSX_RAIN2_CLEAR).</summary>
        public static bool Clear = Env("PSX_RAIN2_CLEAR", true);
        /// <summary>The chase camera's lens drops smaller, flatter and less regular, sliding and
        /// trailing with speed instead of round rimmed bubbles (PSX_RAIN2_LENSDROPS).</summary>
        public static bool LensDrops = Env("PSX_RAIN2_LENSDROPS", true);
        /// <summary>Beads on the car's glass and paint from outside by day: the sky as a soft
        /// highlight over the bead's upper half and a dark lower rim, not white speckle
        /// (PSX_RAIN2_CARBEADS).</summary>
        public static bool CarBeads = Env("PSX_RAIN2_CARBEADS", true);
        /// <summary>(lightlook, 2026-11-23) A lamp seen through the wet windscreen blooms into a soft
        /// star in the water and tightens where the wiper has cleared it (PSXCabinGlass.shader,
        /// _PSXRain2Glass3.y; also off with PSX_LIGHT_LOOK=0) (PSX_RAIN2_LAMPGLOW).</summary>
        public static bool LampGlow = Env("PSX_RAIN2_LAMPGLOW", true);

        static bool Env(string name, bool fallback)
        {
            string v = System.Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrEmpty(v)) return fallback;
            return v != "0";
        }

        static int tierCached = -1;
        /// <summary>PC with REFLECTIONS on is HIGH, a PC without (or a desktop
        /// browser) LOW, a phone MOBILE. PSX_RAIN2_TIER=high|low|mobile forces it.</summary>
        public static Tier CurrentTier
        {
            get
            {
                if (tierCached < 0)
                {
                    string v = System.Environment.GetEnvironmentVariable("PSX_RAIN2_TIER");
                    if (!string.IsNullOrEmpty(v))
                    {
                        v = v.ToLowerInvariant();
                        tierCached = v.StartsWith("h") ? 2 : v.StartsWith("l") ? 1 : v.StartsWith("m") ? 0 : -2;
                    }
                    else tierCached = -2;
                }
                if (tierCached >= 0) return (Tier)tierCached;
                if (Application.isMobilePlatform) return Tier.Mobile;
                return PlatformProfile.PC && ReflectionPrefs.On ? Tier.High : Tier.Low;
            }
        }
        /// <summary>Tools: force a tier (or -1 for the platform's).</summary>
        public static void ForceTier(int tier) { tierCached = tier < 0 ? -2 : Mathf.Clamp(tier, 0, 2); }

        // ---- the play check's meter ---------------------------------------
        /// <summary>The play check turns this on: the three per-frame parts
        /// (the driver, the audio, every car's spray) then add their own time
        /// and managed allocation here. Off (the game): two branches a frame.</summary>
        public static bool Measure;
        public static long DriverTicks, DriverMaxTicks, DriverAlloc, AudioTicks, AudioAlloc, SprayTicks, SprayMaxTicks, SprayAlloc;
        public static int DriverFrames, SprayCalls, DriverOver1ms;
        /// <summary>The managed allocation counter the meter reads: the thread's
        /// own count where the runtime keeps one, else the heap in use (the
        /// editor's Mono keeps none; a collection between two reads then shows
        /// as a drop, which <see cref="AllocSince"/> counts as nothing).</summary>
        public static long AllocNow()
        {
            long a = System.GC.GetAllocatedBytesForCurrentThread();
            return a != 0 ? a : System.GC.GetTotalMemory(false);
        }
        public static long AllocSince(long was) { long d = AllocNow() - was; return d > 0 ? d : 0; }

        public static void MeterReset()
        {
            DriverTicks = DriverMaxTicks = DriverAlloc = AudioTicks = AudioAlloc = SprayTicks = SprayMaxTicks = SprayAlloc = 0;
            DriverFrames = SprayCalls = DriverOver1ms = 0;
        }

        // ---- what the shaders read ----------------------------------------
        static readonly int R2Id = Shader.PropertyToID("_PSXRain2");
        static readonly int CoverId = Shader.PropertyToID("_PSXRain2Cover");
        public static readonly int CoverTexId = Shader.PropertyToID("_PSXRain2CoverTex");
        /// <summary>(rainglass2) x Bank2, y Cover, z Clear, w LensDrops: 1 = on (all 0 without rain 2).</summary>
        static readonly int Glass2Id = Shader.PropertyToID("_PSXRain2Glass2");
        /// <summary>(rainglass2) x CarBeads; (lightlook) y LampGlow.</summary>
        static readonly int Glass3Id = Shader.PropertyToID("_PSXRain2Glass3");

        /// <summary>How hard it is raining on the open road right now, 0..1
        /// (0 when nothing falls), and how much water stands on it, 0..1 - as
        /// last pushed.</summary>
        public static float RainNow { get; private set; }
        /// <summary>The player's car (the chase camera's target) and how long it
        /// has stood still (under 1.5 m/s), counted every frame by Rain2Driver
        /// whatever the view - the wipers park by it.</summary>
        public static CarController StoodCar;
        public static float StoodFor;
        public static float PoolLevel { get; private set; }

        /// <summary>The standing water a road shows for what the weather says
        /// lies on it: filling while it rains (never ahead of the road's own
        /// water), and the last thing to dry afterwards.</summary>
        public static float LevelFor(bool raining, float precipRate, float roadWater)
        {
            roadWater = Mathf.Clamp01(roadWater);
            // (weatherlayers-1223) a DAMP road holds no puddle: its water is in its pores (PSXWet.cginc PSXWetFilm, the same two numbers)
            float film = FilmOf(roadWater);
            if (raining) return film * Mathf.Min(0.6f + 0.4f * Mathf.Clamp01(precipRate), 0.25f + roadWater);
            return film * 0.8f * roadWater;
        }
        public const float FilmFrom = Showers.DampTop, FilmWhole = 0.92f;
        /// <summary>How much of a road with this water has a film standing on it: none of a damp one, all of a wet one.</summary>
        public static float FilmOf(float roadWater) => WeatherLayers.Separate ? RoadSurface.SmoothStep01(FilmFrom, FilmWhole, roadWater) : 1f;

        /// <summary>Set the shaders' rain: <paramref name="rain"/> falling now
        /// 0..1, <paramref name="level"/> standing water 0..1. The game's
        /// driver calls it every frame; a shot tool calls it once.</summary>
        public static void Push(float rain, float level)
        {
            RainNow = On ? Mathf.Clamp01(rain) : 0f;
            PoolLevel = On && Pools ? Mathf.Clamp01(level) : 0f;
            float layers = !On || !Rings ? 0f : CurrentTier == Tier.High ? 2f : CurrentTier == Tier.Low ? 1f : 0f;
            // x is the shaders' one gate: with no pools there is no film/pool
            // split either, and the rings ride the old picture's water
            PushGlass2();
            RainRule.Push(RainNow);   // (rain-1214) the water on glass and cars by how hard it rains
            Shader.SetGlobalVector(R2Id, new Vector4(On && (PoolLevel > 0.001f || (layers > 0f && RainNow > 0.01f) || (Pools && ShowersDriver.Wettest > 0.01f)) ? 1f : 0f,
                                                     RainNow, PoolLevel, layers));
        }

        /// <summary>(rainglass2) The round-2 switches as the shaders read them (every Push; the shot
        /// tools and the perf probe's in-run A/B flip the fields and the next frame shows it).</summary>
        public static void PushGlass2()
        {
            Shader.SetGlobalVector(Glass2Id, On ? new Vector4(Bank2 ? 1f : 0f, Cover ? 1f : 0f, Clear ? 1f : 0f, LensDrops ? 1f : 0f) : Vector4.zero);
            Shader.SetGlobalVector(Glass3Id, On ? new Vector4(CarBeads ? 1f : 0f, LampGlow && LightLook.On ? 1f : 0f, 0f, 0f) : Vector4.zero);
        }

        /// <summary>The cover mask (Rain2Driver): world metres to its uv, or off.</summary>
        public static void PushCover(Texture mask, float metresAcross)
        {
            // (weatherlayers-1223: while showers are about the texture is theirs, with a cover of its own in it)
            if (mask == null || ShowersDriver.Active) { Shader.SetGlobalVector(CoverId, Vector4.zero); return; }
            Shader.SetGlobalTexture(CoverTexId, mask);
            Shader.SetGlobalVector(CoverId, new Vector4(1f / metresAcross, 0f, 1f, 0f));
        }

        // ---- the pool, on the CPU (PSXRain2.cginc's PSXRain2At, part 1) ---
        const float SlopeLo = 0.008f, SlopeHi = 0.070f, Shed = 0.40f, DipA = 0.26f, DipB = 0.61f;
        const float LineDry = 0.86f, LineFull = 0.60f, Edge = 0.035f;

        /// <summary>How much water stands at world point <paramref name="p"/>
        /// of a surface with normal <paramref name="n"/>, 0..1: the tyres'
        /// puddle. The shader's rule, line for line (keep them in step); the
        /// gutter pans are not in it (a tyre is not in the gutter).</summary>
        public static float PoolAt(Vector3 p, Vector3 n)
        {
            float level = On && Pools && ShowersDriver.Wettest > 0f ? Mathf.Max(PoolLevel, ShowersDriver.Standing(p)) : PoolLevel;
            if (level <= 0.001f || n.y * 4f - 2.8f <= 0f) return 0f;
            float slope = Mathf.Sqrt(n.x * n.x + n.z * n.z) / Mathf.Max(n.y, 0.25f);
            float shed = RoadSurface.SmoothStep01(SlopeLo, SlopeHi, slope);
            float nz = RoadSurface.Noise(p.x * DipA + 31.7f, p.z * DipA + 31.7f) * 0.58f
                     + RoadSurface.Noise(p.x * DipB + 7.3f, p.z * DipB + 7.3f) * 0.42f;
            float line = Mathf.Lerp(LineDry, LineFull, level) + shed * Shed;
            return RoadSurface.SmoothStep01(line, line + Edge, nz);
        }

        // ---- the gutter pans ------------------------------------------------
        /// <summary>The city's structure atlas: the band its gutter pans are
        /// drawn from (CityMeshes.Curbs2 UvPanGrey 0.270..0.360; the light pan
        /// of PSX_CITY_PANTONE=0 is 0.900..0.975 and is not pooled).</summary>
        // (srpbatch-1221) the band itself is PSXRain2.cginc's R2_PAN_LO..HI; the renderer only says that it has one, with a
        // bit of its own number (RendererBits) - no property block, which took the city's structure mesh off the SRP batcher.
        // With the batcher off, and on the phone: the block.
        internal static readonly Vector4 PanBand = new Vector4(0.268f, 0.362f, 1f, 0f);
        internal static readonly int PoolBandId = Shader.PropertyToID("_PoolBand");
        static MaterialPropertyBlock panBlock;

        /// <summary>Called by WetReflections.Tag for every wet renderer: the
        /// city's structure mesh (pans, lids, grates) is told which of its
        /// atlas bands is the gutter, so its water stands and runs.</summary>
        public static void TagRenderer(Renderer r, Material[] mats)
        {
            if (!On || !Pools || r == null || mats == null) return;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || !m.name.StartsWith("CityStructure", System.StringComparison.Ordinal)) continue;
                if (RendererBits.Set(r, RendererBits.Pan, RendererBits.Pan)) return;
                if (panBlock == null) panBlock = new MaterialPropertyBlock();
                r.GetPropertyBlock(panBlock);
                panBlock.SetVector(PoolBandId, PanBand);
                RendererBits.SetBlock(r, panBlock);
                return;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            // domain reload off: nothing of the last session's rain survives
            RainNow = 0f; PoolLevel = 0f;
            Shader.SetGlobalVector(R2Id, Vector4.zero);
            Shader.SetGlobalVector(CoverId, Vector4.zero);
            Shader.SetGlobalVector(Glass2Id, Vector4.zero);
            Shader.SetGlobalVector(Glass3Id, Vector4.zero);
        }
    }
}
