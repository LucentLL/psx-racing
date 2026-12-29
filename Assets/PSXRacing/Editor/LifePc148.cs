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
    ///   ShotsSkip: that question over the pages it comes from, at a wide window, 4:3 and two phones; the DRIVE line
    /// </summary>
    public static class LifePc148
    {
        static readonly (string, int, int)[] Sizes = { ("16x9", 1920, 1080), ("4x3", 1024, 768), ("phone", 2340, 1080), ("phone_wide", 1998, 891) };
        internal static string Out => DeskShots.Env("PSX_LIFE148_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "life148"));

        public static void PlaySkip() => Play("skip");
        public static void PlayBody() => Play("body");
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
