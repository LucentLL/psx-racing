using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using MenuKit = PSXRacing.LifeSim.MenuKit;

namespace PSXRacing
{
    /// <summary>
    /// THE SETTINGS MENU (owner, 2026-10-04: "The game needs a proper menu with
    /// tabs for Gameplay, Visuals, Audio, Settings"). One page with four tabs
    /// over <see cref="SettingsCatalog"/>, opened from the pause menu and from
    /// both front ends' OPTIONS pages, so every setting lives in one place.
    ///
    /// A page of its own over its host, like the debug bench and CREDITS: its
    /// own MenuKit canvas (matched to HEIGHT, the GT2 charcoal and blueprint
    /// grid), and while it is up it owns the keys - its host checks
    /// <see cref="IsOpen"/> and <see cref="ClosedFrame"/> and stands back.
    ///
    ///   tabs     : tap or click one; LB / RB or Q / E step through them (Q / E
    ///              are the gear keys, but the car takes no input while the
    ///              pause menu is up).
    ///   pages    : a tab longer than the screen turns by page and nothing else
    ///              moves (SettingsPaging): PREVIOUS / NEXT under the rows,
    ///              DOWN past the last row or UP past the first, LT / RT, the
    ///              mouse wheel, Page Up / Down. The page is remembered.
    ///   rows     : a STEP row is a button whose press moves the setting on and
    ///              rewrites its value in place (no rebuild, so the cursor stays
    ///              where it is); a SLIDER is a UGUI Slider - dragged with a
    ///              finger or the mouse, walked a notch at a time with left /
    ///              right on a pad, the d-pad or the arrow keys.
    ///   help     : the line under the rows says what the row under the cursor
    ///              (or the mouse) does.
    ///   back     : B / Circle, Escape and START close it, as they close every
    ///              page over the pause menu; BACK does it for a finger.
    ///
    /// Laid out by anchors and fixed steps from the top - nothing measures a
    /// rect - and sized for the 560-unit column a phone in landscape gets, seven
    /// rows; a monitor's 720 holds ten.
    /// </summary>
    public class SettingsPanel : MonoBehaviour
    {
        /// <summary>The drive's extras (camera, debug), or null in the front end.</summary>
        public SettingsHost host;
        public System.Action onClosed;
        /// <summary>True while something the host opened over this page (the
        /// debug bench) owns the keys.</summary>
        public System.Func<bool> blocked;

        /// <summary>What this page shows: the settings menu (null) or a page
        /// of its own over it, like the WHEEL SETUP (<see cref="OpenSub"/>).</summary>
        public SettingsPages pages;
        SettingsPages P => pages ?? SettingsPages.Main;

        public bool IsOpen { get; private set; }
        static int openPages;
        /// <summary>A settings page is up somewhere (PictureClock: what is changed on it settles behind it).</summary>
        public static bool AnyOpen => openPages > 0;
        /// <summary>The frame this page closed on: B / Escape on that frame was
        /// the press that closed it, and must not also back the host out.</summary>
        public int ClosedFrame { get; private set; } = -1;
        public SettingsTab Tab => (SettingsTab)tab;
        public int Page => tab;

        /// <summary>Over the pause menu's 200 and every front-end canvas,
        /// under the bench and CREDITS at 210, which open on top of it.</summary>
        public const int SortOrder = 205;

        // Layout, in MenuKit units from the top of a 560-unit column (a phone
        // in landscape); a taller column centres the block (see Off).
        const float TitleY = -12f, TabY = -62f, TabH = 44f, TabGap = 8f;
        const float RowTop = -120f, RowH = 40f, RowStep = 46f;   // 7 rows (VISUALS, 2026-10-11)
        // (with pages: three whole lines of help between the last row and BACK, twelve units under BACK as over the title)
        static float HelpY => SettingsPaging.On ? -437f : -444f;
        static float HelpH => SettingsPaging.On ? 70f : 56f;
        static float FooterY => SettingsPaging.On ? -508f : -504f;
        static float FooterH => SettingsPaging.On ? 40f : 42f;
        const float BackW = 200f, PadX = 18f;
        const float BlockH = SettingsPaging.BlockH;
        /// <summary>The pager's row, in the place of the page's last: the look of
        /// LifeHomeScreen.Pager.cs (PREVIOUS, where you are, NEXT).</summary>
        const float PagerRowH = 39f, PagerBtnW = 170f;
        static readonly Color PagerBg = new Color(0.20f, 0.30f, 0.24f, 1f);
        /// <summary>PSX_SETTINGS_PAGES=0, the scrolling list: from just over the
        /// first row's top to just over the help line, seven rows.</summary>
        const float RowsPad = 2f;
        static float RowsViewH => RowTop + RowsPad - HelpY - 4f;   // -118 down to -440: 322 units

