using System;
using System.IO;

using UnityEditor;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The pictures and the starts of the LIFE round of PC148 (life148-1228). PSX_LIFE148_OUT = folder of the pictures.
    ///   PlaySkip: the question before something booked is skipped, pressed (DeskPlayCheck.SkipAsk.cs)
    ///   ShotsSkip: that question over the pages it comes from, at a wide window, 4:3 and two phones; the DRIVE line
    /// </summary>
    public static class LifePc148
    {
        static readonly (string, int, int)[] Sizes = { ("16x9", 1920, 1080), ("4x3", 1024, 768), ("phone", 2340, 1080), ("phone_wide", 1998, 891) };
        internal static string Out => DeskShots.Env("PSX_LIFE148_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "life148"));

        public static void PlaySkip()
        {
            Environment.SetEnvironmentVariable("PSX_DESKSHOTS_PLAY", "1");
            Environment.SetEnvironmentVariable("PSX_DESKSHOTS_PLAYONLY", "skip");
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

    }
}
