using System;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE CONDITIONS PAGE (weatherlayers-1223): the five layers of the weather, each its own row with AUTO first, whole
    /// choices beside them, and the day the AUTO rows read. One page for every place the weather is chosen (Arcade, the city's
    /// own races, the debug bench in a drive); each hands it a <see cref="Host"/>. The owner, 2026-12-23: "season can be fall,
    /// sky can be partly cloudy, ambient can be light rain, road can be damp, terrain can be wet."
    ///
    /// It fits whole at every size, never scrolls, and every control is a button, so touch, the mouse and a pad all have it.
    /// </summary>
    public static class ConditionsPage
    {
        public sealed class Host
        {
            public WeatherPicks picks;
            public Action<WeatherPicks> set;
            /// <summary>The weather these choices make, where and when the drive is.</summary>
            public Func<WeatherPicks, WeatherNow> resolve;
            /// <summary>The day the AUTO rows read (0 = none) and a step of it, in days.</summary>
            public int autoDay; public Action<int> stepDay;
            public int hour;
            /// <summary>The season on AUTO.</summary>
            public Season autoSeason;
        }

        /// <summary>The page's own rows are this tall, where the room allows.</summary>
        const float Row = 48f, RowMin = 40f, Gap = 6f, Gutter = 22f, Step = 46f, Head = 32f;

        /// <summary>
        /// Draw it from <paramref name="y"/> down, <paramref name="left"/> wide by <paramref name="width"/>, in
        /// <paramref name="room"/> units of height. Returns the y under it. <paramref name="heads"/> = with its two headings
        /// and the line of temperatures (a page that has the room).
        /// </summary>
        public static float Build(Transform body, float left, float width, float y, float room, Host h, bool heads = true)
        {
            var p = h.picks;
            var w = h.resolve(p);
            float headH = heads ? Head : 0f, footH = heads ? 30f : 0f;
            float row = Mathf.Clamp((room - headH - footH - Gap * 4f) / 5f, RowMin, Row);
            float lw = Mathf.Clamp(width * 0.53f, Mathf.Min(470f, width * 0.55f), 620f);
            float rx = left + lw + Gutter, rw = Mathf.Min(width - lw - Gutter, 640f);
            float top = y;

            // ---- the five rows ----
            if (heads) Section(body, left, ref y, lw, "EACH ON ITS OWN");
            for (int axis = 0; axis < WeatherPicks.Axes; axis++)
            {
                int a = axis;
                void By(int d) => h.set(Stepped(p, a, d));
                string key = WeatherLayers.AxisNames[a].ToLowerInvariant();
                Btn(body, "<", left, y, Step, row, "cond_" + key + "_prev", () => By(-1));
                var b = Btn(body, " ", left + Step + Gap, y, lw - 2f * (Step + Gap), row, "cond_" + key, () => By(1));
                b.GetComponentInChildren<Text>().text = "";
                var name = MenuKit.Label(b.transform, WeatherLayers.AxisNames[a], 20, new Vector2(0f, 0.5f), new Vector2(12f, 0f),
                    TextAnchor.MiddleLeft, MenuKit.Dim, 120f, height: 30f, bold: true);
                string value = ValueOf(p, a, w, h.autoSeason);
                float vw = lw - 2f * (Step + Gap) - 24f - Mathf.Ceil(name.preferredWidth) - 10f;
                var v = MenuKit.Label(b.transform, value, 20, new Vector2(1f, 0.5f), new Vector2(-12f, 0f),
                    TextAnchor.MiddleRight, p[a] < 0 ? Color.white : MenuKit.Accent, vw, height: 30f, bold: true);
                MenuKit.FitOneLine(v, vw);
                Btn(body, ">", left + lw - Step, y, Step, row, "cond_" + key + "_next", () => By(1));
                y -= row + Gap;
            }
            float under = y;

            // ---- whole choices, the owner's two examples among them ----
            y = top;
            if (heads) Section(body, rx, ref y, rw, "OR ALL AT ONCE");
            var all = WeatherLayers.Presets;
            float cw = (rw - Gap) * 0.5f;
            for (int i = 0; i < all.Length; i++)
            {
                var picks = all[i].picks;
                var b = Btn(body, all[i].name, rx + (i % 2) * (cw + Gap), y, cw, row, "cond_preset_" + i, () => h.set(picks));
                MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), cw - 12f);
                if (picks.Pack() == p.Pack()) MenuKit.MarkTab(b, true);
                if (i % 2 == 1) y -= row + Gap;
            }

            // ---- the day AUTO reads ----
            if (h.stepDay != null)
            {
                Btn(body, "<", rx, y, Step, row, "cond_day_prev", () => h.stepDay(-1));
                var d = Btn(body, "AUTO: " + DayWords(h.autoDay, h.hour), rx + Step + Gap, y, rw - 2f * (Step + Gap), row, "cond_day",
                    () => h.stepDay(1));
                MenuKit.FitOneLine(d.GetComponentInChildren<Text>(), rw - 2f * (Step + Gap) - 12f);
                Btn(body, ">", rx + rw - Step, y, Step, row, "cond_day_next", () => h.stepDay(1));
                y -= row + Gap;
            }
            y = Mathf.Min(y, under);

            // ---- what it comes to ----
            if (heads)
            {
                var t = MenuKit.Label(body, Seasons.TempLine(w), MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(left, y),
                    TextAnchor.MiddleLeft, MenuKit.Dim, width, height: 26f);
                MenuKit.FitOneLine(t, width);
                y -= footH;
            }
            return y;
        }

        /// <summary>The row's choice a step on (or back) in its own circle, AUTO first.</summary>
        public static WeatherPicks Stepped(WeatherPicks p, int axis, int by)
        {
            int n = WeatherPicks.Count[axis] + 1;
            p[axis] = ((p[axis] + 1 + by) % n + n) % n - 1;
            return p;
        }

        /// <summary>"DAMP", or "AUTO (DAMP)" where the row is left alone.</summary>
        public static string ValueOf(in WeatherPicks p, int axis, in WeatherNow w, Season autoSeason)
        {
            if (p[axis] >= 0) return WeatherLayers.Word(axis, p[axis]);
            string s = axis == WeatherPicks.Season ? WeatherLayers.Word(axis, (int)autoSeason)
                     : axis == WeatherPicks.Sky ? Seasons.SkyWord(w.sky)
                     : axis == WeatherPicks.Ambient ? Seasons.AirWord(w)
                     : axis == WeatherPicks.Road ? Seasons.RoadWord(w.road)
                     : WeatherLayers.Word(axis, (int)WeatherLayers.GroundOf(w));
            return "AUTO (" + s + ")";
        }

        /// <summary>One line for the button that opens the page: the layers that say something.</summary>
        public static string Short(in WeatherPicks p, in WeatherNow w)
        {
            for (int i = 0; i < WeatherLayers.Presets.Length; i++)
                if (WeatherLayers.Presets[i].picks.Pack() == p.Pack()) return WeatherLayers.Presets[i].name;
            return Seasons.SkyLine(w);
        }

        /// <summary>The door's own words: the whole line where it fits, else what falls, else the sky.</summary>
        public static void Door(Button b, float width, Kept k, string venueId, int hour)
        {
            var t = b.GetComponentInChildren<Text>();
            t.text = "CONDITIONS:  " + k.Line(venueId, hour);
            if (t.preferredWidth <= width) return;
            var w = Seasons.AtPicks(venueId, hour, k.Picks, k.Day);
            t.text = "CONDITIONS:  " + (w.precip != PrecipKind.None || w.showers != ShowerKind.None ? Seasons.AirWord(w) : Seasons.SkyWord(w.sky));
            MenuKit.FitOneLine(t, width);
        }

        static readonly string[] Months = { "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" };
        /// <summary>"OCT 15, 4 PM"; the mild fixed afternoon the scenes were baked as has no day.</summary>
        public static string DayWords(int day, int hour)
        {
            if (day <= 0) return "A MILD DAY";
            var d = Climate.DateOf(day);
            int c = Mathf.RoundToInt(TimeOfDay.ClockHours(hour)) % 24;
            return Months[d.Month - 1] + " " + d.Day + ", " + (c % 12 == 0 ? 12 : c % 12) + (c < 12 ? " AM" : " PM");
        }

        static void Section(Transform body, float x, ref float y, float w, string text)
        {
            var l = MenuKit.Label(body, text, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, w, height: 26f, bold: true);
            MenuKit.FitOneLine(l, w);
            y -= Head;
        }

        static Button Btn(Transform body, string label, float left, float y, float w, float h, string name, UnityEngine.Events.UnityAction act)
        {
            var b = MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, w), y), new Vector2(w, h), act, 20);
            b.gameObject.name = "Btn_" + name;
            return b;
        }

        // ---- what a front end remembers -----------------------------------------------------------------------------------

        /// <summary>
        /// A front end's own choices, kept in its preferences. The first start after the update looks as it was left: a saved
        /// one-word weather (PC138 and before) reads as the layers that word meant, until something is chosen here. AUTO reads
        /// a day of the front end's own (mid October until it is stepped), which touches nothing that was chosen.
        /// </summary>
        public sealed class Kept
        {
            readonly string picksKey, dayKey, wordKey;
            public Kept(string prefix) { picksKey = prefix + ".conditions"; dayKey = prefix + ".climateday"; wordKey = prefix + ".weather"; }

            public WeatherPicks Picks
            {
                get => PlayerPrefs.HasKey(picksKey) ? WeatherPicks.Unpack(PlayerPrefs.GetInt(picksKey, 0))
                       : WeatherLayers.FromWord(Mathf.Clamp(PlayerPrefs.GetInt(wordKey, (int)Weather.Clear), 0, 3));
                set { PlayerPrefs.SetInt(picksKey, value.Pack()); PlayerPrefs.Save(); }
            }

            public int Day
            {
                get { int d = PlayerPrefs.GetInt(dayKey, 0); return d > 0 ? d : WeatherLayers.DayIn(Season.Fall); }
                set { PlayerPrefs.SetInt(dayKey, value); PlayerPrefs.Save(); }
            }

            /// <summary>Into the request a scene is launched with.</summary>
            public void Hand()
            {
                RaceHandoff.Picks = Picks; RaceHandoff.ClimateDay = Day;
                RaceHandoff.WeatherOverride = RaceHandoff.SkyOverride = RaceHandoff.RoadOverride = -1; RaceHandoff.RainRateOverride = -1f;
                RaceHandoff.CalendarDay = 0;
            }

            public Host HostFor(string venueId, int hour, Action changed)
            {
                var p = Picks; int own = Day;
                return new Host
                {
                    picks = p, hour = hour,
                    set = v => { Picks = v; changed(); },
                    resolve = v => Seasons.AtPicks(venueId, hour, v, own),
                    autoDay = WeatherLayers.ClimateDay(0, own, p.season),
                    autoSeason = WeatherLayers.SeasonOfDay(own),
                    stepDay = by => { Day = WeatherLayers.StepDay(own, by); changed(); },
                };
            }

            public string Line(string venueId, int hour) { var p = Picks; return Short(p, Seasons.AtPicks(venueId, hour, p, Day)); }
        }
    }
}
