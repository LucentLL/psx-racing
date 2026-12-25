using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Pictures of TRACK TIMES (v35, LifeHomeScreen.Records.cs) at 1080, on a phone and in a 4:3 window, each held to
    /// the overlap and no-scroll probes: the page empty, mid month and led, after each kind of run, MY TIMES, a month's
    /// result, and the three doors to it. Screenshots/trackrecords; PSX_MENU_ONLY = some of them, by name.
    /// Batch: -executeMethod PSXRacing.EditorTools.HomePcPreview.CaptureTrackRecords
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly (string name, int w, int h)[] RecSizes = { ("1080", 1920, 1080), ("phone", 2400, 1080), ("4x3", 1024, 768) };

        [MenuItem("PSX Racing/Preview Track Times")]
        public static void CaptureTrackRecords()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "trackrecords");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            string only = System.Environment.GetEnvironmentVariable("PSX_MENU_ONLY");
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline;
            HomeMenu.On = true;
            LifeHomeScreen.PcOnline = true;
            fails = 0;
            m1222.Length = 0;
            m1222Pages.Clear();
            void P(string label, string tab, System.Action before, params (string, object)[] f) => Q(label, tab, before, null, 0, 0, null, f);
            // (calView, calDay, calSlot: a page of the calendar; toast: what the house says as it opens, with the letters that wait)
            void Q(string label, string tab, System.Action before, string calView, int calDay, int calSlot, string toast, params (string, object)[] f)
            {
                if (!string.IsNullOrEmpty(only) && !System.Array.Exists(only.Split(','), o => label.Contains(o))) return;
                string letter = toast != null ? Duty.lastNotice : null;
                Duty.lastNotice = null; Places.lastHeard = null;
                void Look(LifeHomeScreen sc, string w)
                {
                    if (toast != null)
                    {
                        Duty.lastNotice = letter;
                        typeof(LifeHomeScreen).GetMethod("Toast", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(sc, new object[] { toast });
                        Canvas.ForceUpdateCanvases();
                    }
                    Overlaps(sc, w); M1222Probe(sc, w);
                }
                try { LifeHomePreview.Shoot(outDir, label, tab, sizes: RecSizes, fields: f, before: before, calView: calView, calDay: calDay, calSlot: calSlot, probe: Look); }
                catch (System.Exception ex) { Fail(label + " threw: " + (ex.InnerException ?? ex)); }
            }
            try
            {
                var s = M1222Career(3);
                s.recBoards.Clear(); s.recResults.Clear(); s.recResultsSeen = true; s.recMonth = 0;
                s.dutyFrom = s.jobFrom = Duty.Ord(s.day + 90, 0);   // no shift over the pictures
                int first = TrackRecords.FirstDay(TrackRecords.MonthKey(LifeRules.NewGameDay) + 1);
                var car = s.ActiveCar;
                int cls = TrackRecords.ClassOf(car);
                string road = null, strip = null, sprint = null;
                for (int i = 0; i < TrackCatalog.Count; i++)
                {
                    var t = TrackCatalog.At(i);
                    if (!TrackCatalog.Offered(i) || !TrackRecords.HasBoard(t.id)) continue;
                    if (road == null && t.stage && !t.IsSprintVariant && !t.IsDragEvent) { road = t.id; s.trackIndex = i; }
                    if (strip == null && t.IsDragEvent) strip = t.id;
                    if (sprint == null && t.IsSprintVariant) sprint = t.id;
                }
                (string, object)[] At(string track, int c = -1) => new (string, object)[] { ("recTrack", track), ("recCls", c), ("recClsCar", s.activeCar), ("recView", "") };
                void Run(string track, int c, float share, string mark = "", bool clean = true, string why = "")
                {
                    int ms = Mathf.RoundToInt(TrackRecords.Record(s, track, c).ms * share);
                    TrackRecords.Submit(s, track, c, new RecTime { ms = ms, s1 = ms / 4, s2 = ms / 2, s3 = ms * 3 / 4, day = s.day, car = CarCatalog.Get(car.specId)?.name ?? "", hp = 170, road = mark }, clean, why);
                }

                // ---- one track through a month ----
                s.day = first; s.slotIndex = LifeRules.MorningSlot;
                TrackRecords.Last = null;
                P("rec_first_day", "records", null, At(road));
                s.day = first + 16;
                P("rec_mid_month", "records", null, At(road));
                P("rec_other_class", "records", null, At(road, TrackRecords.Open));
                P("rec_class_super", "records", null, At(road, TrackRecords.Super));
                if (strip != null) P("rec_strip", "records", null, At(strip));
                if (sprint != null) P("rec_sprint", "records", null, At(sprint));
                Run(road, cls, 1.10f, "WET");
                P("rec_run_slow_wet", "records", null, At(road));
                Run(road, cls, 1.004f);
                P("rec_run_leads", "records", null, At(road));
                Run(road, cls, 0.99f, "", false, "PUT BACK ON THE ROAD");
                P("rec_run_void", "records", null, At(road));
                Run(road, cls, 0.993f);
                P("rec_run_record", "records", null, At(road));
                TrackRecords.Last = null;
                P("rec_player_holds", "records", null, At(road));

                // ---- his list, and the month that ends on it ----
                int n = 0;
                for (int i = 0; i < TrackCatalog.Count && n < 13; i++)
                {
                    var t = TrackCatalog.At(i);
                    if (!TrackCatalog.Offered(i) || !TrackRecords.HasBoard(t.id) || t.id == road) continue;
                    Run(t.id, n % 3 == 2 ? TrackRecords.ClassOrder[n % 2 == 0 ? 2 : 3] : cls, n % 2 == 0 ? 1.002f : 1.05f);
                    n++;
                }
                TrackRecords.Last = null;
                P("rec_my_times", "records", null, ("recView", "mine"));
                // the calendar while he leads: the 1st to come, in the plan of that day, the week and the month
                int pay = TrackRecords.LastDay(TrackRecords.MonthKey(s.day)) + 1;
                Q("cal_plan_1st", "main", null, null, pay, LifeRules.MorningSlot, null);
                Q("cal_week_1st", "main", null, "Week", 0, 0, null, ("calWeekDay", pay));
                Q("cal_month", "main", null, "Month", 0, 0, null);
                Q("cal_month_next", "main", null, "Month", 0, 0, null, ("calMonthDay", pay));
                s.day = pay;
                Duty.lastNotice = null;
                TrackRecords.Tick(s);
                s.recResultsSeen = true;
                Q("letter_month", "main", null, null, 0, 0, "SLEPT THE NIGHT — " + LifeRules.DateLabel(s.day));   // (with the letter's line in RECENTLY)
                Q("cal_month_after", "main", null, "Month", 0, 0, null);
                P("rec_month_over", "main", () => s.recResultsSeen = false);   // it opens by itself
                s.recResultsSeen = true;
                P("rec_my_times_later", "records", null, ("recView", "mine"));

                // ---- a month he won nothing, and a career with no time at all ----
                s.recBoards.Clear();
                Run(road, cls, 1.2f);
                TrackRecords.Last = null;
                s.day = TrackRecords.FirstDay(TrackRecords.MonthKey(s.day) + 1);
                TrackRecords.Tick(s);
                P("rec_month_nothing", "main", () => s.recResultsSeen = false);
                s.recResultsSeen = true;
                s.recBoards.Clear();
                P("rec_my_times_none", "records", null, ("recView", "mine"));

                // ---- the other two letters: the boards said once in a career, and a time of his that was beaten ----
                int lastAny = s.lastAnyRaceDay;
                s.recResultsMonth = 0; s.lastAnyRaceDay = s.day - 1; Duty.lastNotice = null;
                TrackRecords.Tick(s);
                Q("letter_first", "main", null, null, 0, 0, "SLEPT THE NIGHT — " + LifeRules.DateLabel(s.day));
                s.lastAnyRaceDay = lastAny;
                s.day += 9;   // (nobody has run on the 1st)
                Run(road, cls, TrackRecords.Board(s, road, cls)[0].ms * 0.9995f / TrackRecords.Record(s, road, cls).ms);
                TrackRecords.Last = null; Duty.lastNotice = null;
                for (int d = 0; d < 27 && Duty.lastNotice == null; d++) { s.day++; TrackRecords.Tick(s); }
                if (Duty.lastNotice != null) Q("letter_beaten", "main", null, null, 0, 0, "SLEPT THE NIGHT — " + LifeRules.DateLabel(s.day));
                s.recBoards.Clear();

                // ---- the doors to it ----
                s.day += 9; s.slotIndex = LifeRules.MorningSlot;
                P("rec_door_race_page", "prerace", null);
                P("rec_door_line", "prerace", null, ("raceFromLine", true));
                s.lastRaceDay = s.day;
                P("rec_door_raced_today", "main", null);
                P("rec_door_line_raced", "prerace", null, ("raceFromLine", true));
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                TrackRecords.Last = null;
            }
            foreach (var kv in m1222Pages) M1222Log("  " + kv.Key.PadRight(28) + kv.Value);
            Debug.Log("[TrackRecordsPreview] " + (fails == 0 ? "OK" : fails + " FAILED") + "\n" + m1222);
            if (Application.isBatchMode) EditorApplication.Exit(fails == 0 ? 0 : 1);
        }
    }
}
