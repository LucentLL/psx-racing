using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ROUND COMPUTER 3 (owner, 2026-12-13, PC113): "player should never have
    /// to scroll down to see options off screen". Every control of a page is on
    /// screen at once; a page with more than one screen of them is cut into
    /// SCREENS, and a row at the page's foot turns them: PREVIOUS, PAGE 2 / 3,
    /// NEXT, in the same place on every such page.
    ///
    /// How a page is cut (PageByScreen, after the page is built): its rows are
    /// the bands of the scroll content that overlap in height (a button and
    /// the label beside it are one row; a stage and its band of figures are
    /// one). Rows fill a screen top down; a heading is never left as the last
    /// row of a screen; the rows of the other screens are switched off, so the
    /// pad's cursor and a finger only ever meet what is on screen. A page whose
    /// controls all fit is left exactly as it was (read-only text under the
    /// last control still scrolls). The computer has its own windows and is
    /// not touched. LAB row homemenu OFF: the old scrolling pages.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The foot of a paged screen: the row of PREVIOUS / NEXT and its gap.</summary>
        const float PagerRowH = 44f;
        internal const float PagerFoot = 54f;
        int pagerPage, pagerPages = 1;
        string pagerKey = "";

        /// <summary>What a stage leaves free under itself on a page that goes on
        /// below it (LifeHomeScreen.Showroom.cs, HeroRoom): the pager's foot by
        /// default; a page with its own rows under the stage says how much.</summary>
        static float heroReserve = -1f;
        static float HeroReserve => !HomeMenu.On ? 0f : heroReserve >= 0f ? heroReserve : PagerFoot;

        /// <summary>The page's identity: a new page starts at its first screen;
        /// the same page keeps its screen through a rebuild (a button pressed on screen 2).</summary>
        string PagerKeyNow() => tab + "|" + evView + "|" + clubView + "|" + garageCarId + "|" + recView + "|" + (garageList ? "L" : "") + "|" + calView;

        // ---------------- round MENUS-1214: the frame holds still, nothing scrolls, one pager ----------------
        // Owner, 2026-12-14 (PC119): "I'm still able to scroll down in many menus ... 23 pages of cars, but I
        // can only view two of them ... The information should cycle without move the viewing area ... no menu
        // header is scrolled off screen." So: (1) a house page's view cannot scroll at all (LockScroll: the
        // content is the view's own height and the ScrollRect is off); (2) the page's own top rows - its
        // title line, or what a page names with FrameEndsAt - stay in place on every screen of a cut page;
        // (3) a list that pages itself (ADD ANY CAR, the parts shelf) takes its rows-per-page from the room
        // over the pager's foot and draws THE pager's row (ListPagerFoot): the screen is not cut a second time;
        // (4) the shoulders, PAGE UP / DOWN and the wheel turn the screen.

        /// <summary>The page in hand pages a list of its own: the screen's pages are the list's.</summary>
        bool listPager;
        /// <summary>What PREVIOUS / NEXT do on this screen (null: one screen, nothing turns).</summary>
        System.Action<int> pagerTurnAct;
        bool pagerHasPrev, pagerHasNext;
        float pagerWheelAt;
        /// <summary>Rows whose bottom is at or above this height (a y below zero) are the page's frame.
        /// 0 = not said: the title line, when the page's first row is one.</summary>
        float pagerHeadBottom;

        /// <summary>For the preview's count (HomePcPreview.Frame.cs): the controls a cut page built and
        /// those of its frame; a paged list's rows in all and on this screen. -1 = not such a page.</summary>
        internal static int PagerBuilt = -1, PagerHead = -1, PagerItems = -1, PagerItemsShown = -1;

        void PagerReset()
        {
            listPager = false;
            pagerTurnAct = null;
            pagerHasPrev = pagerHasNext = false;
            pagerHeadBottom = 0f;
            PagerBuilt = PagerHead = PagerItems = PagerItemsShown = -1;
        }

        /// <summary>The rows built so far, down to y, are the page's frame: they stay on every screen.</summary>
        void FrameEndsAt(float y) { pagerHeadBottom = Mathf.Min(-0.01f, y); }

        /// <summary>How many rows a list may show from y (its first row's top) down to the pager's foot.
        /// <paramref name="pitch"/> is a row and its gap, <paramref name="gap"/> the gap alone.</summary>
        static int ListRowsThatFit(float y, float pitch, float gap) =>
            Mathf.Max(1, Mathf.FloorToInt((BodyH - PagerFoot + y + gap) / pitch));

        /// <summary>
        /// The foot of a page whose list turns its own pages: the same row, in the same place, as a
        /// cut page's. <paramref name="turn"/> gets -1 or +1 and rebuilds. With one page there is no row.
        /// </summary>
        void ListPagerFoot(int page, int pages, int items, int shown, System.Action<int> turn)
        {
            PagerItems = items;
            PagerItemsShown = shown;
            if (pages < 2) return;
            listPager = true;
            pagerTurnAct = turn;
            pagerHasPrev = page > 0;
            pagerHasNext = page < pages - 1;
            PagerFootRow(page, pages);
        }

        /// <summary>PREVIOUS, where you are, NEXT: at the body's foot.</summary>
        void PagerFootRow(int page, int pages) => PagerFootRow(body, ColL, ColR, BodyH, page, pages, d => PagerStep(d));

        /// <summary>The same row for a menu of its own (the arcade: ArcadeFrontEnd). <paramref name="step"/> gets -1 or +1.</summary>
        internal static void PagerFootRow(RectTransform body, float colL, float colR, float bodyH, int page, int pages, System.Action<int> step)
        {
            float rowTop = -(bodyH - PagerRowH - 4f);
            float bw = Mathf.Min(240f, (colR - colL - 190f) * 0.5f);
            bool hasPrev = page > 0, hasNext = page < pages - 1;
            var prevBtn = MenuKit.Button(body, "<  PREVIOUS", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(colL, bw), rowTop),
                new Vector2(bw, PagerRowH), hasPrev ? (UnityEngine.Events.UnityAction)(() => step(-1)) : null, 17,
                hasPrev ? GoBg : MenuKit.BtnBgDisabled);
            prevBtn.gameObject.name = "Btn_pager_prev";
            var nextBtn = MenuKit.Button(body, "NEXT  >", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(colR - bw, bw), rowTop),
                new Vector2(bw, PagerRowH), hasNext ? (UnityEngine.Events.UnityAction)(() => step(1)) : null, 17,
                hasNext ? GoBg : MenuKit.BtnBgDisabled);
            nextBtn.gameObject.name = "Btn_pager_next";
            MenuKit.Label(body, "PAGE " + (page + 1) + " / " + pages, 20, new Vector2(0.5f, 1f),
                new Vector2((colL + colR) * 0.5f, rowTop), TextAnchor.MiddleCenter, MenuKit.Accent, 180f, PagerRowH, bold: true)
                .gameObject.name = "PagerWhere";
        }

        /// <summary>Turn the screen, if this page has more than one and there is one that way.
        /// True when the page has a pager (the press is its own, whether or not it turned).</summary>
        bool PagerStep(int d)
        {
            if (pagerTurnAct == null) return false;
            if (d < 0 ? pagerHasPrev : pagerHasNext) pagerTurnAct(d < 0 ? -1 : 1);
            return true;
        }

        /// <summary>The shoulders / PAGE UP / PAGE DOWN (<paramref name="step"/>) and the wheel on a page
        /// with a pager: they turn the screen. True when the press was taken.</summary>
        bool PagerInput(int step)
        {
            if (!HomeMenu.On || pagerTurnAct == null) return false;
            if (step == 0) step = PagerWheel(ref pagerWheelAt);
            return step != 0 && PagerStep(step);
        }

        /// <summary>A notch of the wheel: a page on or back, five a second at the most.</summary>
        internal static int PagerWheel(ref float last)
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            float wy = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            if (Mathf.Abs(wy) <= 0.01f || Time.unscaledTime - last <= 0.2f) return 0;
            last = Time.unscaledTime;
            return wy < 0f ? 1 : -1;
        }

        /// <summary>A house page's view does not scroll: the content is the view's height, the ScrollRect off.</summary>
        void LockScroll()
        {
            if (body == null || bodyViewport == null) return;
            body.sizeDelta = new Vector2(0f, BodyH - bodyBottomInset);
            body.anchoredPosition = Vector2.zero;
            var sr = bodyViewport.GetComponent<ScrollRect>();
            if (sr != null) { sr.vertical = false; sr.enabled = false; }
        }

        // ---------------- MY CARS: the row under the stage, and the list ----------------

        /// <summary>MY CARS is showing the list of every car (ALL MY CARS), not the stage.</summary>
        bool garageList;

        /// <summary>One row of four where each is wide enough for its words; two rows of two on a narrow page.</summary>
        static bool GarageRowTwoRows => (ColW - 8f * 3f) / 4f < 228f;

        /// <summary>What the stage leaves under itself for that row (and the page's own slack).</summary>
        static float GarageRowReserve() => (GarageRowTwoRows ? 46f * 2f + 8f : 46f) + 8f + MenuKit.ScrollPad;

        /// <summary>
        /// Under MY CARS' stage: TOOLBOX, the fuel truck for the car you are in,
        /// ALL MY CARS (the list) and THE TAPE SHELF. These and the stage's own
        /// two buttons are every option of the page, on one screen.
        /// </summary>
        void GarageRow(ref float y)
        {
            var active = S.ActiveCar ?? S.cars[0];
            bool two = GarageRowTwoRows;
            int per = two ? 2 : 4;
            const float Gap = 8f, RowH = 46f;
            float w = (ColW - Gap * (per - 1)) / per;
            int k = 0;
            float top = y;
            Button Cell(string label, UnityEngine.Events.UnityAction act, Color? bg, string name)
            {
                float x = ColL + (k % per) * (w + Gap), cy = top - (k / per) * (RowH + Gap);
                k++;
                var b = MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, w), cy), new Vector2(w, RowH), act, 17, bg);
                if (name != null) b.gameObject.name = name;
                MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), w - 16f);
                return b;
            }
            Cell("TOOLBOX", () => { garageCarId = S.activeCar; tab = "toolbox"; Rebuild(); }, null, null);
            int truck = LifeRules.CallOutRefuelCost(active);
            bool canFill = active.fuel < 99.5f && S.money >= truck;
            Cell(active.fuel >= 99.5f ? "TANK FULL" : "FUEL TRUCK - " + MenuKit.Money(truck),
                canFill ? (UnityEngine.Events.UnityAction)(() =>
                {
                    S.money -= truck;
                    active.fuel = 100f;
                    S.calendarLog.Add(LifeRules.LogDate(S.day) + ": fuel truck call-out - " + MenuKit.Money(truck));
                    LifeSimManager.Save(); Rebuild();
                    Toast("TANK FILLED - " + MenuKit.Money(truck));
                }) : null, canFill ? (Color?)null : MenuKit.BtnBgDisabled, "Btn_FUEL TRUCK");
            Cell("ALL MY CARS (" + S.cars.Count + ")", () => { garageList = true; Rebuild(); }, new Color(0.42f, 0.34f, 0.10f, 1f), "Btn_ALL MY CARS");
            if (Tapes.Enabled && !FootageUp)
                Cell("TAPE SHELF (" + Tapes.Count() + ")", () => { tab = "tapes"; Rebuild(); }, new Color(0.22f, 0.16f, 0.26f, 1f), "Btn_tapeshelf");
            y = top - ((k + per - 1) / per) * (RowH + Gap);
        }

        /// <summary>ALL MY CARS: the way back to the stage, then the list (every car a row; it turns in screens).</summary>
        void BuildGarageList(ref float y)
        {
            if (HomeMenu.On && S.cars.Count > 0) { BuildGarageCards(); return; }   // MENUS-1222: LifeHomeScreen.EatPage.cs
            MenuKit.Button(body, "<  " + GarageWordTab, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, 240f), y), new Vector2(240f, 44f),
                () => { garageList = false; Rebuild(); }, 17, GoBg).gameObject.name = "Btn_GARAGE_STAGE";
            y -= 54f;
            FrameEndsAt(y - 30f);   // the way back and the list's heading line stay on every screen of the list
            BuildGarageSwitcher(ref y);
        }

        struct PagerBand
        {
            public float top, bottom;
            public List<RectTransform> items;
            public bool control;
        }

        static float PagerTop(RectTransform rt) => rt.anchoredPosition.y + rt.sizeDelta.y * (1f - rt.pivot.y);
        static float PagerBottom(RectTransform rt) => rt.anchoredPosition.y - rt.sizeDelta.y * rt.pivot.y;

        /// <summary>
        /// A box inside a page (the computer's site page, an event's page): its content is cut into
        /// screens of whole rows and one is shown, so the box never scrolls. Returns how many screens
        /// there are; <paramref name="page"/> comes back inside them.
        /// </summary>
        static int CutRows(RectTransform content, float viewH, ref int page)
        {
            var items = new List<RectTransform>();
            for (int i = 0; i < content.childCount; i++)
            {
                if (!(content.GetChild(i) is RectTransform rt) || !rt.gameObject.activeSelf) continue;
                if (rt.anchorMin.y < 0.999f || rt.anchorMax.y < 0.999f) continue;
                items.Add(rt);
            }
            items.Sort((a, b) => PagerTop(b).CompareTo(PagerTop(a)));
            var bands = new List<PagerBand>();
            float lowest = 0f;
            foreach (var rt in items)
            {
                float top = PagerTop(rt), bottom = PagerBottom(rt);
                lowest = Mathf.Min(lowest, bottom);
                float need = Mathf.Max(10f, 0.4f * Mathf.Min(top - bottom, 60f));
                if (bands.Count > 0 && top > bands[bands.Count - 1].bottom + need)
                {
                    var b = bands[bands.Count - 1];
                    b.bottom = Mathf.Min(b.bottom, bottom);
                    b.items.Add(rt);
                    bands[bands.Count - 1] = b;
                }
                else bands.Add(new PagerBand { top = top, bottom = bottom, items = new List<RectTransform> { rt } });
            }
            if (lowest >= -(viewH + 2f) || bands.Count < 2) { page = 0; return 1; }

            const float TopPad = 8f;
            var pages = new List<List<int>>();
            var first = new List<float>();
            for (int i = 0; i < bands.Count; i++)
            {
                bool fits = pages.Count > 0 &&
                            (pages.Count == 1 ? bands[i].bottom >= -viewH
                                              : first[pages.Count - 1] - bands[i].bottom <= viewH - TopPad);
                if (!fits)
                {
                    // (a table's name and its dark head line go over to the next screen with its first row: neither stands
                    // alone at a screen's foot)
                    int from = i;
                    if (pages.Count > 0)
                    {
                        var last = pages[pages.Count - 1];
                        while (last.Count > 1 && from == last[last.Count - 1] + 1 && HeadOfWhatFollows(bands, from - 1)) { from--; last.RemoveAt(last.Count - 1); }
                    }
                    pages.Add(new List<int>());
                    first.Add(pages.Count == 1 ? 0f : bands[from].top);
                    for (int k = from; k < i; k++) pages[pages.Count - 1].Add(k);
                }
                pages[pages.Count - 1].Add(i);
            }
            page = Mathf.Clamp(page, 0, pages.Count - 1);
            for (int p = 0; p < pages.Count; p++)
            {
                float lift = p == 0 ? 0f : -TopPad - first[p];
                foreach (int bi in pages[p])
                    foreach (var rt in bands[bi].items)
                    {
                        if (p != page) { rt.gameObject.SetActive(false); continue; }
                        if (lift != 0f) rt.anchoredPosition += new Vector2(0f, lift);
                    }
            }
            PagerItems = bands.Count;
            PagerItemsShown = pages[page].Count;
            return pages.Count;
        }
        /// <summary>A row that belongs to the one under it: a table's head line (PcTh), the one line of text right over it, or a
        /// heading in bold over a plain line ("CARS - the clubs" ended the paper's first screen on a phone, its news on the next).</summary>
        static bool HeadOfWhatFollows(List<PagerBand> bands, int i)
        {
            if (i < 0 || i + 1 >= bands.Count) return false;
            if (bands[i].items.Exists(r => r.name == "PcTh")) return true;
            if (bands[i].top - bands[i].bottom > 44f || !bands[i].items.TrueForAll(r => r.GetComponent<Text>() != null)) return false;
            if (bands[i + 1].items.Exists(r => r.name == "PcTh")) return true;
            bool Bold(RectTransform r) { var t = r.GetComponent<Text>(); return t != null && (t.fontStyle == FontStyle.Bold || t.fontStyle == FontStyle.BoldAndItalic); }
            return bands[i].items.TrueForAll(Bold) && bands[i + 1].items.TrueForAll(r => r.GetComponent<Text>() != null && !Bold(r));
        }

        void PagerTurn(int d)
        {
            pagerPage = Mathf.Clamp(pagerPage + d, 0, Mathf.Max(0, pagerPages - 1));
            Rebuild();
        }

        /// <summary>
        /// Cut the page just built into screens when its controls do not all
        /// fit on one. True when it was cut (the content then has no slack
        /// under it: nothing scrolls).
        /// </summary>
        bool PageByScreen()
        {
            pagerPages = 1;
            if (!HomeMenu.On || body == null || tab == "computer" || tab == "popup" || bodyBottomInset > 0f) return false;
            string key = PagerKeyNow();
            if (key != pagerKey) { pagerKey = key; pagerPage = 0; }
            // A list that turns its own pages (rows-per-page from this same room) is the screen's one pager.
            if (listPager) { pagerPage = 0; return true; }

            // ---- the rows ----
            var items = new List<RectTransform>();
            for (int i = 0; i < body.childCount; i++)
            {
                if (!(body.GetChild(i) is RectTransform rt) || !rt.gameObject.activeSelf) continue;
                // Only top-anchored children are rows of the top-down flow.
                if (rt.anchorMin.y < 0.999f || rt.anchorMax.y < 0.999f) continue;
                items.Add(rt);
            }
            items.Sort((a, b) => PagerTop(b).CompareTo(PagerTop(a)));
            var bands = new List<PagerBand>();
            foreach (var rt in items)
            {
                float top = PagerTop(rt), bottom = PagerBottom(rt);
                bool control = rt.GetComponentInChildren<Selectable>(false) != null;
                // One row is what overlaps in height by a good part of itself. A label's box may dip into the
                // row under it (rows of 30 units drawn in boxes of 40): that is not one row, and a column of
                // such lines must not chain into a single block that no screen can hold.
                float need = Mathf.Max(10f, 0.4f * Mathf.Min(top - bottom, 60f));
                if (bands.Count > 0 && top > bands[bands.Count - 1].bottom + need)
                {
                    var b = bands[bands.Count - 1];
                    b.bottom = Mathf.Min(b.bottom, bottom);
                    b.control |= control;
                    b.items.Add(rt);
                    bands[bands.Count - 1] = b;
                }
                else bands.Add(new PagerBand { top = top, bottom = bottom, control = control, items = new List<RectTransform> { rt } });
            }

            // ---- does every control fit on one screen? ----
            float lowestControl = 0f;
            float lowestAny = 0f;
            foreach (var b in bands)
            {
                lowestAny = Mathf.Min(lowestAny, b.bottom);
                if (b.control) lowestControl = Mathf.Min(lowestControl, b.bottom);
            }
            // (Reading matter that runs under the fold is turned to as well: a pad has no other way to it.
            // A line whose box only dips a few units under the edge is not a second screen.)
            // (Round MENUS-1214: the view no longer scrolls, so what dips under the edge is cut by it. 12 units
            // of a line's box was let through when the page could still be nudged; 4 is its empty margin only.)
            if (lowestControl >= -(BodyH - 2f) && lowestAny >= -(BodyH + 4f)) { pagerPage = 0; return false; }

            // ---- fill the screens ----
            float H = BodyH - PagerFoot;
            const float TopPad = 8f;
            // ---- the page's frame (round MENUS-1214): its top rows stay where they are on every screen ----
            int headN = 0;
            if (pagerHeadBottom < 0f)
                while (headN < bands.Count - 1 && bands[headN].bottom >= pagerHeadBottom - 0.5f) headN++;
            else if (bands.Count > 1 && !bands[0].control && bands[0].top - bands[0].bottom <= 64f && bands[0].top > -40f)
                headN = 1;
            if (headN > 0 && bands[headN - 1].bottom < -0.45f * H) headN = 0;   // (a frame that would leave no room is not one)
            float headBottom = headN > 0 ? bands[headN - 1].bottom : 0f;
            float Hn = H + headBottom - TopPad;   // the room of a screen after the first, under the frame
            var pages = new List<List<int>>();
            var first = new List<float>();
            for (int i = headN; i < bands.Count; i++)
            {
                bool fits = pages.Count > 0 &&
                            (pages.Count == 1 ? bands[i].bottom >= -H
                                              : first[pages.Count - 1] - bands[i].bottom <= Hn);
                if (!fits)
                {
                    // A heading is not left behind as the last row of the screen before - nor the
                    // line or two of words under it: every short row without a control at the screen's
                    // end goes over with the row it introduces, while that still fits one screen.
                    if (pages.Count > 0)
                    {
                        var prev = pages[pages.Count - 1];
                        int take = 0;
                        while (prev.Count - take > 1)
                        {
                            int cand = prev[prev.Count - 1 - take];
                            if (bands[cand].control || bands[cand].top - bands[cand].bottom > 64f) break;
                            if (bands[cand].top - bands[i].bottom > Hn) break;
                            take++;
                        }
                        if (take > 0)
                        {
                            var moved = prev.GetRange(prev.Count - take, take);
                            prev.RemoveRange(prev.Count - take, take);
                            moved.Add(i);
                            pages.Add(moved);
                            first.Add(bands[moved[0]].top);
                            continue;
                        }
                    }
                    pages.Add(new List<int>());
                    first.Add(pages.Count == 1 ? 0f : bands[i].top);
                }
                pages[pages.Count - 1].Add(i);
            }
            // ONE ROW TOO MANY (a lone BACK, WRITE IT IN, a last choice under the fold): it takes
            // the foot of the screen, where the PREVIOUS / NEXT row would stand, and the page stays one screen.
            if (pages.Count == 2 && pages[1].Count == 1)
            {
                var tail = bands[pages[1][0]];
                float th = tail.top - tail.bottom;
                if (tail.control && th <= PagerFoot - 4f)
                {
                    float lift = -(BodyH - th - 5f) - tail.top;
                    foreach (var rt in tail.items) rt.anchoredPosition += new Vector2(0f, lift);
                    pagerPage = 0;
                    return true;
                }
            }
            pagerPages = pages.Count;
            if (pagerPages < 2) { pagerPage = 0; return false; }
            pagerPage = Mathf.Clamp(pagerPage, 0, pagerPages - 1);

            // (For the preview's count: every control the page built, and those of its frame.)
            int builtC = 0, headC = 0;
            for (int i = 0; i < bands.Count; i++)
                foreach (var rt in bands[i].items)
                {
                    int n = rt.GetComponentsInChildren<Selectable>(false).Length;
                    builtC += n;
                    if (i < headN) headC += n;
                }
            PagerBuilt = builtC;
            PagerHead = headC;

            // ---- show one screen ----
            for (int p = 0; p < pages.Count; p++)
            {
                float lift = p == 0 ? 0f : headBottom - TopPad - first[p];
                foreach (int bi in pages[p])
                    foreach (var rt in bands[bi].items)
                    {
                        if (p != pagerPage) { rt.gameObject.SetActive(false); continue; }
                        if (lift != 0f) rt.anchoredPosition += new Vector2(0f, lift);
                    }
            }

            // ---- the foot: PREVIOUS, where you are, NEXT ----
            pagerTurnAct = PagerTurn;
            pagerHasPrev = pagerPage > 0;
            pagerHasNext = pagerPage < pagerPages - 1;
            PagerFootRow(pagerPage, pagerPages);
            return true;
        }
    }
}
