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
    public static class LifePc148
    {
        static readonly (string, int, int)[] Sizes = { ("16x9", 1920, 1080), ("4x3", 1024, 768), ("phone", 2340, 1080), ("phone_wide", 1998, 891) };
        internal static string Out => DeskShots.Env("PSX_LIFE148_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "life148"));

        public static void PlaySkip() => Play("skip");
        public static void PlayBody() => Play("body");
        public static void PlayGap() => Play("gap");
        static void Play(string part)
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

        public static void ShotsRoom()
        {
            LifeSimManager.UseScratchSave("Life148");
            LifeSimManager.StartNewGame("Life148", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar;
            car.upPower = 2; car.upTires = 1; car.upSuspension = 1; car.upBrakes = 3; car.upWeight = 2;
            foreach (var id in new[] { Toolbox.Lamp, Toolbox.Impact, Toolbox.Scope }) if (!s.tools.Contains(id)) s.tools.Add(id);
            LifeSimManager.Save();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Garage.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            var cam = GameObject.Find("PSXCamera")?.GetComponent<Camera>();
            var world = UnityEngine.Object.FindFirstObjectByType<OnFoot.GarageWorld>();
            if (cam == null || world == null) { Debug.LogError("[Life148] no camera or no room"); return; }
            UnityEngine.Object.FindFirstObjectByType<PSXGlobals>()?.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
            world.PreviewBuild();
            void At(string name, Vector3 eye, Vector3 aim) => PSXScreenshotTool.ShotAs(cam, "life148_" + name, eye, Quaternion.LookRotation(aim - eye));
            var body = world.fridge.Find("FridgeBody");
            Vector3 f = body.position, c = world.crateAnchor.position, t = world.toolAnchor.position;
            Debug.Log("[Life148] fridge " + f + " " + body.lossyScale + ", boxes " + c + ", tools " + t + ", floor 0");
            At("door", f + new Vector3(1.4f, 1.1f, -5.5f), f + new Vector3(1.2f, 0.4f, 0f));
            At("room", new Vector3(f.x + 1.6f, 1.62f, f.z + 0.2f), new Vector3(f.x + 1.0f, 0.9f, f.z + 4.5f));
            // the car out of the way, to see what stands behind it
            foreach (var bay in world.bays) foreach (var r in bay.GetComponentsInChildren<Renderer>()) r.enabled = false;
            At("empty", new Vector3(f.x + 1.9f, 1.62f, f.z - 0.4f), new Vector3(f.x + 0.7f, 0.8f, f.z + 4.5f));
            At("wall", new Vector3(c.x + 2.1f, 1.5f, c.z - 1.4f), new Vector3(c.x, 0.5f, c.z - 1.0f));
            At("rack", new Vector3(t.x - 1.9f, 1.62f, t.z - 0.2f), new Vector3(t.x, 1.3f, t.z));
            At("fridge", f + new Vector3(1.35f, 0.75f, 0.95f), f + new Vector3(0f, -0.05f, 0f));
            At("fridge_top", f + new Vector3(0.85f, 1.05f, -0.75f), f);
            At("boxes", c + new Vector3(1.9f, 1.5f, -2.9f), c + new Vector3(0f, 0.45f, -1.3f));
            At("boxes_near", c + new Vector3(1.2f, 1.2f, -1.0f), c + new Vector3(0f, 0.5f, -1.35f));
            At("tools", t + new Vector3(-0.95f, 0.15f, 0.35f), t + new Vector3(0.6f, 0.05f, -0.15f));
            Debug.Log("[Life148] ROOM PICTURES DONE");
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
