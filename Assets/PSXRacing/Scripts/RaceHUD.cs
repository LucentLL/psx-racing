using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// Updates the UGUI HUD: speed, gear, RPM bar, lap, times, position,
    /// countdown and results.
    ///
    /// Every text field is change-gated. Assigning Text.text rebuilds the mesh
    /// and allocates, and most of these values change once a lap — rebuilding
    /// all seven strings every frame was the single largest managed allocation
    /// in the game.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        public CarController car;
        /// <summary>The analog dials, which own the speed and the gear. The
        /// HUD used to print both in a corner as well, and a number in the
        /// corner and a number on the instrument are the same number — printing
        /// it twice is how a HUD ends up with a readout that disagrees with its
        /// own gauge. The dials themselves no longer print either: the needle
        /// IS the speedometer, and the gear has its own small panel beside the
        /// tach when nothing else on screen is showing it.</summary>
        public GaugeCluster cluster;
        public Text lapText;
        public Text timeText;
        public Text lastLapText;
        public Text posText;
        public Text centerText;
        /// <summary>Flashes the name of the camera view for a moment after it
        /// changes. Six views are worth having only if the player can tell
        /// which one they just switched to.</summary>
        public Text camText;

        /// <summary>
        /// WRONG WAY, under the stuck watchdog and over everything else.
        ///
        /// Under it because being wedged on your roof is the more urgent news
        /// and the two can be true at once; over the pump and the venue prompts
        /// because none of those matter while you are driving at the field.
        /// The AI have had this test since P2 and act on it silently; the
        /// player gets told and left to steer.
        /// </summary>
        string WrongWayPrompt() =>
            stuck != null && stuck.WrongWay ? "WRONG WAY" : null;

        /// <summary>The player car's stuck watchdog. Its prompt takes over the
        /// centre banner while racing — the banner is empty then anyway, and a
        /// car that cannot move is the only thing worth saying at that
        /// moment.</summary>
        public StuckRecovery stuck;

        /// <summary>The live tank. Optional — a scene built before fuel existed
        /// simply has no gauge.</summary>
        public FuelTank tank;
        /// <summary>Level text beside the bar: "FUEL 62%".</summary>
        public Text fuelText;
        /// <summary>The bar itself. Emptied by shrinking the rect from the left
        /// edge, so it needs no sliced sprite and no fill mode.</summary>
        public RectTransform fuelFill;
        /// <summary>Full width of the fill, in framebuffer pixels. Set by the
        /// builder alongside the rect, because reading sizeDelta back on the
        /// frame the rect was created is the stale-read trap the menus already
        /// learned about the hard way.</summary>
        public float fuelFillWidth = 46f;

        static readonly Color FuelOk = new Color(0.55f, 0.95f, 0.6f);
        static readonly Color FuelLow = new Color(1f, 0.78f, 0.25f);
        static readonly Color FuelOut = new Color(1f, 0.35f, 0.3f);

        int lastFuelPct = int.MinValue;
        /// <summary>Whether the fuel bar is up: 1 shown, 0 hidden because a
        /// dial is carrying the fuel gauge, -1 not decided since something
        /// else hid it (the replay, getting out of the car).</summary>
        int fuelBarShown = -1;

        /// <summary>
        /// The temperature warning light, and why it is not on the cluster.
        ///
        /// The coolant NEEDLE is on the cluster, where a needle belongs, and it
        /// is the instrument: it moves the whole time and it is what a driver
        /// learns to read. This is the other half of what a real car does — the
        /// lamp that comes on when the needle has gone somewhere it should not,
        /// because a needle is something you have to look AT and a lamp is
        /// something that appears in the corner of your eye at 180 km/h.
        ///
        /// Built at runtime rather than by the scene baker, deliberately: every
        /// circuit, stage, city and town scene in the project is already baked,
        /// and a HUD element added to the builder would be missing from all of
        /// them until each one is rebuilt. This one exists the first frame it
        /// is needed, in every scene that has ever been baked.
        /// </summary>
        EngineTemp temp;
        bool tempFound;
        Text tempText;
        string lastTempLabel;

        EngineTemp Temp
        {
            get
            {
                if (tempFound) return temp;
                tempFound = true;
                // Off the tank, which the builder already wires to the player
                // car, and off the race manager when there is no tank — a
                // preview scene, or one baked before fuel existed.
                var go = tank != null ? tank.gameObject
                       : RaceManager.Instance != null && RaceManager.Instance.playerCar != null
                            ? RaceManager.Instance.playerCar.gameObject : null;
                temp = go != null ? go.GetComponent<EngineTemp>() : null;
                return temp;
            }
        }

        /// <summary>Set by RaceHandoffApplier from the car's faults. A dead
        /// cluster blanks speed/gear/tach; a failing tach wanders.</summary>
        public bool hideGauges;
        public bool rpmFlutter;

        int lastLap = int.MinValue;
        int lastPos = int.MinValue;
        int lastTimeCentis = int.MinValue;
        float lastBest = -1f;
        string lastCenter;
        HudDragTree dragTree;
        string lastCam;
        /// <summary>Whether the player has changed view yet this race. Until
        /// they do, the flash carries the control that changes it — after that
        /// they plainly know, and repeating it would be nagging.</summary>
        bool camHintUsed;
        ChaseCamera.View lastCamView;

        /// <summary>How long the camera name stays up after a switch. Long
        /// enough to read at a glance, short enough not to become chrome.</summary>
        const float CamFlashSeconds = 2.4f;

        /// <summary>The OpenStreetMap attribution ODbL requires wherever the
        /// road data is shown, and how long it holds its slot. The city has
        /// always shown it; a stage is the same map data with elevation under
        /// it, so it shows the same line for the same seven seconds.</summary>
        const string OsmAttribution = "MAP DATA (C) OPENSTREETMAP CONTRIBUTORS";
        const float AttributionSeconds = 7f;
        /// <summary>Whether this race is on baked map data. Read once off the
        /// handoff's venue: the HUD serves every scene and a circuit owes
        /// nobody an attribution.</summary>
        bool? stageVenue;
        bool lastAttribution;

        /// <summary>Invariant culture: on a machine with a comma decimal
        /// separator the lap clock would otherwise read 1'23,456.</summary>
        static string FormatTime(float t)
        {
            if (t <= 0f) return "--'--\"---";
            int m = (int)(t / 60f);
            float s = t - m * 60;
            return string.Format(CultureInfo.InvariantCulture, "{0}'{1:00.000}", m, s)
                         .Replace(".", "\"");
        }

        /// <summary>VIEW-1220 (owner, PC133 slide 6: "Fuel % is still on screen ... Road, mode, gps location and
        /// menu button do not need to be visible on HUD either"): the driver's seat carries only what a driver
        /// needs - position, lap or checkpoint, time, the map. No fuel text and bar (the cabin's fuel needle
        /// reads it), no road name, no FREE ROAM label, no signpost line, no MENU button off a touch screen
        /// (ESC / START open the menu). PSX_COCKPIT_CLEANHUD=0 / LAB OLD: as PC133.</summary>
        public static bool CleanCockpitHud = System.Environment.GetEnvironmentVariable("PSX_COCKPIT_CLEANHUD") != "0";

        /// <summary>The clean driver's-seat HUD applies now: the switch, and the cockpit view.</summary>
        public static bool CockpitClean => CleanCockpitHud && ChaseCamera.Current == ChaseCamera.View.Cockpit &&
                                           !RaceReplay.Playing && !OnFoot.ForecourtMode.OnFoot;

        static void Set(Text field, string value)
        {
            // The HUD labels baked into the race scenes are plain Text, not
            // SafeText: make the string drawable here (Glyphs - the player's
            // font has no em dash, and "E - ORDER AT ..." came out holed).
            value = Glyphs.Safe(value);
            if (field != null && field.text != value) field.text = value;
        }

        /// <summary>
        /// The free-roam HUD: the lap slot carries the street name (which is
        /// what Midnight Club printed there, and the single most useful line
        /// in a real city), the clock carries the session, the position slot
        /// says what mode this is, and the centre banner keeps its watchdog
        /// and dry-tank duties. The first seconds also carry the OSM
        /// attribution the road data legally requires.
        /// </summary>
        void UpdateCity(City.CityMode city)
        {
            if (cluster != null)
            {
                cluster.hideGauges = hideGauges;
                cluster.rpmFlutter = rpmFlutter;
            }
            ShowMinimap(null);

            // The venue's own name, not a literal: this same HUD serves the
            // town, and a street called CHARLOTTE two hundred miles from
            // Charlotte was in the first screenshot the owner sent back.
            string street = city.CurrentStreet;
            // VIEW-1220: from the driver's seat no road name, no mode label and no signpost line (the map
            // keeps the way); the OSM attribution keeps its seven seconds.
            bool clean = CockpitClean;
            SetName(clean ? "" : DragStrip.NameAt(car) ?? (string.IsNullOrEmpty(street) ? city.VenueName : street));   // (on the drag strip's grounds: its name)

            int centis = Mathf.FloorToInt(city.SessionSeconds * 100f);
            if (centis != lastTimeCentis) { lastTimeCentis = centis; Set(timeText, FormatTime(city.SessionSeconds)); }

            Set(posText, clean ? "" : "FREE ROAM");
            // The attribution has its seven seconds, then the slot becomes the
            // signpost. Ten restaurants over 2,574 km of road behind a 500 m
            // fog wall are findable only by accident otherwise — the question
            // that prompted this was literally "where are they?". The town has
            // no attribution and no food index; its errand cue rides the same
            // slot instead — where the shift wants you, with the same arrow.
            // The cue is asked every frame, attribution or not: it is also
            // what tells the map where free roam is heading (timer-gated).
            string food = FoodCue();
            Set(lastLapText, city.SessionSeconds < AttributionSeconds && world != null && world.Map != null
                ? OsmAttribution
                : clean ? "" : DragRun.Info ?? Town.TownWorld.Cue ?? food);   // (at the drag strip: his place in line, his lane, his time)

            UpdateFuel(ownsActionButton: false);
            UpdateTemp();

            if (lastCamView != ChaseCamera.Current) { lastCamView = ChaseCamera.Current; camHintUsed = true; }
            string cam = "";
            if (Time.unscaledTime - ChaseCamera.ChangedAt < CamFlashSeconds)
            {
                cam = ChaseCamera.ViewNames[(int)ChaseCamera.Current];
                if (!camHintUsed) cam += "   " + CameraHowTo();
            }
            else cam = PizzaHold.Hint ?? "";     // (a hand on the boxes: how, and what it cannot do meanwhile)
            if (cam != lastCam) { lastCam = cam; Set(camText, cam); }

            string center = !city.Live ? city.VenueName
                : (CarOut.On && !OnFoot.ForecourtMode.OnFoot ? CarOut.Notice(car) : null)   // it cannot go on (12-25)
                  ?? (stuck != null ? stuck.Prompt : null)
                  ?? DragRun.Prompt   // (the drag strip: the staging, the result, the slip)
                  // No WrongWayPrompt here on purpose: UpdateCity only runs
                  // when there is no RaceManager, and the wrong-way test needs
                  // that manager's path, so it is always false on this branch.
                  ?? GasPump.Prompt
                  // THE VENUE BEFORE THE DOOR HANDLE. ForecourtMode used to win
                  // this chain and suppressed itself by reading TownVenue's
                  // AtVenue — a static written in the SAME frame by a component
                  // with no execution order against it, so on the frame the car
                  // stops the banner can read "GET OUT AND WALK" over a junction
                  // that is offering a menu. Ordering the chain by specificity
                  // makes it true regardless of who ran first.
                  ?? Town.TownVenue.Prompt
                  ?? OnFoot.ForecourtMode.Prompt
                  ?? Town.TownEdge.Prompt
                  ?? City.CityRaceStarts.Prompt
                  ?? DriveThru.Prompt
                  ?? SeizedPrompt()
                  ?? HotPrompt()
                  ?? DryTankPrompt()
                  ?? City.FirstDrive.Prompt
                  ?? Town.CityVisit.Prompt
                  ?? "";
            var glass = centerText != null && centerText.canvas != null ? ((RectTransform)centerText.canvas.transform).rect.size : Vector2.zero;
            if (center != lastCenter || glass != centerGlass) { lastCenter = center; centerGlass = glass; Set(centerText, center); BesideMenu(centerText, glass); }
            HudDragTree.Tick(transform, car, ref dragTree);   // (the lamps of his tree beside those words)

            // ONE DECISION PER FRAME FOR THE ONE CONTEXTUAL BUTTON A PHONE HAS.
            //
            // This used to be a RECLAIM: UpdateFuel hid the button for a nozzle
            // that does not exist out here, and this chain took it back twenty
            // lines later. Both calls land inside the same Update, so the
            // button's GameObject was SetActive(false) and SetActive(true)
            // again on every rendered frame the player spent in free roam —
            // and a UI object deactivated under a finger has its press
            // cancelled. Whatever else that costs, it is not something to leave
            // in the path of the only button that opens a menu.
            //
            // Ordered by who is PROMPTING, most specific first, and it always
            // ends by clearing: a chain with no else leaves a stale label on
            // screen from the last thing that wanted it.
            var cityTouch = TouchControls.Instance;
            if (cityTouch != null)
            {
                if ((GasPump.AtPump && GasPump.Prompt != null) || OnFoot.ForecourtMode.OfferFuel)
                    cityTouch.SetAction(true, "FUEL");
                else if (City.CityRaceStarts.AtStart) cityTouch.SetAction(true, "START");
                else if (DragRun.AtSlip) cityTouch.SetAction(true, DragRun.Action);
                else if (DriveThru.AtBay) cityTouch.SetAction(true, "ORDER");
                else if (Town.TownVenue.AtVenue) cityTouch.SetAction(true, "OPEN");
                // No edge branch: a zone line opens its menu on crossing and
                // never asks to be pressed (TownEdge.AtEdge is always false).
                else if (OnFoot.ForecourtMode.OfferGetOut)
                    cityTouch.SetAction(true, OnFoot.ForecourtMode.OfferWord);
                else cityTouch.SetAction(false);
            }
        }


        /// <summary>
        /// Which way to the nearest drive-thru, and how far. An eight-point
        /// arrow relative to where the CAR IS POINTING rather than a compass
        /// bearing, because a player mid-corner can act on "over your left
        /// shoulder" and cannot act on "north-north-east".
        ///
        /// Refreshed on a timer rather than per frame: it is a string built by
        /// concatenation on a screen whose whole design is change-gated, and
        /// the answer moves by a metre a frame.
        /// </summary>
        static readonly string[] FoodArrows =
            { "^", "/^", ">", "\v", "v", "v/", "<", "^\\" };

        float foodNext;
        string foodLine = "";
        string lastCpLine, lastCpCue;

        string FoodCue()
        {
            // No signpost to a counter that does not serve (the CITY edition:
            // DriveThru.Serves). The slot stays empty after the attribution.
            bool guided = City.FirstDrive.Active;
            // ON THE WAY TO THE DRAG STRIP (DRIVE THERE on its page): its gate is the destination.
            if (!guided && world != null && DragVisit.Cue(car, out string stripName, out Vector2 stripAt)) return Toward(stripName, stripAt);
            // THE TOWN'S DROP: the house the order on the seat is for, marked
            // on the map. The signpost line itself is TownWorld.Cue's.
            if (world == null && Town.TownWorld.MapTarget(out Vector2 townDrop))
            {
                if (minimap != null) minimap.SetDestination(townDrop, true);
                return "";
            }
            string visitLabel = null; Vector2 visitAt = default;
            bool visiting = !guided && Town.CityVisit.Cue(out visitLabel, out visitAt);   // a car for sale he is on his way to
            if ((!DriveThru.Serves && !guided && !visiting) || world == null || car == null)
            {
                if (minimap != null) minimap.SetDestination(default, false);
                return "";
            }
            if (Time.unscaledTime < foodNext) return foodLine;
            foodNext = Time.unscaledTime + 0.4f;

            string label = visiting ? visitLabel : City.FirstDrive.TargetLabel;
            Vector2 at = visiting ? visitAt : City.FirstDrive.Target;
            float dist = Vector2.Distance(at, new Vector2(car.transform.position.x, car.transform.position.z));
            if (visiting ? false : guided ? !City.FirstDrive.HasTarget
                       : !world.NearestFood(car.transform.position, out label, out at, out dist))
            {
                foodLine = "";
                if (minimap != null) minimap.SetDestination(default, false);
                return foodLine;
            }
            // The map routes there along the streets (its GPS line) ...
            if (minimap != null) minimap.SetDestination(at, true);

            // Standing in the car park already: the order prompt says the rest.
            if (dist < 30f) { foodLine = label; return foodLine; }

            // ... and where it has a route, the distance here is the ROAD
            // distance it prints under its arrow: one number, not two.
            if (minimap != null && minimap.GpsRemaining(out float road)) dist = road;
            return foodLine = Arrowed(label, at, dist);
        }

        /// <summary>The line and the route to a place he chose himself.</summary>
        string Toward(string label, Vector2 at)
        {
            if (Time.unscaledTime < foodNext) return foodLine;
            foodNext = Time.unscaledTime + 0.4f;
            float dist = Vector2.Distance(at, new Vector2(car.transform.position.x, car.transform.position.z));
            if (minimap != null) { minimap.SetDestination(at, true); if (minimap.GpsRemaining(out float road)) dist = road; }
            return foodLine = Arrowed(label, at, dist);
        }

        /// <summary>Which way it is from his nose, its name and how far.</summary>
        string Arrowed(string label, Vector2 at, float dist)
        {
            Vector3 to = new Vector3(at.x - car.transform.position.x, 0f,
                                     at.y - car.transform.position.z);
            float rel = Vector3.SignedAngle(
                new Vector3(car.transform.forward.x, 0f, car.transform.forward.z), to, Vector3.up);
            int oct = Mathf.RoundToInt(Mathf.Repeat(rel, 360f) / 45f) % 8;

            string range = SpeedUnits.Range(dist);
            return FoodArrows[oct] + "  " + label + "  " + range;
        }

        /// <summary>The city world, for the attribution gate above. Wired by
        /// the city scene builder; null on every circuit.</summary>
        public City.CityWorld world;

        /// <summary>
        /// Name the control the player actually HAS. On a phone there is no C
        /// key, and telling someone to press one on a device without a keyboard
        /// reads as the game not knowing what it is running on — the same
        /// mistake the finish banner used to make about RESTART.
        /// </summary>
        static string CameraHowTo()
        {
            if (TouchControls.Instance != null && TouchControls.Instance.Visible)
                return "(MENU → CAMERA)";
            return UnityEngine.InputSystem.Gamepad.current != null
                ? "(TRIANGLE / Y)" : "(PRESS C)";
        }

        // =================== the map ===================
        //
        // ONE map for free roam and every race, after Need for Speed (2015):
        // HudMinimap. No box - faint roads straight over the picture, the
        // route bright, heading up with the arrow low, rivals as dots and the
        // distance left under the arrow (the owner, 2026-10-26: "I want city
        // and race maps to be more like NFS (not with orange square blocking
        // view)"). Built at runtime, so it reaches every baked venue without
        // a rebake, and rebuilt when the frame's line count or the touch
        // panel changes.
        //
        // WHERE: on a PC in the bottom-LEFT corner, where the reference puts
        // it - below the horizon, over road the car has already passed - and
        // the two dials share the bottom-right (GaugeCluster). On a phone the
        // corners belong to the wheel and the pedals, so it stays at the TOP
        // of the left edge under the lap line, with MENU between it and the
        // wheel and the pizza cam opposite it (2026-09-25).

        /// <summary>Desktop: the map's square as a fraction of the frame
        /// height, and its margin off the left and bottom edges (the dials'
        /// own margin).</summary>
        public const float PcMapFrac = 0.30f, PcMapMarginFrac = 0.03f;
        /// <summary>The desktop map's centre as a fraction of the frame
        /// height. The pizza cam stands level with it unless the speedometer
        /// is in the way, which in the bottom corner it always is.</summary>
        public static float PcMapCentreFrac => PcMapMarginFrac + PcMapFrac * 0.5f;

        /// <summary>
        /// On a PHONE the map goes to the TOP of the left edge, just under the
        /// lap/DROP line — the owner, 2026-09-25: "On mobile, pizza cam and
        /// race map should be top of screen, menu button can be lowered to
        /// middle left". A shade smaller than the desktop map, because the
        /// MENU button stands between it and the steering wheel and a 20:9
        /// phone has only so much left edge.
        /// </summary>
        public const float TouchMapTopFrac = 0.11f, TouchMapFrac = 0.26f;

        /// <summary>
        /// The map's square on a frame <paramref name="frameH"/> units tall:
        /// the anchor it hangs from, its CENTRE's offset from that anchor and
        /// its side. One answer for the game and for DriveHudPreview, which
        /// measures it against the wheel, MENU and the pizza cam.
        /// </summary>
        public static void MapRect(bool touch, float frameH, out Vector2 anchor, out Vector2 centre, out float size)
        {
            if (touch)
            {
                size = Mathf.Max(24f, Mathf.Round(frameH * TouchMapFrac));
                anchor = new Vector2(0f, 1f);
                centre = new Vector2(4f + size * 0.5f, -Mathf.Round(frameH * TouchMapTopFrac) - size * 0.5f);
            }
            else
            {
                size = Mathf.Max(24f, Mathf.Round(frameH * PcMapFrac));
                float m = Mathf.Round(frameH * PcMapMarginFrac);
                anchor = Vector2.zero;
                centre = new Vector2(m + size * 0.5f, m + size * 0.5f);
            }
        }

        HudMinimap minimap;
        int minimapH = -1;
        bool minimapTouch;
        /// <summary>The map, for the tools (HUD previews and shots).</summary>
        public HudMinimap Minimap => minimap;

        int FrameHeight()
        {
            var rt = transform as RectTransform;
            float h = rt != null ? rt.rect.height : 0f;
            return h < 32f ? 240 : Mathf.RoundToInt(h);
        }

        /// <summary>The venue this race is on. The handoff's index when the
        /// race came from the LifeSim; the scene's own name otherwise, so an
        /// editor race on Beech Gap does not draw the city circuit's map.</summary>
        internal static TrackCatalog.TrackDef VenueDef()
        {
            if (RaceHandoff.FromLifeSim) return TrackCatalog.At(RaceHandoff.TrackIndex);
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            foreach (var t in TrackCatalog.Scened) if (t.id == scene) return t;
            return TrackCatalog.At(RaceHandoff.TrackIndex);
        }

        /// <summary>
        /// The map's street network: Charlotte's, where there is one — free
        /// roam, and a city race (whose scene streams the same streets).
        /// Never parsed for a venue that has none: a mountain stage asks for
        /// nothing here.
        /// </summary>
        City.CityMap StreetsHere(bool racing)
        {
            // Free roam's own world, whose graph is the one already parsed
            // (asked for again, not parsed twice, if it has not wired it yet).
            if (world != null) return world.Map != null ? world.Map : City.CityMap.Get();
            var active = City.CityWorld.Active;
            if (active != null && active.Map != null) return active.Map;
            if (racing)
            {
                var v = VenueDef();
                if (v != null && v.IsCityRace) return City.CityMap.Get();
            }
            return null;
        }

        /// <summary>Build the map if it is missing or the frame has changed
        /// under it. <paramref name="rm"/> is the race (null in free roam);
        /// <paramref name="path"/> its route.</summary>
        void EnsureMinimap(RaceManager rm, TrackPath path, bool roam)
        {
            if (car == null) return;
            int h = FrameHeight();
            bool touch = TouchControls.Showing;
            if (minimap != null && minimap.Root != null && h == minimapH && touch == minimapTouch) return;
            if (minimap != null && minimap.Root != null)
            {
                if (Application.isPlaying) Destroy(minimap.Root); else DestroyImmediate(minimap.Root);
            }
            minimap = null;
            minimapH = h;
            minimapTouch = touch;
            var streets = StreetsHere(!roam);
            // The town shares this HUD and has no road graph: no map there —
            // unless it handed the map its roads as lines (the merged town,
            // TownWorld.roadPoints), which is where a delivery's house is
            // marked.
            if (roam && streets == null && !HudMinimap.HasLocalRoads) return;
            MapRect(touch, h, out var anchor, out var centre, out float size);
            minimap = HudMinimap.Create(transform, anchor, centre, size, car.transform,
                                        streets, path, rm, roam);
        }

        /// <summary>Hide the map (a replay, getting out of the car).</summary>
        void HideMinimap()
        {
            if (minimap != null && minimap.Root != null && minimap.Root.activeSelf)
                minimap.Root.SetActive(false);
        }

        void ShowMinimap(RaceManager rm)
        {
            EnsureMinimap(rm, rm != null ? rm.path : null, rm == null);
            if (minimap != null && minimap.Root != null && !minimap.Root.activeSelf)
                minimap.Root.SetActive(true);
        }

        /// <summary>Build the map and lay it out for the car where it stands,
        /// outside play mode — for the screenshot tools, which otherwise
        /// photograph a HUD with no map because nothing calls Update. A scene
        /// with a RaceManager is a race (its rivals are every other car in
        /// the scene); one without is free roam, heading for the nearest
        /// food.</summary>
        public void PreviewMap()
        {
            minimapH = -1;
            var rm = Object.FindAnyObjectByType<RaceManager>();
            EnsureMinimap(Application.isPlaying ? rm : null, rm != null ? rm.path : null, rm == null);
            if (minimap == null) return;
            minimap.Root.SetActive(true);
            if (minimap.freeRoam && world != null && car != null
                && world.NearestFood(car.transform.position, out _, out Vector2 at, out _))
                minimap.SetDestination(at, true);
            minimap.PreviewNow();
            HudOnTop.Apply(minimap.Root);
        }

        /// <summary>Tools only: build the map again from scratch.</summary>
        public void RebuildPreviewMap() => PreviewMap();

        // =================== the replay readout ===================
        //
        // While the replay plays the HUD is the spectator's: the lap, clock
        // and position of the car being watched at the moment being watched,
        // REPLAY and the car's name in the corner the reference put them in,
        // and none of the driver's things — no fuel, no map, no cluster.

        bool replayWasOn;
        Text replayText, replayCarText;

        Text MakeHudText(string name, Vector2 anchor, Vector2 pos, int size, TextAnchor align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<SafeText>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.color = Color.white;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            // An edge on every side (the colour pass, C9; HudOnTop.OutlineText).
            HudOnTop.AddOutline(go);
            var rt = t.rectTransform;
            rt.anchorMin = anchor; rt.anchorMax = anchor;
            rt.pivot = new Vector2(anchor.x, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(200f, 30f);
            HudOnTop.Apply(go);
            return t;
        }

        void OnReplayToggled(bool on)
        {
            if (on)
            {
                if (replayText == null)
                {
                    replayText = MakeHudText("Replay", new Vector2(0f, 0f), new Vector2(10f, 30f), 12, TextAnchor.MiddleLeft);
                    replayCarText = MakeHudText("ReplayCar", new Vector2(0f, 0f), new Vector2(10f, 16f), 10, TextAnchor.MiddleLeft);
                    replayCarText.color = new Color(0.85f, 0.85f, 0.85f);
                }
                replayText.gameObject.SetActive(true);
                replayCarText.gameObject.SetActive(true);
                if (fuelFill != null && fuelFill.parent != null) fuelFill.parent.gameObject.SetActive(false);
                Set(fuelText, "");
                fuelBarShown = -1;
                HideMinimap();
                var touch = TouchControls.Instance;
                if (touch != null) { touch.SetAction(false); touch.SetContinue(true); }
            }
            else
            {
                if (replayText != null) replayText.gameObject.SetActive(false);
                if (replayCarText != null) replayCarText.gameObject.SetActive(false);
                // Not switched back on here: UpdateFuel decides, because the
                // speedometer may be carrying the fuel gauge.
                fuelBarShown = -1;
                // Every change-gate reset, so the race's own readouts repaint.
                lastLap = int.MinValue; lastPos = int.MinValue;
                lastTimeCentis = int.MinValue; lastBest = -1f;
                lastCenter = null; lastCam = null; lastTipLine = null;
                lastFuelPct = int.MinValue;
                lastFuelColor = new Color(-1f, -1f, -1f, -1f);
            }
        }

        void UpdateReplay(RaceManager rm)
        {
            var rp = RaceReplay.Instance;
            if (rp == null) return;
            // THE CAMCORDER (2026-11-16): the tape's own OSD (CamcorderOSD) is
            // the whole readout - a bystander's tape has no lap counter on it.
            if (rp.Mode == RaceReplay.CamMode.Camcorder || Camcorder.Vcr)
            {
                SetName(""); Set(timeText, ""); lastTimeCentis = int.MinValue;
                Set(lastLapText, ""); Set(posText, "");
                Set(centerText, rp.Paused && !Camcorder.Vcr ? "PAUSED" : "");
                Set(replayText, ""); Set(replayCarText, "");
                Set(camText, Time.unscaledTime - rp.ModeChangedAt < CamFlashSeconds ? RaceReplay.CamNames[(int)rp.Mode] : "");
                return;
            }
            var f = rp.FocusFrame;
            bool ends = rm.path != null && rm.path.HasEnds;
            SetName(ends ? rm.path.dragLabel : "LAP " + Mathf.Max(1, (int)f.lap) + "/" + rm.totalLaps);
            int centis = Mathf.FloorToInt(rp.ReplayTime * 100f);
            if (centis != lastTimeCentis) { lastTimeCentis = centis; Set(timeText, FormatTime(rp.ReplayTime)); }
            Set(lastLapText, "");
            Set(posText, RaceHandoff.Delivery ? "" : RaceHandoff.RecordRun ? "SOLO RUN" : "POS " + Mathf.Max(1, (int)f.place) + "/" + rm.allCars.Count);
            Set(centerText, rp.Paused ? "PAUSED" : "");
            Set(replayText, "REPLAY");
            Set(replayCarText, rp.FocusName);
            string cam = Time.unscaledTime - rp.ModeChangedAt < CamFlashSeconds
                ? RaceReplay.CamNames[(int)rp.Mode]
                : ReplayHowTo();
            Set(camText, cam);
        }

        /// <summary>The replay's controls, named for the device in hand.</summary>
        static string ReplayHowTo()
        {
            if (TouchControls.Instance != null && TouchControls.Instance.Visible) return "";
            return UnityEngine.InputSystem.Gamepad.current != null
                ? "A PLAY/PAUSE   D-PAD SKIP / CAR   Y CAMERA   B EXIT"
                : "SPACE PLAY/PAUSE   ARROWS SKIP / CAR   C CAMERA   ESC EXIT";
        }

        /// <summary>The line under the results that offers the replay.</summary>
        static string ReplayOffer(bool touch)
        {
            var rp = RaceReplay.Instance;
            // ...and SAVE TO TAPE under it (TapeOffer, 2026-11-16).
            if (rp == null || !rp.Available) return TapeOffer.OfferLine(touch);
            if (touch) return "\nTAP REPLAY TO WATCH IT BACK" + TapeOffer.OfferLine(touch);
            return (UnityEngine.InputSystem.Gamepad.current != null
                ? "\nX / SQUARE FOR REPLAY" : "\nV FOR REPLAY") + TapeOffer.OfferLine(touch);
        }

        void Awake()
        {
            HudOnTop.Apply(gameObject);
            if (centerText != null)
            {
                var rt = centerText.rectTransform;
                midAnchor = rt.anchorMin; midPivot = rt.pivot; midPos = rt.anchoredPosition;
                midSize = rt.sizeDelta; midAlign = centerText.alignment; midFont = centerText.fontSize;
            }
            PlaceBanner(false);
        }

        Vector2 midAnchor, midPivot, midPos, midSize, centerGlass;
        TextAnchor midAlign;
        int midFont;
        bool bannerPlaced, bannerMid;

        /// <summary>
        /// NOTHING OVER THE LINE OF SIGHT, even an important notice (owner,
        /// 2026-11-06). In code rather than the builder so that every scene
        /// already baked moves too: a notice hangs under the timer, in the sky
        /// or the cabin roof, and grows downwards. The lights and the finish
        /// sheet share this Text and keep the middle: nobody is driving yet, or
        /// any more.
        /// </summary>
        void PlaceBanner(bool mid)
        {
            if (centerText == null || (bannerPlaced && bannerMid == mid)) return;
            bannerPlaced = true;
            bannerMid = mid;
            var rt = centerText.rectTransform;
            rt.anchorMin = rt.anchorMax = mid ? midAnchor : new Vector2(0.5f, 1f);
            rt.pivot = mid ? midPivot : new Vector2(0.5f, 1f);
            rt.anchoredPosition = mid ? midPos : new Vector2(0f, -44f);
            rt.sizeDelta = mid ? midSize : new Vector2(640f, 100f);
            centerText.alignment = mid ? midAlign : TextAnchor.UpperCenter;
            centerText.fontSize = mid ? midFont : Mathf.Min(midFont, 16);
        }

        /// <summary>
        /// THE TOP LEFT CORNER IS THE MENU BUTTON'S ON A PC (owner, PC136 slide 19: "NODA" lay half under it). The
        /// name of the road, the lap, the checkpoint or the drop stands beside the button, on the timer's line; with
        /// the touch panel up MENU is at the wheel and the corner is the name's. The button is on the device's
        /// canvas and this is on the frame's, so its edge is worked out in the frame's own units. In code rather
        /// than the builder, so every scene already baked moves too.
        /// </summary>
        public static float NameLeft(bool touch, Vector2 frame)
        {
            if (touch) return NameTouchX;
            float s = Mathf.Sqrt(frame.x / 1280f * (frame.y / 720f));   // (PauseMenu's CanvasScaler, match 0.5)
            return PauseMenu.BesideButton * s;
        }

        /// <summary>Two offers in one line ("... · SQUARE / X - GET OUT") reach under the MENU button on a 4:3 screen (12-26): there
        /// they stand on two lines.</summary>
        static void BesideMenu(Text t, Vector2 frame)
        {
            if (t == null || !PauseMenu.InCorner || frame.x < 1f) return;
            var at = t.text.IndexOf(" · ", System.StringComparison.Ordinal);
            if (at < 0 || t.text.IndexOf('\n') >= 0) return;
            if (frame.x * 0.5f - t.preferredWidth * 0.5f > NameLeft(false, frame)) return;
            t.text = t.text.Substring(0, at).TrimEnd() + "\n" + t.text.Substring(at + 3).TrimStart();
        }

        /// <summary>
        /// How a name is written between the button and the timer: as it is, in the HUD's 12, wherever it fits. Else the
        /// first of a road's two names; then Boulevard as a street sign has it, Blvd; then in smaller letters; and where
        /// they would be too small to read, without its last words (a letter of the 240-line picture is twice the size).
        /// </summary>
        public static string NameFit(string said, float left, Vector2 frame, System.Func<string, float> wideAt12, out int size)
        {
            float room = frame.x * 0.5f - TimerHalf - left, wide = wideAt12(said);
            int least = NameLeast(frame.y);
            size = NameSize;
            if (wide <= room) return said;
            int two = said.IndexOf(" / ", System.StringComparison.Ordinal);
            if (two > 0) { said = said.Substring(0, two); wide = wideAt12(said); if (wide <= room) return said; }
            string sign = said + " ";
            for (int i = 0; i < OnASign.Length; i += 2) sign = sign.Replace(OnASign[i], OnASign[i + 1], System.StringComparison.OrdinalIgnoreCase);
            if (sign.Length <= said.Length)
            {
                said = said == said.ToUpperInvariant() ? sign.ToUpperInvariant().TrimEnd() : sign.TrimEnd();
                wide = wideAt12(said);
                if (wide <= room) return said;
            }
            size = Mathf.FloorToInt(NameSize * room / wide);
            for (int cut; size < least && (cut = said.LastIndexOf(' ')) > 0;)
            {
                said = said.Substring(0, cut);
                size = Mathf.FloorToInt(NameSize * room / wideAt12(said));
            }
            size = Mathf.Clamp(size, least, NameSize);
            return said;
        }

        static readonly string[] OnASign =
        {
            " Boulevard ", " Blvd ", " Street ", " St ", " Road ", " Rd ", " Avenue ", " Ave ", " Drive ", " Dr ",
            " Parkway ", " Pkwy ", " Highway ", " Hwy ", " Expressway ", " Expy ", " Freeway ", " Fwy ", " Lane ", " Ln ",
            " Court ", " Ct ", " Place ", " Pl ", " Circle ", " Cir ", " Terrace ", " Ter ",
            " North ", " N ", " South ", " S ", " East ", " E ", " West ", " W ",
        };

        /// <summary>How wide a string is in the name's own type at 12, in the frame's units.</summary>
        public static float NameWide(Text t, string s)
        {
            var g = t.GetGenerationSettings(Vector2.zero);
            g.fontSize = NameSize;
            return t.cachedTextGeneratorForLayout.GetPreferredWidth(s, g) / t.pixelsPerUnit;
        }

        public const int NameSize = 12;
        public static int NameLeast(float lines) => lines > 240f ? 9 : 7;
        /// <summary>Half the timer's width with ten minutes on it, and the space before it.</summary>
        public const float TimerHalf = 38f;
        const float NameTouchX = 44f;

        Vector2 nameFrame;
        bool nameTouch;
        string nameSaid, nameShown;

        /// <summary>The top left line: the road, the lap, the checkpoint, the drop.</summary>
        void SetName(string s)
        {
            if (lapText == null || s == nameSaid) return;
            nameSaid = s;
            nameShown = null;
        }

        void LateUpdate()
        {
            if (lapText == null) return;
            nameSaid ??= lapText.text ?? "";    // (what the scene was built with, until the race says something)
            var frame = ((RectTransform)transform).rect.size;
            bool touch = TouchControls.Showing;
            if (nameShown != null && frame == nameFrame && touch == nameTouch) return;
            nameFrame = frame; nameTouch = touch;
            float left = NameLeft(touch, frame);
            nameShown = NameFit(Glyphs.Safe(nameSaid), left, frame, s => NameWide(lapText, s), out int size);
            lapText.fontSize = size;
            lapText.rectTransform.anchoredPosition = new Vector2(left, lapText.rectTransform.anchoredPosition.y);
            lapText.text = nameShown;
        }

        /// <summary>Whether the last frame was drawn for somebody on foot.
        /// Drives the one-shot blank/restore below.</summary>
        bool lastFoot;

        /// <summary>
        /// A driver's HUD for a player who is not driving is noise — the lap
        /// clock, the fuel bar and the mode banner were all still printing over
        /// the walk-around view, reported as "while walking, I still see race
        /// car UI on screen". Blank the lot on the way out of the car and
        /// reset every change-gate on the way back in, so the fields repaint
        /// with live values rather than trusting stale ones.
        /// </summary>
        bool OnFootNow()
        {
            bool foot = OnFoot.ForecourtMode.OnFoot;
            if (foot == lastFoot) return foot;
            lastFoot = foot;
            if (foot)
            {
                SetName(""); Set(timeText, ""); Set(lastLapText, "");
                Set(posText, ""); Set(centerText, ""); Set(camText, "");
                Set(fuelText, "");
                HideMinimap(); HudDragTree.Off(dragTree);
                if (fuelFill != null && fuelFill.parent != null)
                    fuelFill.parent.gameObject.SetActive(false);
                fuelBarShown = -1;
                var touch = TouchControls.Instance;
                if (touch != null) { touch.SetAction(false, ""); touch.SetContinue(false); }
            }
            else
            {
                // UpdateFuel puts the bar back, if no dial is carrying fuel.
                fuelBarShown = -1;
                lastLap = int.MinValue; lastPos = int.MinValue;
                lastTimeCentis = int.MinValue; lastBest = -1f;
                lastCenter = null; lastCam = null; lastTipLine = null;
                lastFuelPct = int.MinValue;
                lastFuelColor = new Color(-1f, -1f, -1f, -1f);
            }
            return foot;
        }

        void Update()
        {
            var rm = RaceManager.Instance;
            if (car == null) return;
            if (OnFootNow()) return;
            if (rm == null)
            {
                // No RaceManager means Charlotte: same canvas, no laps to count.
                var city = City.CityMode.Instance;
                if (city != null) UpdateCity(city);
                return;
            }
            var p = rm.GetProgress(car);

            bool replaying = RaceReplay.Playing;
            if (replaying != replayWasOn) { replayWasOn = replaying; OnReplayToggled(replaying); }
            if (replaying) { UpdateReplay(rm); return; }

            // A dead instrument cluster ($350 to fix) blanks the readouts rather
            // than hiding the widgets: the player should see that the gauges are
            // broken, not that the HUD is missing.
            if (cluster != null)
            {
                cluster.hideGauges = hideGauges;
                cluster.rpmFlutter = rpmFlutter;
            }

            bool drag = rm.path != null && rm.path.drag;
            bool ends = rm.path != null && rm.path.HasEnds;

            if (p != null)
            {
                // A strip has no laps to count, so the slot names the distance
                // instead — "LAP 1/1" on a quarter mile is a readout that tells
                // the player nothing they did not already know. A stage names
                // its run the same way.
                if (RaceHandoff.Delivery && (ends || rm.Sprint))
                {
                    // A delivery is a SPRINT to a door: the slot says how far
                    // the door is rather than a lap count that never reaches
                    // 2 — and on a stage it replaces the run's name for the
                    // same reason. The range is a float that moves every
                    // frame, so it is timer-gated and rounded before it is
                    // allowed anywhere near Text.text.
                    UpdateDropRange(p, rm);
                }
                else if (rm.Checkpoints != null)
                {
                    // A CHECKPOINT RACE: CHECKPOINT k/N (with the lap on a circuit of more than one), FINISH for the
                    // last gate. Change-gated: the string only moves at a gate or a lap.
                    string cpLine = rm.Checkpoints.LapLine(car);
                    if (cpLine != lastCpLine) { lastCpLine = cpLine; SetName(cpLine); }
                }
                else
                {
                    // A sprint round part of a loop is ONE run too: its
                    // finish's name, not "LAP 1/1".
                    bool oneRun = ends || rm.Sprint;
                    int lap = oneRun ? 1 : Mathf.Min(p.lap, rm.totalLaps);
                    if (lap != lastLap)
                    {
                        lastLap = lap;
                        SetName(oneRun ? rm.path.dragLabel : "LAP " + lap + "/" + rm.totalLaps);
                    }
                }

                // The clock only needs redrawing when a hundredth ticks over.
                int centis = Mathf.FloorToInt(p.raceTime * 100f);
                if (centis != lastTimeCentis) { lastTimeCentis = centis; Set(timeText, FormatTime(p.raceTime)); }

                // On a stage the BEST slot carries the map attribution for its
                // first seconds — it has nothing to say before the first lap
                // anyway — and hands the slot back by resetting the change-
                // gate, so it repaints on the next frame rather than waiting
                // for a best lap that a point-to-point run never sets.
                if (stageVenue == null)
                {
                    // A city race is on OpenStreetMap data too.
                    var venue = TrackCatalog.At(RaceHandoff.TrackIndex);
                    stageVenue = venue.stage || venue.IsCityRace;
                }
                bool attribution = stageVenue.Value && p.raceTime < AttributionSeconds;
                if (attribution != lastAttribution) { lastAttribution = attribution; lastBest = -1f; }
                if (attribution)
                    Set(lastLapText, OsmAttribution);
                else if (rm.Checkpoints != null && rm.Checkpoints.Ready && !p.finished)
                {
                    // the next gate: an arrow relative to the car and the road distance (refreshed 4 times a second)
                    string cue = rm.Checkpoints.Cue(car);
                    if (cue != lastCpCue) { lastCpCue = cue; Set(lastLapText, cue); }
                    lastBest = -1f;
                }
                else if (!Mathf.Approximately(p.bestLapTime, lastBest))
                {
                    lastBest = p.bestLapTime;
                    Set(lastLapText, p.bestLapTime > 0f ? "BEST " + FormatTime(p.bestLapTime) : "");
                }
            }

            int pos = rm.GetPosition(car);
            if (RaceHandoff.Delivery)
            {
                // A delivery has no field, so "POS 1/1" is a readout that tells
                // the player nothing — the slot carries the tip instead. It has
                // to be here and it has to be LIVE: the whole job is now graded
                // on the clock and on the state of the box, and a grade the
                // player only learns about on the results screen is not a rule
                // they can drive to, it is a surprise. Watching it fall as you
                // run late, and drop a band the moment you hit something, is the
                // mechanic.
                UpdateDeliveryTip(p);
            }
            else if (RaceHandoff.RecordRun)
            {
                // A solo run has no position either: the slot carries the time to beat.
                string beat = SoloRun.Instance != null && SoloRun.Instance.Lost != null ? "NO TIME" : beatLine ?? (beatLine = SoloRun.BeatLine(FormatTime));
                if (beat != lastBeatLine) { lastBeatLine = beat; Set(posText, beat); }
            }
            else if (TeamRace.On)
            {
                // two clubs in one race: the score as it stands, beside his place (the letters are the clubs' marks)
                var at = TeamRace.Score(rm);
                if (pos != lastPos || at != lastScore)
                {
                    lastPos = pos; lastScore = at;
                    var us = LifeSim.Clubs.ById(RaceHandoff.ClubRaceClub);
                    Set(posText, "POS " + pos + "/" + rm.allCars.Count + "   " + LifeSim.Clubs.Letter(us) + " " + at.us + " - " + at.them + " " + LifeSim.Clubs.Letter(TeamRace.Against));
                }
            }
            else if (pos != lastPos) { lastPos = pos; Set(posText, "POS " + pos + "/" + rm.allCars.Count); }

            ShowMinimap(rm);
            UpdateFuel();
            UpdateTemp();

            // Unscaled: the pause menu freezes time, and a view switched just
            // before pausing should not have its label frozen on screen with it.
            if (lastCamView != ChaseCamera.Current) { lastCamView = ChaseCamera.Current; camHintUsed = true; }
            string cam = "";
            if (Time.unscaledTime - ChaseCamera.ChangedAt < CamFlashSeconds)
            {
                cam = ChaseCamera.ViewNames[(int)ChaseCamera.Current];
                if (!camHintUsed) cam += "   " + CameraHowTo();
            }
            else cam = PizzaHold.Hint ?? "";
            if (cam != lastCam) { lastCam = cam; Set(camText, cam); }

            string center = null;
            switch (rm.State)
            {
                case RaceManager.RaceState.Countdown:
                    float remaining = rm.CountdownRemaining - 1f;
                    center = LaunchGrid.Banner ?? (remaining > 0f ? Mathf.CeilToInt(remaining).ToString() : "GO!");
                    break;
                case RaceManager.RaceState.Racing:
                    // Priority, most urgent first: the lights, then the stuck
                    // watchdog, then the nozzle, then a dry tank.
                    //
                    // The watchdog is above the pump because it now only speaks
                    // when the car is on its ROOF or pinned against a wall — it
                    // stands down for a car merely parked on a forecourt. When
                    // it does speak on a forecourt, it is because the player
                    // rolled it there, and "HOLD F TO FUEL" over the top of the
                    // only instructions for getting out is the game answering a
                    // question nobody asked.
                    // No "GO!" on a rolling start: the car was already going
                    // when the scene opened. The countdown is zero there so
                    // this is only a guard, but it is the guard that keeps a
                    // banner off a screen the player is already driving on.
                    center = rm.CountdownRemaining > 0f && !rm.RollingStart ? "GO!"
                           : (rm.ResetWaits ? "WAITING FOR A GAP" : null)   // never while RaceManager.PlayerRejoinHoldS is 0 (12-26)
                             ?? (CarOut.On && !OnFoot.ForecourtMode.OnFoot ? CarOut.Notice(car) : null)   // it cannot go on: nothing else on the road matters now (12-25)
                             ?? (stuck != null ? stuck.Prompt : null)
                             ?? WrongWayPrompt()
                             ?? GasPump.Prompt
                             ?? OnFoot.ForecourtMode.Prompt
                             ?? Town.TownVenue.Prompt
                             ?? Town.TownEdge.Prompt
                             ?? DriveThru.Prompt
                             ?? SeizedPrompt()
                             ?? (SoloRun.Instance != null ? SoloRun.Instance.Banner : null)   // a split, a few seconds: a hot engine's line stands on and hid it
                             ?? HotPrompt()
                             ?? DryTankPrompt()
                             ?? rm.Checkpoints?.Banner(car)
                             ?? "";
                    break;
                case RaceManager.RaceState.Finished:
                    // A blacklist challenge is about the name, not the position:
                    // the ladder headline goes first and the timing sheet after.
                    //
                    // And it is ONE RACE OF THREE. "DEFEATED" over the finish
                    // line was true while a challenge was a single race; it is
                    // a lie two races out of three now, so what goes up here is
                    // the leg — the board says who took the rank once the
                    // series is settled.
                    string ladder = !string.IsNullOrEmpty(RaceHandoff.RivalAlias)
                        ? "#" + RaceHandoff.RivalRank + " " + RaceHandoff.RivalAlias +
                          (pos == 1 ? " — YOU TAKE THIS ONE\n" : " — THEY TAKE THIS ONE\n") +
                          (string.IsNullOrEmpty(RaceHandoff.RivalSeries)
                              ? "" : RaceHandoff.RivalSeries + "\n")
                        : "";
                    // Name the control the player actually HAS. On a phone there
                    // is no R key, and telling someone to press one on a device
                    // without a keyboard reads as the game not knowing what it
                    // is running on. The CONTINUE button appears at the bottom of
                    // a touch screen for exactly this moment.
                    bool touch = TouchControls.Instance != null && TouchControls.Instance.Visible;
                    string how = touch ? "TAP CONTINUE"

                               : UnityEngine.InputSystem.Gamepad.current != null ? "PRESS A / CROSS"
                               : "PRESS R";
                    // A drag result is an ET and a trap speed. Reporting a "best
                    // lap" for a single 402 m run would be the circuit's answer
                    // to a question the strip did not ask. A stage result is an
                    // ET too — but a trap speed on a mountain finish line is
                    // drag talk, so the stage sheet is the time alone. A sprint
                    // round part of a circuit is one run as well: its ET is the
                    // result, and "BEST" of one lap nobody completed is blank.
                    string sheet = ends || rm.Sprint
                        ? "\nET " + FormatTime(p != null ? p.finishTime : 0f) +
                          (drag ? "   TRAP " + Mathf.RoundToInt(SpeedUnits.FromKmh(
                                      p != null ? p.trapSpeedKmh : 0f)) + SpeedUnits.Suffix : "")
                        : "\nBEST " + FormatTime(p != null ? p.bestLapTime : 0f);
                    // A delivery is not a race result. Reporting "FINISH! P1" for
                    // a solo run to a customer's door would be the circuit's
                    // answer to a question the job did not ask; what the player
                    // wants at that moment is whether the tip survived.
                    // A rival who crashed out is told HERE and only here (owner,
                    // 2026-11-04: remove the on-screen "Rival - Wrecked Out"
                    // while racing - "this can be discovered once a race is
                    // finished").
                    // THE ARCADE'S FULL DAMAGE (ArcadeDamage): a structural
                    // FAIL ended the player's race. No position, no time.
                    string head = rm.PlayerOut && ArcadeDamage.Dnf
                        ? "DNF\nTHE CAR CANNOT GO ON"
                        : RaceHandoff.RecordRun
                        ? SoloRun.Sheet(p != null ? p.finishTime : 0f, FormatTime)
                        : RaceHandoff.Delivery
                        ? DeliverySheet(p != null ? p.finishTime : 0f)
                        : ladder + (clubSheet ?? (clubSheet = RaceHandoff.ClubRace && RaceHandoff.FromLifeSim ? LifeSim.Clubs.FinishSheet(LifeSim.LifeSimManager.State, RaceHandoff.FinishPos, RaceHandoff.ClubPlaces, RaceHandoff.PurseWin) : "")) +
                          "FINISH!  P" + pos + sheet +
                          (rm.RetiredCount > 0 ? "\n" + rm.RetiredCount + (TeamRace.On ? " CAR" : " RIVAL") +
                                                 (rm.RetiredCount > 1 ? "S" : "") + " OUT (DNF)" : "");
                    center = head +
                             "\n\n" + how +
                             (RaceResults.On && !RaceHandoff.Delivery ? " FOR THE RESULTS"
                              : !RaceHandoff.FromLifeSim ? " TO RESTART"
                              : Edition.HasCareer ? " TO GO HOME" : " TO CONTINUE") +
                             ReplayOffer(touch);
                    break;
            }
            PlaceBanner((rm.State != RaceManager.RaceState.Racing || center == "GO!") && !LaunchGrid.Staging);
            if (center != lastCenter) { lastCenter = center; Set(centerText, center); }
        }

        // =================== the delivery readout ===================
        //
        // Both halves below go through LifeRules.ScoreDelivery, which is also
        // what the apply-back pays from. That is deliberate and it is the whole
        // point of the function existing: a HUD that counts down its own idea of
        // the tip and a wallet that grants a different one is worse than showing
        // nothing, because the player would learn to distrust the number and
        // then the mechanic is invisible again.

        string lastTipLine, beatLine, lastBeatLine;
        /// <summary>A club match at the finish, worked out once (Clubs.FinishSheet).</summary>
        string clubSheet;
        (int, int) lastScore;
        /// <summary>Rebuilt on a timer rather than per frame. It is a string
        /// built out of two floats and every assignment to Text.text rebuilds
        /// the mesh — the same reason every other field on this HUD is
        /// change-gated. Four times a second is faster than a tip actually
        /// moves.</summary>
        float nextTipAt;
        const float TipRefreshSeconds = 0.25f;

        /// <summary>Live damage off the car itself. The stamped
        /// RaceHandoff.DamageScore does not exist until the run ends, and the
        /// point of this readout is to react the instant the player hits
        /// something.</summary>
        CollisionResponder responder;
        bool responderChecked;

        /// <summary>The last DROP range painted, in the units it was painted
        /// at — whole tens of metres under a kilometre, whole hundreds over —
        /// so the slot repaints only when a digit would.</summary>
        int lastDropM = int.MinValue;
        float nextDropAt;

        /// <summary>
        /// "DROP 450 ft" / "DROP 0.8 mi" (or m and km) in the lap slot: how far the door is.
        /// Off RaceManager.RemainingToFinishM, which is the same progress the
        /// standings use. Same cadence as the tip beside it (TipRefreshSeconds)
        /// and the same formatter as the city's food cue, for the same reason:
        /// a range is read at a glance, and tens of metres is the resolution a
        /// driver can act on.
        /// </summary>
        void UpdateDropRange(RaceManager.CarProgress p, RaceManager rm)
        {
            if (lapText == null) return;
            if (Time.unscaledTime < nextDropAt) return;
            nextDropAt = Time.unscaledTime + TipRefreshSeconds;

            float m = Mathf.Max(0f, rm.RemainingToFinishM(p));
            int key = SpeedUnits.RangeKey(m);
            if (key == lastDropM) return;
            lastDropM = key;
            SetName("DROP " + SpeedUnits.RangeText(key));
        }

        void UpdateDeliveryTip(RaceManager.CarProgress p)
        {
            if (posText == null) return;
            if (Time.unscaledTime < nextTipAt) return;
            nextTipAt = Time.unscaledTime + TipRefreshSeconds;

            if (!responderChecked)
            {
                responder = car != null ? car.GetComponent<CollisionResponder>() : null;
                responderChecked = true;
            }

            var drop = LiveDrop(p != null ? p.raceTime : 0f);
            // Short. This is the top-right corner of a 240-line framebuffer at
            // 12 px, and the slot it inherited held "POS 1/4". The box only
            // earns a mention once it has stopped being intact — a state line
            // that is showing the good news every second of every clean run is
            // chrome, and it would push the number that matters off the edge.
            //
            // IT NEVER SAYS "REFUSED" WHILE THE RUN IS GOING. Refusal is the
            // customer's decision, made at a door the player has not reached
            // yet: reported as "it says the pizza is refused before I finished
            // delivery — this is not possible to know until attempting to
            // deliver". What the driver CAN see is the state of the box, so
            // that is what this says. The tip beside it already falls to zero,
            // which is the honest half of the same news.
            // What is still edible decides it (2026-10-02): RUINED only when
            // no pizza is left in its box, a lost pizza is named.
            string order = LifeSim.LifeRules.OrderLabel(drop, LiveBoxes());
            string line = "TIP $" + drop.tip + (order.Length > 0 ? "  " + order : "");
            if (line != lastTipLine) { lastTipLine = line; Set(posText, line); }

        }

        /// <summary>
        /// Score the drop as it stands.
        ///
        /// Off the LIVE responder while the run is going, because
        /// RaceHandoff.DamageScore does not exist until the finish and the point
        /// of the readout is to react the instant the player hits something —
        /// but off the STAMPED numbers once the result is in. RaceManager kills
        /// input at the line and the car keeps rolling; a delivery that coasted
        /// into a barrier on its slowing-down lap would otherwise show a result
        /// screen worse than the one the wallet is about to pay from, which is
        /// the one direction this readout must never drift.
        /// </summary>
        /// <summary>How many boxes the order is: the live rig's while the run
        /// is going, the stamped count after.</summary>
        static int LiveBoxes() => RaceHandoff.ResultReady ? RaceHandoff.CargoBoxes
            : PizzaCargo.Instance != null ? PizzaCargo.Instance.BoxCount : 0;

        LifeSim.LifeRules.DeliveryOutcome LiveDrop(float seconds)
        {
            bool stamped = RaceHandoff.ResultReady;
            // The live cargo while the run is going, the stamped value after —
            // same rule as the damage tally below it, and for the same reason:
            // input dies at the line but the car keeps rolling, and a box that
            // slid off on the slowing-down lap must not make the results screen
            // read worse than the wallet.
            bool live = PizzaCargo.Instance != null && PizzaCargo.Instance.BoxCount > 0;
            float? cargo = stamped
                ? (RaceHandoff.CargoReported ? RaceHandoff.CargoCondition : (float?)null)
                : (live ? PizzaCargo.Instance.EdibleCondition : (float?)null);
            float edible = stamped
                ? (RaceHandoff.CargoReported ? RaceHandoff.CargoConsumable : -1f)
                : (live ? PizzaCargo.Instance.Consumable : -1f);
            // Whether anything was HIT with the order aboard, either leg — a
            // refusal needs it (LifeRules.ScoreDelivery). With no simulation
            // the damage tally is the only model, and it only ever falls
            // because of impacts, so the question answers itself.
            bool hit = cargo == null || RaceHandoff.CarryHit ||
                       (stamped ? RaceHandoff.CargoImpacts > 0
                                : PizzaCargo.Instance != null && PizzaCargo.Instance.Impacts > 0);
            return LifeSim.LifeRules.ScoreDelivery(
                RaceHandoff.DeliveryPay, RaceHandoff.TrackIndex, seconds,
                stamped ? RaceHandoff.DamageScore
                        : (responder != null ? responder.DamageScore : 0f),
                stamped ? RaceHandoff.HardHits
                        : (responder != null ? responder.HardHits : 0),
                inProgress: !stamped, cargoCondition: cargo,
                carryCondition: RaceHandoff.CarryCondition,
                // THE SAME PAR THE WALLET USES. This argument was missing, and
                // ScoreDelivery's own note says what that does: "a par sized to
                // a lap in one and to the sprint in the other would be a tip
                // that changes on the results screen". It defaults to a whole
                // lap, and on anything with a lap (a circuit, a loop stage) the
                // door is 55 to 95 percent of the way round one — so this
                // readout and the DELIVERED sheet graded those runs against a
                // par up to 1.8 times the one they were paid on: the falling
                // tip too generous all run, and a sheet that said "2:15 under
                // par" over a payout that had used a different clock.
                // Point-to-point stages were unaffected; their run is baked.
                dropFraction: RaceHandoff.DeliveryDropFraction,
                hitSomething: hit,
                consumable: edible,
                carryConsumable: RaceHandoff.CarryConsumable);
        }

        string DeliverySheet(float finishTime)
        {
            if (!responderChecked)
            {
                responder = car != null ? car.GetComponent<CollisionResponder>() : null;
                responderChecked = true;
            }
            var drop = LiveDrop(finishTime);
            string clock = LifeSim.LifeRules.DeliveryClock(drop.seconds) +
                           "  (PAR " + LifeSim.LifeRules.DeliveryClock(drop.parSeconds) + ")";
            if (drop.refused)
                return "REFUSED\nthe box was a write-off\n" + clock + "\nNO TIP";
            return "DELIVERED\n" + clock +
                   "\nBOX " + (LifeSim.LifeRules.OrderLabel(drop, LiveBoxes()) is string ol && ol.Length > 0 ? ol : "INTACT") +
                   "\nTIP  " + LifeSim.MenuKit.Money(drop.tip);
        }

        Color lastFuelColor = new Color(-1f, -1f, -1f, -1f);

        /// <summary>
        /// The fuel bar, and the contextual touch button that goes with it.
        ///
        /// The bar is the fallback, not the gauge: whenever the speedometer is
        /// carrying its fuel needle the bar is not drawn at all (see below).
        ///
        /// This one readout lives on the 240-line HUD canvas rather than in the
        /// device-resolution cluster, and the split is the project's own: the
        /// CABIN — what you read under a needle and what you hold — is at device
        /// resolution, and the RACE DATA printed over the world stays at 240
        /// lines. How much fuel is left is race data. It is also the only number
        /// on screen that can end the race on its own, which is why it gets a
        /// bar rather than a line of text: a bar is read at a glance mid-corner
        /// and a percentage is not.
        /// </summary>
        /// <param name="ownsActionButton">False on the free-roam path, which
        /// arbitrates the ACTION button itself against the pump, the order
        /// window, the venues and the door handle. Passing true from two places
        /// that both write the same button every frame is how it ended up being
        /// toggled off and on once per frame.</param>
        void UpdateFuel(bool ownsActionButton = true)
        {
            // ONLY WHEN NO DIAL IS SHOWING IT. The twin-dial speedometer carries
            // a fuel needle, and a bar printing the same reading at the top of
            // the screen was redundant (the owner, 2026-09-21). The bar stays
            // for the layouts with no fuel needle in them: the cockpit binnacle
            // (one dial, coolant only) and a speedometer too small to carry its
            // sub-gauge. Re-decided every frame, because the view can change
            // under it; the replay and on-foot blanks set fuelBarShown back to
            // -1 so this puts back whatever the rule says, not what they found.
            // VIEW-1220: the cockpit's own cluster carries a fuel needle too (owner, PC133: "Fuel % is still
            // on screen, when it should not be since it is on gauge cluster").
            bool bar = !(cluster != null && cluster.CarriesFuel) && !(CockpitClean && CockpitInterior.GaugesShowing);
            if ((bar ? 1 : 0) != fuelBarShown)
            {
                fuelBarShown = bar ? 1 : 0;
                if (fuelFill != null && fuelFill.parent != null)
                    fuelFill.parent.gameObject.SetActive(bar);
                if (!bar) Set(fuelText, "");
                // Repaint from scratch when it comes back.
                lastFuelPct = int.MinValue;
                lastFuelColor = new Color(-1f, -1f, -1f, -1f);
            }

            if (bar && tank != null)
            {
                float pct = Mathf.Clamp(tank.percent, 0f, 100f);

                if (fuelFill != null)
                {
                    float w = fuelFillWidth * pct * 0.01f;
                    var size = fuelFill.sizeDelta;
                    if (!Mathf.Approximately(size.x, w))
                        fuelFill.sizeDelta = new Vector2(w, size.y);

                    Color want = tank.Empty ? FuelOut : tank.Low ? FuelLow : FuelOk;
                    if (want != lastFuelColor)
                    {
                        lastFuelColor = want;
                        var img = fuelFill.GetComponent<Image>();
                        if (img != null) img.color = want;
                        if (fuelText != null) fuelText.color = want;
                    }
                }

                // Ceil, not round: a tank with anything at all in it must not
                // read as 0%, because 0% is the number that means the engine
                // has stopped.
                int shown = tank.Empty ? 0 : Mathf.Max(1, Mathf.CeilToInt(pct));
                if (shown != lastFuelPct)
                {
                    lastFuelPct = shown;
                    Set(fuelText, "FUEL " + shown + "%");
                }
            }

            // The FUEL button only exists while a nozzle is offering itself, and
            // CONTINUE only once the race is over — the two contextual controls
            // that replaced the permanent CAM and RESET pair.
            var touch = TouchControls.Instance;
            if (touch != null)
            {
                bool over = RaceManager.Instance != null &&
                            RaceManager.Instance.State == RaceManager.RaceState.Finished;
                if (ownsActionButton)
                {
                    // The one contextual button offers the replay once the
                    // race is over and there is one to offer.
                    bool replayOffer = over && RaceReplay.Instance != null && RaceReplay.Instance.Available;
                    if (replayOffer) touch.SetAction(true, "REPLAY");
                    else touch.SetAction(!over && ((GasPump.AtPump && GasPump.Prompt != null) ||
                                                   OnFoot.ForecourtMode.OfferFuel), "FUEL");
                }
                touch.SetContinue(over);
            }
        }

        /// <summary>
        /// What to say to a player whose engine just stopped.
        ///
        /// It has to name the way OUT, not just the problem. A dry tank is the
        /// one state in the game the car cannot drive itself out of, so the
        /// banner points at the pause menu, where the fuel truck is.
        /// </summary>
        string DryTankPrompt()
        {
            if (tank == null || !tank.Empty) return null;
            string how = TouchControls.Instance != null && TouchControls.Instance.Visible
                ? "TAP MENU (TOP LEFT)"
                : UnityEngine.InputSystem.Gamepad.current != null ? "PRESS START" : "PRESS ESC";
            return "OUT OF FUEL\n" + how + " TO CALL THE FUEL TRUCK";
        }

        /// <summary>
        /// What to say to a player whose engine has just destroyed itself.
        ///
        /// The same shape as <see cref="DryTankPrompt"/> and for the same
        /// reason: it names the way out. There is no way out of this one on the
        /// road — the car is not going to restart — so what it names is the
        /// door back to the menu, and it says plainly that the car is going
        /// home on a truck, because a player left sitting in a silent car with
        /// no banner would sit there trying to restart it.
        /// </summary>
        string SeizedPrompt()
        {
            var t = Temp;
            // R1a part 2: the structural FAIL takes the same line (DamageRules)
            bool wreck = t != null && DamageRules.Wrecked(t.car);
            if (t == null || (!t.Seized && !wreck)) return null;
            if (CarOut.On) return CarOut.Notice(t.car);
            string how = TouchControls.Instance != null && TouchControls.Instance.Visible
                ? "TAP MENU (TOP LEFT)"
                : UnityEngine.InputSystem.Gamepad.current != null ? "PRESS START" : "PRESS ESC";
            // Answer 8: in a career the leave row reads CALL TOW TRUCK.
            return (t.Seized ? "THE ENGINE HAS LET GO\n" : "THE CAR CANNOT GO ON\n") + how + (CareerDrive.Strict ? " AND PICK CALL TOW TRUCK" : " AND PICK TOW CAR HOME");
        }

        /// <summary>
        /// What to say while heat is cutting power. A playtester lost half the
        /// car's pace to a coolant leak, read it as a mystery governor holding
        /// them to 60 mph, and drove on flat out until the engine let go: the
        /// only clue was a small blinking temperature lamp. This names the cause
        /// and the cure while it is happening. The derate starts at
        /// <see cref="EngineTemp.RedMark"/>, the same point the lamp turns red.
        /// </summary>
        string HotPrompt()
        {
            var t = Temp;
            if (t == null || t.Seized || !t.Overheating) return null;
            // 2026-12-19 (slide 11): warnings are dash lamps, not text - the TEMP lamp says it (WarningLamps)
            if (WarningLamps.On) return null;
            // R0b: the shout without the effect number (it read the derate out
            // as "POWER CUT x%"); the car's own loss of pull says how much.
            return "ENGINE OVERHEATING\nEASE OFF OR IT WILL LET GO";
        }

        /// <summary>The temperature lamp's line when the fuel bar is up: the
        /// bar's rect ends at -45, so this clears it by a line.</summary>
        const float TempUnderBarY = -56f;

        /// <summary>
        /// The warning lamp, top right: under the fuel bar when there is one,
        /// in the fuel line's slot when the speedometer is carrying fuel.
        ///
        /// Two stages, because a gauge is only useful if it warns BEFORE the
        /// damage: amber when the needle is past the middle and climbing, red
        /// and blinking once it is in the band where condition is coming off
        /// the engine every second. Nothing at all the rest of the time — a
        /// permanent temperature readout is chrome, and chrome is what a driver
        /// stops seeing.
        /// </summary>
        void UpdateTemp()
        {
            var t = Temp;
            // the "! TEMP 112C" line is the TEMP lamp now (owner, 2026-12-19, slide 11; WarningLamps)
            bool hot = t != null && !hideGauges && (t.RunningHot || t.Seized) && !WarningLamps.On;
            if (!hot)
            {
                if (tempText != null && tempText.gameObject.activeSelf)
                {
                    tempText.gameObject.SetActive(false);
                    lastTempLabel = null;
                }
                return;
            }

            // In the same right-hand column and on the same canvas the builder
            // puts the fuel readouts on. TempPlayCheck measures where it lands
            // rather than trusting it.
            if (tempText == null)
                tempText = MakeHudText("Temp", new Vector2(1f, 1f),
                    new Vector2(-10f, TempUnderBarY), 10, TextAnchor.MiddleRight);
            if (!tempText.gameObject.activeSelf) tempText.gameObject.SetActive(true);
            // With no fuel bar up (the speedometer is carrying fuel) the lamp
            // takes the fuel line's own slot under the position counter,
            // rather than hanging under a gap the height of a bar.
            float y = fuelBarShown == 0 && fuelText != null
                ? fuelText.rectTransform.anchoredPosition.y : TempUnderBarY;
            var trt = tempText.rectTransform;
            if (!Mathf.Approximately(trt.anchoredPosition.y, y))
                trt.anchoredPosition = new Vector2(trt.anchoredPosition.x, y);

            // A blink rather than a steady lamp once it is doing damage. Half a
            // second on, a fifth off — fast enough to read as an alarm, slow
            // enough not to be mistaken for the game dropping frames.
            bool red = t.Seized || t.Overheating;
            bool lit = !red || t.Seized || Mathf.Repeat(Time.time, 0.7f) < 0.5f;
            string label = t.Seized ? "ENGINE"
                         : red ? "! TEMP " + Mathf.RoundToInt(t.celsius) + "C"
                               : "TEMP " + Mathf.RoundToInt(t.celsius) + "C";
            if (label != lastTempLabel)
            {
                lastTempLabel = label;
                Set(tempText, label);
            }
            var want = !lit ? new Color(1f, 0.35f, 0.3f, 0.15f)
                     : red ? FuelOut : FuelLow;
            if (tempText.color != want) tempText.color = want;
        }
    }
}
