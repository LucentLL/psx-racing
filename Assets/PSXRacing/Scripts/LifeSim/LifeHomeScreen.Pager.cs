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
        const float PagerRowH = 44f, PagerFoot = 54f;
        int pagerPage, pagerPages = 1;
        string pagerKey = "";

        /// <summary>What a stage leaves free under itself on a page that goes on
        /// below it (LifeHomeScreen.Showroom.cs, HeroRoom): the pager's foot by
        /// default; a page with its own rows under the stage says how much.</summary>
        static float heroReserve = -1f;
        static float HeroReserve => !HomeMenu.On ? 0f : heroReserve >= 0f ? heroReserve : PagerFoot;

        /// <summary>The page's identity: a new page starts at its first screen;
        /// the same page keeps its screen through a rebuild (a button pressed on screen 2).</summary>
        string PagerKeyNow() => tab + "|" + evView + "|" + clubView + "|" + garageCarId + "|" + (garageList ? "L" : "") + "|" + calView;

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
            if (Tapes.Enabled)
                Cell("TAPE SHELF (" + Tapes.Count() + ")", () => { tab = "tapes"; Rebuild(); }, new Color(0.22f, 0.16f, 0.26f, 1f), "Btn_tapeshelf");
            y = top - ((k + per - 1) / per) * (RowH + Gap);
        }

        /// <summary>ALL MY CARS: the way back to the stage, then the list (every car a row; it turns in screens).</summary>
        void BuildGarageList(ref float y)
        {
            MenuKit.Button(body, "<  MY CARS", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, 240f), y), new Vector2(240f, 44f),
                () => { garageList = false; Rebuild(); }, 17, GoBg).gameObject.name = "Btn_GARAGE_STAGE";
            y -= 54f;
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
            if (lowestControl >= -(BodyH - 2f) && lowestAny >= -(BodyH + 12f)) { pagerPage = 0; return false; }

            // ---- fill the screens ----
            float H = BodyH - PagerFoot;
            const float TopPad = 8f;
            var pages = new List<List<int>>();
            var first = new List<float>();
            for (int i = 0; i < bands.Count; i++)
            {
                bool fits = pages.Count > 0 &&
                            (pages.Count == 1 ? bands[i].bottom >= -H
                                              : first[pages.Count - 1] - bands[i].bottom <= H - TopPad);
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
                            if (bands[cand].top - bands[i].bottom > H - TopPad) break;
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

            // ---- show one screen ----
            for (int p = 0; p < pages.Count; p++)
            {
                float lift = p == 0 ? 0f : -TopPad - first[p];
                foreach (int bi in pages[p])
                    foreach (var rt in bands[bi].items)
                    {
                        if (p != pagerPage) { rt.gameObject.SetActive(false); continue; }
                        if (lift != 0f) rt.anchoredPosition += new Vector2(0f, lift);
                    }
            }

            // ---- the foot: PREVIOUS, where you are, NEXT ----
            float rowTop = -(BodyH - PagerRowH - 4f);
            float bw = Mathf.Min(240f, (ColW - 190f) * 0.5f);
            bool hasPrev = pagerPage > 0, hasNext = pagerPage < pagerPages - 1;
            var prevBtn = MenuKit.Button(body, "<  PREVIOUS", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, bw), rowTop),
                new Vector2(bw, PagerRowH), hasPrev ? (UnityEngine.Events.UnityAction)(() => PagerTurn(-1)) : null, 17,
                hasPrev ? GoBg : MenuKit.BtnBgDisabled);
            prevBtn.gameObject.name = "Btn_pager_prev";
            var nextBtn = MenuKit.Button(body, "NEXT  >", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColR - bw, bw), rowTop),
                new Vector2(bw, PagerRowH), hasNext ? (UnityEngine.Events.UnityAction)(() => PagerTurn(1)) : null, 17,
                hasNext ? GoBg : MenuKit.BtnBgDisabled);
            nextBtn.gameObject.name = "Btn_pager_next";
            MenuKit.Label(body, "PAGE " + (pagerPage + 1) + " / " + pagerPages, 20, new Vector2(0.5f, 1f),
                new Vector2((ColL + ColR) * 0.5f, rowTop), TextAnchor.MiddleCenter, MenuKit.Accent, 180f, PagerRowH, bold: true)
                .gameObject.name = "PagerWhere";
            return true;
        }
    }
}
