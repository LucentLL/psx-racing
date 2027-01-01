using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing.OnFoot
{
    /// <summary>
    /// Fills the empty room the scene builder saved with whatever the save file
    /// says the player owns: their cars in the bays, their parts on the rack,
    /// their tools on the board.
    ///
    /// The split is deliberate. The ROOM is baked — walls, floor, lights,
    /// shelving, the door — because none of it depends on the player and
    /// nothing is cheaper than geometry that is already there. The CONTENTS are
    /// spawned here, because a garage that showed four cars in a scene file
    /// would be showing four cars to a player who owns one.
    ///
    /// Every interaction that needs a MENU walks the player back to the
    /// LifeHome screen on the right tab rather than rebuilding that menu in 3D.
    /// The tuning ladder, the fault quotes and the toolbox are hundreds of lines
    /// of rules each; a second implementation of them standing at a workbench
    /// would be a second set of prices to keep in agreement with the first.
    /// What happens IN here is what only makes sense in here — walking up to a
    /// particular car and choosing it because you are looking at it.
    /// </summary>
    public class GarageWorld : MonoBehaviour
    {
        [Header("Wired by the scene builder")]
        /// <summary>Parking spots, nose along each transform's +Z.</summary>
        public Transform[] bays = new Transform[0];
        public Transform partsRack;
        public Transform toolBoard;
        public Transform workbench;
        public Transform exitDoor;
        /// <summary>The garage fridge. Eating at home, without the menu: the
        /// same EatMeal rule the EAT tab runs, standing in front of the thing
        /// the food is actually in.</summary>
        public Transform fridge;
        /// <summary>One aim point over each bed the house has, placed by the
        /// scene builder off the model's own bed_NN objects. Sleeping at the
        /// bed, without the menu — the fridge's rule applied to the other
        /// thing the day is spent on. Three of them, because the house has
        /// three bedrooms and the player is not told which one is theirs.
        /// </summary>
        public Transform[] beds = new Transform[0];
        public FootScreen screen;

        /// <summary>Where spawned crates go — the empty shelf run beside the
        /// rack. PSX materials come from the builder as assets rather than
        /// being made here, so the room and its contents shade identically.
        /// </summary>
        public Transform crateAnchor;
        public Transform toolAnchor;
        public Material crateMaterial;
        public Material toolMaterial;
        /// <summary>The jack, the stands and the lift. Its own material, and a
        /// flat unpainted colour: the tool-board texture stretched up a
        /// three-metre column reads as a concrete pillar, which turned the
        /// first version of this room into a car park.</summary>
        public Material rigMaterial;

        /// <summary>
        /// STANDING IN THE NEIGHBOURHOOD rather than in a scene of its own
        /// (owner, 2026-09-26: the walk-in "shouldn't take me to a different
        /// house and map than when choosing Drive"). The rooms are the same;
        /// what changes is that the car with the keys is a REAL car
        /// (<see cref="liveCar"/>) - you get into it and drive off the drive
        /// rather than loading a scene - so it is not drawn as a shell, the
        /// drive is left clear for it, and every way out banks the visit
        /// through TownExit like any other exit from the street.
        /// </summary>
        public bool embedded;
        public CarController liveCar;

        /// <summary>
        /// One parking spot and everything the room knows about it: whose car
        /// is in it, the two things the player can do to that car, and the gear
        /// that holds it up when it is in the air.
        ///
        /// The shell is kept as ONE transform — body, wheels and the collider
        /// you walk around, all under a single parent — for exactly one reason:
        /// a car goes up as a car. Raising six separate objects by the same
        /// amount is six chances for one of them to be left on the floor.
        /// </summary>
        class BayState
        {
            public Transform bay;
            public OwnedCar car;
            /// <summary>Bay 0: under the roof. The LIFT is bolted to the
            /// garage floor, so it is the only bay that has one — a car on the
            /// drive or out on the grass goes up on stands at most. It used to
            /// be "every occupied bay gets one", which was tolerable while the
            /// other bays were a drive and a kerb nobody walked out to, and is
            /// four red two-post lifts on the front lawn now that the cars the
            /// garage cannot hold stand in the yard.</summary>
            public bool garage;
            /// <summary>The bay holds the LIVE car (embedded): no shell, the
            /// car itself goes up on the lift.</summary>
            public bool live;
            /// <summary>The live car's root height over its bay when it is on
            /// its wheels, taken as it goes up.</summary>
            public float liveBase = 0.35f;
            public FootTarget hook;      // the car itself
            public FootTarget rigHook;   // the jack, or the lift
            public Transform shell;      // body + wheels + collider, as one
            public CarPartsFoot parts;   // carparts: a target per hood, trunk, door (a car with parts only)
            public CarModelDef def;
            public Transform stands;     // four of them, standing on the floor
            public Transform arms;       // lift arms, which ride up with the car
            public float standsHeight, liftHeight;
            /// <summary>Where the shell is, and where it is going. Separate
            /// because the car takes a couple of seconds to get there and the
            /// player is watching it happen.</summary>
            public float height, target;
            /// <summary>Which gear is currently drawn under the car. Held past
            /// the moment the player presses LOWER so the stands do not blink
            /// out from under a car that is still two feet in the air.</summary>
            public Toolbox.Raise drawn = Toolbox.Raise.Ground;
        }

        readonly System.Collections.Generic.List<BayState> bayStates =
            new System.Collections.Generic.List<BayState>();

        /// <summary>Metres per second. A real two-post lift is slower than
        /// this; two seconds is as long as anyone wants to stand and watch.
        /// </summary>
        const float RaiseSpeed = 0.9f;

        FootTarget rackHook, toolHook, benchHook, doorHook, fridgeHook;
        readonly System.Collections.Generic.List<FootTarget> bedHooks =
            new System.Collections.Generic.List<FootTarget>();

        LifeState S => LifeSimManager.State;

        bool built;

        System.Collections.IEnumerator Start()
        {
            // (the engine on the hoist comes in beside the game while the room is still empty)
            HoistLook.Expect(bays.Length > 0 ? bays[0] : null, S);
            // In the street, wait for the arrival to put the car where it is
            // going (the garage, or nowhere) - whether the live car is here
            // decides which bays the others stand in.
            if (embedded)
            {
                float waited = 0f;
                while (!HomeArrival.Settled && waited < 3f)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
            PreviewBuild();
            if (embedded) HookForecourt();
        }

        /// <summary>The header to toast on: this room's own in the walk-in
        /// scene, the forecourt walker's in the street.</summary>
        FootScreen Scr => screen != null ? screen : ForecourtMode.Instance != null ? ForecourtMode.Instance.Screen : null;

        /// <summary>The car with the keys, in the street and drivable.</summary>
        bool LiveHere => embedded && liveCar != null && liveCar.gameObject.activeInHierarchy;

        BayState liveSt;

        /// <summary>
        /// Fill the room.
        ///
        /// Named for the tool that needs it public: AddComponent does not call
        /// Start outside play mode, so a reference shot of this scene would
        /// otherwise be a photograph of an empty garage — the same trap
        /// <see cref="CarLights.PreviewBuild"/> exists to get out of, and the
        /// reason the screenshot pass can say anything about the bays at all.
        /// Idempotent, so the two callers cannot double the contents.
        /// </summary>
        public void PreviewBuild()
        {
            if (built) return;
            built = true;
            BuildCars();
            BuildParts();
            BuildTools();
            BuildFixtures();
            if (Application.isPlaying && bays.Length > 0) HoistLook.Find(bays[0], rigMaterial);   // (LAB "hoistlook")
            RefreshLabels();
        }

        /// <summary>Destroy that works in both modes. Object.Destroy is
        /// deferred to the end of the frame and there are no frames in the
        /// editor, so a collider killed that way outside play mode is still
        /// there when the scene is photographed.</summary>
        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ------------------------------------------------------------------
        //  cars
        // ------------------------------------------------------------------
        void BuildCars()
        {
            // THE CARS THAT ARE AT HOME, IN THE ORDER THEY ARE PARKED — the
            // same list the MY CARS page reads its GARAGE / DRIVEWAY / YARD
            // from (CarWhere.HomeOrder), against bays the builder lays out in
            // that order: the garage, the drive, then the grass. It used to be
            // S.cars by index, which put the starter car under cover for ever
            // and — since a job at a shop started keeping the car — would
            // have stood a car in its bay while the page said it was across
            // town on a ramp.
            var cars = CarWhere.HomeOrder(S);
            // IN THE STREET the car with the keys is the real one, parked in
            // the garage or wherever the player left it, and the drive is its
            // way out - so the others stand on the lawn (bays 2..) and the
            // drive bay (1) is never used. With no live car (the keys are on a
            // car at a shop, or one with no engine) the garage takes a shell
            // as it always did.
            bool live = LiveHere;
            if (live && S.ActiveCar != null) cars.Remove(S.ActiveCar);
            var order = new System.Collections.Generic.List<int>();
            for (int i = 0; i < bays.Length; i++)
                if (!embedded || (i != 1 && !(live && i == 0))) order.Add(i);
            for (int k = 0; k < order.Count; k++)
            {
                int i = order[k];
                var bay = bays[i];
                if (bay == null) continue;

                OwnedCar car = k < cars.Count ? cars[k] : null;
                var st = new BayState { bay = bay, car = car, garage = i == 0 };
                bayStates.Add(st);

                var hookGO = new GameObject(car != null ? "Bay_" + car.displayName : "Bay_Empty");
                hookGO.transform.SetParent(bay, false);
                var hook = hookGO.AddComponent<FootTarget>();
                hook.range = 4.6f;
                st.hook = hook;

                // Every bay gets an aim point off the floor, INCLUDING an empty
                // one. A bay marks a parking spot, so its transform sits on the
                // tarmac — and a hook that aims at the tarmac is a hook the
                // ground itself stands between you and, which is a sight test
                // that hides the EMPTY BAY prompt from every position on Earth.
                // An occupied bay overwrites this with its own roof line below.
                var floorFocus = new GameObject("Focus");
                floorFocus.transform.SetParent(bay, false);
                floorFocus.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                hook.focus = floorFocus.transform;

                if (car == null) continue;
                var spec = CarCatalog.Get(car);
                var def = spec != null ? CarModelLibrary.LoadFor(spec)
                                       : CarModelLibrary.Load(CarModelLibrary.Default);
                if (def == null) continue;

                // Paint decides, not this. It used to salt the livery off the
                // OWNED CAR's id while CarBody salted off the SPEC's, so a car
                // could stand blue in its own bay and race silver, with
                // nothing anywhere claiming they were the same colour. One
                // answer now, and it is the one the body shop can change.
                int skin = Paint.SkinFor(car, spec, def);
                // A car with no wheels is on stands; this bay's rig draws them.
                if (car.noWheels && Toolbox.RaiseOf(S, car) == Toolbox.Raise.Ground) Toolbox.ToggleRaise(S, car);
                st.shell = SpawnShell(bay, def, skin, out Vector3 roofPoint, spec, car);
                PaintGloss.WriteAll(st.shell, PaintGloss.Of(car));
                st.def = def;
                // carparts: the player's own car in its bay opens on foot
                st.parts = CarPartsFoot.Attach(st.shell, st.shell != null ? st.shell.Find("Body")?.GetComponent<MeshFilter>() : null, def);
                // and its engine loaded now, ready before the hood can move (decision 10)
                if (st.parts != null) CarEngineBay.Preload(st.shell.Find("Body").GetComponent<MeshFilter>(), def, spec);

                BuildRaiseRig(st, def, spec);
                // Straight to wherever the save says it was left. A car the
                // player put on the lift last night is on the lift when they
                // walk back in, and it does not perform the two seconds of
                // going up again for an audience that has just arrived.
                SetRaise(st, RaiseHere(st), instant: true);

                // Aim at the roof line rather than at the parking spot on the
                // floor: standing beside a car and looking at it means looking
                // at the bodywork, and a focus point at ground level between the
                // axles is one the player has to look DOWN to find.
                //
                // Parented to the BAY and not to the shell, so a car up on the
                // lift keeps a focus point at head height. Aiming at the roof of
                // a car two metres in the air means looking at the ceiling to
                // select the thing you are standing under.
                hook.focus.localPosition = roofPoint;
            }
            if (live) BuildLiveBay();
        }

        /// <summary>
        /// Bay 0 for the LIVE car: no shell and no hook of its own (the walker's
        /// GET IN target is on the car), but the jack, the stands and the lift
        /// all work on it - the car itself goes up. Only while it is standing
        /// in the bay; parked anywhere else it is a car on a drive.
        /// </summary>
        void BuildLiveBay()
        {
            var car = S.ActiveCar;
            if (car == null || bays.Length == 0 || bays[0] == null) return;
            var spec = CarCatalog.Get(car);
            var def = spec != null ? CarModelLibrary.LoadFor(spec) : CarModelLibrary.Load(CarModelLibrary.Default);
            if (def == null) return;
            liveSt = new BayState { bay = bays[0], car = car, garage = true, live = true };
            bayStates.Add(liveSt);
            BuildRaiseRig(liveSt, def, spec);
            if (LiveInBay())
                SetRaise(liveSt, RaiseHere(liveSt), instant: true);
            else if (Toolbox.RaiseOf(S, car) != Toolbox.Raise.Ground)
            {
                // It was driven here, so it is on its wheels whatever the
                // save last said about it.
                Toolbox.SetRaise(S, car, Toolbox.Raise.Ground);
                LifeSimManager.Save();
            }
        }

        /// <summary>The live car is standing in the garage bay, square to it.</summary>
        bool LiveInBay()
        {
            if (!LiveHere || bays.Length == 0 || bays[0] == null) return false;
            Vector3 d = liveCar.transform.position - bays[0].position;
            d.y = 0f;
            return d.magnitude < 0.8f &&
                   Vector3.Angle(liveCar.transform.forward, bays[0].forward) < 15f &&
                   Mathf.Abs(liveCar.speedKmh) < 1f;
        }

        /// <summary>
        /// A parked car: body and four wheels, placed with exactly the geometry
        /// <see cref="CarBody"/> and the menu turntable use. The numbers are
        /// measured off the mesh at bake time, so re-deriving them here would be
        /// a third opinion about where a Charger's wheels go.
        /// </summary>
        /// <summary>Straight through to <see cref="CarShell.Spawn"/>, which is
        /// where this used to live. It moved out when the town and the seller's
        /// driveway wanted parked cars too — three copies of the wheel geometry
        /// would be three opinions about where a Charger's wheels go. The
        /// SOLIDITY is the one thing the garage cares about specially: the box
        /// is inside the shell, so a car on the lift takes it up and the player
        /// can walk underneath, which is the whole point of the lift.</summary>
        Transform SpawnShell(Transform bay, CarModelDef def, int skin, out Vector3 roofPoint, CarSpec spec,
                             OwnedCar owned = null) =>
            CarShell.Spawn(bay, def, skin, out roofPoint, owned: owned, standsHere: false,
                           widthMm: spec != null ? spec.widthMm : 0, spec: spec);

        // ------------------------------------------------------------------
        //  getting the car in the air
        // ------------------------------------------------------------------
        /// <summary>
        /// The jack, the stands and — once it is paid for — the lift.
        ///
        /// All of it is primitives. There are no models for this gear yet, and
        /// a box on four posts is an honest placeholder in a game whose cars
        /// are three hundred triangles: what has to be right today is the
        /// HEIGHT and the position, because those are what the player reads as
        /// "the car is up and I can see under it". Swapping in real meshes
        /// later is a change to this one method.
        /// </summary>
        /// <summary>
        /// How high this car stands IN THIS BAY: what the save says, held to
        /// what the bay can do. The save can say LIFT about a car that is on
        /// the grass — it was put up in the garage and another car has taken
        /// the garage since — and out there it is on stands.
        /// </summary>
        Toolbox.Raise RaiseHere(BayState st)
        {
            var r = Toolbox.RaiseOf(S, st.car);
            if (st.live && st.height <= 0f && st.target <= 0f && !LiveInBay()) return Toolbox.Raise.Ground;
            return NoLiftOutside(st, r);
        }

        /// <summary>The best this bay can raise a car to.</summary>
        Toolbox.Raise BestHere(BayState st) => NoLiftOutside(st, Toolbox.BestRaise(S, st.car));

        /// <summary>On the grass there is no lift: stands, or with no jack nothing (12-31: the jack is bought).</summary>
        Toolbox.Raise NoLiftOutside(BayState st, Toolbox.Raise r) =>
            st.garage || r != Toolbox.Raise.Lift ? r : Toolbox.StandsHere(S, st.car) ? Toolbox.Raise.Stands : Toolbox.Raise.Ground;

        /// <summary>With nothing to raise it, and the car on its wheels, there is nothing here to press.</summary>
        bool CanRaise(BayState st) => BestHere(st) != Toolbox.Raise.Ground || RaiseHere(st) != Toolbox.Raise.Ground;

        void BuildJack(Transform bay, BayState st, float sillZ, float centre)
        {
            if (!Toolbox.Owned(S, Toolbox.Jack)) return;
            // Kept small — the first pass was a 0.64 x 1.7 m slab with a
            // beam through it, which read as a pile of scrap rather than as a
            // tool. LATER: a proper model (it is a box with a stick).
            if (st.garage)
            {
                // Put away: at the rear wall between its two doors, the handle up. (At the nose it stood between the engine
                // crane's legs, under the engine.)
                Prop(bay, "FloorJack", new Vector3(-0.84f, 0.09f, -6.81f), new Vector3(0.16f, 0.09f, 0.34f));
                Prop(bay, "JackHandle", new Vector3(-0.84f, 0.47f, -6.57f), new Vector3(0.03f, 0.03f, 0.36f), pitch: -100f);
            }
            else
            {
                Prop(bay, "FloorJack", new Vector3(-1.32f, 0.09f, sillZ + 1.30f - centre),
                     new Vector3(0.16f, 0.09f, 0.34f));
                Prop(bay, "JackHandle", new Vector3(-1.32f, 0.30f, sillZ + 0.92f - centre),
                     new Vector3(0.03f, 0.03f, 0.36f), pitch: 32f);
            }
        }

        void BuildRaiseRig(BayState st, CarModelDef def, CarSpec spec)
        {
            var bay = st.bay;
            // Under the sills, inboard of the wheels — where a jack stand goes.
            // Off the same fit the shell was spawned with (CarShell.Spawn).
            var fit = CarModelLibrary.Fit(def, spec);
            float sillX = Mathf.Max(0.52f, Mathf.Min(fit.trackF, fit.trackR) * 0.42f);
            float sillZ = Mathf.Max(0.62f, fit.wheelbase * 0.30f);
            float centre = fit.P(def.colliderCenter).z;
            float floor = def.colliderCenter.y + fit.dy - def.colliderSize.y * 0.5f;

            // Real stands run 33-53 cm. The low end is honest and reads as
            // nothing at all from across the room, so this sits high in the
            // range: the whole point is that a player can SEE which cars are up.
            st.standsHeight = 0.44f;
            // High enough to walk under. The player capsule is 1.75 m tall and
            // the measured underside is not the same on any two shells, so the
            // clearance is computed rather than picked — a number that happens
            // to work on the FD is a number that traps somebody's Land Rover.
            st.liftHeight = Mathf.Clamp(1.95f - floor, 1.55f, 2.15f);

            // The trolley jack, once it is his (owner, 2026-12-31: one buys it).
            BuildJack(bay, st, sillZ, centre);

            // Somewhere to stand while you work the jack: at the front corner,
            // outside the bay lines and well clear of the next car along, so
            // the interactor is never choosing between a jack and a bonnet.
            var rigGO = new GameObject("RaiseHook");
            rigGO.transform.SetParent(bay, false);
            rigGO.transform.localPosition = new Vector3(-1.35f, 0f, sillZ + 1.1f - centre);
            st.rigHook = rigGO.AddComponent<FootTarget>();
            st.rigHook.range = 2.7f;
            var rigFocus = new GameObject("Focus");
            rigFocus.transform.SetParent(rigGO.transform, false);
            rigFocus.transform.localPosition = new Vector3(0f, 0.75f, 0f);
            st.rigHook.focus = rigFocus.transform;
            if (!CanRaise(st)) rigGO.SetActive(false);

            var standsGO = new GameObject("Stands");
            standsGO.transform.SetParent(bay, false);
            st.stands = standsGO.transform;
            // Top of the saddle meets the underside of the raised car. Derived
            // rather than dialled in: the underside sits at the shell's own
            // measured floor, which is a different height on every model, and a
            // stand that stops two inches short reads as broken.
            float saddleTop = st.standsHeight + floor;
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -1f : 1f) * sillX;
                float z = (i < 2 ? 1f : -1f) * sillZ - centre;
                // A stand is a foot, a post and a saddle.
                Prop(standsGO.transform, "StandFoot", new Vector3(x, 0.03f, z),
                     new Vector3(0.26f, 0.03f, 0.26f), PrimitiveType.Cylinder);
                Prop(standsGO.transform, "StandPost",
                     new Vector3(x, (saddleTop - 0.12f) * 0.5f, z),
                     new Vector3(0.12f, (saddleTop - 0.12f) * 0.5f, 0.12f), PrimitiveType.Cylinder);
                Prop(standsGO.transform, "StandSaddle", new Vector3(x, saddleTop - 0.06f, z),
                     new Vector3(0.16f, 0.06f, 0.20f));
            }
            standsGO.SetActive(false);

            // THE GARAGE BAY ONLY — see BayState.garage.
            if (!st.garage || !Toolbox.Owned(S, Toolbox.Lift)) return;

            // Two posts, bolted to the floor, standing whether or not anything
            // is on them — a lift is installed equipment, not something you get
            // out of a drawer. The car-shuffling errand that "one lift bay"
            // used to mean is one press now: the garage holds the car the
            // player DRIVES (CarWhere.HomeOrder), so taking a car's keys is
            // what puts it over the lift.
            //
            // Solid, because they are three metres of steel in the middle of
            // the walking route and walking through them would say otherwise.
            float postX = Mathf.Min(1.48f, sillX + 0.62f);
            // Tall enough to clear the roof of THIS car once it is up there.
            // A fixed 3.15 m is right for a coupe and cuts a van in half —
            // every shell in the pack is a different height and the lift is
            // built per bay anyway, so it may as well be built to fit.
            float postTop = Mathf.Clamp(
                st.liftHeight + Mathf.Max(def.roofY, 1.1f) + 0.22f, 3.0f, 4.25f);
            foreach (float side in new[] { -1f, 1f })
            {
                Prop(bay, "LiftPost", new Vector3(side * postX, postTop * 0.5f, -centre),
                     new Vector3(0.15f, postTop * 0.5f, 0.15f), solid: true);
                Prop(bay, "LiftBase", new Vector3(side * postX, 0.035f, -centre),
                     new Vector3(0.30f, 0.035f, 0.44f));
            }
            // The overhead beam is what makes two posts read as a LIFT rather
            // than as two pillars. It is also the piece a player recognises
            // from every workshop they have ever stood in.
            Prop(bay, "LiftBeam", new Vector3(0f, postTop - 0.09f, -centre),
                 new Vector3(postX + 0.15f, 0.09f, 0.13f));

            // The arms ride WITH the car: parented to the shell, so they hold
            // the sills at every height instead of being drawn at one.
            var armsGO = new GameObject("LiftArms");
            // The live car's own frame is the def's, not the shell's: CarShell
            // slides a body back by the collider's centre, the car does not.
            armsGO.transform.SetParent(st.live ? liveCar.transform : st.shell, false);
            if (st.live) armsGO.transform.localPosition = new Vector3(0f, 0f, centre);
            st.arms = armsGO.transform;
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                float z = (i < 2 ? 1f : -1f) * sillZ - centre;
                float inner = sillX * 0.98f;
                Prop(armsGO.transform, "LiftArm",
                     new Vector3(side * (postX + inner) * 0.5f, floor - 0.05f, z),
                     new Vector3((postX - inner) * 0.5f + 0.16f, 0.05f, 0.09f));
                Prop(armsGO.transform, "LiftPad", new Vector3(side * inner, floor - 0.01f, z),
                     new Vector3(0.13f, 0.04f, 0.13f), PrimitiveType.Cylinder);
            }
            armsGO.SetActive(false);
        }

        /// <summary>A placeholder box or post, shaded like everything else the
        /// room spawns. Sizes are given the way Unity's primitives take them:
        /// HALF-EXTENTS for a cube, and diameter across by half-height up for a
        /// cylinder, whose mesh is one unit wide and two tall.</summary>
        Transform Prop(Transform parent, string name, Vector3 pos, Vector3 halfSize,
                       PrimitiveType type = PrimitiveType.Cube, float pitch = 0f,
                       bool solid = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!solid) Kill(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            go.transform.localScale = type == PrimitiveType.Cube ? halfSize * 2f : halfSize;
            var mat = rigMaterial != null ? rigMaterial : toolMaterial;
            if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        float HeightFor(BayState st, Toolbox.Raise r) =>
            r == Toolbox.Raise.Lift ? st.liftHeight
            : r == Toolbox.Raise.Stands ? st.standsHeight : 0f;

        /// <summary>Send the car up or down. The gear appears the moment it is
        /// asked for and is cleared only when the car is back on the floor, so
        /// nothing ever hangs unsupported.</summary>
        void SetRaise(BayState st, Toolbox.Raise to, bool instant = false)
        {
            st.target = HeightFor(st, to);
            if (to != Toolbox.Raise.Ground) st.drawn = to;
            if (instant)
            {
                st.height = st.target;
                if (to == Toolbox.Raise.Ground) st.drawn = Toolbox.Raise.Ground;
                Place(st);
            }
            RefreshRig(st);
        }

        void Place(BayState st)
        {
            if (st.live) { PlaceLive(st); return; }
            if (st.shell == null) return;
            var p = st.shell.localPosition;
            st.shell.localPosition = new Vector3(p.x, st.height, p.z);
        }

        /// <summary>The real car, up or down. Up, it is kinematic and square
        /// to the bay; back on its wheels it is handed back to the physics
        /// exactly where it went up from.</summary>
        void PlaceLive(BayState st)
        {
            if (liveCar == null) return;
            var rb = liveCar.Body != null ? liveCar.Body : liveCar.GetComponent<Rigidbody>();
            if (rb == null) return;
            bool up = st.height > 0.001f || st.target > 0.001f;
            if (up)
            {
                if (!rb.isKinematic)
                {
                    // Taken off its wheels from where it stands, which the
                    // bay test has just called square to the bay.
                    st.liveBase = liveCar.transform.position.y - st.bay.position.y;
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.isKinematic = true;
                }
                Vector3 p = st.bay.position + Vector3.up * (st.liveBase + st.height);
                var interp = rb.interpolation;
                rb.interpolation = RigidbodyInterpolation.None;
                rb.position = p;
                rb.rotation = st.bay.rotation;
                liveCar.transform.SetPositionAndRotation(p, st.bay.rotation);
                rb.interpolation = interp;
            }
            else if (rb.isKinematic)
            {
                liveCar.TeleportTo(st.bay.position + Vector3.up * st.liveBase, st.bay.rotation);
                rb.isKinematic = false;
            }
        }

        void RefreshRig(BayState st)
        {
            bool up = st.height > 0.01f || st.target > 0.01f;
            var shell = st.live && liveCar != null ? liveCar.transform : st.shell;
            if (shell != null && shell.TryGetComponent<InspectionGear>(out var gear))
                gear.Raise(up, st.height);
            if (st.stands != null)
                st.stands.gameObject.SetActive(up && st.drawn == Toolbox.Raise.Stands);
            if (st.arms != null)
                st.arms.gameObject.SetActive(up && st.drawn == Toolbox.Raise.Lift);
        }

        void Update()
        {
            for (int i = 0; i < bayStates.Count; i++)
            {
                var st = bayStates[i];
                if (st.live && st.rigHook != null)
                {
                    // The jack is offered while the car stands in the bay, or
                    // while it is up - never to a car parked on the drive.
                    bool show = st.height > 0f || st.target > 0f || LiveInBay() && BestHere(st) != Toolbox.Raise.Ground;
                    if (st.rigHook.gameObject.activeSelf != show)
                    {
                        st.rigHook.gameObject.SetActive(show);
                        if (show) RefreshRigLabel(st);
                    }
                }
                if ((st.shell == null && !st.live) || st.height == st.target) continue;
                st.height = Mathf.MoveTowards(st.height, st.target, RaiseSpeed * Time.deltaTime);
                Place(st);
                if (st.height == st.target && st.target <= 0f) st.drawn = Toolbox.Raise.Ground;
                RefreshRig(st);
            }
        }

        // ------------------------------------------------------------------
        //  parts and tools
        // ------------------------------------------------------------------
        /// <summary>
        /// Boxes on the rack: one per upgrade stage the player has actually
        /// bought across every car they own, plus one per job still in the post.
        /// A rack with nothing on it is the correct picture for a new career and
        /// a full one is the correct picture for a career that has been spending
        /// — which is the only reason to draw the rack at all.
        /// </summary>
        void BuildParts()
        {
            if (crateAnchor == null) return;

            int crates = 0;
            foreach (var c in S.cars)
                crates += c.upPower + Upgrades.GetStage(c, Upgrades.Kind.Weight) + c.upBrakes + c.upSuspension + c.upTires +
                          (c.welded ? 1 : 0) + (c.supercharged ? 1 : 0);
            crates += S.pendingParts.Count;
            crates = Mathf.Min(crates, 24);
            // life148: boxes stacked by the wall, not a store room's sheet on cubes across the floor
            if (GarageProps.Of(gameObject, rigMaterial) is GarageProps props) { props.Stack(crateAnchor, crates); return; }

            // Three shelves of eight, filled from the bottom up the way a shelf
            // actually fills.
            const int perShelf = 8;
            for (int i = 0; i < crates; i++)
            {
                int shelf = i / perShelf;
                int slot = i % perShelf;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Crate";
                Kill(go.GetComponent<Collider>());
                go.transform.SetParent(crateAnchor, false);
                go.transform.localScale = new Vector3(0.42f, 0.3f, 0.36f);
                go.transform.localPosition = new Vector3(
                    -1.7f + slot * 0.48f, 0.22f + shelf * 0.62f, 0f);
                go.transform.localRotation = Quaternion.Euler(0f, (i % 3 - 1) * 4f, 0f);
                if (crateMaterial != null)
                    go.GetComponent<MeshRenderer>().sharedMaterial = crateMaterial;
            }
        }

        void BuildTools()
        {
            if (toolAnchor == null) return;

            int slot = 0;
            foreach (var t in Toolbox.All)
            {
                if (!Toolbox.Owned(S, t.id)) continue;
                var props = GarageProps.Of(gameObject, rigMaterial);   // life148: what he bought, not a roller shutter's picture on a cube
                if (props != null) { props.Tool(t.id, toolAnchor); continue; }
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Tool_" + t.id;
                Kill(go.GetComponent<Collider>());
                go.transform.SetParent(toolAnchor, false);
                // Hung on the board: wide and flat against the wall, and
                // progressively bigger down the list, so the two-post lift is
                // visibly the thing that cost two thousand dollars.
                float size = 0.26f + slot * 0.06f;
                go.transform.localScale = new Vector3(size, size * 0.8f, 0.08f);
                go.transform.localPosition = new Vector3(-1.1f + slot * 0.58f, 0.1f, 0f);
                if (toolMaterial != null)
                    go.GetComponent<MeshRenderer>().sharedMaterial = toolMaterial;
                slot++;
            }
        }

        // ------------------------------------------------------------------
        //  fixtures
        // ------------------------------------------------------------------
        void BuildFixtures()
        {
            if (partsRack != null && crateAnchor != null && GarageProps.Of(gameObject, rigMaterial) != null) partsRack.position = crateAnchor.TransformPoint(GarageProps.RackAim);
            rackHook = Hook(partsRack, 3.4f);
            toolHook = Hook(toolBoard, 3.0f);
            benchHook = Hook(workbench, 3.0f);
            doorHook = Hook(exitDoor, 4.0f);
            fridgeHook = Hook(fridge, 3.0f);
            GarageProps.Of(gameObject, rigMaterial)?.Fridge(fridge);
            GarageProps.Of(gameObject, rigMaterial)?.Floor(crateAnchor);

            if (rackHook != null) rackHook.onUse = () => GoHome("tune");
            if (toolHook != null) toolHook.onUse = () => GoHome("toolbox");
            if (benchHook != null) benchHook.onUse = () => GoHome("carmenu");
            if (doorHook != null) doorHook.onUse = () => GoHome("main");
            if (fridgeHook != null) fridgeHook.onUse = EatFromFridge;

            // THE BEDS. A hook per bedroom, all three doing the same thing —
            // the player is never told which bed is theirs, and a house where
            // two of the three cannot be slept in is a house with two props in
            // it that look exactly like the one that works.
            //
            // The anchor already IS the aim point, so it is both the hook's
            // parent and its focus: the builder put it in clear air over the
            // pillows precisely so the sight test can reach it, and re-aiming
            // at the parent's own origin here would throw that away.
            bedHooks.Clear();
            for (int i = 0; i < beds.Length; i++)
            {
                var h = Hook(beds[i], 3.4f);
                if (h == null) continue;
                h.focus = beds[i];
                h.onUse = SleepInBed;
                bedHooks.Add(h);
            }
        }

        static FootTarget Hook(Transform where, float range)
        {
            if (where == null) return null;
            var go = new GameObject("Hook");
            go.transform.SetParent(where, false);
            var h = go.AddComponent<FootTarget>();
            h.range = range;
            return h;
        }

        // ------------------------------------------------------------------
        //  labels
        // ------------------------------------------------------------------
        /// <summary>
        /// Rewrite every prompt from the current save. Called once at Start and
        /// again whenever something in here changes the state — which today is
        /// only choosing a car, but choosing a car changes the wording on FIVE
        /// separate prompts, and rebuilding the room to say so would be absurd.
        /// </summary>
        void RefreshLabels()
        {
            // EVERY action HAS ITS VERB BESIDE IT. The verb is the word on the
            // thumb button (FootTarget.verb, USE when unset) and it is written
            // here, next to the sentence it belongs to, because the two flip
            // together — a verb set once at spawn is a button that lies after
            // the first press. The self-test sweep fails any target that has an
            // action and no verb.
            var away = new System.Collections.Generic.List<OwnedCar>();
            foreach (var c in S.cars) if (CarWhere.Away(S, c)) away.Add(c);
            int awayNext = 0;
            for (int i = 0; i < bayStates.Count; i++)
            {
                var st = bayStates[i];
                if (st.live) { RefreshRigLabel(st); continue; }
                var hook = st.hook;
                if (hook == null) continue;
                var car = st.car;

                if (car == null)
                {
                    // A space with nothing in it is, first, the space of a car
                    // that is AWAY: the player walked out here to look at it
                    // and it is not there, and the honest thing for the bare
                    // tarmac to say is where it went and when it is back.
                    if (awayNext < away.Count)
                    {
                        var gone = away[awayNext++];
                        hook.title = gone.displayName.ToUpperInvariant();
                        hook.detail = "Not here. " + CarWhere.BlockedReason(S, gone) + ".";
                        hook.action = "";
                        hook.verb = "";
                        hook.onUse = null;
                        continue;
                    }
                    hook.title = "EMPTY SPACE";
                    hook.detail = S.cars.Count >= LifeSim.Room.GarageSlots(S)
                        ? "No room booked for another car."
                        : "Room for one more.";
                    hook.action = "READ THE CLASSIFIEDS";
                    hook.verb = "READ";
                    hook.onUse = () => GoHome("market");
                    continue;
                }

                bool active = car.id == S.activeCar;
                var spec = CarCatalog.Get(car);
                hook.title = car.displayName.ToUpperInvariant() + (active ? "   ·   YOURS" : "");
                hook.detail = Condition(car) + "   ·   " + car.odoMiles.ToString("N0") + " mi" +
                              (spec != null ? "   ·   " + spec.name : "");
                // The car you have the keys to gets the verb a car deserves.
                // Both of its old verbs survive elsewhere: the garage menu is
                // one press away on the parts rack and the workbench, and
                // INSPECT is the second verb below. This is the walk-in
                // scene's only door out into the town, and it has to be the
                // obvious thing to press when you are stood at your own car.
                hook.action = active ? "GET IN AND DRIVE" : "TAKE THE KEYS TO THIS ONE";
                hook.verb = active ? "GET IN" : "TAKE KEYS";

                var target = car;
                hook.onUse = active
                    ? (System.Action)DriveOut
                    : () =>
                    {
                        S.activeCar = target.id;
                        S.calendarLog.Add(LifeRules.LogDate(S.day) + ": took the keys to " + target.displayName);
                        LifeSimManager.Save();
                        // In the street the car with the keys is the one you
                        // can get into: it has to be put in the garage, and
                        // the one it replaces out on the lawn. Round through
                        // the front end, which banks this visit, and back.
                        if (embedded) { Leave("garagewalk"); return; }
                        RefreshLabels();
                        Scr?.Toast("NOW DRIVING: " + target.displayName.ToUpperInvariant());
                    };

                // The second verb on a car, and the only second verb in the
                // room: getting UNDER it rather than into it. It says what it
                // costs, because it costs a third of a day and nothing else you
                // can press in here does.
                bool open = Inspection.OpenToday(S, car);
                hook.action2 = open ? "CARRY ON INSPECTING IT" : "INSPECT IT  (a time slot)";
                hook.onUse2 = () => OpenInspection(target);
                // carparts: the hood's target carries the car's INSPECT IT too
                // (and the LAB preview switched on since the bay was filled)
                if (st.shell != null && st.def != null)
                    st.parts = CarPartsFoot.Attach(st.shell, st.shell.Find("Body")?.GetComponent<MeshFilter>(), st.def);
                if (st.parts != null && st.parts.HoodTarget != null)
                {
                    st.parts.HoodTarget.action2 = hook.action2;
                    st.parts.HoodTarget.onUse2 = hook.onUse2;
                }

                RefreshRigLabel(st);
            }

            var activeCar = S.ActiveCar;

            if (rackHook != null)
            {
                rackHook.title = "PARTS RACK";
                rackHook.detail = RackLine(activeCar);
                rackHook.action = "OPEN PARTS + TUNING";
                rackHook.verb = "OPEN";
            }

            if (toolHook != null)
            {
                toolHook.title = "TOOL BOARD";
                toolHook.detail = ToolLine();
                toolHook.action = "OPEN THE TOOLBOX";
                toolHook.verb = "OPEN";
            }

            if (benchHook != null)
            {
                benchHook.title = "WORKBENCH";
                benchHook.detail = BenchLine(activeCar);
                benchHook.action = "LOOK THE CAR OVER";
                benchHook.verb = "CHECK";
            }

            if (doorHook != null)
            {
                doorHook.title = "THE FRONT DOOR";
                doorHook.detail = "Back inside, to the desk and the phone.";
                doorHook.action = "GO INSIDE";
                doorHook.verb = "ENTER";
            }

            if (fridgeHook != null)
            {
                bool canEat = S.foodStock > 0 && !S.ateToday;
                fridgeHook.title = "GARAGE FRIDGE";
                fridgeHook.detail = S.foodStock <= 0
                    ? "Empty. The drive-thrus and the EAT page sell more."
                    : S.foodStock + " meal" + (S.foodStock == 1 ? "" : "s") + " in there (" +
                      (string.IsNullOrEmpty(S.lastMealTier) ? "regular" : S.lastMealTier) + ")" +
                      (S.ateToday ? "  ·  already ate today" : "");
                fridgeHook.action = canEat ? "EAT A MEAL" : "";
                fridgeHook.verb = canEat ? "EAT" : "";
            }

            // THE BED SAYS WHERE THE EIGHT HOURS LAND, which is the one thing
            // about sleeping the player cannot work out by looking. The menu's
            // SLEEP button carries the same caption under it for the same
            // reason — it stopped saying UNTIL TOMORROW when it stopped meaning
            // it, and a bed that promised a new day two times out of three
            // would be the same lie in a nicer room.
            for (int i = 0; i < bedHooks.Count; i++)
            {
                var h = bedHooks[i];
                if (h == null) continue;
                h.title = "BED";
                // The same words as the menu's SLEEP caption (LifeRules owns
                // them): a night's sleep or a nap, and the block it wakes in.
                h.detail = "It is " + LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0,
                               LifeRules.SlotCount - 1)] + ".  " + LifeRules.SleepCaption(S) + "." +
                           (S.daysSinceSleep > 0
                               ? "  ·  " + S.daysSinceSleep + " night" +
                                 (S.daysSinceSleep == 1 ? "" : "s") + " without one."
                               : "");
                h.action = "SLEEP";
                // The one prompt whose sentence IS its verb; FootScreen prints
                // it once. The self-test asserts both words at the bed.
                h.verb = "SLEEP";
            }

            // The prompt on screen is change-gated on WHICH interactable is in
            // front of the player, and this rewrote the wording of the one they
            // are already looking at without changing which one it is. Without
            // this the car they just took the keys to still says TAKE THE KEYS
            // until they look away and back.
            Scr?.Invalidate();
            if (embedded) ForecourtMode.Instance?.Relabel();
        }

        /// <summary>Eat standing at the fridge — the same rule the EAT tab
        /// runs, so the two doors into a meal can never disagree on what one
        /// costs or does.</summary>
        void EatFromFridge()
        {
            if (S.foodStock <= 0 || S.ateToday) return;
            string tier = string.IsNullOrEmpty(S.lastMealTier) ? "regular" : S.lastMealTier;
            LifeRules.EatMeal(S, tier);
            LifeSimManager.Save();
            RefreshLabels();
            Scr?.Toast("ATE A " + tier.ToUpperInvariant() + " MEAL — " +
                          S.foodStock + " LEFT");
        }

        /// <summary>
        /// Eight hours, in the bed rather than on the menu page.
        ///
        /// A LINE-FOR-LINE PORT OF LifeHomeScreen.DoSleep, and deliberately not
        /// a second set of rules: LifeRules.Sleep owns the slot clock and the
        /// rollover it turns into on the night slot, and everything that hangs
        /// off a rollover — the payday, the bills, the no-show ladder, the
        /// health settle — happens inside it. What is copied here is only the
        /// three things the PAGE does around that call, and each is load-bearing:
        ///
        ///   TownReturn.Clear, because sleeping ends the day and an errand that
        ///   left a car parked outside a body shop is not somewhere you wake up;
        ///
        ///   the overnight test taken BEFORE the call, because afterwards the
        ///   slot has already wrapped and every sleep looks like a nap.
        ///
        /// The third thing the page does — draining LifeRules.lastPage so the
        /// blacklist's call-out is not lost — belongs to FootScreen.Toast
        /// rather than here, for the same reason it lives in the menu's Toast
        /// and not in its DoSleep: this is the first walk-in verb that can roll
        /// a day and it will not be the last.
        /// </summary>
        void SleepInBed()
        {
            if (SkipPrompt.Ask(S, LifeRules.SleepBlocks(S), SkipPrompt.Sleeping(S), SleepInBed)) return;
            Town.TownReturn.Clear();
            bool overnight = LifeRules.SleepIsTheNight(S);
            bool late = LifeRules.LateNightOwed(S);
            LifeRules.Sleep(S);
            LifeSimManager.Save();
            RefreshLabels();
            Scr?.Toast((late ? "SLEPT IT OFF — " : overnight ? "SLEPT THE NIGHT — " : "A NAP — ") +
                       LifeRules.SlotNames[S.slotIndex]);
        }

        /// <summary>
        /// The jack in each bay: what the car is standing on now, and the one
        /// button that changes it.
        ///
        /// One control rather than a choice of heights. There is no reason to
        /// pick jack stands over a lift already paid for, so this raises to the
        /// best gear owned and the title says which that is.
        /// </summary>
        void RefreshRigLabel(BayState st)
        {
            var hook = st.rigHook;
            if (hook == null || st.car == null) return;

            var now = RaiseHere(st);
            var best = BestHere(st);
            bool up = now != Toolbox.Raise.Ground;
            string name = st.car.displayName.ToUpperInvariant();

            hook.title = best == Toolbox.Raise.Lift ? "TWO-POST LIFT" : "FLOOR JACK + STANDS";
            hook.detail = now == Toolbox.Raise.Lift
                ? name + " is up on the lift — you can walk under it."
                : now == Toolbox.Raise.Stands
                    ? name + " is up on stands. Room to get underneath."
                    : name + " is sat on its wheels.";
            hook.action = up && st.car.noWheels ? "PUT WHEELS ON FIRST"
                             : up ? "SET IT BACK DOWN"
                             : best == Toolbox.Raise.Lift ? "RAISE IT ON THE LIFT"
                                                          : "PUT IT UP ON STANDS";
            // RAISE for stands as well as the lift: the button is about which
            // way the car goes, and the title already says what it goes up on.
            hook.verb = up ? "LOWER" : "RAISE";

            var bay = st;
            hook.onUse = () =>
            {
                if (bay.live && RaiseHere(bay) == Toolbox.Raise.Ground && !LiveInBay())
                {
                    Scr?.Toast("PARK IT SQUARE IN THE GARAGE FIRST");
                    return;
                }
                // It has nothing to come down on: the menu's raise row refuses too.
                if (bay.car.noWheels && RaiseHere(bay) != Toolbox.Raise.Ground)
                {
                    Scr?.Toast(LifeRules.NoWheelsLine);
                    return;
                }
                // Up to the best THIS BAY has, or back down. Toolbox.ToggleRaise
                // would send a car on the lawn up a lift that is in the garage.
                var to = Toolbox.SetRaise(S, bay.car,
                    RaiseHere(bay) == Toolbox.Raise.Ground ? BestHere(bay) : Toolbox.Raise.Ground);
                SetRaise(bay, to);
                LifeSimManager.Save();
                RefreshLabels();
                Scr?.Toast(to == Toolbox.Raise.Ground
                    ? "WHEELS BACK ON THE FLOOR"
                    : "UP " + Toolbox.RaiseName(to));
            };
        }

        /// <summary>The line under a car's name when you walk up to it. Words
        /// rather than percentages, for the reason LifeHomeScreen.DrawBar gives:
        /// a driver standing next to their own car can tell it is rough, not
        /// that it is at 29. Under DEBUG it reads the save out exactly, which is
        /// what DEBUG is for. FUEL keeps its number in both — a fuel gauge is an
        /// instrument the driver really has.</summary>
        static string Condition(OwnedCar car) =>
            (LifeSimManager.State != null && LifeSimManager.State.debugMode
                ? "ENG " + Mathf.RoundToInt(car.engine) + "%   TYR " + Mathf.RoundToInt(car.tires) +
                  "%   BODY " + Mathf.RoundToInt(car.carHP) + "%"
                : "ENG " + CarBars.Word(car, CarBars.Part.Engine, car.engine) +
                  "   TYR " + CarBars.Word(car, CarBars.Part.Tires, car.tires) +
                  "   BODY " + CarBars.Word(car, CarBars.Part.Body, car.carHP))
            + "   FUEL " + Mathf.RoundToInt(car.fuel) + "%";

        string RackLine(OwnedCar car)
        {
            var sb = new StringBuilder();
            if (car != null)
            {
                int stages = car.upPower + Upgrades.GetStage(car, Upgrades.Kind.Weight) + car.upBrakes + car.upSuspension + car.upTires;
                sb.Append(stages == 0 ? "Nothing bolted to your car yet."
                                      : stages + " upgrade stage" + (stages == 1 ? "" : "s") +
                                        " installed on " + car.displayName + ".");
                if (car.welded) sb.Append("  Welded diff.");
                if (car.supercharged) sb.Append("  Blower.");
            }
            else sb.Append("No car to put anything on.");

            int onOrder = S.pendingParts.Count;
            if (onOrder > 0)
            {
                int soonest = int.MaxValue;
                foreach (var p in S.pendingParts) soonest = Mathf.Min(soonest, p.readyDay - S.day);
                sb.Append("   ·   ").Append(onOrder).Append(" on order, next in ")
                  .Append(Mathf.Max(0, soonest)).Append(soonest == 1 ? " day" : " days");
            }
            return sb.ToString();
        }

        string ToolLine()
        {
            var sb = new StringBuilder();
            int n = 0;
            foreach (var t in Toolbox.All)
            {
                if (!Toolbox.Owned(S, t.id)) continue;
                if (n++ > 0) sb.Append(", ");
                sb.Append(t.name);
            }
            if (n == 0) return "Bare board.";
            int missing = Toolbox.Missing(S).Count;
            if (missing > 0) sb.Append("   ·   ").Append(missing).Append(" more at the mechanic's");
            return sb.ToString();
        }

        string BenchLine(OwnedCar car)
        {
            if (car == null) return "Nothing on the bench.";
            int known = FaultView.KnownCount(car);   // R0b: the one gate
            if (known == 0) return "Nothing wrong that anyone has found.";
            return known + (known == 1 ? " fault" : " faults") + " waiting on " + car.displayName + ".";
        }

        // ------------------------------------------------------------------
        //  leaving
        // ------------------------------------------------------------------
        /// <summary>
        /// Open an inspection on the car the player is standing at.
        ///
        /// The car does NOT have to be the one they have the keys to. Looking
        /// underneath a car you own is not driving it, and making the player
        /// take the keys first would be an errand between them and the thing
        /// they walked over here to do.
        ///
        /// The slot is spent HERE rather than on arrival at the menu, for the
        /// same reason the garage screen spends it in its own button: Enter is
        /// what knows whether today's inspection is already open, and a second
        /// caller guessing at that is a second chance to charge twice.
        /// </summary>
        void OpenInspection(OwnedCar car)
        {
            if (car == null) return;
            bool wasOpen = Inspection.OpenToday(S, car);
            if (!wasOpen && SkipPrompt.Ask(S, 1, SkipPrompt.Takes("THE INSPECTION", "INSPECT ANYWAY", "bench"), () => OpenInspection(car))) return;
            Inspection.Enter(S, car);
            LifeHomeScreen.PendingInspectCar = car.id;
            // FINISH INSPECTION walks back in here rather than dropping the
            // player in a menu they never opened.
            LifeHomeScreen.InspectReturnScene = embedded ? TrackCatalog.NeighborhoodSceneIndex
                                                         : TrackCatalog.GarageSceneIndex;
            Scr?.Toast(wasOpen ? "BACK UNDER " + car.displayName.ToUpperInvariant()
                                  : "INSPECTING " + car.displayName.ToUpperInvariant());
            GoHome("inspect");
        }


        /// <summary>
        /// Walk back to the front end, opening it on a particular tab.
        ///
        /// The cursor is released first and explicitly. A browser keeps pointer
        /// lock across a Unity scene load, so without this the player arrives at
        /// a menu they cannot click on and no cursor to see where they are
        /// clicking — which reads as the menu being broken.
        /// </summary>
        /// <summary>
        /// Get in and drive off the lot.
        ///
        /// The town scene contains this house — the player arrives standing in
        /// their own driveway with the engine running — so this is a real
        /// journey and not a menu jump, and it is stamped like one: the same
        /// canonical order every scene load in this game uses, ending in
        /// FillCarRequestFor so the car out there carries the parts and the
        /// faults the car in here has.
        ///
        /// Refused on an empty tank, the same guard PizzaShift carries. A
        /// career that can strand itself on the far side of a scene load is a
        /// career that cannot recover.
        /// </summary>
        void DriveOut()
        {
            var car = S.ActiveCar;
            if (car == null) { GoHome("garage"); return; }
            // Belt and braces: every car standing in a bay is at home by
            // construction, but the keys can be on one that is not — and one
            // standing in its own bay with no engine in it is at home and still
            // not going anywhere.
            string refused = LifeRules.DriveRefusal(S, car);
            if (refused != null) { Scr?.Toast(refused); return; }
            if (car.fuel <= 5f)
            {
                Scr?.Toast("THE TANK IS DRY — FUEL IT ON THE BILLS PAGE FIRST");
                return;
            }

            // HOME is the town's west end on the merged map (TownLayout).
            int idx = PSXRacing.Town.TownLayout.HomeSceneIndex;
            if (idx <= 0 || idx >= SceneManager.sceneCountInBuildSettings)
            {
                // A bad index reaching LoadScene is a black screen with no
                // error at all. Falling back to the menu at least leaves the
                // player somewhere they can act.
                GoHome("main");
                return;
            }

            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.FreeRoam = true;
            RaceHandoff.CarId = car.id;
            RaceHandoff.CarSpecId = car.specId;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.ForSlot(S.slotIndex, S.day);
            RaceHandoff.StartFuelPct = car.fuel;
            LifeHomeScreen.FillCarRequestFor(S, car);
            LifeSimManager.Save();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneGate.Load(idx);
        }

        /// <summary>
        /// Out of the street to the front end, the way every exit from it
        /// goes: TownExit stamps the visit, so a drive round the block before
        /// walking in the front door is banked (metres, fuel, wear) - and a
        /// visit that never went anywhere costs no time. Walking round your own
        /// house is not a drive; it did not cost a block in the walk-in scene
        /// and it does not here.
        /// </summary>
        void Leave(string tab)
        {
            var cm = City.CityMode.Instance;
            bool stayedHome = cm == null || cm.MetersDriven < 60f;
            Town.TownExit.GoHome(liveCar, tab, commute: stayedHome);
        }

        /// <summary>The walker's GET IN target on the live car says what the
        /// bay hooks say about a car at home - its name, condition and miles -
        /// and carries INSPECT as its second verb; and nobody drives a car off
        /// the lift.</summary>
        void HookForecourt()
        {
            ForecourtMode.GetInRefusal = () =>
                liveSt != null && (liveSt.height > 0.001f || liveSt.target > 0.001f)
                    ? "SET IT BACK DOWN FIRST" : null;
            ForecourtMode.DecorateCarTarget = t =>
            {
                var car = S.ActiveCar;
                if (car == null || !LiveHere) return;
                var spec = CarCatalog.Get(car);
                t.title = car.displayName.ToUpperInvariant() + "   ·   YOURS";
                t.detail = Condition(car) + "   ·   " + car.odoMiles.ToString("N0") + " mi" +
                           (spec != null ? "   ·   " + spec.name : "");
                bool open = Inspection.OpenToday(S, car);
                t.action2 = open ? "CARRY ON INSPECTING IT" : "INSPECT IT  (a time slot)";
                t.onUse2 = () => OpenInspection(car);
            };
            ForecourtMode.Instance?.Relabel();
        }

        void GoHome(string tab)
        {
            if (embedded) { Leave(tab); return; }
            LifeHomeScreen.PendingTab = tab;
            LifeSimManager.Save();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(0);
        }
    }
}
