using System.Collections.Generic;
using System.Linq;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SETTINGS TURN BY PAGE (owner, 2026-12-13: "player should never have to scroll down to see options off
    /// screen"; 12-14: "no menu header is scrolled off screen"). The real panel is built at his window, a small
    /// monitor and two phones, and every tab of SETTINGS, LAB and WHEEL SETUP is leafed through twice: with NEXT, and
    /// with DOWN alone. Every row of every list must come up, on screen, with the frame round it standing still.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Only this, for a shared sandbox: seconds, no scene build. Writes PSXRacing_selftest_settingspages.txt.</summary>
        public static void RunSettingsPages()
        {
            log = new System.Text.StringBuilder();
            failures = 0;
            Guard(nameof(TestSettingsPages), TestSettingsPages);
            Line(failures == 0 ? "SETTINGS PAGES SELF-TEST OK" : "SETTINGS PAGES SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_settingspages.txt"), log.ToString());
        }

        /// <summary>The test and then its pictures in one start of the editor (the pictures only with a graphics card).</summary>
        public static void RunSettingsPagesWithPictures()
        {
            RunSettingsPages();
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            DebugBenchPreview.CaptureSettingsPages();
        }

        static readonly (string name, int w, int h)[] SettingsScreens =
        {
            ("his window 2572x1447", 2572, 1447), ("1280x720", 1280, 720), ("phone 1998x891", 1998, 891), ("phone 780x340", 780, 340),
        };

        static void TestSettingsPages()
        {
            Line("settings pages:");
            var screenWas = MenuKit.ScreenSizeOverride;
            bool onWas = SettingsPaging.On;
            bool hadEvents = Object.FindAnyObjectByType<EventSystem>() != null;
            GameObject go = null;
            try
            {
                SettingsPaging.On = true;
                foreach (var size in SettingsScreens)
                {
                    MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
                    foreach (var set in new[] { SettingsPages.Main, LabCatalog.Pages, WheelSetupCatalog.Pages, ButtonsCatalog.Pages })
                    {
                        set.Forget();
                        if (go != null) Object.DestroyImmediate(go);
                        go = new GameObject("SettingsPagesTest");
                        var panel = go.AddComponent<SettingsPanel>();
                        panel.host = new SettingsHost { debugInfo = () => false, toggleDebugInfo = () => { }, openBench = () => { } };
                        panel.pages = set == SettingsPages.Main ? null : set;
                        panel.OpenPage(0);
                        for (int t = 0; t < set.tabNames.Length; t++) LeafThrough(panel, set, t, size.name);
                        panel.Close();
                    }
                }

                // ---- a changed row stands first, on CHANGED, and the menu comes back to the page he left ----
                MenuKit.ScreenSizeOverride = new Vector2(2572, 1447);
                var pages = LabCatalog.Pages;
                pages.Forget();
                int world = (int)LabGroup.World;
                var flip = LabSwitches.Rows(LabGroup.World).First(r => r.when != LabWhen.BuiltIn && !r.EnvHeld && !r.Changed);
                bool was = flip.Chosen;
                LabSwitches.Set(flip, !was, false);
                try
                {
                    Object.DestroyImmediate(go);
                    go = new GameObject("SettingsPagesTest");
                    var panel = go.AddComponent<SettingsPanel>();
                    panel.pages = pages;
                    panel.OpenPage(world);
                    // (other tests may have left rows changed, so CHANGED can be more than one page: all of it is read)
                    bool opensThere = PagerSays(panel).StartsWith(SettingsPaging.ChangedPage);
                    var onChanged = new List<string>();
                    for (int i = 0; i < 60 && PagerSays(panel).StartsWith(SettingsPaging.ChangedPage); i++)
                    {
                        onChanged.AddRange(RowNames(panel));
                        int here = panel.PageAt;
                        panel.TurnPage(1, SettingsPanel.PageCursor.Keep);
                        if (panel.PageAt == here) break;
                    }
                    Check(opensThere && onChanged.Contains(flip.name) && onChanged.Contains("RESET ALL TO DEFAULT"),
                          "LAB > WORLD opens on CHANGED with the changed row (" + flip.name + ") and RESET ALL", string.Join(", ", onChanged));
                    for (int i = 0; i < 3; i++) panel.TurnPage(1, SettingsPanel.PageCursor.Keep);
                    string left = PagerSays(panel);
                    var rowsLeft = RowNames(panel);
                    panel.Close();
                    LabSwitches.Set(flip, was, false);   // CHANGED is gone: every page has moved up by one
                    panel.OpenPage(pages.lastTab);
                    Check(panel.Page == world && RowNames(panel).SequenceEqual(rowsLeft), "closed and opened again, it is on the tab and the page he left",
                          left + " -> " + PagerSays(panel));
                    panel.Close();
                }
                finally { LabSwitches.Set(flip, was, false); }

                foreach (var n in LabThemes.Names.Concat(new[] { "DETAIL", "MIRRORS, LOOK" }))
                    Check(MenuWidth(n + "  ·  PAGE 28 / 28", 20) <= 760f - 170f * 2f - 16f, "page title " + n + " fits between PREVIOUS and NEXT",
                          MenuWidth(n + "  ·  PAGE 28 / 28", 20).ToString("0"));
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                if (!hadEvents) { var es = Object.FindAnyObjectByType<EventSystem>(); if (es != null) Object.DestroyImmediate(es.gameObject); }
                SettingsPages.Main.Forget(); LabCatalog.Pages.Forget(); WheelSetupCatalog.Pages.Forget();
                SettingsPaging.On = onWas;
                MenuKit.ScreenSizeOverride = screenWas;
            }
        }

        /// <summary>One tab, to its end by NEXT and again by DOWN.</summary>
        static void LeafThrough(SettingsPanel panel, SettingsPages set, int t, string screen)
        {
            var want = set.items(panel.host, t, () => { }).Select(i => i.name).ToList();
            panel.ShowPage(t, false);
            panel.ShowPage(t, true);   // the tab pressed again: its first page
            string frame = FrameOf(panel), wrong = TabNamesFit(panel);
            var seen = new List<string>();
            int pages = panel.PageCount, at = 0;
            while (true)
            {
                at++;
                bool changedPage = PagerSays(panel).StartsWith(SettingsPaging.ChangedPage);
                var names = RowNames(panel);
                if (!changedPage) seen.AddRange(names);
                if (FrameOf(panel) != frame) wrong += " page " + at + ": the frame moved;";
                wrong += OffScreen(panel, at) + HelpFits(panel, set, at);
                if (panel.GetComponentsInChildren<ScrollRect>(true).Length > 0) wrong += " something scrolls;";
                var next = ButtonNamed(panel, "Btn_pager_next");
                if (next == null || !next.interactable || at > 60) break;
                next.onClick.Invoke();
            }
            bool all = want.All(n => seen.Contains(n)) && seen.Count == want.Count;
            Check(all && at == pages && wrong.Length == 0,
                  screen + ", " + set.title + " > " + set.tabNames[t] + ": all " + want.Count + " rows come up by NEXT (" + pages + " pages), each inside the screen, the frame still",
                  wrong.Length > 0 ? wrong : seen.Count + " seen; missing " + string.Join(", ", want.Where(n => !seen.Contains(n))));

            // DOWN from the first row, nothing else, to BACK
            panel.ShowPage(t, true);
            var walked = new List<string>();
            Selectable on = Rows(panel).FirstOrDefault();
            int steps = 0;
            while (on != null && on.name != "Btn_BACK" && steps++ < 400)
            {
                if (!on.name.StartsWith("Btn_pager")) walked.Add(on.name);
                var edge = on.GetComponent<SettingsPageEdge>();
                if (edge != null && edge.next)
                {
                    edge.OnMove(new AxisEventData(EventSystem.current) { moveDir = MoveDirection.Down });
                    on = panel.CursorOn != null ? panel.CursorOn.GetComponent<Selectable>() : null;
                }
                else on = on.navigation.selectOnDown;
            }
            int down = walked.Count, turned = panel.PageAt;
            // and UP from the last row back to the tab
            on = Rows(panel).LastOrDefault();
            int up = 0;
            steps = 0;
            while (on != null && !on.name.StartsWith("Tab_") && steps++ < 400)
            {
                up++;
                var edge = on.GetComponent<SettingsPageEdge>();
                if (edge != null && edge.prev)
                {
                    edge.OnMove(new AxisEventData(EventSystem.current) { moveDir = MoveDirection.Up });
                    on = panel.CursorOn != null ? panel.CursorOn.GetComponent<Selectable>() : null;
                }
                else on = on.navigation.selectOnUp;
            }
            // (rows on CHANGED are met twice)
            Check(down >= want.Count && up == down && turned == pages - 1 && panel.PageAt == 0 && on != null && on.name == "Tab_" + set.tabNames[t],
                  screen + ", " + set.title + " > " + set.tabNames[t] + ": DOWN alone goes through every row to BACK, UP alone back to the tab",
                  down + " down, " + up + " up of " + want.Count + "; ends on " + (on != null ? on.name : "nothing"));
        }

        static IEnumerable<Selectable> Rows(SettingsPanel p) =>
            p.GetComponentsInChildren<Selectable>(false).Where(s => s.GetComponent<SettingsHelpTag>() != null && !s.name.StartsWith("Tab_") &&
                                                                    s.name != "Btn_BACK" && !s.name.StartsWith("Btn_pager"));
        static List<string> RowNames(SettingsPanel p) => Rows(p).Select(s => s.name.Substring(s.name.IndexOf('_') + 1)).ToList();
        static Button ButtonNamed(SettingsPanel p, string n) => p.GetComponentsInChildren<Button>(false).FirstOrDefault(b => b.name == n);
        static string PagerSays(SettingsPanel p) => p.GetComponentsInChildren<Text>(false).FirstOrDefault(x => x.name == "PagerWhere")?.text ?? "";

        /// <summary>Every tab's name inside its own button. (KEEP OR CUT ran over RAIN on 12-30.)</summary>
        static string TabNamesFit(SettingsPanel p) =>
            string.Concat(p.GetComponentsInChildren<Button>(false).Where(b => b.name.StartsWith("Tab_"))
                .Select(b => (b, t: b.GetComponentInChildren<Text>())).Where(x => x.t.preferredWidth > ((RectTransform)x.b.transform).sizeDelta.x)
                .Select(x => " " + x.t.text + " is wider than its tab;"));

        /// <summary>Title, tabs, help line, hint and BACK, by place and size.</summary>
        static string FrameOf(SettingsPanel p) =>
            string.Join("|", p.GetComponentsInChildren<RectTransform>(false)
                .Where(r => r.name == "Title" || r.name == "Help" || r.name == "Hint" || r.name == "Btn_BACK" || r.name.StartsWith("Tab_"))
                .Select(r => r.name + r.anchoredPosition + r.sizeDelta));

        /// <summary>The help text of every row on the page, as the cursor would show it: inside its place, not empty, its
        /// place clear of BACK. (LAB's long texts ran over BACK and off the screen until 12-24.)</summary>
        static string HelpFits(SettingsPanel p, SettingsPages set, int page)
        {
            string bad = "";
            var all = p.GetComponentsInChildren<RectTransform>(false);
            var help = all.First(r => r.name == "Help"); var back = all.First(r => r.name == "Btn_BACK");
            if (help.anchoredPosition.y - help.sizeDelta.y < back.anchoredPosition.y) bad += " the help line's place runs into BACK;";
            var label = help.GetComponent<Text>();
            if (label.fontSize < MenuKit.MinLabelSize || label.resizeTextForBestFit) bad += " the help line shrinks its type;";
            foreach (var s in Rows(p))
            {
                string said = s.GetComponent<SettingsHelpTag>().text;
                p.ShowRowHelp(said);
                if (p.HelpSpill > 0f) bad += " page " + page + ": the help of " + s.name + " is " + p.HelpSpill.ToString("0") + " too tall;";
                // (a wheel capture in hand talks in the row's place)
                if (set.helpOverride != null && set.helpOverride() != null) continue;
                if (!string.IsNullOrEmpty(said) && (label.text.Length == 0 || !said.StartsWith(label.text.Split(' ')[0]))) bad += " page " + page + ": the help of " + s.name + " says \"" + label.text + "\";";
            }
            return bad;
        }

        /// <summary>Everything hangs from the column's top edge, so where it ends is arithmetic: rows and pager above the
        /// help line, none over another, BACK inside the column.</summary>
        static string OffScreen(SettingsPanel p, int page)
        {
            string bad = "";
            var all = p.GetComponentsInChildren<RectTransform>(false);
            float help = all.First(r => r.name == "Help").anchoredPosition.y, half = MenuKit.HalfWidth;
            var back = all.First(r => r.name == "Btn_BACK");
            if (back.anchoredPosition.y - back.sizeDelta.y < -MenuKit.DesignHeight) bad += " BACK below the screen;";
            var hint = p.GetComponentsInChildren<Text>(false).First(x => x.name == "Hint");
            if (hint.text.EndsWith("…")) bad += " the key hint is cut: " + hint.text + ";";
            float floor = 0f;
            foreach (var s in Rows(p).Concat(p.GetComponentsInChildren<Selectable>(false).Where(x => x.name == "Btn_pager_next")))
            {
                var r = (RectTransform)s.transform;
                float top = r.anchoredPosition.y, end = top - r.sizeDelta.y;
                if (floor != 0f && top > floor) bad += " page " + page + ": " + s.name + " over the row above;";
                if (end < help) bad += " page " + page + ": " + s.name + " runs into the help line;";
                if (Mathf.Abs(r.anchoredPosition.x) + r.sizeDelta.x * 0.5f > half) bad += " " + s.name + " wider than the screen;";
                floor = end;
            }
            return bad;
        }
    }
}
