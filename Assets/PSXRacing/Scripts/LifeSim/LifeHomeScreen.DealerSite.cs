using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ROUND MENUS-1214 PART B: THE DEALER'S SITE, WITH PICTURES.
    ///
    /// Owner, 2026-12-14: "Dealership websites should have visuals and
    /// information of cars"; after PC122, on the text table: "I don't see
    /// previews of the cars like the Gran Turismo screenshot reference on
    /// dealership web pages"; and his rule of the same day: "The information
    /// should cycle without move the viewing area ... Like Gran Turismo,
    /// switching cars. The car and information changes, but no menu header is
    /// scrolled off screen."
    ///
    /// Two pages in the browser window, neither of which scrolls:
    ///   THE LINE-UP: the lot as cards in two columns, as many rows as the
    ///   page's box holds - a picture of the car (CarPics), its name on two
    ///   lines, the year, NEW or USED with its miles and condition, and the
    ///   price with the standing's deal in it (Relations.Price, as on the lot).
    ///   PAGE UP / PAGE DOWN on the bar turn it: the page's one pager.
    ///   THE CAR PAGE (a card pressed): one car at a time. The picture is the
    ///   showroom's turntable (drag to turn); beside it the figures out of the
    ///   catalog and three bars. PREV CAR / NEXT CAR stand where PAGE UP /
    ///   PAGE DOWN do and change the car without leaving the page.
    /// Nothing is bought here: CALL, MAP, BACK, as on every site.
    /// LAB row "dealerpics" OFF: the text table (SiteDealer).
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The dealer's site: -1 = the line-up; else the car of the lot on the car page.</summary>
        int pcCarShow = -1;
        /// <summary>Back from a car page: the line-up opens on the screen that holds this car.</summary>
        int pcLotFocus = -1;
        /// <summary>The page in hand is the paper's (its classifieds), not the dealer's.</summary>
        bool lotIsPaper;
        Coroutine pcPicsCo;
        readonly List<KeyValuePair<RawImage, CarSpec>> pcPicsWait = new List<KeyValuePair<RawImage, CarSpec>>();

        const float LotCardH = 66f, LotCardGap = 4f, LotColGap = 10f;

        /// <summary>The lot in the order every page of the dealer shows it: new first, then used.</summary>
        List<CarListing> DealerLotOrdered()
        {
            if (S.dealerLot.Count == 0) CarMarket.RefreshLot(S);
            var lot = new List<CarListing>();
            foreach (var l in S.dealerLot) if (l != null && l.isNew) lot.Add(l);
            foreach (var l in S.dealerLot) if (l != null && !l.isNew) lot.Add(l);
            return lot;
        }

        /// <summary>Pictures still to come stop when the page goes (Rebuild): a
        /// snapshot hides the turntable, and the next page may be showing it.</summary>
        void DealerPicsStop()
        {
            if (pcPicsCo != null) StopCoroutine(pcPicsCo);
            pcPicsCo = null;
            pcPicsWait.Clear();
        }

        /// <summary>After a page is built: its pictures still to come start arriving.</summary>
        void DealerPicsStart()
        {
            if (pcPicsWait.Count > 0 && pcPicsCo == null && Application.isPlaying) pcPicsCo = StartCoroutine(DealerPicsLoad());
        }

        /// <summary>The paper's cars for sale, as they are printed.</summary>
        List<CarListing> PaperLot()
        {
            var lot = new List<CarListing>();
            if (S.newspaper != null) foreach (var l in S.newspaper) if (l != null) lot.Add(l);
            return lot;
        }

        /// <summary>The price a page prints: the dealer's with the standing's deal in it, a seller's as asked.</summary>
        int LotPrice(CarListing l) => lotIsPaper ? l.price : Relations.Price(S, "dealer", l.price);

        /// <summary>One picture a frame, in the order the cards stand.</summary>
        IEnumerator DealerPicsLoad()
        {
            for (int i = 0; i < pcPicsWait.Count; i++)
            {
                yield return null;
                var raw = pcPicsWait[i].Key;
                if (raw == null) continue;
                var tex = CarPics.Get(Viewer, pcPicsWait[i].Value);
                if (raw == null) continue;
                if (tex != null) { raw.texture = tex; raw.color = Color.white; }
            }
            pcPicsWait.Clear();
            pcPicsCo = null;
        }

        /// <summary>
        /// The catalog's one name on two lines, as a line-up card prints a car:
        /// the maker and the model (the words in capitals), then the grade.
        /// Every word of the name is on one line or the other; the model year
        /// off its end is printed as the year.
        /// </summary>
        static void LotNameLines(string name, out string model, out string grade)
        {
            string n = (name ?? "").Trim();
            int sp = n.LastIndexOf(' ');
            if (sp > 0)
            {
                string last = n.Substring(sp + 1);
                if (last.Length == 3 && (last[0] == '`' || last[0] == '\'' || last[0] == '’') &&
                    char.IsDigit(last[1]) && char.IsDigit(last[2]))
                    n = n.Substring(0, sp).TrimEnd();
            }
            var w = n.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (w.Length <= 2) { model = n; grade = ""; return; }
            bool Caps(string s)
            {
                bool letter = false;
                foreach (char c in s)
                {
                    if (char.IsLower(c)) return false;
                    if (char.IsLetter(c)) letter = true;
                }
                return letter;
            }
            int take = 1;                                   // the maker
            if (!Caps(w[1])) take = 2;                      // a maker of two words, or a model in small letters
            while (take < w.Length && Caps(w[take])) take++;   // the model
            if (take < 2) take = 2;
            model = string.Join(" ", w, 0, take);
            grade = take < w.Length ? string.Join(" ", w, take, w.Length - take) : "";
        }

        /// <summary>One line that must show all of its words: smaller type before any cut.</summary>
        static void LotFit(Text t, float width)
        {
            if (t == null || string.IsNullOrEmpty(t.text) || t.preferredWidth <= width) return;
            for (int size = t.fontSize - 1; size >= 15; size--)
            {
                t.fontSize = size;
                if (t.preferredWidth <= width) return;
            }
            MenuKit.FitOneLine(t, width);
        }

        Text LotText(string s, int size, float left, float top, float w, float h, Color ink,
                     TextAnchor align = TextAnchor.MiddleLeft, bool bold = false, Transform parent = null)
        {
            var t = PcText(s, size, left, top, w, h, ink, align, bold, parent);
            t.gameObject.name = "LotText";
            return t;
        }

        /// <summary>A picture in the page: a dark box with a hairline round it, the picture inside.</summary>
        RawImage LotPicture(Transform parent, float left, float top, float w, float h)
        {
            var frame = PcRect(parent, "LotPicFrame", left, top, w, h, new Color(0.03f, 0.03f, 0.05f, 1f));
            var go = new GameObject("LotPic");
            go.transform.SetParent(frame, false);
            var raw = go.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.color = new Color(0f, 0f, 0f, 0f);
            var rt = raw.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(1f, 1f); rt.offsetMax = new Vector2(-1f, -1f);
            return raw;
        }

        /// <summary>The picture now if it is made (or this is the editor's still
        /// preview); else the box waits its turn, one picture a frame.</summary>
        void LotPicFill(RawImage raw, CarSpec spec)
        {
            if (raw == null || spec == null) return;
            var tex = CarPics.Cached(spec);
            if (tex == null && !Application.isPlaying) tex = CarPics.Get(Viewer, spec);
            if (tex != null) { raw.texture = tex; raw.color = Color.white; return; }
            pcPicsWait.Add(new KeyValuePair<RawImage, CarSpec>(raw, spec));
        }

        static readonly Color LotNewInk = new Color(0f, 0.42f, 0.10f, 1f), LotNewInkNight = new Color(0.45f, 0.95f, 0.55f, 1f);

        /// <summary>The dealer's page in the browser window's box. No part of it scrolls.</summary>
        void BuildPcDealer(Place p, float x0, float boxTop, float cw, float winBottom, float freeRight, float barY, float PageBtn,
                           Color paper, Color bannerBg, Color bannerInk)
        {
            float boxH = boxTop - (winBottom + 10f);
            var box = PcRect(body, "PcPaper", x0, boxTop, cw, boxH, paper);
            PcBevel(box, false);
            PcRect(body, "PcDealerMark", x0, boxTop, 0f, 0f, new Color(0f, 0f, 0f, 0f));   // (for the preview's frame check)
            float px = x0 + 14f, pw = cw - 28f;
            float y = boxTop - 13f;
            float floor = boxTop - boxH + 9f;
            lotIsPaper = p.kind == PlaceKind.Paper;
            var lot = lotIsPaper ? PaperLot() : DealerLotOrdered();
            if (pcCarShow >= lot.Count) pcCarShow = -1;
            bool carPage = pcCarShow >= 0;

            // The name bar. What the place says of itself stands in it where there is room beside the name.
            PcRect(body, "PcBanner", px, y, pw, 54f, bannerBg);
            // Both boxes are sized from the COUNT of their letters, never from a measure of them: a measured
            // width is a pixel or two different on a rebuild, and the frame's boxes must not be.
            var nameT = PcText(p.name, 32, px + 12f, y, pw - 24f, 54f, bannerInk, bold: true);
            MenuKit.FitOneLine(nameT, pw - 24f);
            string blurb = p.blurb ?? "";
            float nameNeed = p.name.Length * 22f + 16f, besideW = pw - 24f - nameNeed;
            // (beside the name while its words fit that box at 16 units or larger; LotFit sets the size)
            bool blurbUnder = blurb.Length > 0 && besideW < blurb.Length * (PcDeskOn ? 8.3f : 7.6f);   // (the desk's smallest type is 17 units)
            if (blurb.Length > 0 && !blurbUnder)
                LotFit(PcText(blurb, 20, px + pw - 12f - besideW, y, besideW, 54f, bannerInk, TextAnchor.MiddleRight), besideW);
            y -= 62f;

            if (carPage) { DealerCarPage(lot, px, pw, y, floor, freeRight, barY, PageBtn); return; }

            // (Measured paragraphs: what follows them stands at a whole number of lines under their top, so
            // the line-up's rows and its heading do not move by the unit a measure differs on a rebuild.)
            if (blurbUnder)
            {
                float b0 = y;
                PcPara(p.blurb, 20, px, ref y, pw, PcInk, bold: true);
                int lines = Mathf.Max(1, Mathf.RoundToInt((b0 - y - 8f) / 24f));
                y = b0 - (lines * 24f + 8f);
                WholeLines(lines);
            }
            float s0 = y;
            PcStandingLine(p, ref y, px, pw);
            if (y < s0)
            {
                int lines = Mathf.Max(1, Mathf.RoundToInt((s0 - y - 10f) / 24f));
                y = s0 - (lines * 24f + 12f);
                WholeLines(lines);
            }
            DealerLineUp(lot, px, pw, y, floor, freeRight, barY, PageBtn);
        }

        /// <summary>The paragraph just written (the body's last child): its box is a whole number of
        /// lines tall, not its measured height - the box is part of the page's frame.</summary>
        void WholeLines(int lines)
        {
            if (body == null || body.childCount == 0) return;
            var t = body.GetChild(body.childCount - 1).GetComponent<Text>();
            if (t != null) t.rectTransform.sizeDelta = new Vector2(t.rectTransform.sizeDelta.x, lines * 24f + 2f);
        }

        // ---------------- the line-up ----------------

        void DealerLineUp(List<CarListing> lot, float px, float pw, float y, float floor, float freeRight, float barY, float PageBtn)
        {
            int nNew = 0;
            foreach (var l in lot) if (l.isNew) nNew++;
            float headY = y;
            y -= 28f;
            // As many rows as the box holds at the least card (64), and the cards then share the box's height (to 78):
            // eight cards on a 720-unit screen, four larger ones on his.
            const float MinCard = 64f, MaxCard = 78f;
            int rows = Mathf.Max(1, Mathf.FloorToInt((y - floor + LotCardGap) / (MinCard + LotCardGap)));
            float cardH = Mathf.Clamp(Mathf.Floor((y - floor + LotCardGap) / rows - LotCardGap), MinCard, MaxCard);
            int per = rows * 2;
            // Round PCMODEL-1215: the CRT's box holds six rows a column, so a lot of eight stood 6 + 2. On the
            // modelled PC a lot that fits one page is split evenly between the two columns (4 + 4).
            int colRows = rows;
            if (deviceLayout && lot.Count > 0 && lot.Count <= per)
            {
                colRows = Mathf.CeilToInt(lot.Count / 2f);
                cardH = Mathf.Clamp(Mathf.Floor((y - floor + LotCardGap) / colRows - LotCardGap), MinCard, MaxCard);
            }
            int pages = Mathf.Max(1, Mathf.CeilToInt(lot.Count / (float)per));
            int page = Mathf.RoundToInt(pcPageScroll);
            if (pcLotFocus >= 0) { page = pcLotFocus / per; pcLotFocus = -1; }
            page = Mathf.Clamp(page, 0, pages - 1);
            pcPageScroll = page;
            int first = page * per, last = Mathf.Min(lot.Count, first + per);

            string head = "LINE UP  -  " + lot.Count + (lot.Count == 1 ? " car" : " cars") +
                          (lot.Count > 0 ? ":  " + nNew + " new,  " + (lot.Count - nNew) + " used" : "");
            string where = lot.Count == 0 ? "" : "CARS " + (first + 1) + " TO " + last + (pages > 1 ? "     PAGE " + (page + 1) + " / " + pages : "");
            float headW = Mathf.Floor(pw * 0.56f), whereBoxW = pw - headW - 10f;
            var whereT = PcText(where, 20, px + pw - whereBoxW, headY, whereBoxW, 26f, PcDim, TextAnchor.MiddleRight);
            whereT.gameObject.name = "PagerWhere";
            LotFit(whereT, whereBoxW);
            var headT = PcText(head, 20, px, headY, headW, 26f, PcInk, bold: true);
            if (headT.preferredWidth > headW) headT.text = "LINE UP  -  " + lot.Count + (lot.Count == 1 ? " car" : " cars");
            LotFit(headT, headW);
            if (lot.Count == 0)
                LotText("None this week.", 20, px, y, pw, 26f, PcDim);

            float cardW = Mathf.Floor((pw - LotColGap) * 0.5f);
            for (int i = first; i < last; i++)
            {
                // Down the left column, then down the right (as a printed line-up reads).
                int k = i - first, col = k / colRows, row = k % colRows;
                DealerCard(lot[i], i, px + col * (cardW + LotColGap), y - row * (cardH + LotCardGap), cardW, cardH);
            }
            PagerItems = lot.Count;
            PagerItemsShown = last - first;
            PcPagerButtons(page, pages, freeRight, barY, PageBtn, "PAGE UP", "PAGE DOWN",
                d => { pcPageScroll = Mathf.RoundToInt(pcPageScroll) + d; Rebuild(); });
        }

        /// <summary>The paper's cars for sale as the same cards, two to a row, in its own page (SitePaper).</summary>
        void PaperCards(ref float y, float px, float pw)
        {
            lotIsPaper = true;
            var lot = PaperLot();
            float cardW = Mathf.Floor((pw - LotColGap) * 0.5f);
            for (int i = 0; i < lot.Count; i++)
                DealerCard(lot[i], i, px + (i % 2) * (cardW + LotColGap), y - (i / 2) * (LotCardH + LotCardGap), cardW, LotCardH);
            y -= ((lot.Count + 1) / 2) * (LotCardH + LotCardGap) + 8f;
        }

        /// <summary>One car of the line-up: its picture, its name on two lines, what it is and the price.</summary>
        void DealerCard(CarListing l, int index, float x, float y, float w, float h)
        {
            var spec = CarCatalog.Get(l.specId);
            int idx = index;
            var b = PcButton("", x, y, w, h, () => { pcCarShow = idx; if (viewer != null) viewer.ResetStudioAngle(); Rebuild(); }, 20, PcField);
            b.gameObject.name = "Lot_" + index + "_" + l.specId;
            // A 1999 table's cell: one grey hairline all round (not a grey button's bevel).
            foreach (string edge in new[] { "BevelT", "BevelL", "BevelB", "BevelR" })
            {
                var e = b.transform.Find(edge);
                if (e != null) { var ei = e.GetComponent<Image>(); if (ei != null) ei.color = PcShade; }
            }
            float L = -w * 0.5f;
            float picH = h - 8f, picW = Mathf.Round(picH * 1.6f);
            LotPicFill(LotPicture(b.transform, L + 4f, -4f, picW, picH), spec);

            float tx = L + picW + 14f, tw = w - picW - 22f;
            LotNameLines(l.displayName, out string model, out string grade);
            if (PcDeskOn && EvTextW(model, 17, true) > tw && model.LastIndexOf(" (") > 0)
            {   // desktop-1224: the chassis code goes down to the second line before the name takes a type too small to read
                int cut = model.LastIndexOf(" (");
                grade = (model.Substring(cut + 1) + "  " + grade).Trim();
                model = model.Substring(0, cut);
            }
            // Three lines down the card, whatever its height.
            float lp = (h - 24f - 3f) * 0.5f;
            // (on a low card the second and third line are a size smaller: the tails of one touched the next)
            int small = lp < 21f ? 17 : 20;
            LotFit(LotText(model, lp < 21f ? 20 : 22, tx, -1f, tw, 24f, PcAccentInk, TextAnchor.MiddleLeft, true, b.transform), tw);
            int year = spec != null && spec.modelYear > 0 ? spec.modelYear : Showroom.YearOf(l.displayName);
            string line2 = grade + (year > 0 ? (grade.Length > 0 ? "    " : "") + year : "");
            if (line2.Length > 0)
                LotFit(LotText(line2, small, tx, -1f - lp, tw, 24f, PcInk, parent: b.transform), tw);
            var priceT = LotText(MenuKit.Money(LotPrice(l)), 22, tx, -1f - lp * 2f, tw, 24f, PcInk,
                TextAnchor.MiddleRight, true, b.transform);
            float tagW = tw - priceT.preferredWidth - 12f;
            bool showNew = l.isNew && !lotIsPaper;   // (the paper prints every car's miles and condition, as its table did)
            string tag = showNew ? "NEW" : (lotIsPaper ? "" : "USED  ") + l.odoMiles.ToString("N0") + " mi  cond " + l.cond;
            if (PcDeskOn && !showNew && EvTextW(tag, 17, false) > tagW) tag = l.odoMiles.ToString("N0") + " mi  cond " + l.cond;   // (its miles say that it is used)
            LotFit(LotText(tag, small, tx, -1f - lp * 2f, tagW, 24f, showNew ? (PcNight ? LotNewInkNight : LotNewInk) : PcDim, parent: b.transform), tagW);
        }

        // ---------------- one car ----------------

        static bool lotRanged;
        static float lotTopLo, lotTopHi, lotPwLo, lotPwHi, lotGripLo, lotGripHi;

        /// <summary>The scale of the three bars: the least and the most among the cars the career sells.</summary>
        static void LotRanges()
        {
            if (lotRanged || !CarCatalog.Ready) return;
            lotRanged = true;
            lotTopLo = lotPwLo = lotGripLo = float.MaxValue;
            lotTopHi = lotPwHi = lotGripHi = 0f;
            foreach (var c in CarCatalog.All)
            {
                if (c == null || (CarFacts.MarketOn ? !CarFacts.CareerSells(c) : c.IsRaceCar)) continue;
                if (c.topSpeedMps > 1f) { lotTopLo = Mathf.Min(lotTopLo, c.topSpeedMps); lotTopHi = Mathf.Max(lotTopHi, c.topSpeedMps); }
                if (c.kg > 0 && c.hp > 0)
                {
                    float pwt = CarSpec.ToHp(c.hp) * 1000f / c.kg;
                    lotPwLo = Mathf.Min(lotPwLo, pwt); lotPwHi = Mathf.Max(lotPwHi, pwt);
                }
                if (c.gripF > 0 && c.gripR > 0)
                {
                    float g = (c.gripF + c.gripR) * 0.5f;
                    lotGripLo = Mathf.Min(lotGripLo, g); lotGripHi = Mathf.Max(lotGripHi, g);
                }
            }
        }

        /// <summary>For the checks: where a figure stands on its bar, 0 to 1 (-1 = the catalog has no figure).</summary>
        internal static float LotBar01(float v, float lo, float hi) =>
            v <= 0f || hi <= lo ? -1f : Mathf.Clamp01((v - lo) / (hi - lo));

        void LotBar(string label, string value, float f01, float x, float y, float w, float h)
        {
            float lw = Mathf.Min(170f, w * 0.36f), vw = Mathf.Min(150f, w * 0.30f);
            LotFit(LotText(label, 20, x, y, lw, h, PcInk, TextAnchor.MiddleLeft, true), lw);
            float bx = x + lw + 6f, bw = w - lw - vw - 12f;
            var track = PcRect(body, "LotBarTrack", bx, y - 4f, bw, h - 8f, PcRowAlt);
            PcBevel(track, false, 1f);
            if (f01 >= 0f)
                PcRect(body, "LotBarFill", bx + 1f, y - 5f, Mathf.Max(3f, (bw - 2f) * f01), h - 10f, PcNight ? new Color(0.45f, 0.60f, 1f, 1f) : PcNavy);
            LotFit(LotText(f01 >= 0f ? value : "no figure", 20, x + w - vw, y, vw, h, PcInk, TextAnchor.MiddleRight), vw);
        }

        void DealerCarPage(List<CarListing> lot, float px, float pw, float y, float floor, float freeRight, float barY, float PageBtn)
        {
            int n = lot.Count;
            pcCarShow = Mathf.Clamp(pcCarShow, 0, n - 1);
            var l = lot[pcCarShow];
            var spec = CarCatalog.Get(l.specId);
            float room = y - floor;
            float leftW = Mathf.Floor(pw * 0.50f);

            // Under the picture, where the money changes hands (the old page's foot): on every car's page, in one place.
            const float NoteH = 24f;
            var noteT = PcText(lotIsPaper ? "Nothing is sold here. CALL to see it; you pay the seller."
                                          : "Nothing is sold here. You pay in person, on the lot.", 20, px, floor + NoteH, leftW, NoteH, PcDim);
            LotFit(noteT, leftW);
            float stageH = room - NoteH - 2f;

            // ---- the picture: the showroom's turntable in the page (drag to turn) ----
            var stage = PcRect(body, "PcStage", px, y, leftW, stageH, new Color(0.03f, 0.03f, 0.05f, 1f));
            CarModelDef def = null;
            if (spec != null && pcDrawing != null && !pcDrawFront)
            {
                // desktop-1224: there is one turntable, and the front window has it; a window behind shows the car's still picture
                def = CarModelLibrary.LoadFor(spec);
                float sw = Mathf.Min(leftW - 8f, (stageH - 8f) * 1.6f), sh = sw / 1.6f;
                LotPicFill(LotPicture(stage, -sw * 0.5f, -(stageH - sh) * 0.5f, sw, sh), spec);
            }
            else if (spec != null && CarModelLibrary.LoadFor(spec) != null)
            {
                Viewer.Show(spec);
                Viewer.Dress(Viewings.Find(S, l)?.car);   // a car looked over: as the visit holds it
                if (!lotIsPaper) Viewer.DealerPlate(CarWhere.DealerName);
                def = Viewer.Shown;
                if (def != null)
                {
                    var view = new GameObject("PcStageView").AddComponent<RectTransform>();
                    view.SetParent(stage, false);
                    view.anchorMin = Vector2.zero; view.anchorMax = Vector2.one;
                    view.offsetMin = new Vector2(1f, 1f); view.offsetMax = new Vector2(-1f, -1f);
                    Viewer.AttachStudio(view);
                }
            }
            if (def == null)
                LotText("NO PICTURE", 20, px, y - stageH * 0.5f + 13f, leftW, 26f, new Color(0.7f, 0.7f, 0.7f, 1f), TextAnchor.MiddleCenter);
            else if (S.debugMode)
                // DEBUG: which model of the game stands for this catalog car.
                LotText("model: " + def.key, 20, px + 6f, y - stageH + 26f, leftW - 12f, 24f, new Color(0.75f, 0.75f, 0.78f, 1f));

            // ---- beside it: the name, what it is, the price, the figures, three bars ----
            float rx = px + leftW + 14f, rw = pw - leftW - 14f;
            // (Narrow columns: PAINT has a row of its own, and its name the row's width.)
            bool paintRow = (rw - 6f) * 0.5f < 216f;
            float u = Mathf.Clamp(room / (paintRow ? 10.2f : 9.2f), 22f, 30f);
            float ry = y;
            LotNameLines(l.displayName, out string model, out string grade);
            string count = "CAR " + (pcCarShow + 1) + " OF " + n;
            var countT = PcText(count, 20, rx, ry, rw, u + 2f, PcDim, TextAnchor.MiddleRight);
            countT.gameObject.name = "PagerWhere";
            float nameW = rw - countT.preferredWidth - 14f;
            var nameT = LotText(model, 24, rx, ry, nameW, u + 2f, PcAccentInk, TextAnchor.MiddleLeft, true);
            nameT.gameObject.name = "LotCar_" + pcCarShow + "_" + l.specId;
            LotFit(nameT, nameW);
            ry -= u + 2f;
            int year = spec != null && spec.modelYear > 0 ? spec.modelYear : Showroom.YearOf(l.displayName);
            string line2 = (grade.Length > 0 ? grade : "") + (year > 0 ? (grade.Length > 0 ? "     " : "") + year : "");
            LotFit(LotText(line2, 20, rx, ry, rw, u, PcInk), rw);
            ry -= u;
            int price = LotPrice(l);
            var priceT = LotText(MenuKit.Money(price), 26, rx, ry, rw, u + 4f, PcInk, TextAnchor.MiddleRight, true);
            float tagW = rw - priceT.preferredWidth - 14f;
            bool showNew = l.isNew && !lotIsPaper;   // (the paper prints every car's miles and condition, as its table did)
            string tag = showNew ? "NEW   in the showroom"
                       : (lotIsPaper ? "PRIVATE SALE   " : "USED   ") + l.odoMiles.ToString("N0") + " mi   condition " + l.cond;
            if (price != l.price) tag += "   (list " + MenuKit.Money(l.price) + ")";
            LotFit(LotText(tag, 20, rx, ry, tagW, u + 4f, showNew ? (PcNight ? LotNewInkNight : LotNewInk) : PcDim), tagW);
            ry -= u + 8f;

            // The figures, out of the catalog: a 1999 table of two columns.
            if (spec != null)
            {
                int skin = def != null ? Paint.FactorySkin(spec, def) : -1;
                // (a colour's name where the model's sheet is named for one; a sheet named for its file is FACTORY)
                string paint = def != null ? (Showroom.PaintName(def, skin) ?? "FACTORY") : "";
                var cells = new List<string[]>
                {
                    new[] { paintRow ? "DRIVE" : "DRIVETRAIN", spec.drv + "  " + DriveSide.Label(spec.id) },
                    new[] { "POWER", CarSpec.ToHp(spec.hp) + " hp" },
                    new[] { "WEIGHT", Upgrades.WeightText(Mathf.RoundToInt(spec.kg)) },
                    new[] { "PAINT", paint },
                };
                if (paintRow) cells.Insert(3, new[] { "YEAR", year > 0 ? year.ToString() : "-" });
                float cw2 = Mathf.Floor((rw - 6f) * 0.5f);
                for (int i = 0; i < cells.Count; i++)
                {
                    bool wide = paintRow && i == cells.Count - 1;
                    float cx = rx + (wide ? 0 : i % 2) * (cw2 + 6f), cy = ry - (i / 2) * u;
                    if (wide) cw2 = rw;
                    PcRect(body, "LotFact", cx, cy, cw2, u - 2f, (i / 2) % 2 == 0 ? PcRowAlt : PcField);
                    var kT = LotText(cells[i][0], 20, cx + 6f, cy, cw2 - 12f, u - 2f, PcDim);
                    float vw = cw2 - 12f - kT.preferredWidth - 8f;
                    float vx = cx + 6f + kT.preferredWidth + 8f;
                    if (cells[i][0] == "PAINT" && def != null)
                    {
                        // The factory colour: its swatch, then its name. The dealer sells the car in it (no colour is chosen here).
                        var sw = PcRect(body, "LotSwatch", vx, cy - 4f, u - 10f, u - 10f, Paint.SwatchOf(def, skin));
                        PcBevel(sw, false, 1f);
                        vx += u - 4f; vw -= u - 4f;
                    }
                    LotFit(LotText(cells[i][1], 20, vx, cy, vw, u - 2f, PcInk, TextAnchor.MiddleRight, true), vw);
                }
                ry -= u * (paintRow ? 3f : 2f) + 6f;

                LotRanges();
                float pwt = spec.kg > 0 ? CarSpec.ToHp(spec.hp) * 1000f / spec.kg : 0f;
                float grip = spec.gripF > 0 && spec.gripR > 0 ? (spec.gripF + spec.gripR) * 0.5f : 0f;
                LotBar("TOP SPEED", Mathf.RoundToInt(SpeedUnits.FromKmh(spec.topSpeedMps * 3.6f)) + SpeedUnits.Suffix,
                    LotBar01(spec.topSpeedMps > 1f ? spec.topSpeedMps : 0f, lotTopLo, lotTopHi), rx, ry, rw, u);
                ry -= u;
                LotBar("ACCELERATION", Upgrades.PowerToWeightIn(CarSpec.ToHp(spec.hp), Mathf.RoundToInt(spec.kg)) + (SpeedUnits.Mph ? " hp/ton" : " hp/tonne"), LotBar01(pwt, lotPwLo, lotPwHi), rx, ry, rw, u);
                ry -= u;
                LotBar("HANDLING", "grip " + grip.ToString("0.#"), LotBar01(grip, lotGripLo, lotGripHi), rx, ry, rw, u);
                ry -= u + 4f;
            }

            // Where the money changes hands (the old page's foot), while there is room for all of a line.
            foreach (string note in new[]
            {
                // (a seller's own word on the car, where the advert gives one; the dealer's terms)
                lotIsPaper ? (string.IsNullOrEmpty(l.problem) ? "" : "The seller says: " + Viewings.AdSays(l))
                           : "Credit on file: " + S.creditScore + " (" + CarMarket.CreditTier(S.creditScore).name + "). Finance is arranged on the lot.",
            })
            {
                if (note.Length == 0) continue;
                var t = MenuKit.Para(body, note, 20, new Vector2(0.5f, 1f), new Vector2(rx, ry), out float used, TextAnchor.UpperLeft, PcDim, rw);
                if (ry - used < floor) { KillNow(t); break; }
                t.gameObject.name = "LotText";
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                ry -= used + 2f;
            }

            PagerItems = n;
            PagerItemsShown = 1;
            PcPagerButtons(pcCarShow, n, freeRight, barY, PageBtn, "< PREV CAR", "NEXT CAR >",
                d => { pcCarShow += d; if (viewer != null) viewer.ResetStudioAngle(); Rebuild(); });
        }
    }
}