        Canvas canvas;
        RectTransform body;
        ScrollRect rowsScroll;
        Text help;
        Button back;
        MenuNavWatch watch;
        CreditsPanel credits;
        int tab;
        /// <summary>The rows this screen has room for, the same on every tab and page of an open menu.</summary>
        int slots = SettingsPaging.MinSlots;
        /// <summary>The tab in hand, cut into screens when it was turned to: a row flipped on it does not move
        /// the pages under the cursor.</summary>
        List<SettingsPageCut> cuts;
        int page;
        Button prev, next;
        float wheelAt;
        float liveTimer;
        SettingsPanel sub;
        internal GameObject lastSel;
        readonly List<Button> tabs = new List<Button>();
        readonly List<Selectable> rows = new List<Selectable>();
        readonly List<KeyValuePair<SettingItem, Text>> live = new List<KeyValuePair<SettingItem, Text>>();
        readonly List<MenuNavWatch> stoodDown = new List<MenuNavWatch>();

        static float Width => Mathf.Min(760f, MenuKit.HalfWidth * 2f - 80f);
        /// <summary>How much lower than on a phone the help line and BACK stand: the rows a taller screen adds.</summary>
        float Drop => (slots - SettingsPaging.MinSlots) * RowStep;
        float Off => Mathf.Max(0f, (MenuKit.DesignHeight - BlockH - Drop) * 0.5f);

        /// <summary>The page of the tab in hand and how many it has (the self-test and the preview read them).</summary>
        public int PageAt => page;
        public int PageCount => cuts != null ? cuts.Count : 1;
        /// <summary>The control the cursor was last put on.</summary>
        public GameObject CursorOn => lastSel;

        public void Open(SettingsTab at) => OpenPage((int)at);

        public void OpenPage(int at)
        {
            if (IsOpen) { ShowPage(at, false); return; }
            IsOpen = true; openPages++;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            MenuKit.EnsureEventSystem();
            // The host's nav watch would pull the cursor back onto its own
            // rows; it stands down while this page is up (as for CREDITS).
            stoodDown.Clear();
            foreach (var w in FindObjectsByType<MenuNavWatch>(FindObjectsInactive.Exclude))
                if (w != null && w.enabled) { w.enabled = false; stoodDown.Add(w); }

            canvas = MenuKit.Canvas(transform, "SettingsCanvas", P.sortOrder);
            MenuKit.Panel(canvas.transform, "Backdrop", new Color(0.08f, 0.08f, 0.08f, 1f));
            MenuKit.GridBackdrop(canvas.transform);
            BuildChrome();
            ShowPage(at, false);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false; openPages = Mathf.Max(0, openPages - 1);
            ClosedFrame = Time.frameCount;
            if (credits != null && credits.IsOpen) credits.Close();
            if (sub != null && sub.IsOpen) sub.Close();
            P.onClose?.Invoke();
            foreach (var w in stoodDown) if (w != null) w.enabled = true;
            stoodDown.Clear();
            if (canvas != null) Kill(canvas.gameObject);
            canvas = null; body = null; help = null; back = null; watch = null; lastSel = null;
            prev = next = null; cuts = null; rowsScroll = null;
            tabs.Clear(); rows.Clear(); live.Clear();
            onClosed?.Invoke();
        }

        void OnDisable() { if (IsOpen) Close(); }

        /// <summary>Put the cursor back where it was - after a page this one
        /// opened (the bench, CREDITS) closes.</summary>
        public void Refocus()
        {
            if (!IsOpen) return;
            if (lastSel != null && lastSel.activeInHierarchy) MenuNav.Select(lastSel.GetComponent<Selectable>());
            else MenuNav.Select(rows.Count > 0 ? rows[0] : back);
        }

        void OpenCredits()
        {
            if (!IsOpen) return;
            if (credits == null)
            {
                credits = gameObject.AddComponent<CreditsPanel>();
                credits.onClosed = () => { if (this != null) Refocus(); };
            }
            credits.Open();
        }

        /// <summary>A page of its own over this one (the WHEEL SETUP): the
        /// same rows and strip, its own list, and this page stands back while
        /// it is up, as it does for CREDITS.</summary>
        public SettingsPanel OpenSub(SettingsPages p, int page = 0)
        {
            if (!IsOpen) return null;
            if (sub == null)
            {
                var go = new GameObject("SubPage");
                go.transform.SetParent(transform, false);
                sub = go.AddComponent<SettingsPanel>();
                sub.onClosed = () =>
                {
                    if (this == null) return;
                    if (canvas != null) canvas.gameObject.SetActive(true);
                    Refocus();
                };
            }
            sub.host = host;
            sub.pages = p;
            sub.OpenPage(page);
            // One page on screen at a time: this one hides under its sub page
            // (as the pause screen hides under this one).
            if (sub.IsOpen && canvas != null) canvas.gameObject.SetActive(false);
            return sub;
        }

