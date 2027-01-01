using System;
using System.IO;

using UnityEditor;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The pictures and the starts of the LIFE round of PC148 (life148-1228). PSX_LIFE148_OUT = folder of the pictures.
    ///   PlayBody: body work ordered at the paint shop's counter, pressed (DeskPlayCheck.BodyWork.cs)
    ///   ShotsBody: the wreck at the paint shop, at the mechanic, on the phone, on MY CARS before and after
    ///   PlaySkip: the question before something booked is skipped, pressed (DeskPlayCheck.SkipAsk.cs)
    ///   PlayGap: the hours between the races of an event and the trunk, pressed (DeskPlayCheck.EventGap.cs)
    ///   ShotsGap: that page at the track, at home, over a week, and the trunk; the event's page with the way in; MAIN
    ///   ShotsRoom: the garage's fridge, parts boxes and tool cases (GarageProps), in Garage.unity
    ///   ShotsSkip: that question over the pages it comes from, at a wide window, 4:3 and two phones; the DRIVE line
    /// </summary>
    public static partial class LifePc148
    {
        static readonly (string, int, int)[] Sizes = { ("16x9", 1920, 1080), ("4x3", 1024, 768), ("phone", 2340, 1080), ("phone_wide", 1998, 891) };
        internal static string Out => DeskShots.Env("PSX_LIFE148_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "life148"));

        public static void PlaySkip() => Play("skip");
        public static void PlayBody() => Play("body");
        public static void PlayGap() => Play("gap");
        public static void PlayGapRace() => Play("gaprace");
        public static void PlayArcade() => Play("arcade");
        public static void PlayHoist() => Play("hoist");
        public static void PlayInvite() => Play("invite");
        internal static void Play(string part)
        {
            Environment.SetEnvironmentVariable("PSX_DESKSHOTS_PLAY", "1");
            Environment.SetEnvironmentVariable("PSX_DESKSHOTS_PLAYONLY", part);
            Directory.CreateDirectory(DeskShots.OutDir);
            DeskShots.faults = 0;
            LifeSimManager.UseScratchSave("DeskShots");
            DeskPlayCheck.Begin();
        }

        /// <summary>His Saturday: ROOKIE CUP, race 1 of 2, MORNING.</summary>
        internal static LifeState Saturday()
        {
            var s = HomePcPreview.PcModelCareer();
            s.playerJob = ""; s.evEntries.Clear(); s.bookings.Clear(); s.dutyLog.Clear();
            s.clubs.Clear();
            var ev = Events.ById("rookie");
            if (!Events.SignUp(s, ev, out string said, 0, true)) Debug.LogError("[Life148] no sign-up: " + said);
            var e = s.evEntries[s.evEntries.Count - 1];
            s.day = Events.RaceDay(ev, e.edition, 0); s.slotIndex = LifeRules.MorningSlot;
            return s;
        }

        public static void ShotsSkip()
        {
            LifeSimManager.UseScratchSave("Life148");
            string dir = Path.Combine(Out, "skip"); Directory.CreateDirectory(dir);
            int cut = 0;
            void Page(string label, string tab, Action<LifeState> set, Func<LifeState, SkipPrompt.Doing?> ask, int blocks = 0, string attending = null)
            {
                LifeSimManager.StartNewGame("Life148", 25, LifeRules.DefaultJobIndex);
                var s = Saturday();
                set?.Invoke(s);
                LifeSimManager.Save();
                Duty.lastNotice = null;
                LifeHomePreview.afterStart = (screen, name) =>
                {
                    var d = ask?.Invoke(LifeSimManager.State);
                    if (d == null) return;
                    var canvas = MenuKit.Canvas(new GameObject("SkipPrompt").transform, "SkipPromptCanvas", SkipPrompt.Order);
                    // (the picture's own size decides the canvas, not the editor window's)
                    var list = SkipAsk.In(LifeSimManager.State, blocks > 0 ? blocks : LifeRules.SleepBlocks(LifeSimManager.State), attending);
                    var size = MenuKit.ScreenSizeOverride;
                    canvas.renderMode = RenderMode.WorldSpace;
                    ((RectTransform)canvas.transform).sizeDelta = new Vector2(MenuKit.DesignHeight * size.x / size.y, MenuKit.DesignHeight);
                    SkipPrompt.Paint(canvas.transform, list, d.Value, () => { }, () => { }, out _, out var safe);
                    // (the cursor as the game shows it)
                    var c = safe.colors; safe.GetComponent<UnityEngine.UI.Image>().color *= c.selectedColor == Color.white ? Color.white : c.selectedColor;
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                };
                int was = LifeHomePreview.clipCount;
                try { LifeHomePreview.Shoot(dir, label, tab, sizes: Sizes); }
                finally { LifeHomePreview.afterStart = null; }
                cut += LifeHomePreview.clipCount - was;
            }
            try
            {
                Page("home_sat_morning", "main", null, null);
                Page("sleep_rookie", "main", null, s => SkipPrompt.Sleeping(s));
                Page("sleep_rookie_last", "main", s => { var e = s.evEntries[s.evEntries.Count - 1]; e.place[0] = Events.NoShow; s.day++; }, s => SkipPrompt.Sleeping(s));
                Page("inspect_rookie", "main", null, s => SkipPrompt.Takes("THE INSPECTION", "INSPECT ANYWAY"), 1);
                Page("sleep_shift_second", "main", s => { s.evEntries.Clear(); s.playerJob = LifeRules.DeliveryJobName; s.jobFrom = 0; s.day += 2; s.slotIndex = LifeRules.EveningSlot;
                    s.dutyLog.Add(new DutyRecord { day = s.day - 4, slot = LifeRules.AfternoonSlot, kind = Duty.KindShift, outcome = Duty.Missed, club = "", note = "" }); }, s => SkipPrompt.Sleeping(s));
                Page("sleep_shift_first", "main", s => { s.evEntries.Clear(); s.playerJob = LifeRules.DeliveryJobName; s.jobFrom = 0; s.day += 2; s.slotIndex = LifeRules.EveningSlot; }, s => SkipPrompt.Sleeping(s));
                Page("sleep_club", "main", s => { s.evEntries.Clear(); s.day--; s.slotIndex = LifeRules.NightSlot; LifeSimSelfTest.SkMember(s, Clubs.ById("american")); }, s => SkipPrompt.Sleeping(s), 1);
                Page("sleep_callout", "main", s => { s.evEntries.Clear(); s.slotIndex = LifeRules.NightSlot; s.day += 3; s.blChallenge = new RankChallenge { alias = "GHOST", deadlineDay = s.day, openedDay = s.day - 3, youLegs = 1 }; }, s => SkipPrompt.Sleeping(s));
                Page("sleep_everything", "main", s =>
                {
                    s.day--; s.slotIndex = LifeRules.NightSlot;   // FRI NIGHT into SAT MORNING and on
                    foreach (var id in new[] { "american", "japanese" }) LifeSimSelfTest.SkMember(s, Clubs.ById(id));
                    LifeRules.Book(s, s.day, LifeRules.NightSlot, 3, false);
                    if (Dyno.Up) DynoShop.Book(s, s.ActiveCar, Duty.Ord(s.day + 1, LifeRules.DawnSlot));
                }, s => SkipPrompt.Sleeping(s), 3);
                Debug.Log("[Life148] SKIP PICTURES DONE, " + cut + " cut texts -> " + dir);
            }
            finally { MenuKit.ScreenSizeOverride = Vector2.zero; }
        }

        /// <summary>BETWEEN THE RACES (LAB "eventgap"): the ROOKIE CUP after race 1 with a bent and tired car, at the track, at home, over
        /// a week, with the race on.</summary>
        public static void ShotsGap()
        {
            LifeSimManager.UseScratchSave("Life148");
            string dir = Path.Combine(Out, "gap"); Directory.CreateDirectory(dir);
            int cut = 0; bool was = EventGap.On; EventGap.On = true;
            string only = DeskShots.Env("PSX_LIFE148_ONLY", "");
            void Page(string label, Action<LifeState, OwnedCar, EventEntry> set, params (string, object)[] fields) => PageOf("eventgap", label, set, fields);
            void PageOf(string tab, string label, Action<LifeState, OwnedCar, EventEntry> set, params (string, object)[] fields)
            {
                if (only != "" && !Array.Exists(only.Split(','), label.Contains)) return;
                LifeSimManager.StartNewGame("Life148", 25, LifeRules.DefaultJobIndex);
                var s = Saturday();
                var e = s.evEntries[s.evEntries.Count - 1];
                var car = s.ActiveCar;
                Bent(s, car);
                e.place[0] = 3; e.prize[0] = Events.ById(e.id).prizes[2];
                s.slotIndex = LifeRules.NoonSlot; s.evTrack = e.Key; s.money = 1240;
                s.tools.Clear(); s.tools.Add(Toolbox.Lamp); s.evPacked.Clear(); s.evPacked.Add(Toolbox.Lamp);
                var part = new SparePart { id = "sp_gap", label = "USED PLUG SET", grade = 70, stat = "engine", add = 12, basePrice = 30 };
                s.partsShelf.Clear(); s.partsShelf.Add(part); s.evPacked.Add(EventGap.PartKey(part));
                set?.Invoke(s, car, e);
                LifeSimManager.Save();
                Duty.lastNotice = null;
                int before = LifeHomePreview.clipCount;
                LifeHomePreview.Shoot(dir, label, tab, sizes: Sizes, fields: fields);
                cut += LifeHomePreview.clipCount - before;
            }
            try
            {
                Page("gap_track", (s, c, e) => { e.plan.Add(DamageModel.PanelId); e.plan.Add("spark_plugs"); });
                Page("gap_track_empty", null);
                Page("gap_home", (s, c, e) => { e.plan.Add("spark_plugs"); e.plan.Add("alternator"); }, ("gapPlace", 1));
                Page("gap_over", (s, c, e) => { s.evTrack = ""; e.awake = false; s.slotIndex = LifeRules.EveningSlot; foreach (var id in new[] { "spark_plugs", "alternator", DamageModel.LampId }) e.plan.Add(id); });
                Page("gap_wreck", (s, c, e) =>
                {
                    foreach (var id in new[] { VisualOnly.PanelId, DamageModel.GlassId, "radiator_leak", "exhaust_damage", "tire_wear", "paint_bubble", "bumper_crack", "strut_wear" })
                    { var f = FaultCatalog.MakeById(id, FaultCatalog.FamilyOf(c)); if (f == null) continue; f.hidden = false; c.faults.Add(f); }
                    e.plan.Add(DamageModel.BarId); e.plan.Add(DamageModel.LampId);
                });
                Page("gap_sound", (s, c, e) => c.faults.Clear());
                Page("gap_now", (s, c, e) => { s.day++; s.slotIndex = LifeRules.MorningSlot; });
                Page("gap_days", (s, c, e) =>
                {
                    s.evEntries.Clear(); s.racingRep = 30f; s.money = 3000; s.day = 1; s.slotIndex = LifeRules.MorningSlot;
                    s.playerJob = LifeRules.DeliveryJobName; s.jobFrom = 0;
                    var ev = Events.ById("jpcup");
                    if (!Events.SignUp(s, ev, out string said, 0, true)) Debug.LogError("[Life148] no sign-up: " + said);
                    var e2 = s.evEntries[s.evEntries.Count - 1];
                    e2.place[0] = 1; e2.prize[0] = ev.prizes[0]; e2.place[1] = 2; e2.prize[1] = ev.prizes[1];
                    s.day = Events.RaceDay(ev, e2.edition, 1); s.slotIndex = LifeRules.NoonSlot; s.evTrack = "";
                    e2.plan.Add("alternator"); e2.plan.Add("spark_plugs");
                });
                // wired: what is patched, what is all back together, home with the road before him, the short tank
                Page("gap_patched", (s, c, e) =>
                {
                    foreach (var f in c.faults) if (f.id == DamageModel.PanelId || f.id == DamageModel.BarId) f.patched = true;
                    c.fuel = 4f; e.plan.Add(DamageModel.LampId);
                    var k = c.faults.Find(f => f.id == "spark_plugs"); var est = Workbench.ForRepair(s, c, k);
                    c.benchJobs.Add(new BenchJob { faultId = "spark_plugs", steps = est.steps, done = est.steps, partInHand = true, minutes = 200 });
                });
                Page("gap_dry", (s, c, e) => { c.fuel = 4f; e.plan.Add("spark_plugs"); });
                Page("gap_at_home", (s, c, e) => { s.evTrack = ""; s.slotIndex = LifeRules.AfternoonSlot; e.plan.Add("alternator"); });
                Page("gap_leave", (s, c, e) => { s.evTrack = ""; s.day++; s.slotIndex = LifeRules.DawnSlot; });
                void Full(LifeState s)
                {
                    s.evTrack = ""; s.slotIndex = LifeRules.MorningSlot;
                    s.tools.Clear(); foreach (var id in new[] { Toolbox.Lamp, Toolbox.Impact, Toolbox.Scope, Toolbox.Lift }) s.tools.Add(id);
                    int n = 0;
                    foreach (var (label, add) in new[] { ("USED ALTERNATOR", 10), ("USED RADIATOR", 12), ("PART-WORN PAIR", 20), ("STRAIGHT DOOR", 12), ("MATCHED SET + TYRES", 30) })
                        s.partsShelf.Add(new SparePart { id = "sp_" + n++, label = label, grade = 62 + n * 4, stat = "engine", add = add, basePrice = 60 });
                }
                PageOf("trunk", "trunk", (s, c, e) => { Full(s); e.place[0] = Events.Pending; }, ("trunkEv", Events.ById("rookie")), ("trunkThen", (Action)(() => { })));
                PageOf("trunk", "trunk_few", (s, c, e) => { s.partsShelf.Clear(); s.tools.Clear(); s.evTrack = ""; s.evPacked.Clear(); }, ("trunkEv", Events.ById("rookie")));
                PageOf("events", "event_pack", (s, c, e) => { Full(s); e.place[0] = Events.Pending; s.day--; }, ("evView", "rookie"));
                PageOf("events", "event_between", (s, c, e) => s.evTrack = "", ("evView", "rookie"));
                PageOf("main", "main_between", (s, c, e) => s.evTrack = "");
                PageOf("inspect", "bench_at_track", (s, c, e) => { }, ("gapBench", true), ("benchFaultId", "spark_plugs"), ("inspectComp", Inspection.Comp.Engine), ("benchSubKey", Workbench.SubOf("spark_plugs", out _).key));
                Debug.Log("[Life148] GAP PICTURES DONE, " + cut + " cut texts -> " + dir);
            }
            finally { MenuKit.ScreenSizeOverride = Vector2.zero; EventGap.On = was; }
        }

        /// <summary>PSX_LIFE148_ROOM=Town: the same rooms in the house at the end of the street; without it the garage's own scene.</summary>
        static void OpenRoom() => UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + DeskShots.Env("PSX_LIFE148_ROOM", "Garage") + ".unity", UnityEditor.SceneManagement.OpenSceneMode.Single);

        /// <summary>From the garage scene's own metres to where the same room stands in this scene (in the town it is turned and up a hill).</summary>
        static Matrix4x4 RoomIn(OnFoot.GarageWorld world) =>
            Matrix4x4.TRS(world.crateAnchor.position, world.crateAnchor.rotation, Vector3.one) * Matrix4x4.TRS(new Vector3(-4.81f, 0.05f, -1.09f), Quaternion.Euler(0f, 180f, 0f), Vector3.one).inverse;

        public static void ShotsRoom()
        {
            LifeSimManager.UseScratchSave("Life148");
            LifeSimManager.StartNewGame("Life148", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar;
            car.upPower = 2; car.upTires = 1; car.upSuspension = 1; car.upBrakes = 3; car.upWeight = 2;
            // (a car whose body has the fine sheets, as most of his have)
            foreach (var spec in CarCatalog.All) { var def = CarModelLibrary.LoadFor(spec); if (def != null && def.key == "civic_eg") { car.specId = spec.id; Debug.Log("[Life148] car " + spec.id + " " + def.key); break; } }
            foreach (var id in new[] { Toolbox.Lamp, Toolbox.Impact, Toolbox.Scope }) if (!s.tools.Contains(id)) s.tools.Add(id);
            LifeSimManager.Save();
            OpenRoom();
            var cam = GameObject.Find("PSXCamera")?.GetComponent<Camera>(); if (cam == null) cam = Camera.main;
            var world = UnityEngine.Object.FindFirstObjectByType<OnFoot.GarageWorld>();
            if (cam == null || world == null) { Debug.LogError("[Life148] no camera or no room"); return; }
            UnityEngine.Object.FindFirstObjectByType<PSXGlobals>()?.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
            world.PreviewBuild();
            // (the hoist as the running game builds it, not its picture sheet)
            OnFoot.HoistLook.Find(world.bays[0], world.rigMaterial);
            var hoist = UnityEngine.Object.FindFirstObjectByType<OnFoot.HoistLook>();
            if (hoist != null) typeof(OnFoot.HoistLook).GetMethod("Dress", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(hoist, null);
            PSXScreenshotTool.HeightOverride = 900;
            var room = RoomIn(world); var back = room.inverse;
            void At(string name, Vector3 eye, Vector3 aim) => PSXScreenshotTool.ShotAs(cam, "life148_" + (DeskShots.Env("PSX_LIFE148_ROOM", "") + "_").TrimStart('_') + name, room.MultiplyPoint3x4(eye), Quaternion.LookRotation(room.MultiplyVector(aim - eye)));
            var body = world.fridge.Find("FridgeBody");
            Vector3 f = back.MultiplyPoint3x4(body.position), c = back.MultiplyPoint3x4(world.crateAnchor.position), t = back.MultiplyPoint3x4(world.toolAnchor.position);
            Debug.Log("[Life148] fridge " + f + " " + body.lossyScale + ", boxes " + c + ", tools " + t + ", floor 0");
            At("door", f + new Vector3(1.4f, 1.1f, -5.5f), f + new Vector3(1.2f, 0.4f, 0f));
            At("room", new Vector3(f.x + 1.6f, 1.62f, f.z + 0.2f), new Vector3(f.x + 1.0f, 0.9f, f.z + 4.5f));
            // from the garage door, past the car; from the small door
            At("from_door", new Vector3(-2.45f, 1.68f, -4.9f), new Vector3(-1.95f, 0.75f, 2.4f));
            At("from_door_high", new Vector3(-3.0f, 2.05f, -5.4f), new Vector3(-2.2f, 0.6f, 2.4f));
            At("from_small_door", new Vector3(-2.6f, 1.68f, 4.2f), new Vector3(-1.7f, 0.5f, 2.3f));
            // the car out of the way, to see what stands behind it
            foreach (var bay in world.bays) foreach (var r in bay.GetComponentsInChildren<Renderer>()) r.enabled = false;
            At("empty", new Vector3(f.x + 1.9f, 1.62f, f.z - 0.4f), new Vector3(f.x + 0.7f, 0.8f, f.z + 4.5f));
            At("from_door_no_car", new Vector3(-3.0f, 1.68f, -5.4f), new Vector3(-2.2f, 0.6f, 2.4f));
            At("wall", new Vector3(c.x + 2.1f, 1.5f, c.z - 1.4f), new Vector3(c.x, 0.5f, c.z - 1.0f));
            At("rack", new Vector3(t.x - 1.9f, 1.62f, t.z - 0.2f), new Vector3(t.x, 1.3f, t.z));
            At("back", new Vector3(c.x + 1.3f, 1.62f, c.z + 0.3f), new Vector3(c.x + 1.3f, 0.6f, c.z + 5f));
            At("back_left", new Vector3(c.x + 2.6f, 1.62f, c.z + 1.0f), new Vector3(c.x, 0.5f, c.z + 3.6f));
            At("back_right", new Vector3(c.x + 0.4f, 1.62f, c.z + 1.0f), new Vector3(c.x + 3.0f, 0.5f, c.z + 3.6f));
            At("fridge", f + new Vector3(1.35f, 0.75f, 0.95f), f + new Vector3(0f, -0.05f, 0f));
            At("fridge_top", f + new Vector3(0.85f, 1.05f, -0.75f), f);
            At("boxes", c + new Vector3(1.0f, 1.57f, 1.2f), c + new Vector3(3.2f, 0.5f, 3.9f));
            At("boxes_near", c + new Vector3(1.9f, 1.4f, 3.0f), c + new Vector3(3.2f, 0.45f, 3.9f));
            At("tools", t + new Vector3(-0.95f, 0.15f, 0.35f), t + new Vector3(0.6f, 0.05f, -0.15f));
            At("shelf_foot", new Vector3(-2.9f, 1.2f, 0.6f), new Vector3(-1.5f, 0f, 1.5f));
            At("wall_foot", new Vector3(-2.6f, 1.0f, 3.4f), new Vector3(-1.4f, 0f, 2.0f));
            PSXScreenshotTool.HeightOverride = 0;
            Debug.Log("[Life148] ROOM PICTURES DONE");
        }

        /// <summary>
        /// THE WAY ROUND THE CAR (coordinator, 12-29: the parts boxes are solid, "but leave a way around the car"): the room walked
        /// by the walker's own capsule against its own colliders, from the car's tail, without the boxes and with them, beside the
        /// car that stands there and beside the widest and longest there is. Every place he got to before he still gets to, but for
        /// where the boxes stand. The map: # solid, . he gets there, o free and out of reach, X lost to the boxes, B the boxes.
        /// </summary>
        public static void RoomWay()
        {
            LifeSimManager.UseScratchSave("Life148");
            LifeSimManager.StartNewGame("Life148", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar;
            car.upPower = 3; car.upTires = 3; car.upSuspension = 3; car.upBrakes = 3; car.upWeight = 3;   // (all the boxes there can be)
            LifeSimManager.Save();
            OpenRoom();
            var world = UnityEngine.Object.FindFirstObjectByType<OnFoot.GarageWorld>(FindObjectsInactive.Include);
            var me = UnityEngine.Object.FindFirstObjectByType<CharacterController>(FindObjectsInactive.Include);
            if (world == null) { Debug.LogError("[Life148] WAY FAILED: no room"); return; }
            // (on the street he is made when he gets out of the car: the size he has in the garage)
            float r = me != null ? me.radius : 0.26f, tall = me != null ? me.height : 1.83f, step = me != null ? me.stepOffset : 0.15f; if (me != null) me.enabled = false;
            world.PreviewBuild();
            var room = RoomIn(world);
            var solid = Array.Find(world.bays[0].GetComponentsInChildren<BoxCollider>(true), x => x.name == "Solid");
            if (solid == null)
            {   // (and the car in it is the one he drives: a block of a car's size on the bay)
                solid = new GameObject("Solid").AddComponent<BoxCollider>();
                solid.transform.SetPositionAndRotation(world.bays[0].position + Vector3.up * 0.6f, room.rotation);
                solid.size = new Vector3(1.72f, 1.2f, 4.10f);
            }
            var boxes = world.crateAnchor.GetComponentsInChildren<BoxCollider>();
            Physics.SyncTransforms();
            Vector3 c = room.inverse.MultiplyPoint3x4(solid.bounds.center), own = solid.size, big = own;
            foreach (var spec in CarCatalog.All)
            {
                var def = CarModelLibrary.LoadFor(spec);
                if (def == null) continue;
                var fit = CarModelLibrary.Fit(def, spec);
                big = Vector3.Max(big, new Vector3(def.colliderSize.x * fit.sx, own.y, def.colliderSize.z * fit.sz));
            }
            const float G = 0.05f; const int NX = 96, NZ = 200;
            float x0 = c.x - 1.9f, z0 = c.z - 3.2f;
            Vector3 At(int x, int z, float y) => room.MultiplyPoint3x4(new Vector3(x0 + x * G, y, z0 + z * G));
            bool failed = false;
            foreach (var (name, size) in new[] { ("his car", own), ("the widest and longest", big) })
            {
                solid.size = size;
                bool[][] free = new bool[2][], got = new bool[2][];
                for (int k = 0; k < 2; k++)
                {
                    foreach (var b in boxes) b.enabled = k == 1;
                    Physics.SyncTransforms();
                    free[k] = new bool[NX * NZ]; got[k] = new bool[NX * NZ];
                    for (int z = 0; z < NZ; z++) for (int x = 0; x < NX; x++)
                        free[k][z * NX + x] = !Physics.CheckCapsule(At(x, z, 0.02f + step + r), At(x, z, 0.02f + tall - r), r, ~0, QueryTriggerInteraction.Ignore) &&
                                              Physics.Raycast(At(x, z, 1f), Vector3.down, 1.3f, ~0, QueryTriggerInteraction.Ignore);
                    // he starts behind the car, in the first free place there
                    var todo = new System.Collections.Generic.Queue<int>();
                    for (int z = Mathf.RoundToInt((c.z + size.z * 0.5f + r + 0.05f - z0) / G); z < NZ && todo.Count == 0; z++) { int i = z * NX + Mathf.RoundToInt((c.x - x0) / G); if (free[k][i]) { got[k][i] = true; todo.Enqueue(i); } }
                    while (todo.Count > 0)
                    {
                        int i = todo.Dequeue(), x = i % NX, z = i / NX;
                        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            int nx = x + dx, nz = z + dz, n = nz * NX + nx;
                            if (nx < 0 || nz < 0 || nx >= NX || nz >= NZ || got[k][n] || !free[k][n]) continue;
                            got[k][n] = true; todo.Enqueue(n);
                        }
                    }
                }
                int lost = 0, before = 0;
                var map = new System.Text.StringBuilder();
                for (int z = NZ - 1; z >= 0; z--)
                {
                    bool line = z % 2 == 0;
                    if (line) map.Append((z0 + z * G).ToString("0.0").PadLeft(6)).Append(' ');
                    for (int x = 0; x < NX; x++)
                    {
                        int i = z * NX + x;
                        bool gone = got[0][i] && !got[1][i], under = !free[1][i] && free[0][i];
                        if (got[0][i]) before++;
                        if (gone && !under) lost++;
                        if (line) map.Append(under ? 'B' : gone ? 'X' : got[1][i] ? '.' : free[1][i] ? 'o' : '#');
                    }
                    if (line) map.Append('\n');
                }
                failed |= lost > 0 || before == 0;
                // and every prompt of these rooms is still seen from somewhere he can stand
                foreach (var h in UnityEngine.Object.FindObjectsByType<OnFoot.FootTarget>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    Vector3 to = h.transform.position, inRoom = room.inverse.MultiplyPoint3x4(to);
                    if (inRoom.x < x0 || inRoom.x > x0 + NX * G || inRoom.z < z0 || inRoom.z > z0 + NZ * G || inRoom.y < 0f || inRoom.y > 2.5f) continue;
                    int near = 0, seen = 0;
                    for (int z = 0; z < NZ; z += 2) for (int x = 0; x < NX; x += 2)
                    {
                        if (!got[1][z * NX + x]) continue;
                        Vector3 eye = At(x, z, 1.62f), d = to - eye;
                        if (d.magnitude > h.range) continue;
                        near++;
                        if (!Physics.Raycast(eye, d.normalized, Mathf.Max(0f, d.magnitude - 0.25f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) seen++;
                    }
                    Debug.Log("[Life148] PROMPT " + h.title + " at " + inRoom.ToString("0.00") + ": seen from " + seen + " of " + near + " places in reach");
                }
                Debug.Log("[Life148] WAY " + (lost > 0 || before == 0 ? "FAILED" : "ok") + ", " + name + " " + size.x.ToString("0.00") + " x " + size.z.ToString("0.00") + ": " + (before * G * G).ToString("0.0") +
                          " m2 walked before, " + (lost * G * G).ToString("0.00") + " m2 cut off by " + boxes.Length + " solid; walker " + r + " / " + tall + " / " + step + ", x from " + x0.ToString("0.00") + "\n" + map);
            }
            Debug.Log("[Life148] WAY " + (failed ? "FAILED" : "ALL OK"));
        }

        /// <summary>
        /// NO GAP IN THE GARAGE'S FLOOR (coordinator, 12-29: "a light blue strip between floor and wall ... looks like sky"): what is
        /// DRAWN under each place of the room, 2.5 cm apart, wall to wall. Only what is drawn counts, and only from above; the yard, a
        /// centimeter under the concrete, is a gap. The map: a letter for each thing, a space where the garage has no floor of its own.
        /// </summary>
        public static void FloorGaps()
        {
            LifeSimManager.UseScratchSave("Life148");
            LifeSimManager.StartNewGame("Life148", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(LifeSimManager.State); LifeSimManager.Save();
            OpenRoom();
            var world = UnityEngine.Object.FindFirstObjectByType<OnFoot.GarageWorld>(FindObjectsInactive.Include);
            if (world == null) { Debug.LogError("[Life148] FLOOR FAILED: no room"); return; }
            world.PreviewBuild();
            var room = RoomIn(world); var back = room.inverse;
            const int L = 31; int mask = 1 << L;
            const float X0 = -5.8f, X1 = -0.9f, Z0 = -5.6f, Z1 = 5.0f, G = 0.025f;
            var on = new System.Collections.Generic.Dictionary<Collider, MeshRenderer>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var f = r.GetComponent<MeshFilter>();
                if (!r.enabled || f == null || f.sharedMesh == null || Array.Exists(world.bays, bay => r.transform.IsChildOf(bay))) continue;
                Vector3 c = back.MultiplyPoint3x4(r.bounds.center); float reach = r.bounds.extents.magnitude;
                if (c.x + reach < X0 || c.x - reach > X1 || c.z + reach < Z0 || c.z - reach > Z1) continue;
                var go = new GameObject(r.name) { layer = L };
                go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); go.transform.localScale = r.transform.lossyScale;
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = f.sharedMesh; on[mc] = r;
            }
            Physics.SyncTransforms();
            bool Down(float x, float z, out RaycastHit h) => Physics.Raycast(room.MultiplyPoint3x4(new Vector3(x, 0.10f, z)), Vector3.down, out h, 0.6f, mask);
            // the walls as they are drawn, a hand above the floor
            float mid = -3.56f;
            var letters = new System.Collections.Generic.Dictionary<string, char>(); string abc = "abcdefghijklmnopqrstuvwxyz";
            var map = new System.Text.StringBuilder(); int gaps = 0, cells = 0; float widest = 0f; string where = "";
            for (float z = Z1; z >= Z0; z -= G)
            {
                float Wall(Vector3 way) => Physics.Raycast(room.MultiplyPoint3x4(new Vector3(mid, 0.9f, z)), room.MultiplyVector(way), out var w, 3f, mask) && !Low(w) ? back.MultiplyPoint3x4(w.point).x : mid + way.x * 2.4f;
                bool Low(RaycastHit w) => w.collider.bounds.size.y < 2.0f;
                if (z > 4.38f || z < -5.15f) continue;   // (the doors' own thresholds)
                float left = Mathf.Max(-5.33f, Wall(Vector3.left)), right = Wall(Vector3.right), run = 0f;
                if (right > -1.38f && (z < -0.31f || z > 0.51f)) right = -1.39f;   // (a shelf before the wall)
                bool line = Mathf.RoundToInt((Z1 - z) / G) % 8 == 0;
                if (line) map.Append(z.ToString("0.0").PadLeft(6)).Append(' ');
                for (float x = X0; x <= X1; x += G)
                {
                    bool inside = x > left + 0.01f && x < right - 0.01f, there = Down(x, z, out var h);
                    char m = '|';
                    if (inside)
                    {
                        cells++;
                        // (in the doorway to the house the floor is under the steps)
                        bool steps = x > -1.39f && Physics.Raycast(room.MultiplyPoint3x4(new Vector3(x, 0.9f, z)), Vector3.down, out var st, 0.85f, mask);
                        if (there && (steps || back.MultiplyPoint3x4(h.point).y > 0.005f)) { string key = h.collider.name + " " + (on[h.collider].sharedMaterial != null ? on[h.collider].sharedMaterial.name : "-"); if (!letters.TryGetValue(key, out m)) letters[key] = m = abc[Mathf.Min(25, letters.Count)]; run = 0f; }
                        else { m = ' '; gaps++; run += G; if (run > widest) { widest = run; where = "x " + x.ToString("0.00") + " z " + z.ToString("0.00"); } }
                    }
                    if (line && Mathf.RoundToInt((x - X0) / G) % 2 == 0) map.Append(m);
                }
                if (line) map.Append("|  ").Append(left.ToString("0.00")).Append(" .. ").Append(right.ToString("0.00")).Append('\n');
            }
            var legend = new System.Collections.Generic.List<string>(); foreach (var kv in letters) legend.Add(kv.Value + " = " + kv.Key);
            foreach (var kv in on) if (letters.ContainsKey(kv.Key.name + " " + (kv.Value.sharedMaterial != null ? kv.Value.sharedMaterial.name : "-")))
            { var b = kv.Value.bounds; Debug.Log("[Life148] FLOOR part " + kv.Key.name + ", mesh " + kv.Value.GetComponent<MeshFilter>().sharedMesh.name + " (" + kv.Value.GetComponent<MeshFilter>().sharedMesh.vertexCount + " points, readable " + kv.Value.GetComponent<MeshFilter>().sharedMesh.isReadable + ", static batch " + kv.Value.isPartOfStaticBatch + "), room " + back.MultiplyPoint3x4(b.min).ToString("0.00") + " to " + back.MultiplyPoint3x4(b.max).ToString("0.00") + ", " + kv.Value.sharedMaterials.Length + " materials"); }
            Debug.Log("[Life148] FLOOR " + (gaps == 0 ? "ok" : "FAILED") + ": " + (gaps * G * G).ToString("0.00") + " of " + (cells * G * G).ToString("0.0") + " m2 without a floor, widest " + widest.ToString("0.000") + " m at " + where + "\n" + string.Join(", ", legend.ToArray()) + "\n" + map);
        }

        /// <summary>A hard first race: the nose, a lamp, a bumper, and what a tired engine throws.</summary>
        static void Bent(LifeState s, OwnedCar car)
        {
            car.faults.Clear();
            string family = FaultCatalog.FamilyOf(car);
            foreach (var id in new[] { DamageModel.PanelId, DamageModel.BarId, DamageModel.LampId, "spark_plugs", "alternator" })
            {
                var f = FaultCatalog.MakeById(id, family);
                f.hidden = false; f.diagnosed = true; f.stage = 2f; f.mag = 5f; f.zone1 = DamageModel.ZFront;
                car.faults.Add(f);
            }
            // (one he has not found: it must not show)
            var g = FaultCatalog.MakeById("ball_joint", family); if (g != null) { g.hidden = true; car.faults.Add(g); }
        }

        /// <summary>His wreck at the paint shop and at the mechanic: the phone, the pages, MY CARS before and after.</summary>
        public static void ShotsBody()
        {
            LifeSimManager.UseScratchSave("Life148");
            string dir = Path.Combine(Out, "body"); Directory.CreateDirectory(dir);
            int cut = 0;
            string only = DeskShots.Env("PSX_LIFE148_ONLY", "");   // "phone,mechanic": the pages whose name has one of these
            void Page(string label, string tab, Action<LifeState, OwnedCar> set, string call = null, string[] say = null, params (string, object)[] fields)
            {
                if (only != "" && !Array.Exists(only.Split(','), label.Contains)) return;
                LifeSimManager.StartNewGame("Life148", 25, LifeRules.DefaultJobIndex);
                var car = LifeSimSelfTest.BsWreckIn(LifeSimManager.State, false);
                var s = LifeSimManager.State;
                s.money = 9000; s.day = 4; s.slotIndex = LifeRules.NoonSlot;   // (a workday, everybody is open)
                HomeCalls.TaxiVisitOrd = -1;
                set?.Invoke(s, car);
                LifeSimManager.Save();
                Duty.lastNotice = null;
                var f = new System.Collections.Generic.List<(string, object)> { ("garageCarId", car.id) }; f.AddRange(fields);
                if (call != null)
                {
                    var t = PhoneTalk.Call(s, Places.ById(call));
                    foreach (var k in say ?? new string[0]) { var l = t.Answers(); var a = l.Find(x => x.key == k); if (a != null) t.Choose(a); else Debug.LogError("[Life148] " + label + ": no answer " + k + " in " + t.node); }
                    f.Add(("phonePlace", call)); f.Add(("talk", t));
                }
                int was = LifeHomePreview.clipCount;
                LifeHomePreview.Shoot(dir, label, tab, sizes: Sizes, fields: f.ToArray());
                cut += LifeHomePreview.clipCount - was;
            }
            void At(LifeState s, OwnedCar car, string place)
            {
                string no = HomeCalls.Tow(s, car, place); if (no != null) Debug.LogError("[Life148] no tow: " + no);
                HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = place;
            }
            void Fixed(LifeState s, OwnedCar car)
            {
                At(s, car, "paint");
                var c = ShopTalk.AtCounter(s, car, Places.ById("paint"));
                string no = ShopTalk.Order(s, c, ShopTalk.Listed(c)); if (no != null) Debug.LogError("[Life148] not ordered: " + no);
                for (int i = 0; i < 60 && CarWhere.AwayJob(s, car) != null; i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
                HomeCalls.Tow(s, car, "");
            }
            try
            {
                Page("mycars_before", "garage", null);
                Page("mycars_after", "garage", Fixed);
                Page("paint_page", "paint", (s, c) => At(s, c, "paint"));
                Page("paint_body", "paint", (s, c) => { At(s, c, "paint"); ShopTalk.AtCounter(s, c, Places.ById("paint")); }, null, null, ("paintView", "body"));
                Page("paint_dents", "paint", (s, c) => { At(s, c, "paint"); ShopTalk.AtCounter(s, c, Places.ById("paint")); }, null, null, ("paintView", "body"), ("paintAsked", true));
                Page("paint_working", "paint", (s, c) => { At(s, c, "paint"); var k = ShopTalk.AtCounter(s, c, Places.ById("paint")); ShopTalk.Order(s, k, ShopTalk.Listed(k)); }, null, null, ("paintView", "body"));
                // UNIT 9 SPRAY, the paint shop by word of mouth: its page on the computer, its counter, its body work
                void Unit9(LifeState s, OwnedCar c) { Places.Learn(s, Relations.SprayId, "preview", quiet: true); At(s, c, Relations.SprayId); ShopTalk.AtCounter(s, c, Places.ById(Relations.SprayId)); }
                Page("unit9_site", "computer", (s, c) => { Places.Learn(s, Relations.SprayId, "preview", quiet: true); LifeHomeScreen.PcOnline = true; }, null, null, ("pcView", "site"), ("pcPlace", Relations.SprayId));
                Page("unit9_page", "paint", Unit9);
                Page("unit9_body", "paint", Unit9, null, null, ("paintView", "body"));
                Page("unit9_phone", "phone", (s, c) => { Places.Learn(s, Relations.SprayId, "preview", quiet: true); HomeCalls.Tow(s, c, Relations.SprayId); s.slotIndex = LifeRules.EveningSlot; }, Relations.SprayId, new[] { "look" });
                Page("mechanic_page", "service", (s, c) => At(s, c, "mechanic"));
                Page("repairs_page", "repairs", null);
                Page("phone_estimate", "phone", (s, c) => HomeCalls.Tow(s, c, "paint"), "paint", new[] { "look" });
                Page("phone_dents", "phone", (s, c) => HomeCalls.Tow(s, c, "paint"), "paint", new[] { "paint.only" });
                Page("phone_mechanic", "phone", (s, c) =>
                {
                    HomeCalls.Tow(s, c, "mechanic");
                    var t = PhoneTalk.Call(s, Places.ById("mechanic")); var a = t.Answers().Find(x => x.key == "whatever"); if (a != null) t.Choose(a);
                    for (int i = 0; i < 80 && ShopTalk.CaseOf(s, c) != null && ShopTalk.CaseOf(s, c).state != ShopTalk.Ready; i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
                    while (!ShopTalk.AnswersNow(s, Places.ById("mechanic"))) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
                }, "mechanic");
                Debug.Log("[Life148] BODY PICTURES DONE, " + cut + " cut texts -> " + dir);
            }
            finally { MenuKit.ScreenSizeOverride = Vector2.zero; HomeCalls.TaxiVisitOrd = -1; ShopTalk.Ringing = null; }
        }

    }
}
