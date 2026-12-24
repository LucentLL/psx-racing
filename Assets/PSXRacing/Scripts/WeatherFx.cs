using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Rain and snow: a particle slab that rides above whichever camera is
    /// live, emitting straight down through the frame.
    ///
    /// Built at runtime rather than baked, because the weather is a property
    /// of the DAY and the scene does not know what day it is until it loads.
    /// One instance per scene, made by <see cref="SeasonDress"/> when the
    /// roll says so, destroyed with the scene like everything else.
    ///
    /// Snow goes through PSX/Decal — the skid-mark shader — so the flakes
    /// take the scene's own fog and quantise to the same grid as everything
    /// else; a snowfall that does not fade into the fog wall floats in front
    /// of it. The textures are drawn here, in code, at four by sixteen and
    /// eight by eight: a streak and a dot are not worth a file.
    ///
    /// RAIN IS LIT (2026-09-21, the NFS 2015 night pass). Rain used to go
    /// through PSX/Decal too, which made every streak the same pale blue at
    /// noon and at midnight: a grey screen door over a black night city,
    /// untouched by the lamps and beams it fell through. It now goes through
    /// PSX/Rain, additive and vertex-lit from the street-lamp table, the
    /// headlight table and the scene's ambient — invisible against the dark,
    /// an orange column under every sodium head, a white cone of streaks in
    /// every car's beams, still plainly there on a rainy noon. It is also
    /// THINNER and DENSER than before (the NFS frames are a fine fast
    /// hatching, not a sparse drizzle of fat dashes), and its streaks lean
    /// into the camera's motion at speed. See Build for the numbers.
    ///
    /// On a rain day this also hands every car a <see cref="TireSpray"/>, and
    /// publishes <see cref="LensRain"/> for the lens-drop pass (SpeedBlur's
    /// LensFx) — the water on the camera belongs to the same weather as the
    /// water in the air, so it starts and stops with this instance.
    ///
    /// Sound is deliberately absent. There is no rain loop in the pack yet,
    /// and a silent rain beats a wrong one.
    /// </summary>
    public class WeatherFx : MonoBehaviour
    {
        public Weather weather = Weather.Clear;

        static WeatherFx instance;

        /// <summary>Seconds <see cref="LensRain"/> takes to reach 1 after the
        /// rain starts. Drops GATHER on a lens; a camera that is fully beaded
        /// on the first frame of a race reads as a filter, not as weather.</summary>
        public const float LensRainEase = 3f;

        /// <summary>How wet the camera's lens should be, 0..1: 0 when this
        /// scene has no RAIN instance (snow is not rain — a flake on a lens
        /// is a white speck, not a refracting bead), easing up to 1 over
        /// <see cref="LensRainEase"/> seconds from the moment the rain
        /// started falling. Read every frame by SpeedBlur's LensFx, which owns
        /// every other gate (the LENS FX pref, on foot, top-down view).
        /// Stateless: computed from the start time on each read, so any
        /// number of readers agree and none of them can advance it.</summary>
        public static float LensRain
        {
            get
            {
                if (instance == null || instance.rainSince < 0f || instance.covered) return 0f;
                float x = ShowersDriver.Active ? instance.lensWet : Mathf.Clamp01((Time.time - instance.rainSince) / LensRainEase);
                return x * x * (3f - 2f * x);
            }
        }

        // ---- a shower comes and goes (weatherlayers-1223, ShowersDriver) ---------------------------------------------------
        /// <summary>What falls round the camera, eased; the drops on the glass (they gather over 3 s and run and dry off over
        /// 8) and on the paint (a car stays wet for a minute and a half), 0..1.</summary>
        float fallNow, lensWet, carWet;
        const float LensDryS = 8f, CarDryS = 90f;

        void StepShower(float dt)
        {
            float here = ShowersDriver.RainHere;
            fallNow = Mathf.MoveTowards(fallNow, here, dt * 0.8f);
            lensWet = Mathf.MoveTowards(lensWet, here > 0.03f ? 1f : 0f, dt / (here > 0.03f ? LensRainEase : LensDryS));
            carWet = Mathf.MoveTowards(carWet, here > 0.03f ? 1f : 0f, dt / (here > 0.03f ? LensRainEase : CarDryS));
        }

        /// <summary>(weatherlayers-1223) Is there water on the road for a tyre to throw: the ROAD layer's own, or a shower's?</summary>
        public static bool WetRoadNow
        {
            get
            {
                if (ShowersDriver.Wettest > 0.1f) return true;
                var d = Seasons.Now.road;
                return d.water > 0.25f && !d.ice && d.snow < 0.3f && d.slush < 0.3f;
            }
        }

        /// <summary>The rain's drops on the cars' paint (PSXCarDrops): <see
        /// cref="LensRain"/>, except that a tunnel bore keeps them - a car is
        /// as wet coming out of a tunnel as it went in - and only a building's
        /// roof takes them off.</summary>
        public static float CarRain
        {
            get
            {
                if (instance == null || instance.rainSince < 0f || instance.inRoom) return 0f;
                float x = ShowersDriver.Active ? instance.carWet : Mathf.Clamp01((Time.time - instance.rainSince) / LensRainEase);
                return x * x * (3f - 2f * x);
            }
        }

        /// <summary>True while this scene's rain is falling (built as rain,
        /// not snow, and not yet destroyed). TireSpray gates on it, so a car
        /// that outlives the weather stops throwing water.</summary>
        public static bool Raining => instance != null && instance.rainSince >= 0f && (!ShowersDriver.Active || instance.fallNow > 0.02f);

        /// <summary>(snowcar-1222) True while this scene's snow is falling, wherever the camera stands.</summary>
        public static bool Snowing => instance != null && instance.snowSince >= 0f;
        /// <summary>(snowcar-1222) True while the camera is in a building's room.</summary>
        public static bool InRoom => instance != null && instance.inRoom;

        /// <summary>Seconds settled snow takes to build up on a car's body
        /// (<see cref="CarSnow"/>): it gathers, it does not arrive.</summary>
        public const float CarSnowEase = 40f;

        /// <summary>How much snow has settled on the cars, 0..1 (PSX/CarPaint's
        /// flakes, PSXCarDrops): 0 with no SNOW instance or under cover,
        /// easing to 1 over <see cref="CarSnowEase"/> from the snow's start.
        /// Stateless like <see cref="LensRain"/>.</summary>
        public static float CarSnow
        {
            get
            {
                // under a building's roof only: a car through a tunnel keeps its snow
                if (instance == null || instance.snowSince < 0f || instance.inRoom) return 0f;
                float x = Mathf.Clamp01((Time.time - instance.snowSince) / CarSnowEase);
                return x * x * (3f - 2f * x);
            }
        }

        /// <summary>Make sure the scene has the effect for <paramref name="w"/>,
        /// and nothing for clear or fog (fog is the fog band, not particles).</summary>
        public static void Ensure(Weather w)
        {
            if (w != Weather.Rain && w != Weather.Snow) return;
            if (instance != null) { instance.weather = w; return; }
            var go = new GameObject("WeatherFx");
            instance = go.AddComponent<WeatherFx>();
            instance.weather = w;
        }

        /// <summary>
        /// CHANGE THE WEATHER MID-SCENE — the debug bench's switch.
        ///
        /// <see cref="Ensure"/> is the scene-load entry and only ever ADDS: it
        /// returns on clear and fog, and handed a second kind it renames the
        /// instance without rebuilding it, so rain "switched" to snow kept
        /// falling as rain. Here a change of kind tears the old slab down
        /// (its material and texture with it) and lets Ensure build the new
        /// one, and clear or fog leaves nothing falling. The lens beads and the
        /// tyre spray follow on their own: both read <see cref="Raining"/>.
        /// </summary>
        public static void Set(Weather w)
        {
            if (instance != null && instance.weather != w) PreviewClear();
            Ensure(w);
        }

        ParticleSystem ps;
        Material mat;
        Texture2D tex;
        /// <summary>(snowcar2-1222) the flakes at their real size (LAB "flakes"); null = rain, or a build without them.</summary>
        SnowFall flakes;

        /// <summary>Rain's slab height above the lens (m) and the drops' fall
        /// speed (m/s). Named because the speed lead in LateUpdate is derived
        /// from them: a drop takes RainHeight / RainSpeed seconds to fall to
        /// eye level.</summary>
        const float RainHeight = 13f, RainSpeed = 15f;
        /// <summary>The rain's drops a second in a downpour (Build), and what the emitter is set to now.</summary>
        const float RainRate = 2400f;
        float rainRateNow = RainRate;
        /// <summary>(weatherlayers-1223) The LIGHTEST rain's share of those drops: PC138's half, and the picture tool's to change
        /// for a comparison. Under the old weather (LAB row SEPARATE LAYERS off) it stays the half.</summary>
        public const float LightShareDefault = 0.5f;
        public static float LightShare = LightShareDefault;
        static float RateOf(float rain, float lightest) => RainRate * Mathf.Lerp(WeatherLayers.Separate ? LightShare : 0.5f, 1f, Mathf.InverseLerp(lightest, 1f, rain));
        /// <summary>Cap on the rain slab's speed lead (m), and the one-frame
        /// camera speed (m/s) above which a move is a CUT (respawn, replay
        /// camera switch, scene teleport) rather than motion.</summary>
        const float MaxLead = 50f, CutSpeed = 120f;
        /// <summary>Seconds between scans for cars that need a TireSpray.
        /// Twice a second: a car that spawns mid-scene (a respawn, a meet
        /// arrival) is spraying within half a second, and the scan is one
        /// FindObjectsByType, not a per-frame cost.</summary>
        const float SprayPollSeconds = 0.5f;

        /// <summary>Time.time when the RAIN started (Build), or -1 when this
        /// instance is snow or has not built yet. Drives LensRain and Raining.</summary>
        float rainSince = -1f;
        /// <summary>Time.time when the SNOW started (Build), or -1: drives CarSnow.</summary>
        float snowSince = -1f;
        float sprayPoll;
        /// <summary>Smoothed horizontal camera velocity for the rain lead.</summary>
        Vector3 camVel, lastCamPos;
        bool haveLastCam;

        void Start() => Build();

        void OnDestroy()
        {
            if (instance == this) instance = null;
            if (mat != null) Destroy(mat);
            if (tex != null) Destroy(tex);
            if (flakes != null) Destroy(flakes.gameObject);
        }

        /// <summary>(snowcar2-1222, LAB "flakes") which snow falls: the new flakes or the old discs, whichever the row says; a
        /// flip shows a sky already full of them, so the two can be compared at one moment.</summary>
        void PickFlakes()
        {
            if (flakes == null) return;
            bool want = SnowFall.On;
            if (flakes.Shown == want) return;
            flakes.Shown = want;
            GetComponent<ParticleSystemRenderer>().enabled = !want;
            if (want) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            else { ps.Simulate(7f, true, true); ps.Play(); }
        }

        void LateUpdate()
        {
            // Every car on a rain day throws spray; cars that appear later
            // (respawns, meet arrivals) are found by the poll. Ahead of the
            // camera check: the spray does not need a main camera.
            if (rainSince >= 0f && ShowersDriver.Active) StepShower(Time.deltaTime);
            if (rainSince >= 0f)
            {
                sprayPoll -= Time.unscaledDeltaTime;
                if (sprayPoll <= 0f)
                {
                    sprayPoll = SprayPollSeconds;
                    AttachSpray();
                }
                // RAIN 2: the shower follows the rain's own intensity - a
                // downpour is the density it always was, light rain about half
                // of it (and half its particles). PSX_RAIN2=0: always the full rate.
                if (ps != null)
                {
                    float want = ShowersDriver.Active ? ShowerRate() : Rain2.On ? RateOf(Rain2.RainNow, 0.55f) : RainRate;
                    if (Mathf.Abs(want - rainRateNow) > 20f || want == 0f && rainRateNow != 0f)
                    {
                        var em = ps.emission;
                        em.rateOverTime = want;
                        rainRateNow = want;
                    }
                }
            }

            if (ps != null && weather != Weather.Snow) ApplyRainLook();
            PickFlakes();
            var cam = Camera.main;
            if (flakes != null && flakes.Shown) flakes.Step(Time.deltaTime, cam != null ? cam.transform : null);
            if (cam == null) return;
            var t = cam.transform;
            transform.position = SlabOver(t) + RainLead(t.position);
            CullSheltered(t.position);
        }

        // ------------------------------------------------------------------
        //  under a roof
        // ------------------------------------------------------------------
        /// <summary>
        /// NOTHING FALLS INDOORS. Owner, 2026-09-26, standing in their own
        /// bedroom in the snow: "Buildings should not let weather through the
        /// roof." The slab rides over the CAMERA and knows nothing of what is
        /// between it and the sky, so walking into the house carried the
        /// weather in with you.
        ///
        /// Every drop or flake that falls INTO a building's shelter
        /// (<see cref="WeatherShelter"/>, the rooms' own volume up to the roof
        /// ridge) is ended where it enters - so the weather goes on falling
        /// past the open garage door and the windows, and not on the bed. Only
        /// while a shelter is near the camera: the list is empty on every
        /// circuit but its pump canopies, and a street of scenery with nobody
        /// near a door costs nothing. The lens stays dry while the eye itself
        /// is under one.
        /// </summary>
        void CullSheltered(Vector3 eye)
        {
            WeatherShelter.EnsureVenueBores();
            covered = WeatherShelter.Contains(eye);
            inRoom = covered && WeatherShelter.ContainsRoom(eye);
            if (ps == null || flakes != null && flakes.Shown || !WeatherShelter.AnyNear(eye, ShelterReach)) return;   // (the new flakes read the shelters themselves)
            int max = ps.main.maxParticles;
            if (buf == null || buf.Length < max) buf = new ParticleSystem.Particle[max];
            int n = ps.GetParticles(buf);
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                if (buf[i].remainingLifetime <= 0f || !WeatherShelter.Contains(buf[i].position)) continue;
                buf[i].remainingLifetime = 0f;
                changed = true;
            }
            if (changed) ps.SetParticles(buf, n);
        }

        /// <summary>How close a shelter has to be to the camera for its drops
        /// to be worth checking: the slab is 48 m across at most.</summary>
        const float ShelterReach = 60f;
        ParticleSystem.Particle[] buf;
        bool covered, inRoom;

        /// <summary>True while the camera is under a roof, a building's or a
        /// tunnel bore's: no drops on the lens, and none falling round it. For
        /// the checks.</summary>
        public static bool Covered => instance != null && instance.covered;

        /// <summary>
        /// Where the slab sits for a still camera. Above and a little ahead of
        /// the lens: the slab is wide enough that the camera's own yaw never
        /// finds its edge, and the lead keeps the frame full at speed instead
        /// of the drops falling behind the car. (The fixed six metres only
        /// does that standing still; RainLead adds the part that scales with
        /// speed.)
        /// </summary>
        Vector3 SlabOver(Transform t)
        {
            return t.position + Vector3.up * (weather == Weather.Snow ? 10f : RainHeight)
                   + Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized * 6f;
        }

        /// <summary>
        /// EDIT-MODE entry for screenshot tools: put a settled rain (or snow)
        /// over <paramref name="cam"/> for a render request.
        ///
        /// Edit mode never calls Start on a plain MonoBehaviour, so without this
        /// the lit rain could only ever be seen in play mode and the night-look
        /// shots would photograph a wet road with nothing falling on it. This
        /// builds the same particle system play mode builds, parks the slab
        /// over the shot camera and SIMULATES <paramref name="seconds"/> of
        /// fall (more than the 1.3 s drop life gives the steady state), so the
        /// frame holds exactly the density a player would see. HideFlags
        /// DontSave, so a tool that saves the scene never bakes weather into
        /// it. Publishes NO lens rain (a lens shot sets LensFx.PreviewSet
        /// itself) and attaches no spray. Call <see cref="PreviewClear"/>
        /// afterwards; a call for a different kind rebuilds.
        /// </summary>
        public static void Preview(Weather w, Camera cam, float seconds = 2.5f)
        {
            if (w != Weather.Rain && w != Weather.Snow) { PreviewClear(); return; }
            if (instance != null && instance.ps != null && instance.weather != w) PreviewClear();
            Ensure(w);
            if (instance == null) return;
            instance.gameObject.hideFlags = HideFlags.DontSave;
            if (instance.ps == null) instance.Build();
            // A picture, not weather: nothing downstream reads a preview as rain.
            instance.rainSince = -1f;
            instance.snowSince = -1f;
            if (cam != null) instance.transform.position = instance.SlabOver(cam.transform);
            // The SAME drops and flakes every picture (the colour pass's A/B
            // pairs compare one run's particles with another's, pixel for
            // pixel): a fixed seed, which a stopped system takes.
            instance.PickFlakes();
            if (instance.flakes != null && instance.flakes.Shown) { instance.flakes.Still(cam != null ? cam.transform : null, Mathf.Max(0.1f, seconds), Vector3.zero); return; }
            instance.ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            instance.ps.useAutoRandomSeed = false;
            instance.ps.randomSeed = 20260929u;
            instance.ps.Simulate(Mathf.Max(0.1f, seconds), true, true);
        }

        /// <summary>Remove a <see cref="Preview"/> instance (edit mode or play
        /// mode). The material and texture are freed HERE: OnDestroy is not
        /// called in edit mode on a component that never woke.</summary>
        public static void PreviewClear()
        {
            if (instance == null) return;
            var fx = instance;
            instance = null;
            bool playing = Application.isPlaying;
            if (fx.mat != null) { if (playing) Destroy(fx.mat); else DestroyImmediate(fx.mat); }
            if (fx.tex != null) { if (playing) Destroy(fx.tex); else DestroyImmediate(fx.tex); }
            if (fx.flakes != null) { var fl = fx.flakes; fx.flakes = null; if (playing) Destroy(fl.gameObject); else { fl.Free(); DestroyImmediate(fl.gameObject); } }
            if (playing) Destroy(fx.gameObject); else DestroyImmediate(fx.gameObject);
        }

        /// <summary>
        /// Extra lead for the RAIN slab along the camera's own motion, so the
        /// drops still reach eye level IN FRONT of a moving camera.
        ///
        /// The six-metre lead above is only right standing still. A drop takes
        /// RainHeight / RainSpeed = 0.87 s to fall to the lens's height, and at
        /// 100 km/h the camera covers 24 m in that time — past the far edge of
        /// the slab — so every drop born over the road ahead had been driven
        /// under before it came down, and the frame emptied of rain exactly
        /// when the car was going fastest. Leading by (camera velocity x fall
        /// time) puts the drops where the camera WILL be when they arrive, so
        /// at eye level a moving frame is as full as a still one. Zero for a still
        /// camera (the picture there is unchanged) and for snow (a flake takes
        /// six seconds to fall; no lead can chase that, and snow is not part
        /// of this pass).
        ///
        /// The velocity is measured from the camera's own position, smoothed,
        /// and a one-frame jump faster than CutSpeed is treated as a cut and
        /// resets it: a respawn or a replay camera switch must not fling the
        /// slab fifty metres down the road for the next second.
        /// </summary>
        Vector3 RainLead(Vector3 camPos)
        {
            if (weather == Weather.Snow) { haveLastCam = false; return Vector3.zero; }
            float dt = Time.deltaTime;
            if (haveLastCam && dt > 1e-4f)
            {
                Vector3 v = (camPos - lastCamPos) / dt;
                v.y = 0f;
                if (v.sqrMagnitude > CutSpeed * CutSpeed) camVel = Vector3.zero;
                else camVel = Vector3.Lerp(camVel, v, 1f - Mathf.Exp(-6f * dt));
            }
            lastCamPos = camPos;
            haveLastCam = true;
            return Vector3.ClampMagnitude(camVel * (RainHeight / RainSpeed), MaxLead);
        }

        /// <summary>The drops a second for the rain where the slab stands: over the road a car at speed is about to reach, and
        /// none where that lies under a deck.</summary>
        float ShowerRate()
        {
            Vector3 p = transform.position - Vector3.up * RainHeight;
            float r = ShowersDriver.CoveredAt(p) ? 0f : ShowersDriver.RainAt(p);
            return r <= 0.01f ? 0f : RateOf(r, 0.45f) * RoadSurface.SmoothStep01(0f, 0.25f, r);
        }

        /// <summary>Give every live car without one a <see cref="TireSpray"/>.
        /// Idle sprays cost a component and nothing else (the particle system
        /// is built on the first frame a car actually sprays).</summary>
        internal static void AttachSpray()
        {
            bool trails = Rain2.On && Rain2.Trails;
            foreach (var car in FindObjectsByType<CarController>(FindObjectsInactive.Exclude))
            {
                if (!car.TryGetComponent<TireSpray>(out _)) car.gameObject.AddComponent<TireSpray>();
                // RAIN 2: and the damp strip behind each tyre
                if (trails && !car.TryGetComponent<WetTrail>(out _)) car.gameObject.AddComponent<WetTrail>();
            }
        }

        void Build()
        {
            // Once per instance: a Preview in play mode has already built by
            // the time Start arrives, and a second ParticleSystem cannot be
            // added to the same GameObject.
            if (ps != null) return;
            bool snow = weather == Weather.Snow;
            // Emit straight DOWN: a box shape emits along its own forward.
            transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            // drawn by every world camera, never into a car's reflection
            gameObject.layer = CarReflections.NoReflectLayer;

            ps = gameObject.AddComponent<ParticleSystem>();
            ps.Stop();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = true;
            main.playOnAwake = false;
            // RAIN, retuned for the NFS pass (2026-09-21): thinner (2.8 cm
            // streaks, down from 4.5) and denser (1100 a second over a 40 m
            // slab, 2.3x the old drops per square metre), so it reads as a
            // fine fast hatching rather than a drizzle of fat dashes. About
            // 1430 alive at once (rate x life); the 2200 cap is headroom, not
            // a throttle. Paler colour because the shader now LIGHTS it: the
            // rgb is only the water's faint blue, the brightness comes from
            // the lamps, the beams and the sky.
            // FINER AND FAINTER (owner, 2026-10-19: "It looks amazing on the
            // windshield, but the raindrops that fall are too big and white.
            // They should look more like the rain on the glass"; his NFS 2015
            // wet frames). A 2.8 cm streak a couple of metres from the lens
            // was a dozen pixels wide at 1080 lines and white by day. Now
            // 1.8 cm with a soft core (Streak), at 85% of the light (_Tint),
            // faded out nearer than 2..6 m (_NearM), and denser so the rain
            // still reads as a fine hatching: about 3100 alive. (A first cut
            // at 1.1 cm / 60% was all but invisible: sub-pixel and faint.)
            main.maxParticles = snow ? 900 : 4200;
            main.startLifetime = snow ? 7f : 1.3f;
            main.startSpeed = snow ? 1.6f : RainSpeed;
            main.startSize = snow ? 0.10f : 0.018f;
            main.startColor = snow ? new Color(1f, 1f, 1f, 0.95f) : new Color(0.80f, 0.86f, 0.95f, 0.50f);
            main.gravityModifier = 0f;

            var emission = ps.emission;
            emission.rateOverTime = snow ? 220f : ShowersDriver.Active ? rainRateNow = 0f : 2400f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            // Rain's slab is smaller than snow's so the density buys drops
            // where the camera looks; the speed lead (RainLead) keeps it over
            // the road ahead, which is what used to need the extra width.
            shape.scale = snow ? new Vector3(48f, 48f, 2f) : new Vector3(40f, 40f, 2f);

            // A little wind. Snow drifts, rain leans.
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(snow ? 0.4f : 1.2f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);
            vel.y = new ParticleSystem.MinMaxCurve(0f);
            if (snow)
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.7f;
                noise.frequency = 0.25f;
                noise.scrollSpeed = 0.3f;
            }

            var r = GetComponent<ParticleSystemRenderer>();
            r.renderMode = snow ? ParticleSystemRenderMode.Billboard : ParticleSystemRenderMode.Stretch;
            if (!snow)
            {
                // Streak length from the drop's own fall (15 m/s x 0.045 =
                // 0.68 m), plus a lean into the CAMERA's motion: at 150 km/h
                // the camera term adds another 0.8 m along the direction of
                // travel, so the rain rakes toward the lens the way it does
                // in the NFS frames instead of falling past a car that
                // appears to be parked.
                r.velocityScale = 0.05f;
                r.cameraVelocityScale = 0.02f;
                r.lengthScale = 0f;
            }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = -10f;

            tex = snow ? Dot() : Streak();
            // Rain through PSX/Rain (lit, additive — see the class summary);
            // snow stays on PSX/Decal. If PSX/Rain is missing from a build the
            // rain falls back to the old unlit look rather than to pink.
            Shader shader = null;
            if (!snow) shader = Shader.Find("PSX/Rain");
            if (shader == null) shader = Shader.Find("PSX/Decal");
            mat = new Material(shader != null ? shader : Shader.Find("Sprites/Default")) { name = "WeatherFx (runtime)" };
            mat.mainTexture = tex;
            if (mat.HasProperty("_Tint")) mat.SetColor("_Tint", snow ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f));
            if (!snow && mat.HasProperty("_NearM")) { mat.SetFloat("_NearM", 2.0f); mat.SetFloat("_NearRamp", 4f); }
            // SNOW IS LIT TOO (the colour pass, C7, 2026-09-29): on PSX/Decal's
            // _Lit a flake takes the light it falls through - white by day, a
            // dot of halogen in a beam, next to nothing in the dark - where it
            // used to be a white dot that glowed at midnight.
            if (snow && mat.HasProperty("_Lit")) mat.SetFloat("_Lit", 1f);
            r.sharedMaterial = mat;
            if (!snow) ApplyRainLook();

            ps.Play();
            // (snowcar2-1222) the flakes at their real size, in place of all of the above while the row says so
            if (snow)
            {
                flakes = SnowFall.Make();
                if (flakes != null) { flakes.gameObject.hideFlags = gameObject.hideFlags; flakes.Shown = !SnowFall.On; PickFlakes(); }
            }

            // The rain has started: the lens begins to gather drops from now
            // (LensRain), and the first spray scan runs on the next frame.
            if (!snow)
            {
                rainSince = Time.time;
                sprayPoll = 0f;
            }
            else snowSince = Time.time;   // the cars start gathering it (CarSnow)
        }

        bool rainLookSet, rainLookOn;

        /// <summary>
        /// (rainglass 11-22, Rain2.Streaks) THE STREAKS AS A CAMERA SEES THEM. The owner, of the chase
        /// view: "the water streaks are very large and move in straight lines. Very unrealistic."
        /// Every drop fell at one speed, one lean (1.2 m/s of wind) and one size, stretched to
        /// 0.05 s of its fall (0.75 m) plus 0.02 s of the camera's motion: a sheet of identical
        /// parallel bars, the near ones a hand long in the chase view. Now a streak is about a
        /// 1/60 s exposure - 0.3 m of fall, a little more along the camera's own motion, so at
        /// speed the rain rakes at the lens along the direction of travel - and every drop has its
        /// own fall speed (12.5-17 m/s), width (0.9-1.6 cm) and drift (0.4-2 m/s with the wind,
        /// +-0.6 across), and a low-quality turbulence stirs them. Re-applied when the switch
        /// changes (the perf tour's A/B flips it in one run). Off: the 10-19 settings, to the value.
        /// </summary>
        void ApplyRainLook()
        {
            bool on = Rain2.On && Rain2.Streaks;
            if (rainLookSet && on == rainLookOn) return;
            rainLookSet = true;
            rainLookOn = on;
            var main = ps.main;
            var vel = ps.velocityOverLifetime;
            var noise = ps.noise;
            var r = GetComponent<ParticleSystemRenderer>();
            if (on)
            {
                main.startSpeed = new ParticleSystem.MinMaxCurve(12.5f, 17f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.009f, 0.016f);
                vel.x = new ParticleSystem.MinMaxCurve(0.4f, 2.0f);
                vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
                noise.enabled = true;
                noise.quality = ParticleSystemNoiseQuality.Low;
                noise.strength = 0.9f;
                noise.frequency = 0.35f;
                noise.scrollSpeed = 0.6f;
                noise.octaveCount = 1;
                r.velocityScale = 0.020f;
                r.cameraVelocityScale = 0.012f;
            }
            else
            {
                main.startSpeed = RainSpeed;
                main.startSize = 0.018f;
                vel.x = new ParticleSystem.MinMaxCurve(1.2f);
                vel.y = new ParticleSystem.MinMaxCurve(0f);
                vel.z = new ParticleSystem.MinMaxCurve(0f);
                noise.enabled = false;
                r.velocityScale = 0.05f;
                r.cameraVelocityScale = 0.02f;
            }
        }

        static Texture2D Dot()
        {
            const int n = 8;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x + 0.5f - n * 0.5f, dy = y + 0.5f - n * 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / (n * 0.5f);
                    byte a = (byte)(255f * Mathf.Clamp01(1.15f - d * 1.15f));
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        /// <summary>A rain streak: a soft core across (filtered, so a 1 cm
        /// streak is a faint line, not a pixel-wide bar) and tapered ends.</summary>
        static Texture2D Streak()
        {
            const int w = 8, h = 32;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float ax = 1f - Mathf.Abs(x + 0.5f - w * 0.5f) / (w * 0.5f);
                    float ay = Mathf.Sin((y + 0.5f) / h * Mathf.PI);
                    byte a = (byte)(255f * Mathf.Clamp01(ax * ax * ay * 1.3f));
                    px[y * w + x] = new Color32(255, 255, 255, a);
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }
    }
}
