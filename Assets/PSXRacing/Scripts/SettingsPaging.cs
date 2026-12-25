using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>One screen of a settings tab: its rows, and the theme they share ("" = none).</summary>
    public sealed class SettingsPageCut
    {
        public string name = "";
        /// <summary>What a tab remembers: the theme and which of its screens ("TREES#1").</summary>
        public string key = "";
        public readonly List<SettingItem> rows = new List<SettingItem>();
    }

    /// <summary>
    /// A SETTINGS LIST TURNS BY PAGE (owner, 2026-12-13: "player should never have to scroll down to see options
    /// off screen"; 12-14: "The information should cycle without move the viewing area ... no menu header is
    /// scrolled off screen"). A tab that fits is one screen, as it always was. A longer one is cut into screens of
    /// one theme each (<see cref="SettingItem.page"/>), with the pager's row in the place of the last row; rows that
    /// are off their default come first on a page of their own, CHANGED.
    /// The cut is plain arithmetic on the list, so the self-test counts it for every screen shape.
    /// </summary>
    public static class SettingsPaging
    {
        /// <summary>PSX_SETTINGS_PAGES=0: the scrolling list as before (2026-11-14 to 12-24).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_SETTINGS_PAGES") != "0";

        public const string ChangedPage = "CHANGED";
        /// <summary>Rows in the 560-unit column every phone has, and the most any menu shows.</summary>
        public const int MinSlots = 7;
        public const float BlockH = 560f;

        /// <summary>How many rows a column of this height holds (a phone's 560: 7; a monitor's 720: 10).</summary>
        public static int SlotsThatFit(float designHeight, float rowStep) =>
            MinSlots + Mathf.Max(0, Mathf.FloorToInt((designHeight - BlockH) / rowStep));

        /// <summary>The screens of one tab. With more than one, the last slot of each is the pager's.</summary>
        public static List<SettingsPageCut> Cut(IList<SettingItem> items, int slots)
        {
            var cuts = new List<SettingsPageCut>();
            if (items.Count <= slots)
            {
                var one = new SettingsPageCut();
                one.rows.AddRange(items);
                cuts.Add(one);
                return cuts;
            }

            int cap = Mathf.Max(1, slots - 1);
            var foot = new List<SettingItem>();
            var changed = new List<SettingItem>();
            var themes = new List<string>();
            var byTheme = new Dictionary<string, List<SettingItem>>();
            foreach (var it in items)
            {
                if (it.foot) { foot.Add(it); continue; }
                if (it.changed != null && it.changed()) changed.Add(it);
                string t = it.page ?? "";
                if (!byTheme.TryGetValue(t, out var list)) { byTheme[t] = list = new List<SettingItem>(); themes.Add(t); }
                list.Add(it);
            }
            if (changed.Count > 0) { changed.AddRange(foot); Add(cuts, ChangedPage, changed, cap); }
            foreach (var t in themes) Add(cuts, t, byTheme[t], cap);
            if (foot.Count > 0)
            {
                var last = cuts[cuts.Count - 1];
                if (last.rows.Count + foot.Count <= cap) last.rows.AddRange(foot);
                else Add(cuts, "ALL ROWS", foot, cap);
            }
            return cuts;
        }

        /// <summary>A theme's rows over as many screens as it needs, evenly (ten rows are 5 and 5, not 9 and 1).</summary>
        static void Add(List<SettingsPageCut> cuts, string name, List<SettingItem> rows, int cap)
        {
            int screens = (rows.Count + cap - 1) / cap, at = 0;
            for (int s = 0; s < screens; s++)
            {
                int n = (rows.Count - at + (screens - s) - 1) / (screens - s);
                var cut = new SettingsPageCut { name = name, key = name + "#" + s };
                cut.rows.AddRange(rows.GetRange(at, n));
                cuts.Add(cut);
                at += n;
            }
        }
    }
}
