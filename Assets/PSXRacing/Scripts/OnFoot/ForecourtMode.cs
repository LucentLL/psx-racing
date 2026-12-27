using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace PSXRacing.OnFoot
{
    /// <summary>
    /// Getting out of the car at the pumps, and everything that follows from
    /// it: filling the tank by hand, walking into the shop, and getting back
    /// in.
    ///
    /// Fuelling used to be a control you held from the driver's seat, which
    /// worked and read as a menu. It is now the thing it actually is — you stop,
    /// you shut the engine off, you get out, and the exhaust ticks while you
    /// stand there. The ceremony is not decoration: it is the reason the
    /// forecourt is a place rather than a trigger volume, and it is what makes
    /// the shop worth putting a door on.
    ///
    /// The first-person kit is exactly the one the walk-in garage uses —
    /// <see cref="FirstPersonWalk"/>, <see cref="FootInteractor"/>,
    /// <see cref="FootTarget"/>, <see cref="FootScreen"/>,
    /// <see cref="FootTouchPanel"/>. That is why those five stopped being
    /// called Garage-anything: a garage was simply the first room they were
    /// asked to stand in.
    ///
    /// The RACE CAMERA is borrowed rather than replaced. It carries
    /// PSXCameraOutput — the render texture, the dither blit, the whole
    /// picture — so a second camera would mean a second framebuffer and a HUD
    /// pointing at the wrong one. ChaseCamera is switched off, the camera is
    /// parented to the walker's head, and both are handed back on the way in.
    /// </summary>
    public class ForecourtMode : MonoBehaviour
    {
        [Header("Wired by the scene builder")]
        public CarController playerCar;
        public Camera raceCamera;
        public ChaseCamera chase;
        public PlayerCarInput carInput;
        public EngineAudio engine;

        /// <summary>
        /// Getting out is allowed ANYWHERE the car can stop, not only at a
        /// pump with a thirsty tank. Set by the town's builder and nobody
        /// else: a circuit mid-race is not a place to go for a walk, but the
        /// town is made of doors, and "I can't get out of the car at the
        /// Pizzeria" was reported in exactly those words.
        ///
        /// The pump keeps its own key (USE) and its own priority; this rides
        /// the SECOND verb — E, pad-west, the same second button the walk-in
        /// scenes use — so stopping at a venue never makes one press mean two
        /// things.
        /// </summary>
        public bool anywhereInTown;

        /// <summary>What the on-foot header calls a filling station, and
        /// whether there is a header, with the wallet and the date. The
        /// forecourt's race HUD already prints the fuel and the lap; on your
        /// own street there is no race and the header is the walk-in garage's.
        /// That map has many places on it: NamePlace.</summary>
        public string footPlace = "FORECOURT";
        public bool footWallet;

        /// <summary>The names on this map; made when the player first stands on it.</summary>
        Town.TownPlaces places;
        Vector3 namedAt;
        /// <summary>A step or two: nearer than this the place is still the same.</summary>
        const float NameAgainM = 1.5f;

        /// <summary>The header says where he stands, looked up again only when he has moved on.</summary>
        void NamePlace()
        {
            if (!footWallet || walker == null || screen == null) return;
            Vector3 at = walker.transform.position;
            if (places != null && (at - namedAt).sqrMagnitude < NameAgainM * NameAgainM) return;
            if (places == null)
            {
                var city = City.CityMode.Instance;
                places = new Town.TownPlaces(FindAnyObjectByType<Town.TownWorld>(), city != null ? city.VenueName : footPlace, footPlace);
            }
            namedAt = at;
            screen.place = places.At(at);
        }

        public static ForecourtMode Instance { get; private set; }
        /// <summary>The on-foot header, once the rig exists - for GarageWorld's
        /// toasts when it stands in the same street.</summary>
        public FootScreen Screen => screen;

        /// <summary>Asked before the walker gets back in: a reason not to (the
        /// car is up on the lift), or null. Set by whoever owns the place the
        /// car is parked in; cleared on every scene load.</summary>
        public static System.Func<string> GetInRefusal;
        /// <summary>Lets the place the car is parked in say more about it than
        /// YOUR CAR / GET IN - at home, its name, its condition and INSPECT IT.
        /// Called after the defaults are written.</summary>
        public static System.Action<FootTarget> DecorateCarTarget;

        /// <summary>What stopping HERE means, on a map where he cannot get out anywhere he likes (Charlotte): the errand he is on
        /// (Town.CityVisit) offers the door at the seller's and nowhere else.</summary>
        public struct OutOffer
        {
            /// <summary>The door opens here.</summary>
            public bool offered;
            /// <summary>What the press does, after the key's name; or, not offered, what he has to do first.</summary>
            public string line;
            /// <summary>Something else than getting out (the keys go back to the seller).</summary>
            public System.Action instead;
        }
        /// <summary>Asked every frame the car stands. Cleared on every scene load.</summary>
        public static System.Func<CarController, OutOffer> OfferHere;

        /// <summary>True when a stopped car could be got out of right here,
        /// right now. The HUD reads it to hand the touch ACTION button over
        /// when no pump, venue or order window is claiming it.</summary>
        public static bool OfferGetOut { get; private set; }
        /// <summary>What the phone's one button says for it.</summary>
        public static string OfferWord { get; private set; } = "GET OUT";

        /// <summary>Stopped at a pump with a tank that wants fuel: the touch
        /// ACTION button is FUEL, and pressing it gets you out at the nozzle.
        /// The HUD used to show FUEL only when the PUMP had a prompt - and the
        /// pump says nothing until someone is standing at it - so from the
        /// driver's seat a phone was told "TAP FUEL (TOP RIGHT)" with no button
        /// there to tap.</summary>
        public static bool OfferFuel { get; private set; }

        /// <summary>True from the moment the driver's door shuts behind them to
        /// the moment it shuts in front of them. Read by the HUD and by
        /// StuckRecovery, both of which have nothing useful to say about a car
        /// with nobody in it.</summary>
        public static bool OnFoot { get; private set; }

        /// <summary>The IN-CAR line — what to press, and why you would. The
        /// fuelling numbers are <see cref="GasPump"/>'s; this is only the
        /// invitation.</summary>
        public static string Prompt { get; private set; }

        /// <summary>Below this the car counts as stopped. Same threshold the
        /// pump uses, and for the same reason: you cannot open a door at
        /// speed.</summary>
        const float StopKmh = 4.5f;

        enum Phase { InCar, GettingOut, Afoot, GettingIn }
        Phase phase = Phase.InCar;

        // the rig
        GameObject walker;
        Transform head;
        FirstPersonWalk walk;
        FootInteractor interactor;
        FootScreen screen;
        FootTouchPanel touchPanel;
        StoreScreen store;

        FootTarget storeTarget, carTarget;
        CarPartsFoot parts;
        /// <summary>One prompt per pump in the scene. A single moving one sat
        /// on whichever fuelling volume claimed the car, and an island's
        /// volumes overlap (pumps 2 m apart, volumes 7 m wide), so the claim
        /// was often the pump next to the one the player walked up to. Every
        /// pump offers FILL UP; whichever you use fills the car that is parked
        /// at the island.</summary>
        readonly System.Collections.Generic.List<FootTarget> pumpTargets =
            new System.Collections.Generic.List<FootTarget>();
        Transform camHome;
        AudioSource carAudio;
        float engineVolume = 1f;
        bool drivingPanelWasVisible;

        void Awake()
        {
            Instance = this;
            ClearStatics();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>
        /// NOBODY IS ON FOOT IN A SCENE THAT HAS JUST LOADED.
        ///
        /// Awake was the only reset these three had, which meant they were only
        /// reset in a scene that HAS a ForecourtMode — and the walk-up doors do
        /// not use one. TownWorld's doors go through TownExit.GoHome, which is a
        /// LoadScene from a player who is standing up, so OnFoot went true in
        /// the town and stayed true through the front end and into Charlotte,
        /// which has a RaceHUD, a GaugeCluster, a CockpitView, a StuckRecovery
        /// and a TouchControls and no forecourt to tell any of them otherwise.
        /// Every one of the five reads this flag: the HUD blanks its lap, time
        /// and fuel, the cluster switches both dials and the gear panel off, the
        /// cabin disappears, the stuck watchdog goes dead, and the driving
        /// controls refuse to reveal themselves on a phone. A whole city with no
        /// instruments, from a boolean left true two scenes ago.
        ///
        /// Hooked to sceneLoaded rather than added to the four call sites: this
        /// is a flag about a rig that cannot survive a scene load, so the scene
        /// load is where it belongs. sceneLoaded runs after the new scene's
        /// Awakes, so a forecourt that has just cleared them agrees.
        /// </summary>
        static void ClearStatics()
        {
            OnFoot = false;
            Prompt = null;
            OfferGetOut = false;
            OfferFuel = false;
            GetInRefusal = null;
            DecorateCarTarget = null;
            OfferHere = null;
            WalkerInTraffic.Gone();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void HookSceneLoads()
        {
            ClearStatics();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ClearStatics();

        void Start()
        {
            if (playerCar != null)
            {
                carAudio = playerCar.gameObject.AddComponent<AudioSource>();
                carAudio.playOnAwake = false;
                carAudio.spatialBlend = 1f;
                carAudio.rolloffMode = AudioRolloffMode.Linear;
                carAudio.maxDistance = 40f;
                SoundMix.Route(carAudio);
            }
            if (engine != null) engineVolume = engine.masterVolume;
        }

        void Update()
        {
            if (phase == Phase.InCar) TickInCar();
            else if (phase == Phase.Afoot) TickAfoot();
        }

        // ------------------------------------------------------------------
        //  in the car
        // ------------------------------------------------------------------
        void TickInCar()
        {
            Prompt = null;
            OfferGetOut = false;
            OfferFuel = false;
            if (playerCar == null || PauseMenu.IsOpen) return;
            // Not on the grid and not after the flag — the two windows where the
            // player does not have the car.
            if (carInput != null && !carInput.inputEnabled) return;

            bool stopped = Mathf.Abs(playerCar.speedKmh) <= StopKmh;

            // ---- the pump, exactly as it has always worked ----
            if (GasPump.AtPump)
            {
                var tank = playerCar.GetComponent<FuelTank>();
                // A full car crossing its own forecourt every lap does not need
                // to be asked whether it wants fuel — but in town it can still
                // be got out of, below.
                bool wantsFuel = tank == null || tank.percent < 99.5f;
                if (wantsFuel)
                {
                    if (!stopped)
                    {
                        Prompt = "PUMP — STOP TO FILL UP";
                        return;
                    }
                    Prompt = UseControlName() + " TO GET OUT AND FUEL";
                    OfferFuel = true;
                    if (UsePressed() || (anywhereInTown && OutPressed()))
                        StartCoroutine(GetOut());
                    return;
                }
            }

            // ---- anywhere in town ----
            if (!stopped) return;
            if (!anywhereInTown) { PlaceOffer(); return; }

            OfferGetOut = true;
            OfferWord = "GET OUT";
            // The centre banner belongs to whichever venue is claiming the
            // stopped car; this line only speaks when nothing else is, so the
            // player is never shown two prompts fighting over one slot.
            if (!Town.TownVenue.AtVenue && !DriveThru.AtBay)
                Prompt = OutControlName() + " — GET OUT AND WALK";
            if (OutPressed()) StartCoroutine(GetOut());
        }

        /// <summary>The city's errand: the door, or what else that press does here.</summary>
        void PlaceOffer()
        {
            if (OfferHere == null) return;
            var o = OfferHere(playerCar);
            if (!o.offered) { Prompt = o.line; return; }
            OfferGetOut = true;
            OfferWord = o.instead != null ? "KEYS BACK" : "GET OUT";
            if (!DriveThru.AtBay) Prompt = OutControlName() + " — " + o.line;
            if (!OutPressed()) return;
            if (o.instead != null) o.instead();
            else StartCoroutine(GetOut());
        }

        /// <summary>The SECOND verb, in the car: E, pad-west — the same pair
        /// the walk-in scenes use for their second action — plus the touch
        /// ACTION button when no pump, venue or order window has claimed it
        /// (a phone has one contextual button, and whoever is prompting owns
        /// it).</summary>
        bool OutPressed()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.eKey.wasPressedThisFrame) return true;
            var pad = Gamepad.current;
            if (pad != null && pad.buttonWest.wasPressedThisFrame) return true;
            var touch = TouchControls.Instance;
            return touch != null && touch.Visible && touch.ActionPressed &&
                   !Town.TownVenue.AtVenue && !DriveThru.AtBay && !GasPump.AtPump;
        }

        static string OutControlName()
        {
            if (TouchControls.Instance != null && TouchControls.Instance.Visible)
                return "TAP ACTION";
            return Gamepad.current != null ? "PRESS SQUARE / X" : "PRESS E";
        }

        // ------------------------------------------------------------------
        //  on foot
        // ------------------------------------------------------------------
        void TickAfoot()
        {
            NamePlace();
            WalkerInTraffic.Tick(walker);
            if ((store != null && store.IsOpen) ||
                (counterStore != null && counterStore.IsOpen))
            { GasPump.WalkerAtNozzle = false; return; }

            // The pump fills only for somebody standing at it. GasPump keeps the
            // whole transaction — wallet, tank, save — so that there is one
            // implementation of buying fuel and not two.
            GasPump.WalkerAtNozzle = interactor != null && interactor.Current != null &&
                                     pumpTargets.Contains(interactor.Current);
            Flap();

            RefreshLabels();
        }

        void RefreshLabels()
        {
            var tank = playerCar != null ? playerCar.GetComponent<FuelTank>() : null;

            foreach (var pumpTarget in pumpTargets)
            {
                if (pumpTarget == null) continue;
                // A PROMPT YOU PRESS (owner, 2026-09-26: "I should be prompted
                // when looking at the gas pump"). It used to have no action, so
                // a phone's USE button never appeared at it and the only way to
                // fill was a hold on a driving-panel button that is hidden on
                // foot. FILL UP latches the nozzle on (GasPump.FillLatched) until
                // the tank is full or you press STOP; F / pad-south still fill
                // while held.
                bool full = tank == null || tank.percent >= 99.5f;
                pumpTarget.title = "FUEL PUMP";
                pumpTarget.detail = tank == null ? ""
                    : GasPump.Fuelling || GasPump.FillLatched ? (GasPump.Prompt ?? "Fuelling...")
                    : full ? (GasPump.Prompt ?? "The tank is full.")
                    : GasPump.Prompt ?? "Tank " + Mathf.FloorToInt(tank.percent) + "%";
                pumpTarget.action = full ? "" : GasPump.FillLatched ? "STOP FUELLING" : "FILL UP";
                pumpTarget.verb = full ? "" : GasPump.FillLatched ? "STOP" : "FILL";
            }

            if (carTarget != null)
            {
                carTarget.title = "YOUR CAR";
                carTarget.detail = tank == null ? ""
                    : "Tank " + Mathf.FloorToInt(tank.percent) + "%";
                carTarget.action = "GET IN AND DRIVE";
                // The button word, beside the sentence it belongs to, the way
                // every registrar writes it; see FootTarget.verb.
                carTarget.verb = "GET IN";
                DecorateCarTarget?.Invoke(carTarget);
            }

            // carparts: on foot at the player's OWN car (the driveway, the town,
            // a meet's lot), a target per hood, trunk and door; the hood's
            // second verb is the car's (INSPECT IT at home)
            if (OnFoot && playerCar != null)
            {
                var cb = playerCar.GetComponent<CarBody>();
                parts = cb != null ? CarPartsFoot.Attach(playerCar.transform, cb.bodyFilter, cb.Def) : null;
                if (parts != null) CarEngineBay.Preload(cb.bodyFilter, cb.Def);   // ready before the hood can move
                if (parts != null && parts.HoodTarget != null && carTarget != null)
                {
                    parts.HoodTarget.action2 = carTarget.action2;
                    parts.HoodTarget.onUse2 = carTarget.onUse2;
                }
            }

            if (storeTarget != null)
            {
                storeTarget.title = StationBrand.Name;
                storeTarget.detail = "Coffee, food, and somewhere to stand out of the rain.";
                storeTarget.action = "GO INSIDE";
                storeTarget.verb = "ENTER";
            }
        }

        // ------------------------------------------------------------------
        //  the ceremony
        // ------------------------------------------------------------------
        /// <summary>
        /// Out of the car, asked for by SOMETHING ELSE'S button.
        ///
        /// A phone has one contextual button, and <see cref="OutPressed"/>
        /// hands it to whichever venue, pump or order window is claiming the
        /// stopped car — which is right until the thing the player came for is
        /// through the venue's door. Tony's is that case: the shift is taken at
        /// the counter now, so a touch player parked outside with the venue
        /// holding the button could not get out, and the delivery job was
        /// unreachable on a phone. Returns false if there is nothing to get out
        /// of, so a caller can fall back to whatever it would have done.
        /// </summary>
        public static bool RequestGetOut()
        {
            if (!OfferGetOut || OnFoot) return false;
            var m = FindFirstObjectByType<ForecourtMode>();
            if (m == null || m.playerCar == null || m.phase != Phase.InCar) return false;
            m.StartCoroutine(m.GetOut());
            return true;
        }

        /// <summary>
        /// Out of the car. Engine off first, because everything else is a
        /// consequence of it: the exhaust only ticks once it has stopped
        /// burning, and the door only opens once the car is parked.
        /// </summary>
        IEnumerator GetOut()
        {
            phase = Phase.GettingOut;
            Prompt = null;
            OfferGetOut = false;

            if (carInput != null) carInput.inputEnabled = false;
            playerCar.throttleInput = 0f;
            playerCar.brakeInput = 0f;
            playerCar.handbrakeInput = true;
            // Key off: nobody is in it now (lamps off - CarLights.LitNow).
            playerCar.Unattended = true;

            if (engine != null)
            {
                engine.PlayShutdown();
                // The shutdown sample rides its own one-shot source; masterVolume
                // scales the running band loops. Silencing them here is what
                // makes "off" mean off rather than "idling quietly".
                engine.masterVolume = 0f;
            }
            Play(PackSounds.Live ? PackSounds.One("cooling") ?? FootAudio.Crackle : FootAudio.Crackle, 0.55f);

            yield return new WaitForSeconds(0.6f);
            Play(PackSounds.Door(playerCar, true) ?? FootAudio.DoorOpen, 0.9f);
            yield return new WaitForSeconds(0.55f);
            Play(PackSounds.Door(playerCar, false) ?? FootAudio.DoorClose, 1f);
            yield return new WaitForSeconds(0.25f);

            EnsureRig();
            PlaceTargets();
            PlaceWalker();
            TakeCamera();
            SetDrivingPanel(false);
            walker.SetActive(true);
            NamePlace();
            if (screen != null) screen.show = true;
            OnFoot = true;
            phase = Phase.Afoot;
            RefreshLabels();
        }

        /// <summary>
        /// Start the scene ALREADY on foot, at <paramref name="at"/> - walking
        /// into your own house from the menu. No ceremony: nobody got out of
        /// anything. The car (when there is one) is parked, handbrake on,
        /// engine silent, exactly as if the player had got out and shut it off.
        /// </summary>
        public void BeginAfoot(Vector3 at, Quaternion facing)
        {
            if (phase != Phase.InCar) return;
            if (carInput != null) carInput.inputEnabled = false;
            if (playerCar != null)
            {
                playerCar.throttleInput = 0f;
                playerCar.brakeInput = 0f;
                playerCar.handbrakeInput = true;
                playerCar.Unattended = true;
            }
            if (engine != null) engine.masterVolume = 0f;
            EnsureRig();
            PlaceTargets();
            walker.transform.SetPositionAndRotation(at, facing);
            TakeCamera();
            SetDrivingPanel(false);
            walker.SetActive(true);
            NamePlace();
            if (screen != null) screen.show = true;
            OnFoot = true;
            Prompt = null;
            OfferGetOut = false;
            phase = Phase.Afoot;
            RefreshLabels();
        }

        /// <summary>Rewrite the walker's prompts - the car's line changes when
        /// something at home (the lift) changes it.</summary>
        public void Relabel() { if (phase == Phase.Afoot) RefreshLabels(); screen?.Invalidate(); }

        /// <summary>Back in. The view returns first so the press feels
        /// answered; the doors and the starter play over the top of it, which
        /// is the order they happen in when you actually get into a car.
        /// </summary>
        IEnumerator GetIn()
        {
            phase = Phase.GettingIn;
            // carparts: the walker's part targets go with the walker
            if (playerCar != null) CarPartsFoot.Detach(playerCar.transform);
            parts = null;
            GasPump.WalkerAtNozzle = false;
            Flap();
            OnFoot = false;
            WalkerInTraffic.Gone();

            if (screen != null) screen.show = false;
            if (walker != null) walker.SetActive(false);
            ReleaseCamera();
            SetDrivingPanel(drivingPanelWasVisible);

            Play(PackSounds.Door(playerCar, true) ?? FootAudio.DoorOpen, 0.9f);
            yield return new WaitForSeconds(0.5f);
            Play(PackSounds.Door(playerCar, false) ?? FootAudio.DoorClose, 1f);
            yield return new WaitForSeconds(0.35f);

            // Key on.
            playerCar.Unattended = false;
            if (engine != null)
            {
                engine.masterVolume = engineVolume;
                engine.PlayStartup();
            }
            yield return new WaitForSeconds(0.55f);

            playerCar.handbrakeInput = false;
            if (carInput != null) carInput.inputEnabled = true;
            phase = Phase.InCar;
        }

        /// <summary>In the driver's seat, now, with no walk to the door: behind a dark screen the car under him is about to be
        /// another one (the seller's, for the test drive: Town.CityVisit).</summary>
        public void SeatNow()
        {
            if (phase != Phase.Afoot) return;
            if (playerCar != null) CarPartsFoot.Detach(playerCar.transform);
            parts = null;
            GasPump.WalkerAtNozzle = false;
            Flap();
            OnFoot = false;
            WalkerInTraffic.Gone();
            if (screen != null) screen.show = false;
            if (walker != null) walker.SetActive(false);
            ReleaseCamera();
            SetDrivingPanel(drivingPanelWasVisible);
            playerCar.Unattended = false;
            playerCar.handbrakeInput = false;
            if (engine != null) { engine.masterVolume = engineVolume; engine.PlayStartup(); }
            if (carInput != null) carInput.inputEnabled = true;
            phase = Phase.InCar;
        }

        /// <summary>The walker stands still while a page is up over him, or walks on.</summary>
        public void Hold(bool still)
        {
            if (walk != null) walk.enabled = !still;
            if (interactor != null) interactor.enabled = !still;
            if (screen != null) { screen.show = !still && phase == Phase.Afoot; screen.Invalidate(); }
        }

        /// <summary>(sounds-1224) The filler flap: let go when the nozzle first runs, pushed shut on leaving the pump.</summary>
        void Flap()
        {
            bool open = flapOpen ? GasPump.WalkerAtNozzle : GasPump.WalkerAtNozzle && GasPump.Fuelling;
            if (open == flapOpen) return;
            flapOpen = open;
            if (PackSounds.Live) Play(PackSounds.Pick(open ? "flap_open" : "flap_shut"), 0.8f);
        }
        bool flapOpen;

        void Play(AudioClip clip, float volume)
        {
            if (carAudio == null || clip == null) return;
            carAudio.PlayOneShot(clip, volume * AudioPrefs.Effects);
        }

        // ------------------------------------------------------------------
        //  the rig
        // ------------------------------------------------------------------
        void EnsureRig()
        {
            if (walker != null) return;

            walker = new GameObject("Walker");
            var body = walker.AddComponent<CharacterController>();
            body.height = 1.75f;
            body.radius = 0.3f;
            body.center = new Vector3(0f, 0.9f, 0f);
            body.slopeLimit = 55f;
            // Low, for the same reason the garage's is: a car's collider starts
            // about 22 cm off the ground and the default step height walks you
            // onto the bonnet.
            body.stepOffset = 0.15f;

            var headGO = new GameObject("Head");
            headGO.transform.SetParent(walker.transform, false);
            headGO.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            head = headGO.transform;

            walk = walker.AddComponent<FirstPersonWalk>();
            walk.head = head;

            interactor = walker.AddComponent<FootInteractor>();
            interactor.eye = head;

            var ui = new GameObject("ForecourtUI");
            ui.transform.SetParent(transform, false);
            touchPanel = ui.AddComponent<FootTouchPanel>();
            touchPanel.walker = walk;
            touchPanel.interactor = interactor;
            // THIS ONE HAS A CAR TO GET BACK INTO, and it is the only kind that
            // does. GetIn deactivates the WALKER, and this panel is not on the
            // walker — it hangs off the systems object beside StoreScreen so it
            // survives between visits — so without being told, it went on
            // drawing a USE button over the throttle pedal and a walk stick over
            // the steering wheel for the rest of the session.
            touchPanel.ownedByCar = true;

            screen = ui.AddComponent<FootScreen>();
            screen.interactor = interactor;
            screen.walker = walk;
            screen.panel = touchPanel;
            screen.place = footPlace;
            // The race HUD is already printing the lap, the position and the
            // fuel bar. A second header quoting the wallet and the date over
            // the top of it would be two games talking at once - except at
            // home, where there is no race and the header is the house's.
            screen.showWallet = footWallet;
            screen.show = false;

            if (anywhereInTown && Edition.HasCareer) PhoneInHand.Give(ui, walk, interactor, screen, touchPanel, playerCar);

            store = ui.AddComponent<StoreScreen>();
            store.onClosed = () => { if (walk != null) walk.enabled = true; };

            BuildTargets();
            walker.SetActive(false);
        }

        void BuildTargets()
        {
            // The pumps' prompts and the shop door's are hung on every get-out
            // (PlaceTargets): the pumps and doors near the car are not the same
            // ones twice in a city that streams its stations.
            carTarget = MakeTarget(playerCar != null ? playerCar.transform : null, "CarTarget", 3.6f);

            if (carTarget != null) carTarget.onUse = () =>
            {
                if (phase != Phase.Afoot) return;
                string no = GetInRefusal?.Invoke();
                if (no != null) { screen?.Toast(no); return; }
                StartCoroutine(GetIn());
            };
        }

        /// <summary>
        /// THE SHOP DOOR NEAREST WHERE YOU ARE, EVERY TIME. The targets were
        /// hung once, on the first get-out of the session, nearest the car
        /// then - so at any other forecourt the door prompt was on the first
        /// one's door. And THE PUMPS' PROMPTS, rebuilt every get-out (city fuel
        /// r1): one on every pump standing near the car, from
        /// <see cref="GasPump.All"/>. Charlotte's stations stand up and go with
        /// their tiles, so a list hung once at the first get-out held pumps
        /// long gone and none of the station the car is at now. A prompt (or
        /// the door's) whose pump went with its tile was destroyed with it;
        /// it is simply made again.
        /// </summary>
        void PlaceTargets()
        {
            RebuildPumpTargets();
            // The CITY edition has no career, so the shop is a building, not a
            // counter (as the drive-thrus there: DriveThru.Serves): the store
            // menu pays from the career's pocket and feeds its hunger clock.
            // The pumps still fill - free, GasPump.Life - and nothing prompts
            // at the door.
            if (!Edition.HasCareer)
            {
                if (storeTarget != null) { Destroy(storeTarget.gameObject); storeTarget = null; }
                return;
            }
            var door = NearestDoor();
            if (door == null) return;
            if (storeTarget == null)
            {
                storeTarget = MakeTarget(door, "StoreTarget", 4.2f);
                if (storeTarget != null) storeTarget.onUse = OpenStore;
            }
            if (storeTarget != null)
            {
                storeTarget.transform.SetParent(door, false);
                storeTarget.transform.localPosition = Vector3.zero;
            }
        }

        /// <summary>A pump further than this from the car is another
        /// forecourt's: no prompt on it.</summary>
        const float PumpReachM = 80f;

        /// <summary>A prompt on EVERY pump near the car: see pumpTargets.</summary>
        void RebuildPumpTargets()
        {
            foreach (var t in pumpTargets) if (t != null) Destroy(t.gameObject);
            pumpTargets.Clear();
            Vector3 at = playerCar != null ? playerCar.transform.position : transform.position;
            var pumps = GasPump.All;
            for (int i = 0; i < pumps.Count; i++)
            {
                var gp = pumps[i];
                if (gp == null || (gp.transform.position - at).sqrMagnitude > PumpReachM * PumpReachM) continue;
                var pumpTarget = MakeTarget(gp.transform, "PumpTarget", 2.8f);
                if (pumpTarget == null) continue;
                pumpTargets.Add(pumpTarget);
                // Its anchor is the pump's middle, INSIDE the pump's own solid,
                // and the sight test forgives only the anchor's parent - the
                // fuelling volume, not the pump. The pump itself hid its own
                // prompt from everywhere you could stand. A forecourt has no
                // wall between you and a pump within reach, so no sight test.
                pumpTarget.requireLineOfSight = false;
                pumpTarget.onUse = () =>
                {
                    GasPump.FillLatched = !GasPump.FillLatched;
                    RefreshLabels();
                    screen?.Invalidate();
                };
            }
        }

        /// <summary>The shop door nearest the parked car: the registered
        /// markers (<see cref="StoreDoor"/>), else - a scene built before the
        /// marker had its component - the scene-wide search by name.</summary>
        Transform NearestDoor()
        {
            if (playerCar == null) return null;
            var d = StoreDoor.Nearest(playerCar.transform.position);
            return d != null ? d : NearestNamed(StoreDoor.ObjectName);
        }

        /// <summary>The nearest object with this name to the parked car. The
        /// forecourt has ten pump volumes and one shop; which pump matters is
        /// decided by where the player stopped.</summary>
        Transform NearestNamed(string name)
        {
            if (playerCar == null) return null;
            Transform best = null;
            float bestD = float.MaxValue;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != name) continue;
                float d = (t.position - playerCar.transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = t; }
            }
            return best;
        }

        FootTarget MakeTarget(Transform where, string name, float range)
        {
            if (where == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(where, false);
            var t = go.AddComponent<FootTarget>();
            t.range = range;
            return t;
        }

        /// <summary>Beside the driver's door, facing the car. Left-hand side:
        /// this game's cars are left-hand drive and the shell it is wearing does
        /// not change which side the driver got out of.</summary>
        void PlaceWalker()
        {
            var car = playerCar.transform;
            // The driver's side first, as ever - but only where a person fits.
            // Parked with that door against a pump island, the walker used to
            // be put down ON the island's pump, two metres up, where the pump
            // was out of reach below and the prompt never came. Then the
            // passenger side, behind the car and in front of it: the first spot
            // with a body's room and ground near the car's own level.
            Vector3[] tries =
            {
                -car.right * 1.35f + car.forward * 0.2f,
                car.right * 1.35f + car.forward * 0.2f,
                -car.forward * 3.0f,
                car.forward * 3.0f,
                -car.right * 2.2f,
                car.right * 2.2f,
            };
            float baseY = car.position.y;
            Vector3 at = car.position + tries[0];
            at.y = baseY + 0.4f;
            foreach (var off in tries)
            {
                Vector3 p = car.position + off;
                if (!Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var hit, 5f, ~(1 << 2),
                                     QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y > baseY + 0.6f) continue;   // on top of something
                Vector3 feet = hit.point + Vector3.up * 0.05f;
                bool blocked = Physics.CheckCapsule(feet + Vector3.up * 0.35f, feet + Vector3.up * 1.6f, 0.3f,
                                                    ~(1 << 2), QueryTriggerInteraction.Ignore);
                if (blocked) continue;
                at = feet + Vector3.up * 0.05f;
                break;
            }
            walker.transform.SetPositionAndRotation(
                at, Quaternion.LookRotation(Vector3.ProjectOnPlane(car.position - at, Vector3.up), Vector3.up));
        }

        void TakeCamera()
        {
            if (raceCamera == null) return;
            if (chase != null) chase.enabled = false;
            camHome = raceCamera.transform.parent;
            raceCamera.transform.SetParent(head, false);
            raceCamera.transform.localPosition = Vector3.zero;
            raceCamera.transform.localRotation = Quaternion.identity;
        }

        void ReleaseCamera()
        {
            if (raceCamera == null) return;
            raceCamera.transform.SetParent(camHome, false);
            if (chase != null) chase.enabled = true;
        }

        /// <summary>The wheel and pedals are for somebody sitting down. Hidden
        /// while the player is out, and put back exactly as they were found —
        /// a desktop player never had them and must not be given them.</summary>
        void SetDrivingPanel(bool show)
        {
            var touch = TouchControls.Instance;
            if (touch == null) return;
            if (show == false) drivingPanelWasVisible = touch.Visible;
            touch.SetVisible(show);
        }

        void OpenStore()
        {
            if (store == null) return;
            if (walk != null) walk.enabled = false;
            store.Open();
        }

        StoreScreen counterStore;

        /// <summary>
        /// A DIFFERENT counter, opened from a foot target somewhere in town —
        /// the pizza shop's, today. Its own StoreScreen instance rather than
        /// the station's shop's with the fields swapped, because the station's shop
        /// door and this one can both exist in one scene and the last one
        /// configured would win both.
        /// </summary>
        public void OpenStoreWith(string title, string subtitle, string logPlace,
                                  StoreScreen.Item[] stock)
        {
            if (walker == null) return;   // nobody is on foot
            if (counterStore == null)
            {
                counterStore = gameObject.AddComponent<StoreScreen>();
                counterStore.onClosed = () => { if (walk != null) walk.enabled = true; };
            }
            counterStore.title = title;
            counterStore.subtitle = subtitle;
            counterStore.logPlace = logPlace;
            counterStore.stock = stock;
            if (walk != null) walk.enabled = false;
            counterStore.Open();
        }

        // ------------------------------------------------------------------
        //  controls
        // ------------------------------------------------------------------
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
                return "TAP FUEL (TOP RIGHT)";
            return Gamepad.current != null ? "PRESS X / A" : "PRESS F";
        }

        static string HoldName()
        {
            if (TouchControls.Instance != null && TouchControls.Instance.Visible) return "hold USE";
            return Gamepad.current != null ? "hold X / A" : "hold F";
        }
    }
}