        /// <summary>The page open over this one, if any.</summary>
        public SettingsPanel Sub => sub != null && sub.IsOpen ? sub : null;

        void Update()
        {
            if (!IsOpen) return;
            if (credits != null && (credits.IsOpen || credits.ClosedFrame == Time.frameCount)) return;
            if (sub != null && (sub.IsOpen || sub.ClosedFrame == Time.frameCount)) return;
            if (blocked != null && blocked()) return;
            P.onTick?.Invoke(this);

            var kb = Keyboard.current;
            var pad = Gamepad.current;
            int step = 0, turn = 0;
            if (pad != null)
            {
                if (pad.rightShoulder.wasPressedThisFrame) step = 1;
                else if (pad.leftShoulder.wasPressedThisFrame) step = -1;
                else if (pad.rightTrigger.wasPressedThisFrame) turn = 1;
                else if (pad.leftTrigger.wasPressedThisFrame) turn = -1;
            }
            if (step == 0 && turn == 0 && kb != null)
            {
                if (kb.eKey.wasPressedThisFrame) step = 1;
                else if (kb.qKey.wasPressedThisFrame) step = -1;
                else if (kb.pageDownKey.wasPressedThisFrame) turn = 1;
                else if (kb.pageUpKey.wasPressedThisFrame) turn = -1;
                // On a tab that is one page they step through the tabs, as they always did.
                if (turn != 0 && PageCount < 2) { step = turn; turn = 0; }
            }
            var mouse = Mouse.current;
            if (step == 0 && turn == 0 && mouse != null && PageCount > 1)
            {
                float wy = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wy) > 0.01f && Time.unscaledTime - wheelAt > 0.2f)
                {
                    turn = wy < 0f ? 1 : -1;
                    wheelAt = Time.unscaledTime;
                }
            }
            if (turn != 0 && TurnPage(turn, PageCursor.Keep)) return;
            if (step != 0)
            {
                ShowPage((tab + step + TabCount) % TabCount, false);
                return;
            }
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) ||
                (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)))
            {
                Close();
                return;
            }

            // Values the world can change under the page: the browser takes
            // fullscreen away on its own, and the camera keys still work on a
            // keyboard. Four times a second, on unscaled time (the pause menu
            // runs at timeScale 0).
            liveTimer += Time.unscaledDeltaTime;
            if (liveTimer > P.liveEvery)
            {
                liveTimer = 0f;
                // A page can take the help line over (a capture's instructions).
                string over = P.helpOverride != null ? P.helpOverride() : null;
                if (over != null) ShowHelp(over);
                else if (helpWasOverridden) ShowHelp(lastHelp);
                helpWasOverridden = over != null;
                foreach (var l in live)
                {
                    if (l.Value == null || l.Key.value == null) continue;
                    string s = l.Key.value();
                    if (l.Value.text != s) l.Value.text = s;
                }
            }
        }

        int TabCount => P.tabNames.Length;
        bool helpWasOverridden;
        string lastHelp = "";

        // ---- layout -----------------------------------------------------------

        void BuildChrome()
        {
            var top = new Vector2(0.5f, 1f);
            // As many rows as the longest tab wants and the screen holds: fixed while the menu is open.
            slots = SettingsPaging.MinSlots;
            bool paged = false;
            if (SettingsPaging.On)
            {
                int longest = 0;
                for (int i = 0; i < TabCount; i++) longest = Mathf.Max(longest, P.items(host, i, OpenCredits).Count);
                slots = Mathf.Clamp(longest, SettingsPaging.MinSlots, SettingsPaging.SlotsThatFit(MenuKit.DesignHeight, RowStep));
                paged = longest > slots;
            }
            float w = Width, off = Off;
            var title = MenuKit.Label(canvas.transform, P.title, 34, top, new Vector2(0f, TitleY - off),
                                      TextAnchor.MiddleCenter, MenuKit.Accent, 600f, 44f, bold: true);
            title.name = "Title";

            if (!SettingsPaging.On)
            {
                // THE ROWS SCROLLED (before 12-24) between the strip and the help line (owner,
                // 2026-11-14: "Overlapping buttons and unable to scroll down
                // (even on PC)"). VISUALS grew to thirteen rows under a layout
                // with room for seven, so rows eight on ran over the help line,
                // BACK and the hint and off the column. The help line and the
                // footer now sit under the list, never on it; the cursor's row
                // is kept in view by the nav watch, the wheel and a drag scroll
                // it, and a pad's DOWN on the last row in view scrolls on.
                var vp = new GameObject("Rows", typeof(RectTransform));
                vp.transform.SetParent(canvas.transform, false);
                var vrt = (RectTransform)vp.transform;
                vrt.anchorMin = vrt.anchorMax = top;
                vrt.pivot = new Vector2(0.5f, 1f);
                vrt.anchoredPosition = new Vector2(0f, RowTop - off + RowsPad);
                vrt.sizeDelta = new Vector2(w + 16f, RowsViewH);
                body = MenuKit.ScrollBody(vrt);
                rowsScroll = vrt.GetComponent<ScrollRect>();
            }
            else
            {
                var bodyGO = new GameObject("Body", typeof(RectTransform));
                bodyGO.transform.SetParent(canvas.transform, false);
                body = (RectTransform)bodyGO.transform;
                body.anchorMin = Vector2.zero; body.anchorMax = Vector2.one;
                body.offsetMin = Vector2.zero; body.offsetMax = Vector2.zero;
            }

            // The strip: equal cells across the column. Where a name is wider than that (KEEP OR CUT among seven), every
            // cell gets its own name's width and an equal share of the rest.
            tabs.Clear();
            float even = (w - (TabCount - 1) * TabGap) / TabCount, left = -w * 0.5f;
            var need = new float[TabCount];
            float all = 0f; bool wide = false;
            for (int i = 0; i < TabCount; i++) { need[i] = MenuKit.TabLabelWidth(P.tabNames[i]) + 10f; all += need[i]; wide |= need[i] > even; }
            for (int i = 0; i < TabCount; i++)
            {
                int idx = i;
                var tabName = P.tabNames[i];
                float cell = wide ? need[i] + (even * TabCount - all) / TabCount : even;
                float x = left + cell * 0.5f;
                left += cell + TabGap;
                var tb = MenuKit.Button(canvas.transform, tabName, top,
                                        new Vector2(x, TabY - off), new Vector2(cell, TabH),
                                        () => ShowPage(idx, true), MenuKit.Small);
                tb.name = "Tab_" + tabName;
                MenuKit.FitTabLabel(tb, cell);
                Tag(tb.gameObject, P.tabBlurbs[i]);
                tabs.Add(tb);
            }

            // The help line: what the row under the cursor does. Two lines
            // of room at the type floor under SEVEN rows; the longest sentence
            // takes two on the narrowest column (a 4:3 tablet's).
            help = MenuKit.Label(canvas.transform, "", MenuKit.MinLabelSize, top,
                                 new Vector2(-w * 0.5f, HelpY - Drop - off), TextAnchor.UpperLeft,
                                 MenuKit.Dim, w, HelpH);
            help.horizontalOverflow = HorizontalWrapMode.Wrap;
            help.name = "Help";
            helpRaw = null;

            back = MenuKit.Button(canvas.transform, "BACK", top,
                                  new Vector2(-w * 0.5f + BackW * 0.5f, FooterY - Drop - off),
                                  new Vector2(BackW, FooterH), Close, MenuKit.Small);
            back.name = "Btn_BACK";
            Tag(back.gameObject, "Back to where you came from. B, Circle or Escape does the same.");

            string keys = !paged ? P.hint
                : Gamepad.current != null ? "LB / RB  TABS     LT / RT  PAGE     B  BACK"
                                          : "Q / E  TABS     MOUSE WHEEL  PAGE     ESC  BACK";
            var hint = MenuKit.Label(canvas.transform, keys,
                                     MenuKit.MinLabelSize, top, new Vector2(w * 0.5f, FooterY - Drop - off),
                                     TextAnchor.MiddleRight, MenuKit.Dim, w - BackW - 30f, FooterH);
            hint.name = "Hint";
            MenuKit.FitOneLine(hint, w - BackW - 30f);
        }

        /// <summary>Turn to a tab: mark it, rebuild the rows, rewire the pad.
        /// <paramref name="cursorOnTab"/> keeps the cursor on the strip (the
        /// tab was pressed); otherwise it lands on the first row (the page was
        /// opened at this tab, or stepped to with a shoulder button).</summary>
        public void Show(SettingsTab t, bool cursorOnTab) => ShowPage((int)t, cursorOnTab);

        public void ShowPage(int t, bool cursorOnTab)
        {
            t = Mathf.Clamp(t, 0, Mathf.Max(0, TabCount - 1));
            bool again = cursorOnTab && t == tab && cuts != null;   // the tab you are on, pressed: its first page
            tab = t;
            if (!IsOpen || body == null) return;
            P.lastTab = t;
            for (int i = 0; i < tabs.Count; i++) MenuKit.MarkTab(tabs[i], i == t);
            cuts = SettingsPaging.Cut(P.items(host, t, OpenCredits), SettingsPaging.On ? slots : int.MaxValue);
            page = again ? 0 : P.Recall(t, cuts);
            P.Remember(t, cuts[page]);
            DrawPage(cursorOnTab ? PageCursor.Tab : PageCursor.First);
        }

        /// <summary>Where the cursor lands on a turned page: its first row, its last (UP past the first row), the
        /// tab, or where it was - on a pager button, BACK or a tab it stays, off a row it goes to the first.</summary>
        public enum PageCursor { First, Last, Tab, Keep }

        /// <summary>One page on or back. False at the ends, where nothing changes.</summary>
        public bool TurnPage(int d, PageCursor cursor)
        {
            if (!IsOpen || cuts == null || page + d < 0 || page + d >= cuts.Count) return false;
            page += d;
            P.Remember(tab, cuts[page]);
            DrawPage(cursor);
            return true;
        }

        void DrawPage(PageCursor cursor)
        {
            int t = tab;
            // What the cursor is on, before the page under it goes.
            bool onPrev = prev != null && lastSel == prev.gameObject, onNext = next != null && lastSel == next.gameObject;
            bool onRow = lastSel == null || onPrev || onNext || lastSel.transform.IsChildOf(body);
            prev = next = null;

            for (int i = body.childCount - 1; i >= 0; i--) Kill(body.GetChild(i).gameObject);
            rows.Clear();
            live.Clear();

            // In the scroll list the rows count from the list's top (the first
            // row lands exactly where it always did); without it, from the
            // canvas's.
            float y = rowsScroll != null ? -RowsPad : RowTop - Off;
            foreach (var it in cuts[page].rows)
            {
                rows.Add(it.IsSlider ? SliderRow(it, y) : StepRow(it, y));
                y -= RowStep;
            }
            if (rowsScroll != null)
            {
                MenuKit.FitScrollContent(body, RowsViewH, RowsPad * 2f);
                rowsScroll.StopMovement();
                rowsScroll.verticalNormalizedPosition = 1f;
            }

            // Creation order IS the layout here - one column under one strip -
            // so the chain needs no geometric pass: down off a tab to the first
            // row, up off the first row to the tab you are on, BACK at the foot.
            // Left / right on a row are left empty on purpose: that is what
            // lets a selected Slider take them as "less" and "more".
            var col = new List<Selectable>(rows);
            if (cuts.Count > 1) col.Add(PagerRow());
            col.Add(back);
            MenuNav.Row(new List<Selectable>(tabs));
            MenuNav.Column(col);
            MenuNav.Join(new List<Selectable>(tabs), col, tabs[t]);
            if (cuts.Count > 1) WirePager();
            Selectable first = rows.Count > 0 ? rows[0] : (Selectable)back;
            if (watch == null) watch = MenuNav.Watch(canvas.gameObject, first);
            else watch.fallback = first;

            Selectable sel = first;
            if (cursor == PageCursor.Tab) sel = tabs[t];
            else if (cursor == PageCursor.Last && rows.Count > 0) sel = rows[rows.Count - 1];
            else if (cursor == PageCursor.Keep && (onPrev || onNext))
                sel = onNext ? (next.interactable ? next : prev) : (prev.interactable ? prev : next);
            else if (cursor == PageCursor.Keep && !onRow) sel = lastSel.GetComponent<Selectable>() ?? first;
            lastSel = sel.gameObject;
            MenuNav.Select(sel);
            var tag = sel.GetComponent<SettingsHelpTag>();
            ShowRowHelp(tag != null ? tag.text : "");
        }

        /// <summary>PREVIOUS, where you are, NEXT, in the place of the page's last row. Returns the one the column
        /// goes through (the other is beside it).</summary>
        Selectable PagerRow()
        {
            float w = Width, y = RowTop - (slots - 1) * RowStep - Off;
            bool hasPrev = page > 0, hasNext = page < cuts.Count - 1;
            var top = new Vector2(0.5f, 1f);
            prev = MenuKit.Button(body, "<  PREVIOUS", top, new Vector2(-w * 0.5f + PagerBtnW * 0.5f, y), new Vector2(PagerBtnW, PagerRowH),
                hasPrev ? (UnityEngine.Events.UnityAction)(() => TurnPage(-1, PageCursor.Keep)) : null, 17, hasPrev ? PagerBg : MenuKit.BtnBgDisabled);
            prev.name = "Btn_pager_prev";
            Tag(prev.gameObject, "The page before this one.");
            next = MenuKit.Button(body, "NEXT  >", top, new Vector2(w * 0.5f - PagerBtnW * 0.5f, y), new Vector2(PagerBtnW, PagerRowH),
                hasNext ? (UnityEngine.Events.UnityAction)(() => TurnPage(1, PageCursor.Keep)) : null, 17, hasNext ? PagerBg : MenuKit.BtnBgDisabled);
            next.name = "Btn_pager_next";
            Tag(next.gameObject, "The next page.");
            string where = "PAGE " + (page + 1) + " / " + cuts.Count, name = cuts[page].name;
            var label = MenuKit.Label(body, name.Length > 0 ? name + "  ·  " + where : where, 20, top, new Vector2(0f, y),
                TextAnchor.MiddleCenter, MenuKit.Accent, w - PagerBtnW * 2f - 16f, PagerRowH, bold: true);
            label.name = "PagerWhere";
            return hasNext ? next : prev;
        }

        /// <summary>DOWN past the last row is the next page's first, UP past the first row the last page's last; at the
        /// two ends of the list the cursor goes on to BACK and to the tabs. The buttons are reached from BACK.</summary>
        void WirePager()
        {
            Selectable last = rows[rows.Count - 1];
            if (prev.interactable && next.interactable)
            {
                var np = next.navigation;
                np.selectOnLeft = np.selectOnRight = prev;
                next.navigation = np;
                np.selectOnLeft = np.selectOnRight = next;
                prev.navigation = np;
            }
            if (next.interactable)
            {
                var n = last.navigation; n.selectOnDown = null; last.navigation = n;
                Edge(last).next = true;
            }
            if (prev.interactable)
            {
                var n = rows[0].navigation; n.selectOnUp = null; rows[0].navigation = n;
                Edge(rows[0]).prev = true;
            }
        }

        SettingsPageEdge Edge(Selectable row)
        {
            var e = row.GetComponent<SettingsPageEdge>();
            if (e == null) { e = row.gameObject.AddComponent<SettingsPageEdge>(); e.panel = this; }
            return e;
        }

        internal void ShowHelp(string s)
        {
            if (help == null || helpRaw == (s ?? "")) return;
            helpRaw = s ?? "";
            help.text = helpRaw;
            if (SettingsPaging.On) FitHelp(helpRaw);
        }

        string helpRaw;

        /// <summary>How far the help text in hand runs past its place (the self-test: never).</summary>
        public float HelpSpill => help != null ? help.preferredHeight - help.rectTransform.sizeDelta.y : 0f;

        /// <summary>A LAB row's text can be a page long, and used to run over BACK and off the screen. What does not fit
        /// goes, by whole sentences: first the variable's name, then what the row itself says (Default), then the last
        /// sentence before the comparison. The first sentence and "OLD: ..." stay longest.</summary>
        void FitHelp(string s)
        {
            if (HelpSpill <= 0f) return;
            int tail = s.LastIndexOf("  ");
            if (tail > 0) { s = s.Substring(0, tail).TrimEnd(); help.text = s; }
            var said = new List<string>(System.Text.RegularExpressions.Regex.Split(s, @"(?<=[.!?]) (?=[A-Z0-9])"));
            while (HelpSpill > 0f && said.Count > 1)
            {
                // (the lead, AT ONCE. or NEXT LOAD., is short and stays with the first sentence)
                int keep = said[0].Length <= 24 ? 2 : 1, at = said.FindLastIndex(x => x.StartsWith("Default "));
                if (at < keep) at = said.FindLastIndex(x => !x.StartsWith("OLD"));
                if (at < keep) at = said.Count - 1;
                if (at < keep) break;
                said.RemoveAt(at);
                help.text = string.Join(" ", said);
            }
            // one sentence longer than the place: whole words, and it says that it goes on
            for (string t = help.text; HelpSpill > 0f && t.LastIndexOf(' ') > 0;)
            {
                t = t.Substring(0, t.LastIndexOf(' ')).TrimEnd(' ', ',', ';', ':', '-', '.');
                help.text = t + "\u2026";
            }
        }

        /// <summary>A row's help (not an override): what the line goes back to.</summary>
        public void ShowRowHelp(string s)
        {
            lastHelp = s ?? "";
            if (!helpWasOverridden) ShowHelp(s);
        }

        /// <summary>Rewrite every row's value now (a capture finished).</summary>
        public void RefreshValues()
        {
            string over = P.helpOverride != null ? P.helpOverride() : null;
            if (over != null) ShowHelp(over);
            else if (helpWasOverridden) ShowHelp(lastHelp);
            helpWasOverridden = over != null;
            foreach (var l in live)
            {
                if (l.Value == null || l.Key.value == null) continue;
                string v = l.Key.value();
                if (l.Value.text != v) l.Value.text = v;
            }
        }

        void Tag(GameObject go, string text)
        {
            var t = go.AddComponent<SettingsHelpTag>();
            t.panel = this;
            t.text = text;
        }

        Selectable StepRow(SettingItem it, float y)
        {
            float w = Width;
            Text val = null;
            var item = it;
            var b = MenuKit.Button(body, it.name, new Vector2(0.5f, 1f), new Vector2(0f, y),
                                   new Vector2(w, RowH), () => Press(item, val), MenuKit.Small);
            b.name = "Btn_" + it.name;
            // The name on the left half, the value on the right half in amber:
            // the two halves never share a pixel, whatever either says.
            var cap = b.GetComponentInChildren<Text>();
            cap.alignment = TextAnchor.MiddleLeft;
            cap.rectTransform.offsetMin = new Vector2(PadX, 0f);
            cap.rectTransform.offsetMax = new Vector2(-w * 0.5f, 0f);
            val = MenuKit.Label(b.transform, it.value != null ? it.value() : "", MenuKit.Small,
                                new Vector2(1f, 0.5f), new Vector2(-PadX, 0f), TextAnchor.MiddleRight,
                                MenuKit.Accent, w * 0.5f - PadX * 2f, RowH, bold: true);
            val.name = "Value";
            if (it.dim) { cap.color = MenuKit.Dim; val.color = MenuKit.Dim; }
            live.Add(new KeyValuePair<SettingItem, Text>(it, val));
            Tag(b.gameObject, it.blurb);
            return b;
        }

        void Press(SettingItem it, Text val)
        {
            it.apply?.Invoke();
            PlayerPrefs.Save();
            if (IsOpen && val != null && it.value != null) val.text = it.value();
        }

        /// <summary>
        /// A slider row: name on the left, the track in the middle, the value
        /// on the right. The Slider sits on the whole row so the pad cursor
        /// tints the whole row gold like a button's, but only the TRACK takes
        /// a pointer - a tap on the name must not throw the value to one end.
        /// </summary>
        Selectable SliderRow(SettingItem it, float y)
        {
            float w = Width;
            const float NameW = 210f, ValueW = 90f;

            var go = new GameObject("Slider_" + it.name, typeof(RectTransform));
            go.transform.SetParent(body, false);
            var bg = go.AddComponent<Image>();
            bg.color = MenuKit.BtnBg;
            bg.raycastTarget = false;
            var rt = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(w, RowH);
            // The same amber hairline along the top as every MenuKit button.
            var edge = Child(go.transform, "Edge", new Vector2(0f, 1f), new Vector2(1f, 1f));
            edge.pivot = new Vector2(0.5f, 1f);
            edge.offsetMin = new Vector2(0f, -2f); edge.offsetMax = Vector2.zero;
            Img(edge, MenuKit.Line, false);

            MenuKit.Label(go.transform, it.name, MenuKit.Small, new Vector2(0f, 0.5f), new Vector2(PadX, 0f),
                          TextAnchor.MiddleLeft, Color.white, NameW - PadX, RowH, bold: true).name = "Name";
            var val = MenuKit.Label(go.transform, it.show(it.get()), MenuKit.Small, new Vector2(1f, 0.5f),
                                    new Vector2(-PadX, 0f), TextAnchor.MiddleRight, MenuKit.Accent,
                                    ValueW, RowH, bold: true);
            val.name = "Value";

            // The track: a finger-tall transparent catcher, the bar, the fill
            // and the handle - the shape UGUI's own slider is built in.
            var track = Child(go.transform, "Track", Vector2.zero, Vector2.one);
            track.offsetMin = new Vector2(NameW, 0f);
            track.offsetMax = new Vector2(-(ValueW + PadX * 2f), 0f);
            Img(track, new Color(0f, 0f, 0f, 0f), true);
            var bar = Child(track, "Bar", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f));
            bar.sizeDelta = new Vector2(0f, 8f);
            Img(bar, new Color(0f, 0f, 0f, 0.6f), false);
            var fillArea = Child(track, "FillArea", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f));
            fillArea.sizeDelta = new Vector2(0f, 8f);
            var fill = Child(fillArea, "Fill", Vector2.zero, new Vector2(0f, 1f));
            fill.sizeDelta = Vector2.zero;
            Img(fill, MenuKit.Accent, false);
            // The Slider drives the handle's anchors on BOTH axes (0..1 across
            // the track), so its height is the area's: 28 of the row's 40.
            var handleArea = Child(track, "HandleArea", Vector2.zero, Vector2.one);
            handleArea.offsetMin = new Vector2(8f, 6f); handleArea.offsetMax = new Vector2(-8f, -6f);
            var handle = Child(handleArea, "Handle", new Vector2(0f, 0f), new Vector2(0f, 1f));
            handle.sizeDelta = new Vector2(16f, 0f);
            Img(handle, new Color(0.92f, 0.92f, 0.92f, 1f), false);

            var s = go.AddComponent<Slider>();
            s.targetGraphic = bg;
            s.fillRect = fill;
            s.handleRect = handle;
            s.direction = Slider.Direction.LeftToRight;
            s.wholeNumbers = true;
            s.minValue = it.min;
            s.maxValue = it.max;
            s.SetValueWithoutNotify(it.get());
            // MenuKit's button tints, so a selected slider reads exactly like a
            // selected button: gold, brighter than the mouse hover.
            var c = s.colors;
            c.normalColor = Color.white;
            c.highlightedColor = new Color(1.35f, 1.35f, 1.45f);
            c.pressedColor = new Color(1f, 0.80f, 0.30f);
            c.selectedColor = new Color(1.60f, 1.30f, 0.60f);
            c.disabledColor = new Color(0.7f, 0.7f, 0.7f);
            s.colors = c;
            var item = it;
            s.onValueChanged.AddListener(v =>
            {
                int n = Mathf.RoundToInt(v);
                item.set(n);
                val.text = item.show(n);
            });
            Tag(go, it.blurb);
            return s;
        }

        static RectTransform Child(Transform parent, string name, Vector2 aMin, Vector2 aMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return rt;
        }

        static void Img(RectTransform rt, Color c, bool raycast)
        {
            var i = rt.gameObject.AddComponent<Image>();
            i.color = c;
            i.raycastTarget = raycast;
        }

        /// <summary>Destroy in play mode or in the preview tool (edit mode).</summary>
        static void Kill(GameObject go)
        {
            if (Application.isPlaying) { go.SetActive(false); Destroy(go); } else DestroyImmediate(go);
        }
    }

    /// <summary>
    /// What a <see cref="SettingsPanel"/> shows: its title, its strip of
    /// pages, the rows of each, and the footer hint. <see cref="Main"/> is the
    /// settings menu itself; the WHEEL SETUP is another (WheelSetupCatalog).
    /// </summary>
    public sealed class SettingsPages
    {
        public string title = "OPTIONS";
        public string[] tabNames;
        public string[] tabBlurbs;
        public System.Func<SettingsHost, int, System.Action, List<SettingItem>> items;
        public string hint = "Q / E  ·  LB / RB  PAGES     B / ESC  BACK";
        public int sortOrder = SettingsPanel.SortOrder;
        /// <summary>How often the row values are re-read, unscaled seconds.</summary>
        public float liveEvery = 0.25f;
        /// <summary>Every frame the page is up and has the keys.</summary>
        public System.Action<SettingsPanel> onTick;
        /// <summary>When it closes, whatever closed it.</summary>
        public System.Action onClose;
        /// <summary>Non-null: the help line says this instead of the row's blurb.</summary>
        public System.Func<string> helpOverride;

        /// <summary>The tab it was on, and every tab's page, by theme (pages come and go with CHANGED): what the menu
        /// opens at when he comes back, for as long as the game runs.</summary>
        public int lastTab;
        readonly Dictionary<int, string> lastPage = new Dictionary<int, string>();
        internal void Remember(int tab, SettingsPageCut cut) => lastPage[tab] = cut.key;
        internal int Recall(int tab, List<SettingsPageCut> cuts) =>
            lastPage.TryGetValue(tab, out string key) ? Mathf.Max(0, cuts.FindIndex(c => c.key == key)) : 0;
        public void Forget() { lastTab = 0; lastPage.Clear(); }

        public static readonly SettingsPages Main = new SettingsPages
        {
            tabNames = SettingsCatalog.TabNames,
            tabBlurbs = SettingsCatalog.TabBlurbs,
            items = (h, t, credits) => SettingsCatalog.Items(h, (SettingsTab)t, credits),
        };
    }

    /// <summary>On the first and last row of a page: UP or DOWN past it turns the page.</summary>
    public class SettingsPageEdge : MonoBehaviour, IMoveHandler
    {
        public SettingsPanel panel;
        public bool prev, next;

        public void OnMove(AxisEventData e)
        {
            if (panel == null) return;
            if (next && e.moveDir == MoveDirection.Down) panel.TurnPage(1, SettingsPanel.PageCursor.First);
            else if (prev && e.moveDir == MoveDirection.Up) panel.TurnPage(-1, SettingsPanel.PageCursor.Last);
        }
    }

    /// <summary>Tells the settings page's help line which row the cursor or
    /// the mouse is on, and remembers it for <see cref="SettingsPanel.Refocus"/>.</summary>
    public class SettingsHelpTag : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        public SettingsPanel panel;
        public string text;

        public void OnPointerEnter(PointerEventData e) { if (panel != null) panel.ShowRowHelp(text); }

        public void OnSelect(BaseEventData e)
        {
            if (panel == null) return;
            panel.lastSel = gameObject;
            panel.ShowRowHelp(text);
        }
    }
}
