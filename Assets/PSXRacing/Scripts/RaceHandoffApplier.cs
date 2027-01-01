using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Reads the LifeSim's half of <see cref="RaceHandoff"/> when the race scene
    /// boots and applies it: the player's fault handicaps onto the car, the
    /// opponents' catalog specs onto the AI field, the time-of-day onto the sun,
    /// and the gauge flags onto the HUD.
    ///
    /// Everything here no-ops cleanly when <c>FromLifeSim</c> is false, so
    /// pressing Play on a venue scene in the editor still gives the standalone
    /// demo race it always did. That property is worth protecting: it is the
    /// fastest way to test a physics change without going through the menus.
    ///
    /// RaceManager calls <see cref="Apply"/> at the top of its own Start rather
    /// than letting this run on its own Start, because the field application
    /// RETIRES cars and RaceManager builds its progress table from that list.
    /// Two Starts on the same object have no defined order between them, and the
    /// half of the time it lost that race the manager tracked a car that was not
    /// in the race.
    /// </summary>
    public class RaceHandoffApplier : MonoBehaviour
    {
        public CarController playerCar;
        public RaceHUD hud;
        public Light sun;
        /// <summary>The AI cars in grid order, set by the builder. Order is the
        /// contract with OpponentSpecIds: entry 0 gets the first opponent.</summary>
        public List<CarController> aiCars = new List<CarController>();

        bool applied;

        // Belt and braces: RaceManager normally calls Apply first. If this Start
        // wins the coin flip instead, it must still hand over the manager's list
        // — retiring a car without removing it from that list leaves the timing
        // sheet tracking a deactivated object that never crosses the line.
        // Instance is safe to read here: every Awake runs before every Start.
        void Start() => Apply(RaceManager.Instance != null ? RaceManager.Instance.allCars : null);

        // The engine families this run needs are AssetBundles: start them as
        // early as the scene allows (they were usually asked for already, when
        // the run was set up - this catches every door that did not).
        void Awake() => EngineVoiceLibrary.PrefetchHandoff();

        /// <summary>
        /// Apply the whole request. <paramref name="raceField"/> is RaceManager's
        /// own car list; when supplied, retired opponents are removed from it so
        /// the manager never tracks a car that is not racing. Safe to call twice —
        /// RaceManager calls it first, then this component's Start finds the work
        /// already done.
        /// </summary>
        public void Apply(List<CarController> raceField)
        {
            if (applied) return;
            applied = true;

            // TURN THE CIRCUIT ROUND BEFORE ANYTHING READS IT.
            //
            // A reverse venue races in its forward twin s scene, so the only
            // difference is the order of the waypoints — and RaceManager.Start
            // calls this method and then immediately builds its progress table
            // from that list, while the grid staging a few lines down places
            // the field along it. Both have to see the reversed one, which is
            // why this is the first statement in the method rather than
            // somewhere tidier.
            var venue = TrackCatalog.At(RaceHandoff.TrackIndex);
            if (RaceHandoff.FromLifeSim && venue.TurnedRound)
            {
                var tp = Object.FindFirstObjectByType<TrackPath>();
                ApplyReversal(tp, venue);
            }
            // A SPRINT ON A LOOP: same moment, same reason.
            if (RaceHandoff.FromLifeSim && venue.IsSprintVariant)
                ApplySprint(Object.FindFirstObjectByType<TrackPath>(), venue);
            // A CITY RACE ON A TWO-WAY STREET: the grid out of the oncoming half (RoadSide).
            bool ownHalf = RoadSide.StageGrid(venue, aiCars, playerCar) > 0;
            // Time of day is applied EVEN on a standalone editor race, unlike
            // everything else here: the scene is baked at one hour, and the
            // hour is now the cheapest thing to vary while testing. Pressing
            // Play still gives the sunset the scene was built with, because
            // that is the default the handoff clears to.
            TimeOfDay.Apply(RaceHandoff.TimeOfDayIndex, sun);
            // THE SCENERY AND WHAT FALLS follow the hour just set (weather
            // layers, 2026-10-25): SeasonDress dressed the scene in its Awake,
            // possibly before this hour existed, and snow can fall at dawn and
            // be gone by the afternoon.
            var dressNow = Object.FindFirstObjectByType<SeasonDress>();
            if (dressNow != null)
            {
                if (SeasonDress.AppliedDress != Seasons.CurrentDress || SeasonDress.AppliedGround != Seasons.GroundDress ||
                    SeasonDress.AppliedPatchy != Seasons.GroundPatchy) dressNow.ApplyNow();
                if (dressNow.weatherFx) WeatherFx.Set(Seasons.FallWeather);
            }

            if (!RaceHandoff.FromLifeSim) { DressBuiltInField(); return; }

            if (playerCar != null)
            {
                var spec = RaceHandoff.CarSheet;
                if (spec != null)
                {
                    // Shell BEFORE spec: fitting a body writes wheel radius, and
                    // ApplySpec builds the gearbox off it.
                    ApplyShell(playerCar, spec, RaceHandoff.CarPaintSkin);
                    ApplyWheels(playerCar);
                    SpecPlayerCar(spec);
                    // ARCADE's driving options: the gearbox it starts in and
                    // the slide help (the tyres came in with the spec's stages).
                    if (ArcadeMode.Active) ArcadeMode.ApplyDriving(playerCar);
                }
                else { ApplyPaint(playerCar, RaceHandoff.CarPaintSkin); ApplyWheels(playerCar); }
                ApplyLens(playerCar);

                // The tank arrives with whatever is in it. A car sent out on a
                // third of a tank is a car whose driver has to plan a stop at
                // the forecourt — which is only a decision if the game hands
                // over the real number instead of a full one.
                var tank = playerCar.GetComponent<FuelTank>();
                if (tank != null)
                    tank.percent = Mathf.Clamp(RaceHandoff.StartFuelPct, 0f, 100f);

                ApplyCarCondition(firstRun: true);

                // R0a: a career car rolls the crash stop-gap at the hit
                // (CrashStopGap; PSX_FAULT_CRASH=0 leaves it unarmed).
                CrashStopGap.Arm(playerCar);
                // R0b: a TEST DRIVE measures what the drive did, for NAME WHAT
                // YOU FELT (LifeSim.TestDriveFeel; nothing on any other drive).
                LifeSim.TestDriveFeel.Arm(playerCar);

                // The cargo, and the little window onto it. Spawned HERE rather
                // than baked into every circuit: a delivery is the only run that
                // has any, this is the one place that already knows the run is a
                // delivery and which car is the player's, and a scene that bakes
                // an empty pizza rig into all eleven circuits is eleven things
                // to keep in step for no gain.
                if (RaceHandoff.Delivery)
                {
                    var order = RaceHandoff.OrderToppings;
                    if (order == null || order.Length == 0) order = new[] { 0 };
                    var cargo = PizzaCargo.Spawn(playerCar, order, RaceHandoff.OrderBottles);
                    if (cargo != null) PizzaCam.Spawn(cargo);
                }
            }

            ApplyField(raceField, ownHalf);
            LaunchRows.Spread(Object.FindFirstObjectByType<TrackPath>(), venue, aiCars, playerCar);   // room to leave in (LAB row "launchrevs")

            ApplyHudFlags();
        }

        /// <summary>
        /// Everything the request says the player's car IS, mechanically: the
        /// bolt-ons, the driver's tune, the catalog spec with the stages folded
        /// in, and the voice that goes with them.
        ///
        /// Its own method because it is run TWICE over now — once as the scene
        /// boots, and again by <see cref="ReapplyCar"/> whenever the debug
        /// bench changes the car mid-drive. One definition of "how a request
        /// becomes a car", so a part fitted at the wheel is the same part it
        /// would have been had it come through the garage.
        /// </summary>
        /// <summary>The parts on the player's car as the garage hands them over.</summary>
        public static CarTune.Stages StagesFromHandoff() => new CarTune.Stages
        {
            power = RaceHandoff.UpPower,
            weight = RaceHandoff.UpWeight,
            brakes = RaceHandoff.UpBrakes,
            suspension = RaceHandoff.UpSuspension,
            tires = RaceHandoff.UpTires,
            seat = RaceHandoff.UpSeat,
            under = RaceHandoff.TurboKit ? RaceHandoff.UpUnder : 0, limit = RaceHandoff.CompLimit,
        };

        void SpecPlayerCar(CarSpec spec)
        {
            // MODS BEFORE THE SPEC, not after. ApplySpec ends by capturing a
            // baseline and applying the setup, and the setup READS weldedDiff
            // to decide the differential — so assigning it afterwards meant
            // the weld branch was evaluated with a false it had not been given
            // yet. A welded car raced with an open diff and kept only the
            // weld's drawback: all of the wheelspin, none of the lock. The
            // blower has the same dependency through the torque curve the
            // preload range is scaled from.
            playerCar.weldedDiff = RaceHandoff.Welded;
            playerCar.supercharged = RaceHandoff.Supercharged;
            playerCar.turboKit = RaceHandoff.TurboKit;
            // The driver's own tune goes on before the spec too. ApplySpec
            // applies it at the end whichever order this is written in, but
            // handing it over here says plainly that it is part of specing the
            // car rather than a later bolt-on.
            playerCar.SetSetup(RaceHandoff.Setup);
            // Spec first: ApplySpec rewrites mass, torque curve, gearing and
            // drag from the catalog entry AND the parts bolted to this
            // particular car; the fault handicaps multiply on top of that
            // result.
            playerCar.wheelSet = RaceHandoff.CarWheelKey ?? "";   // (the size of his wheels is part of the spec: CarController.Wheels.cs)
            playerCar.ApplySpec(spec, StagesFromHandoff());
            // The debug bench's DRIVE SIDE pick, after the spec (it is only
            // honoured on a row sold both ways, so it reads activeSpec). The
            // cockpit re-fits off DriveSide.IsRHD on its next frame, which is
            // what makes a mid-drive flip land without a scene reload.
            DriveSide.Pick(playerCar, RaceHandoff.DriveSidePick);
            // The voice comes after the spec, and reads the mods set above it:
            // a blower changes what the car sounds like as well as what it
            // makes.
            ApplyVoice(playerCar, spec, RaceHandoff.Supercharged && !RaceHandoff.TurboKit, isPlayer: true,
                       turboFitted: spec.OnTurboPath(RaceHandoff.TurboKit));
        }

        /// <summary>
        /// What the car's FAULTS do to it, plus the one setup value that lives
        /// off the car. Everything here is a plain field some other component
        /// reads every frame, which is what makes a fault switchable mid-drive
        /// at all — see <see cref="ReapplyCar"/>.
        /// </summary>
        /// <param name="firstRun">The scene is booting. Only then does the
        /// engine start COLD: the bench runs this again mid-drive to fit a part
        /// at the wheel, and a needle dropped back to the ambient every time
        /// somebody opened a debug page would make the one thing this feature
        /// is for — watching it climb — untestable from the seat.</param>
        void ApplyCarCondition(bool firstRun)
        {
            if (playerCar == null) return;

            // A rich mixture or a weeping tank is a fault effect, and it used
            // to be applied once at the end against the whole race. Applied
            // per metre it is the same total and a visibly faster-falling
            // needle.
            var tank = playerCar.GetComponent<FuelTank>();
            if (tank != null) tank.burnMult = RaceHandoff.FuelMult;

            // The cooling system, part by part, and then the cold start.
            //
            // StartCold LAST and deliberately: it is the one call that sets the
            // needle, and a car whose ambient was assigned after it would leave
            // the line already warm by however much a January dawn differs from
            // the 18 C the component is built with. Every drive begins with a
            // cold engine — there is no "warmed up on the way here", because
            // the way here was the last drive and it ended at the kerb.
            var temp = playerCar.GetComponent<EngineTemp>();
            if (temp != null)
            {
                temp.coolMult = RaceHandoff.CoolMult;
                // R0a: a crash this drive is not in the save yet - take it off
                // again, or a bench reapply would mend the radiator.
                temp.radiatorCond = temp.radiatorHit > 0f
                    ? Mathf.Max(0f, RaceHandoff.RadiatorCond - temp.radiatorHit)
                    : RaceHandoff.RadiatorCond;
                temp.fanCond = RaceHandoff.FanCond;
                temp.hoseCond = RaceHandoff.HoseCond;
                temp.engineHealth = Mathf.Clamp01(RaceHandoff.EngineCond * 0.01f);
                if (firstRun)
                {
                    temp.coolantPct = RaceHandoff.CoolantPct;
                    temp.StartCold(CoolingModel.CurrentAmbientC);
                    LifeSim.HeatSoak.Warm(temp);   // R1a part 2: a warm engine starts warm (heat soak)
                }
            }

            // Self-centring is the one setup value that is not a physics
            // field: nothing in the model makes a self-aligning torque, so the
            // honest home for "caster feel" is the input-side unwind rate,
            // which lives on PlayerCarInput and not on the car.
            var pin = playerCar.GetComponent<PlayerCarInput>();
            if (pin != null && RaceHandoff.Setup != null)
                // The car's own SNAPSHOT basis, not FromController on a car
                // ApplySpec has already tuned. It makes no difference to this
                // particular range today, and it is still the rule — deriving
                // a range from a tuned car is how the next setting starts
                // compounding.
                pin.steerReleaseRate = CarSetupRanges
                    .Of(playerCar.SetupRangeBasis, SetupParam.SelfCentre)
                    .Value(RaceHandoff.Setup.selfCentre);

            playerCar.faultAccelMult = RaceHandoff.AccelMult;
            playerCar.faultShape = RaceHandoff.AccelShape;
            playerCar.faultGripMult = RaceHandoff.GripMult;
            playerCar.faultBrakeMult = RaceHandoff.BrakeMult;
            playerCar.faultShiftMult = RaceHandoff.ShiftMult;
            playerCar.faultDamperMult = RaceHandoff.DamperMult;
            playerCar.faultSteerPull = RaceHandoff.SteerPull;
            // R0a: the alignment fault, in road-wheel degrees. hitSteerPull,
            // this drive's crash, is NOT written here (see CarController).
            playerCar.faultSteerPullDeg = RaceHandoff.SteerPullDeg;
        }

        void ApplyHudFlags()
        {
            if (hud == null) return;
            hud.hideGauges = RaceHandoff.HideGauges;
            hud.rpmFlutter = RaceHandoff.RpmFlutter;
        }

        /// <summary>
        /// RE-READ THE CAR HALF OF THE REQUEST, mid-drive.
        ///
        /// The debug bench (<see cref="DebugCarPanel"/>) changes the owned car
        /// — a fault added, a stage bought, a blower bolted on — rewrites the
        /// request through the same FillCarRequestFor the garage uses, and
        /// calls this. So a change made at the wheel takes the identical path
        /// into the physics that it would have taken through a scene load, and
        /// RESTART RACE, which reloads the scene off those same statics, comes
        /// back as the car the tester left it.
        ///
        /// Deliberately NOT re-run: the shell and paint (a body swap rewrites
        /// wheel radius under a moving car, and nothing the bench offers
        /// changes it), the tank LEVEL (it has been burning since the lights),
        /// the cargo, the field and the grid. A car with no catalog entry gets
        /// its faults and nothing else, exactly as it does at boot.
        /// </summary>
        public void ReapplyCar()
        {
            if (playerCar == null) return;
            var spec = RaceHandoff.CarSheet;
            if (spec != null) SpecPlayerCar(spec);
            ApplyCarCondition(firstRun: false);
            ApplyHudFlags();
            // The one shell change the bench makes here: LAMP LENSES A/B. B is
            // the same body to the millimetre outside its lamps (same frame,
            // wheels, collider and livery), so unlike SwapCar it is safe under
            // a moving car.
            ApplyLens(playerCar);
        }

        /// <summary>The debug bench's lamp-lens pick onto the player's shell
        /// (A unless picked; a shell without a variant always shows A).</summary>
        static void ApplyLens(CarController car)
        {
            var shell = car != null ? car.GetComponent<CarBody>() : null;
            if (shell != null) shell.SetLensCovers(RaceHandoff.LampLensB);
        }

        /// <summary>
        /// DEV KEY (debug career only): L flips the car being driven between
        /// lamp lenses A and B - the bench's LAMP LENSES pick without opening
        /// the bench, for flipping back and forth at night. Stored on the car
        /// and saved like the bench's own press. Inert everywhere the bench
        /// would not offer the choice.
        /// </summary>
        void Update()
        {
            if (!RaceHandoff.FromLifeSim || playerCar == null) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !kb.lKey.wasPressedThisFrame) return;
            var s = LifeSim.LifeSimManager.State;
            if (s == null || !s.debugMode) return;
            var car = LifeSim.DebugCarOps.TargetCar(s);
            if (!LifeSim.DebugCarOps.CanPickLens(s, car)) return;
            LifeSim.DebugCarOps.SetLens(s, car, !LifeSim.DebugCarOps.LensB(s, car));
            LifeSim.DebugCarOps.Commit(s, car);
            LifeSim.LifeSimManager.Save();
            Debug.Log("[LampLenses] " + LifeSim.DebugCarOps.LensLabel(LifeSim.DebugCarOps.LensB(s, car)));
        }

        /// <summary>
        /// BECOME A DIFFERENT CAR, mid-drive — the debug bench's CAR page.
        ///
        /// <see cref="ReapplyCar"/> deliberately leaves the shell alone, for
        /// the reason its comment gives: a body swap rewrites wheel radius and
        /// the collider under a moving car. This is the method that DOES do
        /// it, so it also does what makes it safe: the request is read back in
        /// the scene-load order (shell BEFORE spec — the gearbox is built off
        /// the new wheels), and the car is then stood up by however much
        /// lower the new shell reaches than the old one did, so a taller tyre
        /// or a deeper sill starts on the road instead of in it. The speed the
        /// car was carrying is kept: the tester swapped cars, they did not
        /// stop.
        ///
        /// A different car is a different tank and a different engine, so
        /// unlike a bench PART this takes the new car's fuel level and starts
        /// its engine cold (<c>firstRun</c>). False, and nothing touched, when
        /// the request names no catalog car — the built-in RX-7 has no spec to
        /// build from, and comes back on RESTART RACE instead.
        /// </summary>
        public bool SwapCar()
        {
            if (playerCar == null) return false;
            var spec = RaceHandoff.CarSheet;
            if (spec == null) return false;

            var body = playerCar.Body != null ? playerCar.Body : playerCar.GetComponent<Rigidbody>();
            Vector3 vel = body != null ? body.linearVelocity : Vector3.zero;
            Vector3 spin = body != null ? body.angularVelocity : Vector3.zero;
            float reachBefore = ShellReach(playerCar);

            ApplyShell(playerCar, spec, RaceHandoff.CarPaintSkin);
            ApplyWheels(playerCar);
            ApplyLens(playerCar);
            SpecPlayerCar(spec);

            var tank = playerCar.GetComponent<FuelTank>();
            if (tank != null) tank.percent = Mathf.Clamp(RaceHandoff.StartFuelPct, 0f, 100f);
            // R0a: a different car starts with no crash on it - no pull, no
            // cracked core, its own crash ledger (nothing at all when no
            // ledger is armed). Before ApplyCarCondition, which takes the
            // radiatorHit off the radiator it reads.
            CrashStopGap.StartClean(playerCar);
            ApplyCarCondition(firstRun: true);
            ApplyHudFlags();

            float lift = Mathf.Max(0f, ShellReach(playerCar) - reachBefore);
            if (lift > 0f && body != null)
            {
                playerCar.TeleportTo(playerCar.transform.position + Vector3.up * (lift + 0.02f),
                                     playerCar.transform.rotation);
                body.linearVelocity = vel;
                body.angularVelocity = spin;
            }
            // The gear the OLD box was in means nothing in the new one: pick
            // the gear the new car would be in at this road speed, so the swap
            // does not land on the limiter in a first gear built for a kei car.
            // (Reverse is left alone — a tester backing up stays backing up.)
            if (playerCar.currentGear >= 1)
            {
                float mps = Mathf.Abs(Vector3.Dot(vel, playerCar.transform.forward));
                playerCar.currentGear = playerCar.GearForSpeed(mps);
                playerCar.currentRPM = Mathf.Clamp(
                    playerCar.KinematicRPM(mps, playerCar.currentGear),
                    playerCar.idleRPM, playerCar.revLimitRPM);
            }
            return true;
        }

        /// <summary>How far below its own origin a car's shell reaches: the
        /// lower of the collider's underside and the tyres' contact line.</summary>
        static float ShellReach(CarController car)
        {
            // The bigger of the two axles' tyres (a staggered car, to spec).
            float r = Mathf.Max(car.WheelRadiusOf(0), car.WheelRadiusOf(2));
            float wheels = car.mountHeight <= 0f ? r
                         : car.restLength + r - car.mountHeight;
            var shell = car.GetComponent<CarBody>();
            float box = shell != null && shell.box != null
                ? -(shell.box.center.y - shell.box.size.y * 0.5f) : 0f;
            return Mathf.Max(wheels, box);
        }

        /// <summary>
        /// RE-READ THE HOUR AND THE WEATHER, mid-drive — the debug bench's
        /// WORLD page. The hour goes through the same <see cref="TimeOfDay.Apply"/>
        /// the scene booted with (sun, fog, sky, the cars' lamps, the street
        /// lamps, the wet road), and then the three things that only ever
        /// looked at the sky ONCE, as the scene loaded, are asked to look
        /// again: what is falling (<see cref="WeatherFx"/>), what the ground
        /// is wearing (the snow dress is a material swap,
        /// <see cref="SeasonDress"/>), and the air the radiator is working in.
        /// The tyres and the AI's braking need nothing: both ask
        /// <see cref="Seasons"/> every tick.
        /// </summary>
        public void ReapplyWorld()
        {
            Seasons.Invalidate();
            TimeOfDay.Apply(RaceHandoff.TimeOfDayIndex, sun);

            var dress = Object.FindFirstObjectByType<SeasonDress>();
            if (dress != null)
            {
                dress.ApplyNow();
                // Only where the scene draws weather at all — an interior
                // opts out, and the bench must not rain in one.
                if (dress.weatherFx) WeatherFx.Set(Seasons.FallWeather);
            }

            var temp = playerCar != null ? playerCar.GetComponent<EngineTemp>() : null;
            if (temp != null) temp.ambientC = CoolingModel.CurrentAmbientC;
        }

        /// <summary>(weatherlayers-1223) The running scene in the weather as it is now chosen (the LAB rows of WeatherLayers).</summary>
        public static void RefreshWorld()
        {
            if (!Application.isPlaying) return;
            var a = Object.FindFirstObjectByType<RaceHandoffApplier>();
            if (a != null) { a.ReapplyWorld(); return; }
            Seasons.Invalidate();
            TimeOfDay.Reapply();
            var dress = Object.FindFirstObjectByType<SeasonDress>();
            if (dress == null) return;
            dress.ApplyNow();
            if (dress.weatherFx) WeatherFx.Set(Seasons.FallWeather);
        }

        /// <summary>The built-in grid's catalog ids (RacerPool.BuiltInField) around the handoff's car, seeded
        /// by the venue so one course always lines up the same cars.</summary>
        static string[] BuiltInIds(int count)
        {
            var specs = RacerPool.BuiltInField(CarCatalog.Get(RaceHandoff.CarSpecId), count,
                                               1009 + RaceHandoff.TrackIndex * 7919);
            var ids = new string[specs.Count];
            for (int i = 0; i < specs.Count; i++) ids[i] = specs[i].id;
            return ids;
        }

        /// <summary>
        /// A race the menus did not set up (the title screen's attract race, a scene played on its own): the
        /// baked rivals keep their places and skills but each wears a race-legal catalog car (owner,
        /// 2026-12-05) instead of the default shell. Nothing is retired. PSX_CARS_OWN=0 / LAB OLD: as baked.
        /// </summary>
        void DressBuiltInField()
        {
            if (!CarModelLibrary.CarsOwnOn || aiCars == null || aiCars.Count == 0 || !CarCatalog.Ready) return;
            var ids = BuiltInIds(aiCars.Count);
            for (int i = 0; i < aiCars.Count && i < ids.Length; i++)
            {
                var ai = aiCars[i];
                var spec = CarCatalog.Get(ids[i]);
                if (ai == null || spec == null) continue;
                ApplyShell(ai, spec); ai.ApplySpec(spec); ApplyVoice(ai, spec);
            }
        }

        /// <summary>
        /// Spec the AI field from the catalog. Until this existed the player
        /// could buy any of 317 cars and still line up against four identical
        /// RX-7s — a 90 hp hatchback and a 600 hp supercar raced the same
        /// opponents, so the field said nothing about whether the car was any
        /// good. A shorter list than the grid retires the spare cars, which is
        /// how a blacklist challenge gets its 1v1.
        /// </summary>
        void ApplyField(List<CarController> raceField, bool ownHalf = false)
        {
            // Solo first, and BEFORE the empty-list early-out. An empty
            // OpponentSpecIds means "the track's own grid stands", so a
            // delivery run that simply named no opponents would line up against
            // four street racers on the way to drop off a pizza.
            if (RaceHandoff.Solo)
            {
                foreach (var ai in aiCars)
                {
                    if (ai == null) continue;
                    raceField?.Remove(ai);
                    ai.gameObject.SetActive(false);
                }
                return;
            }

            var ids = Split(RaceHandoff.OpponentSpecIds);
            // The venue's own limit (RaceField): an empty list stands the
            // whole baked grid - but never more than a drag strip or a deck
            // takes.
            var rmNow = RaceManager.Instance;
            int cap = RaceField.MaxFor(rmNow != null ? rmNow.path : null, TrackCatalog.At(RaceHandoff.TrackIndex)) - 1;
            int racing = Mathf.Min(ids.Length == 0 ? aiCars.Count : ids.Length, cap);
            // AN EMPTY LIST still races the owner's cars (owner, 2026-12-05): the baked grid stands, but each
            // car wears a race-legal catalog car (RacerPool.BuiltInField) instead of the default shell. The
            // skills stay as baked (none are named).
            bool namedField = ids.Length > 0;
            if (ids.Length == 0 && CarModelLibrary.CarsOwnOn)
                ids = BuiltInIds(Mathf.Min(aiCars.Count, cap));
            if (ids.Length == 0 && racing >= aiCars.Count) return;

            var skills = Split(RaceHandoff.OpponentSkills);
            PSXRacing.City.CityWorld cityWorld = null;

            // Where each slot stands before any car is retired: the grid as
            // staged (baked, reversed, or the city's), AI in list order, the
            // player last. A short field closes up into the first of them.
            var slots = new List<(Vector3 pos, Quaternion rot)>();
            // Only cars still on the grid: a deck run sends its spares home
            // before this (CityMode.SetupDeckRun), and their places are the
            // street they were baked on - the player stood 8 m under the roof.
            foreach (var ai in aiCars) if (ai != null && ai.gameObject.activeInHierarchy) slots.Add((ai.transform.position, ai.transform.rotation));
            if (playerCar != null) slots.Add((playerCar.transform.position, playerCar.transform.rotation));

            for (int i = 0; i < aiCars.Count; i++)
            {
                var ai = aiCars[i];
                if (ai == null) continue;

                if (i >= racing)
                {
                    // Retired. Removed from the manager's list first — a
                    // deactivated object still answers GetComponent, so leaving
                    // it in would keep it on the timing sheet as a car sitting
                    // on the grid forever.
                    raceField?.Remove(ai);
                    ai.gameObject.SetActive(false);
                    // ...and in the city, no longer a car the streamed ground
                    // is kept round (CityMode anchored the whole baked grid).
                    if (cityWorld == null) cityWorld = Object.FindFirstObjectByType<PSXRacing.City.CityWorld>();
                    if (cityWorld != null) cityWorld.anchors.Remove(ai.transform);
                    continue;
                }

                if (i >= ids.Length) continue;   // the baked car, as built
                var spec = CarCatalog.Get(ids[i]);
                if (spec != null) { ApplyShell(ai, spec); ai.ApplySpec(spec); ApplyVoice(ai, spec); }
                TeamRace.Seated(ai, i);
                if (TeamRace.On) OtherPaint(ai, i);

                var driver = ai.GetComponent<AIDriver>();
                if (driver != null && i < skills.Length &&
                    float.TryParse(skills[i], System.Globalization.NumberStyles.Float,
                                   System.Globalization.CultureInfo.InvariantCulture,
                                   out float sk))
                    driver.skill = Mathf.Clamp(sk, 0.8f, 1.05f);
            }

            // CLOSE THE GRID UP: with spares retired the player stood rows
            // behind the last rival (eight slots baked, four racing). Every
            // car still racing takes the next slot from the front, the
            // player last - so a four-car race lines up as it always did.
            // Only a short field moves; a full one is already there.
            if (racing < aiCars.Count && slots.Count > racing)
            {
                int n = 0;
                for (int i = 0; i < aiCars.Count && i < racing; i++)
                {
                    var ai = aiCars[i];
                    if (ai == null) continue;
                    if (n < slots.Count) { ai.TeleportTo(slots[n].pos, slots[n].rot); ai.GetComponent<AIDriver>()?.ReseedPath(); }
                    n++;
                }
                if (playerCar != null && n < slots.Count) playerCar.TeleportTo(slots[n].pos, slots[n].rot);
            }

            // A 1v1 lines up SIDE BY SIDE. The grid staggers four cars over four
            // rows with the player at the back, so retiring two of them leaves
            // the challenger starting twenty metres up the road — which reads as
            // the game cheating rather than as a grudge race. TeleportTo rather
            // than ResetTo: nothing has stepped yet, and ResetTo's ride-height
            // nudge would stack on the grid's own — and rather than a bare
            // transform write, which the player's interpolated body ignores.
            // See CarController.TeleportTo.
            if (namedField && ids.Length == 1 && playerCar != null && aiCars.Count > 0 && aiCars[0] != null)
            {
                var rival = aiCars[0].transform;
                var path = RaceManager.Instance != null ? RaceManager.Instance.path : null;

                if (path != null && path.drag)
                {
                    // A drag venue already stages ABREAST, but in the four-car
                    // lanes — the surviving pair sit lopsided on the left half
                    // of the strip, and "rival.right * 5.2" measured for the
                    // 2x2 circuit grid can push the player to the wall on an
                    // 11 m stage road. Restage both cars in the two CENTRE
                    // lanes off the path itself: a proper heads-up run, on any
                    // road width, on every venue that calls itself a drag.
                    int idx = path.NearestIndex(rival.position);
                    Vector3 centre = path.GetPoint(idx);
                    var rot = path.GetRotation(idx);
                    Vector3 right = rot * Vector3.right;
                    float lane = Mathf.Min(path.roadWidth / 6f, 2.75f);
                    Vector3 lift = Vector3.up * (rival.position.y - centre.y);
                    aiCars[0].TeleportTo(centre - right * lane + lift, rot);
                    playerCar.TeleportTo(centre + right * lane + lift, rot);
                }
                else if (ownHalf && slots.Count > 1)
                {
                    // its own half of a two-way street: the front row's second place, a lane beside the rival
                    playerCar.TeleportTo(slots[1].pos, slots[1].rot);
                }
                else if (path != null && path.roadWidth < RivalGridGapM * 2f)
                {
                    // A REAL-WIDTH TWO-LANE ROAD (6.1-6.7 m) has no room for
                    // 5.2 m between the two: side by side in its two lanes.
                    int idx = path.NearestIndex(rival.position);
                    Vector3 centre = path.GetPoint(idx);
                    var rot = path.GetRotation(idx);
                    Vector3 right = rot * Vector3.right;
                    float lane = path.roadWidth * 0.25f;
                    // The rival's lift over the road under IT (a banked road
                    // stands the two lanes at different heights).
                    float rivalLat = Vector3.Dot(rival.position - centre, right);
                    float liftY = rival.position.y - centre.y - path.CrossSlopeRight(idx, rivalLat) * rivalLat;
                    Vector3 lift = Vector3.up * liftY;
                    Vector3 pa = centre - right * lane + lift, pp = centre + right * lane + lift;
                    Quaternion ra = rot, rp = rot;
                    SeatOnBank(path, idx, -lane, ref pa, ref ra);
                    SeatOnBank(path, idx, lane, ref pp, ref rp);
                    aiCars[0].TeleportTo(pa, ra);
                    playerCar.TeleportTo(pp, rp);
                }
                else
                {
                    playerCar.TeleportTo(
                        rival.position + rival.right * RivalGridGapM, rival.rotation);
                }
            }
        }

        /// <summary>
        /// Give a car the body it actually has. Until the vehicle pack landed
        /// the grid was four RX-7s in four colours whatever the player bought,
        /// so a Charger and a Civic were the same silhouette with different
        /// numbers; CarModelLibrary now picks the closest shell the pack ships.
        ///
        /// Silently does nothing on a car the builder did not give a CarBody —
        /// which is what keeps an older saved scene loading.
        /// </summary>
        /// <param name="paintSkin">The livery the player has had this car
        /// resprayed into, by baked name. Empty or unknown falls through to
        /// the catalog colour, so an opponent — and a car nobody has painted —
        /// takes exactly the path it always did.</param>
        /// <summary>A club brings what it likes, and that can be the same car twice (clubs152): the second one in the paint farthest from the first's, so
        /// that two drivers are told apart on the road. His own car counts too. Many shells ship in one paint only: those get a mixed one out of a street's
        /// ordinary colors (PaintMix).</summary>
        void OtherPaint(CarController car, int i)
        {
            var shell = car.GetComponent<CarBody>(); var def = shell != null ? shell.Def : null; if (def == null || def.SkinCount < 1) return;
            var used = new List<Color>();   // (the two flat-six coupes are one shape to the eye)
            void Note(CarController o) { var b = o != null && o != car ? o.GetComponent<CarBody>() : null; if (b != null && b.Def != null && (b.Def == def || (b.Def.key ?? "").StartsWith("flatsix") && (def.key ?? "").StartsWith("flatsix"))) used.Add(PaintMix.PaintOf(b.Def, b.skinIndex)); }
            float Near(int s) { Color c = PaintMix.PaintOf(def, s); float near = float.MaxValue; foreach (var o in used) near = Mathf.Min(near, Mathf.Abs(c.r - o.r) + Mathf.Abs(c.g - o.g) + Mathf.Abs(c.b - o.b)); return near; }
            for (int k = 0; k < i; k++) Note(aiCars[k]);
            Note(playerCar);
            if (used.Count == 0 || Near(shell.skinIndex) > ClearlyOther) return;
            var may = new List<int>(); for (int s = 0; s < def.SkinCount; s++) may.Add(s);
            if (PaintMix.On && PaintMix.Can(def)) foreach (var c in StreetPaints) may.Add(PaintMix.Code(c));
            int best = -1; float far = Near(shell.skinIndex);
            foreach (int s in may) { float near = Near(s); if (near > far) { far = near; best = s; } }
            if (best >= 0) shell.Apply(def, best);
        }

        /// <summary>Red, green and blue together: from here two paints are two colors on the road as well.</summary>
        const float ClearlyOther = 0.5f;

        static readonly Color32[] StreetPaints =
        {
            new Color32(222, 220, 212, 255), new Color32(24, 24, 27, 255), new Color32(26, 38, 84, 255), new Color32(30, 66, 42, 255),
            new Color32(206, 158, 30, 255), new Color32(150, 154, 158, 255), new Color32(124, 22, 26, 255), new Color32(196, 88, 28, 255),
        };

        static void ApplyShell(CarController car, CarSpec spec, string paintSkin = null)
        {
            var shell = car.GetComponent<CarBody>();
            if (shell == null) return;
            shell.ApplySpec(spec);
            ApplyPaint(car, paintSkin);
        }

        /// <summary>The player's fitted set (WheelSets). The player's car only:
        /// the key in the handoff is theirs, and a rival's shell comes through
        /// ApplyShell too.</summary>
        static void ApplyWheels(CarController car)
        {
            var shell = car.GetComponent<CarBody>();
            if (shell == null || shell.Def == null) return;
            string key = RaceHandoff.CarWheelKey ?? "";
            if (key == (shell.wheelKey ?? "")) return;
            shell.wheelKey = key;
            shell.Apply(shell.Def, shell.skinIndex);
        }

        /// <summary>
        /// The respray, on its own.
        ///
        /// Separate because a car with NO CATALOG ENTRY still has a shell and
        /// can still have been painted: the seeded starter RX-7 carries an
        /// empty specId — it is the built-in car the whole game was tuned on
        /// rather than a catalog row — and ApplyShell above never runs for it.
        /// The first car most players ever paint is that one.
        /// </summary>
        static void ApplyPaint(CarController car, string paintSkin)
        {
            if (string.IsNullOrEmpty(paintSkin)) return;
            var shell = car.GetComponent<CarBody>();
            if (shell == null) return;
            var def = shell.Def;
            int skin = LifeSim.Paint.IndexOf(def, paintSkin);
            if (skin >= 0) shell.Apply(def, skin);
        }

        /// <summary>
        /// Give a car the engine it actually has. Shape gets it only halfway —
        /// sixteen shells cover 317 cars — so the voice still does most of the
        /// work of telling a 660 cc kei car apart from a race V8, which makes
        /// this the single highest-value thing the spec carries after physics.
        ///
        /// Both halves are gated on data, not on assumptions: the family key
        /// comes from RG2's resolver (baked per car), and the forced-induction
        /// layer comes from the GT4 aspiration field. Before this, every car in
        /// the game idled like a 13B and blew off like a sequential twin-turbo.
        /// </summary>
        static void ApplyVoice(CarController car, CarSpec spec, bool blowerFitted = false, bool isPlayer = false,
                               bool turboFitted = false)
        {
            var engine = car.GetComponent<EngineAudio>();
            if (engine != null)
            {
                // Order matters: SetVoice before SetFamily, because SetFamily
                // builds the ladder and a band's home RPM is derived from the
                // car's own rev range. Both are cheap and idempotent.
                engine.SetVoice(spec);
                engine.SetFamily(spec);
            }

            // No per-car formant/rasp EQ any more: it was RG2's procedural-synth
            // layer, and measured as moving the vendor recordings away from the
            // vendor's own rig (see AudioToneChain).

            var boost = car.GetComponent<TurboAudio>();
            if (boost != null)
                boost.SetAspiration(
                    // A turbo KIT sounds like a turbo: spool, blow-off, the lot.
                    (spec.IsTurbo || turboFitted) ? TurboAudio.Aspiration.Turbo :
                    (spec.IsSupercharged || blowerFitted) ? TurboAudio.Aspiration.Supercharger :
                    TurboAudio.Aspiration.NaturallyAspirated);
        }

        /// <summary>Lateral gap for a 1v1 start. The AI car sits 2.6 m left of
        /// the centreline, so this puts the player 2.6 m right of it — clear of
        /// contact, and inside the 12 m road.</summary>
        public const float RivalGridGapM = 5.2f;

        // ------------------------------------------------------------------
        //  reverse venues: the grid
        // ------------------------------------------------------------------
        /// <summary>Metres from the line to the front row, and between rows.
        /// The builder's own figures — see the grid block in
        /// PSXRacingBuilder.BuildRace. Duplicated rather than shared because
        /// one is an editor constant baked into a scene and the other has to
        /// reproduce it at load with no editor assembly to ask.
        ///
        /// TWO LATERALS, because the builder has two: 2.6 m on a circuit and
        /// 2.1 m on a stage, which is not a rounding difference but a road
        /// three metres narrower.</summary>
        const float GridFrontM = 9f, GridRowM = 6.5f, GridLiftM = 0.35f;
        const float GridLateralM = 2.6f, GridLateralStageM = 2.1f;

        /// <summary>
        /// PUT THE FIELD BACK ON THE GRID, POINTING THE OTHER WAY.
        ///
        /// TrackPath's own note says waypoint 0 does not move on a loop, and
        /// that this "keeps the start/finish line, the grid, the fuel-stop
        /// opening and the lap counter exactly where they were baked". That is
        /// true of the start line, which is a painted band and does not care
        /// which way you cross it. It is NOT true of the grid, and the note
        /// saying so is what let this ship: a car is not a band of paint, it
        /// has a NOSE. The four cars are baked facing the forward tangent, and
        /// reversing the list turns the direction of travel at waypoint 0
        /// through 180 degrees without touching a single transform — so every
        /// car on a reverse venue started facing back down the road it was
        /// about to drive.
        ///
        /// What the player then saw is AIDriver noticing: it carries a
        /// wrong-way test (alignment against the path tangent, WrongWayDot
        /// -0.3) and the whole field acted on it at once, which is the reported
        /// "all the cars do a 180".
        ///
        /// They were also on the WRONG SIDE of the line. The grid is laid out
        /// by walking BACKWARDS from waypoint 0, so on the reversed list those
        /// same points are the first few metres AFTER it.
        ///
        /// Restaged here rather than in the builder because a reverse venue has
        /// no scene to bake: it borrows its forward twin's, and this is the one
        /// place that knows the borrowing happened. It runs before RaceManager
        /// builds its progress table (see the note on Apply), so the table is
        /// built from these positions and nothing has to be told twice.
        /// </summary>
        /// <summary>
        /// TURN A VENUE ROUND: the list, the finish, the grid and the piers.
        ///
        /// One method because the ORDER is the load-bearing part and it is not
        /// obvious from any one of the four steps. The datum has to be read
        /// before the finish is remapped, because on a route with ends the
        /// datum IS the old finish and the remap overwrites it. The piers have
        /// to be turned after the grid is restaged, because they re-seed
        /// themselves against where the cars actually are.
        ///
        /// And it is one method because the self-test calls THIS, rather than
        /// repeating the four steps in what it believes is the right order. A
        /// test that reproduces the recipe cannot catch the recipe changing:
        /// swap two lines here and a test written the other way still passes
        /// while every reversed stage silently starts in the wrong place.
        /// </summary>
        /// <returns>The waypoint index the reversed race starts from — the
        /// grid's datum. Returned rather than recomputed by the caller because
        /// RemapReversedFinish overwrites the number it is derived from, so
        /// asking again afterwards gives a different and wrong answer.</returns>
        public int ApplyReversal(TrackPath tp, TrackCatalog.TrackDef venue)
        {
            if (tp == null) return 0;

            // WARM THE BAKE BEFORE READING IT. stageStartLineM is
            // [NonSerialized] and only EnsureStage fills it in, ReverseTwin
            // does not copy it (it cannot — it runs inside the static
            // initialiser, before any bake is loaded), and RemapReversedFinish
            // reads it off the TWIN. Today the venue block warms it on the way
            // past; nothing enforces that, and cold it would put the reversed
            // finish at the last waypoint instead of on the old start line —
            // a longer race than the catalog quotes and than the pre-race fuel
            // gate paid for. EnsureStage is idempotent and self-guarding.
            if (venue != null) TrackCatalog.EnsureStage(venue);

            tp.ReverseInPlace();
            // The list is only half of a direction — see StageReversedGrid.
            int datum = ReversedStartIndex(tp);
            RemapReversedFinish(tp, venue);
            StageReversedGrid(tp, datum);
            // Anything else holding a baked waypoint INDEX has to be turned
            // round too. The piers are the other one, and they go last because
            // they take their bearings from the restaged cars.
            foreach (var bj in Object.FindObjectsByType<BridgeJoints>(
                         FindObjectsSortMode.None))
                if (bj.path == tp) bj.ReverseIndices();

            return datum;
        }

        /// <summary>
        /// A SPRINT ON A LOOP'S ROAD (TrackDef.sprintOf): the whole circuit
        /// stands; the race starts and finishes at two points on it.
        ///
        /// The list is turned round first if the sprint runs against the loop
        /// (a loop keeps waypoint 0 when it turns), then ROTATED so the
        /// sprint's start is waypoint 0 - the lap line, the grid and "crossed
        /// the start once" all key off index 0 - and handed a finish part-way
        /// round, which RaceManager races exactly like a delivery to a door.
        /// A band is painted across the road at the finish, and at the start
        /// if the loop's own line is not already there. The grid is restaged
        /// behind the new line, and the bridge joints - the only other thing
        /// holding a waypoint INDEX - follow the list, after the grid, for the
        /// reason ApplyReversal gives.
        /// </summary>
        public void ApplySprint(TrackPath tp, TrackCatalog.TrackDef venue)
        {
            if (tp == null || venue == null || tp.Count < 20) return;
            if (tp.HasEnds) { ApplySection(tp, venue); return; }
            int n = tp.Count;
            float sp = tp.spacing;
            int s0 = Mathf.RoundToInt(venue.sprintStartM / sp) % n;
            int s1 = Mathf.RoundToInt(venue.sprintFinishM / sp) % n;
            if (venue.sprintReverse)
            {
                tp.ReverseInPlace();
                s0 = (n - s0) % n;
                s1 = (n - s1) % n;
            }
            // In the list as it is now: the loop's own line is at 0.
            if (Mathf.Min(s1, n - s1) > 3) PaintLine(tp, s1, "SprintFinish");
            if (Mathf.Min(s0, n - s0) > 3) PaintLine(tp, s0, "SprintStart");

            tp.RotateInPlace(s0);
            tp.sprintFinish = ((s1 - s0) % n + n) % n;
            if (!string.IsNullOrEmpty(venue.dragLabel)) tp.dragLabel = venue.dragLabel;
            StageReversedGrid(tp, 0);
            foreach (var bj in Object.FindObjectsByType<BridgeJoints>(FindObjectsSortMode.None))
            {
                if (bj.path != tp) continue;
                if (venue.sprintReverse) bj.ReverseIndices();
                bj.ShiftIndices(s0);
            }
        }

        /// <summary>
        /// A SECTION OF A ROUTE WITH ENDS (NC 226A in thirds): the list stays
        /// whole - the road the scene was built on, both ends - and only the
        /// race moves. Turned round if it is driven the other way (a route
        /// with ends simply flips), the finish set to the section's, the grid
        /// staged behind the section's start, bands painted where the stage's
        /// own lines are not already, and the bridge joints turned with it.
        /// </summary>
        void ApplySection(TrackPath tp, TrackCatalog.TrackDef venue)
        {
            int n = tp.Count;
            float sp = tp.spacing;
            int s0 = Mathf.Clamp(Mathf.RoundToInt(venue.sprintStartM / sp), 0, n - 1);
            int s1 = Mathf.Clamp(Mathf.RoundToInt(venue.sprintFinishM / sp), 0, n - 1);
            if (venue.sprintReverse)
            {
                tp.ReverseInPlace();
                s0 = n - 1 - s0;
                s1 = n - 1 - s1;
            }
            if (!LineNear(tp.GetPoint(s0))) PaintLine(tp, s0, "SprintStart");
            if (!LineNear(tp.GetPoint(s1))) PaintLine(tp, s1, "SprintFinish");
            tp.finishIndex = s1;
            if (!string.IsNullOrEmpty(venue.dragLabel)) tp.dragLabel = venue.dragLabel;
            StageReversedGrid(tp, s0);
            if (venue.sprintReverse)
                foreach (var bj in Object.FindObjectsByType<BridgeJoints>(FindObjectsSortMode.None))
                    if (bj.path == tp) bj.ReverseIndices();
        }

        /// <summary>
        /// A grid pose <paramref name="lateral"/> metres right of waypoint
        /// <paramref name="idx"/>'s centre line, laid level at the centre
        /// line's height, SEATED on a banked road's cross-section there
        /// (TrackPath.bankL/bankR, PSXRacingBuilder.Bank): the same lift over
        /// the surface under the car, rolled with it about its own forward.
        /// Nothing changes on a flat path.
        /// </summary>
        internal static void SeatOnBank(TrackPath path, int idx, float lateral, ref Vector3 pos, ref Quaternion rot)
        {
            if (path == null || !path.HasBank) return;
            float s = path.CrossSlopeRight(idx, lateral);
            pos += Vector3.up * (s * lateral);
            Vector3 fwd = rot * Vector3.forward, right = rot * Vector3.right;
            rot = Quaternion.LookRotation(fwd, (Vector3.up - right * s).normalized);
        }

        /// <summary>Is one of the stage's own painted lines already here?</summary>
        static bool LineNear(Vector3 p)
        {
            foreach (var name in new[] { "StartLine", "FinishLine" })
            {
                var go = GameObject.Find(name);
                if (go == null) continue;
                Vector3 d = go.transform.position - p; d.y = 0f;
                if (d.magnitude < 8f) return true;
            }
            return false;
        }

        /// <summary>A start/finish band across the road at waypoint
        /// <paramref name="i"/>: the scene's own StartLine, copied - same
        /// paint, same size, same height over the tarmac.</summary>
        static void PaintLine(TrackPath tp, int i, string name)
        {
            var src = GameObject.Find("StartLine");
            if (src == null) return;
            var go = Object.Instantiate(src, src.transform.parent);
            go.name = name;
            go.isStatic = false;
            float lift = src.transform.position.y - tp.GetPoint(tp.NearestIndex(src.transform.position)).y;
            var mf = go.GetComponent<MeshFilter>();
            if (tp.HasBank && mf != null && mf.sharedMesh != null && mf.sharedMesh.vertexCount == 6)
            {
                // A BANKED ROAD's band (PSXRacingBuilder.Bank: the builder lays
                // the scene's own over the road's cross-section, in a frame
                // turned only about the vertical): the same three columns,
                // re-laid over the cross-section HERE.
                Vector3 fwd = tp.GetTangent(i); fwd.y = 0f;
                if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
                go.transform.SetPositionAndRotation(
                    tp.GetPoint(i) + Vector3.up * Mathf.Clamp(lift, 0.05f, 0.3f),
                    Quaternion.LookRotation(fwd.normalized, Vector3.up));
                var v = mf.sharedMesh.vertices;
                for (int k = 0; k < v.Length; k++)
                    v[k].y = v[k].x * tp.CrossSlopeRight(i, v[k].x);
                var m = Object.Instantiate(mf.sharedMesh);
                m.vertices = v;
                m.RecalculateNormals();
                m.RecalculateBounds();
                mf.sharedMesh = m;
                return;
            }
            go.transform.SetPositionAndRotation(
                tp.GetPoint(i) + Vector3.up * Mathf.Clamp(lift, 0.05f, 0.3f),
                Quaternion.LookRotation(Vector3.down, tp.GetTangent(i)));
        }

        public void StageReversedGrid(TrackPath path) =>
            StageReversedGrid(path, ReversedStartIndex(path));

        /// <summary>
        /// WHERE THE REVERSED RACE STARTS, as a waypoint index.
        ///
        /// A loop starts where it always did: waypoint 0 does not move, and the
        /// start line is a painted band that does not care which way you cross
        /// it.
        ///
        /// A ROUTE WITH ENDS STARTS AT ITS OLD FINISH, and getting this wrong
        /// is not cosmetic. Measuring the grid back from index 0 instead —
        /// which is the far end of the SHUTDOWN, several hundred metres past
        /// where the forward race ever stopped — makes the whole shutdown raced
        /// distance while RemapReversedFinish simultaneously pushes the finish
        /// out to the flip of the old start line. Blue Ridge II came out 280 m
        /// (4.1%) longer than the catalog says it is, and the catalog figure is
        /// what the pre-race fuel gate spends: a stage has no pumps, and
        /// LifeRules.RequiredFuelPct carries no margin over the quoted
        /// distance, so the game would let a car onto a mountain it runs dry
        /// 280 m short of the end of. Anchoring here instead makes the reversed
        /// race old-finish-line to old-start-line — exactly the metres the
        /// catalog already quotes — and turns the forward shutdown back into
        /// what the comment on RemapReversedFinish always claimed it was: the
        /// lead-in.
        ///
        /// MUST be read BEFORE RemapReversedFinish overwrites finishIndex.
        /// </summary>
        public static int ReversedStartIndex(TrackPath path)
        {
            if (path == null || !path.HasEnds || path.finishIndex <= 0) return 0;
            return Mathf.Clamp(path.Count - 1 - path.finishIndex, 1, path.Count - 1);
        }

        public void StageReversedGrid(TrackPath path, int datum)
        {
            if (path == null || path.Count < 2) return;

            // Grid order is the builder's: the AI take the front rows in the
            // order the opponent list addresses them, and the player starts at
            // the back. aiCars is that order already — it is the contract with
            // OpponentSpecIds — so the field is simply that list with the
            // player appended.
            var field = new List<CarController>(aiCars);
            if (playerCar != null) field.Add(playerCar);

            for (int slot = 0; slot < field.Count; slot++)
            {
                var car = field[slot];
                if (car == null) continue;

                // Two abreast (RaceField): the player's slot is the last.
                float back = GridFrontM + RaceField.Row(slot) * GridRowM;
                // NARROWER ON A STAGE, exactly as the builder is. A stage road
                // is 8.5-9.5 m where a circuit is 12, and Beech Gap's tarmac is
                // 4.25 m from the crown: at the circuit's 2.6 m the outer wheels
                // of two of the four cars start out on the shoulder.
                float half = path.HasEnds ? GridLateralStageM : GridLateralM;
                // And never past the lane centre - the builder's own rule
                // (real-width roads: 6.1-6.7 m, the two lanes).
                half = Mathf.Min(half, path.roadWidth * 0.25f);
                float lateral = RaceField.Side(slot) * half;

                PointAlong(path, datum, back,
                           out Vector3 centre, out Vector3 fwd, out Vector3 right);

                // TeleportTo, not ResetTo: nothing has stepped yet, and
                // ResetTo's ride-height lift would stack on the grid's own.
                // Not a bare transform write either — the player's is the one
                // INTERPOLATED body in the field, and it paints its own baked
                // pose back over anything written from outside a physics step.
                // See CarController.TeleportTo.
                Vector3 gpos = centre + right * lateral + Vector3.up * GridLiftM;
                Quaternion grot = Quaternion.LookRotation(fwd, Vector3.up);
                SeatOnBank(path, path.NearestIndex(centre), lateral, ref gpos, ref grot);
                car.TeleportTo(gpos, grot);

                // The AI caches its path index in Start, and Start has no
                // defined order against RaceManager's. One that already ran is
                // holding an index it took while standing on the FORWARD grid,
                // and it only ever refines that hint within a 25-waypoint
                // window afterwards — so a stale one never finds its way back.
                car.GetComponent<AIDriver>()?.ReseedPath();
            }

            // P0 (owner 11-23, PC61, TryonSprintRev in NoDa: "Charlotte levels aren't loading, falling
            // through ground"): in the city the ground under the grid was built for the FORWARD grid
            // (CityMode.SetupRace: the ring round the player, then the course queued from the forward
            // start), and a reversed city route's grid stands at the old finish, 6 km away - its tiles
            // the LAST of the course preload. Physics stepped through the 4-5 s of loading with nothing
            // under the field, and the cars fell through the city during the countdown. The tiles under
            // the restaged grid are built NOW, before anything steps (as SetupRace does for its own).
            var world = PSXRacing.City.CityWorld.Active;
            if (world != null && world.Map != null)
                foreach (var car in field)
                    if (car != null) world.EnsureRing(car.transform.position, car == playerCar ? 1 : 0);
        }

        /// <summary>
        /// A point <paramref name="back"/> metres BEHIND the start of the
        /// reversed path, with the direction of travel there.
        ///
        /// On a LOOP that is a walk backwards round the list from waypoint 0,
        /// which is what the builder does. On a route with ENDS there is
        /// nothing behind waypoint 0 but the end of the road, so the grid is
        /// laid the other way — measured FORWARD from the end, deepest row
        /// nearest it — and the start line is wherever the front row lands.
        /// A mountain stage reversed is a descent that begins at the summit,
        /// and a summit has no lead-in.
        ///
        /// Interpolated between waypoints rather than snapped to one: rows are
        /// 6.5 m apart and waypoints 4, so rounding would put two of the four
        /// rows on top of each other. The tangent is FLATTENED, matching the
        /// builder's Cross(right, up) — a car on a 12% climb should sit level
        /// on its wheels, not pitched to the gradient with its nose in the
        /// tarmac.
        /// </summary>
        static void PointAlong(TrackPath path, int datum, float back,
                               out Vector3 centre, out Vector3 fwd, out Vector3 right)
        {
            int n = path.Count;

            // ONE EXPRESSION FOR BOTH KINDS OF VENUE, now that the datum says
            // where the start is: the grid is always `back` metres before it.
            // On a loop the datum is 0 and this goes negative, which Wrap turns
            // into the last few waypoints — the same walk backwards round the
            // list the builder does. On a route with ends the datum is the old
            // finish line and there are hundreds of metres of former shutdown
            // behind it to stand the field on.
            float fIdx = datum - back / path.spacing;
            if (path.HasEnds) fIdx = Mathf.Clamp(fIdx, 0f, n - 1.001f);

            int i0 = Mathf.FloorToInt(fIdx);
            float frac = fIdx - i0;
            int a = path.Wrap(i0), b = path.Wrap(i0 + 1);

            centre = Vector3.Lerp(path.GetPoint(a), path.GetPoint(b), frac);

            fwd = path.GetTangent(a);
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
            right = Vector3.Cross(Vector3.up, fwd);
        }

        /// <summary>
        /// Move the FINISH to the other end of a reversed stage.
        ///
        /// A circuit is decided by laps and keeps finishIndex at -1, so this is
        /// only ever about a route with ends. There the race is decided by
        /// reaching an INDEX, and ReverseInPlace flips the points without
        /// touching that number — so a reversed stage was still finishing the
        /// same count of waypoints from the start, which after the flip is a
        /// piece of road in the middle of the mountain.
        ///
        /// The mapping is the flip's own: index i becomes n-1-i. A forward
        /// stage is lead-in, start line, road, finish, shutdown; reversed, the
        /// shutdown becomes the lead-in and the OLD START LINE becomes the
        /// finish. So the new finish is the flip of the old start line, not the
        /// flip of the old finish.
        /// </summary>
        public static void RemapReversedFinish(TrackPath path, TrackCatalog.TrackDef venue)
        {
            if (path == null || !path.HasEnds || path.finishIndex <= 0) return;
            int n = path.Count;
            int startLine = Mathf.RoundToInt(venue.stageStartLineM / TrackCatalog.Spacing);
            path.finishIndex = Mathf.Clamp(n - 1 - startLine, 1, n - 1);
        }

        static readonly string[] Empty = new string[0];
        static string[] Split(string joined) =>
            string.IsNullOrEmpty(joined) ? Empty : joined.Split(';');

    }
}
