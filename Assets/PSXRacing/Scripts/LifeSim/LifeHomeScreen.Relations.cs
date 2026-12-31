using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ROUND RELATIONS (owner, 2026-12-13) on the computer: "When viewing the
    /// city map, the color of the location can indicate their relationship
    /// with you/your company." The map's markers and list take the standing's
    /// colour and its mark (++ + = - --: the cue that is not a colour), a
    /// legend says what they mean, a place's web page says the standing in
    /// words, and the two hidden shops have their pages. All of it reads
    /// <see cref="Relations"/>; with the LAB row off the map is as it was.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The LAB row as the page on screen was built with it.</summary>
        bool relationsShown = Relations.On;

        /// <summary>The LAB row flipped under the page: build it again.</summary>
        bool RelationsFlipped()
        {
            if (relationsShown == Relations.On) return false;
            relationsShown = Relations.On;
            return true;
        }

        /// <summary>A marker's colour: the standing with the place; a plain grey
        /// for a place that has none (the paper, the board, a club, an event);
        /// the old colour by kind with the LAB row off.</summary>
        Color PcMarkerColor(Place p)
        {
            if (!Relations.On) return MarkerColor(p.kind);
            return Relations.HasStanding(p) ? Relations.LevelColors[Relations.Level(S, p.id)] : Relations.NoStandingColor;
        }

        /// <summary>The mark for a place's standing: "++", "+", "=", "-", "--"; empty for none.</summary>
        string PcStandingMark(Place p) =>
            Relations.On && Relations.HasStanding(p) ? Relations.LevelMark(S, p.id) : "";

        /// <summary>The mark ON a marker, readable without colour: one or two
        /// dark pips along its top edge for a good standing, along its foot
        /// for a bad one, none at neutral.</summary>
        void PcMarkerPips(RectTransform m, Place p, float mark)
        {
            if (!Relations.On || !Relations.HasStanding(p)) return;
            int level = Relations.Level(S, p.id);
            int n = Mathf.Abs(level - 2);
            if (n == 0) return;
            const float Pip = 5f;
            float top = level > 2 ? -3f : -(mark - 3f - Pip);
            PcRect(m, "Pip", -mark * 0.5f + 4f, top, Pip, Pip, PcOnBright);
            if (n > 1) PcRect(m, "Pip", mark * 0.5f - 4f - Pip, top, Pip, Pip, PcOnBright);
        }

        /// <summary>A swatch in a standing's colour with its mark on it.</summary>
        void PcStandingSwatch(Transform parent, float left, float top, float w, float h, Color c, string mark)
        {
            var sw = PcRect(parent, "Swatch", left, top, w, h, c);
            PcBevel(sw, false, 1f);
            if (!string.IsNullOrEmpty(mark))
                PcText(mark, 20, left, top, w, h, PcOnBright, TextAnchor.MiddleCenter, true, parent);
        }

        /// <summary>The legend, one line across the map window: each level's
        /// colour, its mark and its word, and the plain marker of a place with
        /// no standing. Nothing with the LAB row off.</summary>
        void PcMapLegend(float x0, ref float y, float cw)
        {
            relationsShown = Relations.On;
            if (!Relations.On) return;
            const float H = 26f, Sw = 34f;
            float headW = cw >= 960f ? 128f : 0f;   // the caption is 111 units: the owner's window (979) has room, a 4:3 one (915) has not
            if (headW > 0f) PcText("STANDING:", 20, x0, y, headW - 8f, H, PcInk, bold: true);
            float cell = (cw - headW) / 6f;
            for (int i = 0; i < 6; i++)
            {
                int level = 4 - i;   // best first; the sixth is a place with no standing
                float cx = x0 + headW + i * cell;
                PcStandingSwatch(body, cx, y - 2f, Sw, H - 4f, level >= 0 ? Relations.LevelColors[level] : Relations.NoStandingColor,
                    level >= 0 ? Relations.LevelMarks[level] : "");
                float tw = cell - Sw - 10f;
                MenuKit.FitOneLine(PcText(level >= 0 ? Relations.LevelNames[level] : "NONE", 20, cx + Sw + 6f, y, tw, H, PcInk), tw);
            }
            y -= H + 6f;
        }

        /// <summary>A row of the list beside the map: the swatch with the
        /// standing's mark, then the number and the name.</summary>
        void PcPlaceRow(Button b, Place p, int number, float listW, float rowH)
        {
            const float Sw = 30f;
            bool rel = Relations.On;
            float sw = rel ? Sw : 8f;
            var swatch = PcRect(b.transform, "Swatch", -listW * 0.5f + 4f, -5f, sw, rowH - 10f, PcMarkerColor(p));
            swatch.SetAsFirstSibling();
            if (!rel) return;
            // The name moves clear of the wider swatch; the row's own caption is left empty.
            string mark = PcStandingMark(p);
            if (mark.Length > 0)
                PcText(mark, 20, -listW * 0.5f + 4f, -5f, sw, rowH - 10f, PcOnBright, TextAnchor.MiddleCenter, true, b.transform);
            float tx = -listW * 0.5f + 4f + sw + 6f, tw = listW - sw - 16f;
            MenuKit.FitOneLine(PcText(number + "  " + p.name, 20, tx, 0f, tw, rowH, PcInk, parent: b.transform), tw);
        }

        /// <summary>A place's standing with the player, in words, on its web page.</summary>
        void PcStandingLine(Place p, ref float y, float px, float pw)
        {
            relationsShown = Relations.On;
            string line = Relations.StandingLine(S, p);
            if (string.IsNullOrEmpty(line)) return;
            const float Sw = 40f;
            PcStandingSwatch(body, px, y - 1f, Sw, 24f, PcMarkerColor(p), PcStandingMark(p));
            float y0 = y;
            PcPara(line, 20, px + Sw + 10f, ref y, pw - Sw - 10f, PcInk, bold: true);
            y = Mathf.Min(y, y0 - 32f);
            y -= 4f;
        }

        /// <summary>A hidden shop's page has its own look and its own price list.</summary>
        bool PcHiddenShopLook(Place p, ref Color paper, ref Color bannerBg, ref Color bannerInk)
        {
            if (!Relations.IsHiddenShop(p.id)) return false;
            paper = new Color(0.86f, 0.86f, 0.84f, 1f);
            bannerBg = PcDark;
            bannerInk = p.id == Relations.SprayId ? new Color(1f, 0.55f, 0.85f, 1f) : new Color(1f, 0.80f, 0.25f, 1f);
            return true;
        }

        /// <summary>
        /// What a hidden shop does and what it charges: the ordinary shop's
        /// own work and list prices (LifeRules.MechanicServices, Paint.Cost),
        /// beside this place's price for the player's car (Relations.Price:
        /// its own factor and the standing). True when the page was drawn.
        /// </summary>
        bool SiteHiddenShop(Place p, ref float y, float px, float pw)
        {
            if (!Relations.IsHiddenShop(p.id)) return false;
            var car = S.ActiveCar;
            var rows = new List<string[]>();
            if (p.id == Relations.NightShiftId)
            {
                if (car != null)
                    foreach (var svc in LifeRules.MechanicServices)
                    {
                        if (BodyShop.Service(svc.name)) continue;   // life148: the paint shops' work
                        // integrate1: the day shop's price and this place's own, both from the list price
                        int list = LifeRules.ServiceListCost(car, svc.cost);
                        rows.Add(new[] { svc.name, MenuKit.Money(Relations.Price(S, "mechanic", list)), MenuKit.Money(Relations.Price(S, p.id, list)) });
                    }
                MenuKit.FitOneLine(PcText(car != null ? "WORKSHOP JOBS - QUOTED FOR YOUR " + car.displayName.ToUpperInvariant() : "WORKSHOP JOBS",
                    20, px, y, pw, 26f, PcInk, bold: true), pw);
                y -= 28f;
                PcTable(ref y, px, pw, new[] { "JOB", CarWhere.MechanicName, "HERE" }, new[] { 0.54f, 0.23f, 0.23f },
                    rows, PcDark, "No car on file. Call with a car.");
                PcPara("The same jobs the day shop does, and the same parts. Cash when the car is done. Inspections: see the day shop.",
                    20, px, ref y, pw, PcInk);
            }
            else
            {
                if (car != null)
                {
                    int list = LifeRules.ServiceListCost(car, Paint.RespraySpend);
                    rows.Add(new[] { "FULL REPAINT, ANY COLOR ON THE CHART", MenuKit.Money(Relations.Price(S, "paint", list)), MenuKit.Money(Relations.Price(S, p.id, list)) });
                    if (BodyShop.On)   // life148
                        foreach (var svc in LifeRules.MechanicServices)
                            if (BodyShop.Service(svc.name))
                            {
                                int l = LifeRules.ServiceListCost(car, svc.cost);
                                rows.Add(new[] { svc.name, MenuKit.Money(Relations.Price(S, "paint", l)), MenuKit.Money(Relations.Price(S, p.id, l)) });
                            }
                }
                MenuKit.FitOneLine(PcText(car != null ? "THE BOOTH - QUOTED FOR YOUR " + car.displayName.ToUpperInvariant() : "THE BOOTH",
                    20, px, y, pw, 26f, PcInk, bold: true), pw);
                y -= 28f;
                PcTable(ref y, px, pw, new[] { "JOB", CarWhere.PaintName, "HERE" }, new[] { 0.54f, 0.23f, 0.23f },
                    rows, PcDark, "No car on file. Call with a car.");
                PcPara(BodyShop.On ? "The same chart of colors, the same booth, and the dents come out first. Cash when the car is done." : "The same chart of colors, the same night in the booth. Cash when the car is done.", 20, px, ref y, pw, PcInk);
            }
            // integrate1: no forecourt in the town - the car comes on the truck, the player by cab.
            // round MENU-OPEN: once known it is driven to - a door in town at the address its orders go to.
            if (Relations.Drivable(S, p))
                PcPara("NO SIGN ON THE DOOR: drive in (pick " + p.name + " at the end of your street; its door is marked in town), or have the car towed here (HOOK & HAUL TOWING) and come by cab (NIGHT OWL CAB CO.). Order and pay at the counter.",
                    20, px, ref y, pw, PcInk, bold: true);
            else
                PcPara("NO FORECOURT, NO SIGN: you cannot drive in. Have the car towed here (HOOK & HAUL TOWING) and come by cab (NIGHT OWL CAB CO.); order and pay at the counter.",
                    20, px, ref y, pw, PcInk, bold: true);
            return true;
        }


        /// <summary>At a counter (the yard's page, the dealer's lot): one line
        /// saying why the prices are what they are - "TRUSTED (++)  ·  10% off:
        /// they trust you". Nothing at NEUTRAL (the list price) or with the LAB
        /// row off, so the page is as it was.</summary>
        void RelationsDealLine(string placeId, ref float y)
        {
            relationsShown = Relations.On;
            if (!Relations.On || Mathf.Approximately(Relations.Factor(S, placeId), 1f) || !Relations.HasStanding(Places.ById(placeId))) return;   // integrate1: a hidden shop at NEUTRAL still has its own price
            bool good = Relations.Factor(S, placeId) < 1f;
            // WRAPPED, not cut (owner's picture, PC113: the line ended in an ellipsis at 2000x1077):
            // the standing on one line where it fits, on two where it does not.
            var t = MenuKit.Para(body, "YOUR STANDING HERE: " + Relations.LevelName(S, placeId) + " (" + Relations.LevelMark(S, placeId) + ")  ·  " +
                    Relations.DealText(S, placeId), 15, new Vector2(0.5f, 1f), new Vector2(ColL, y), out float used, TextAnchor.UpperLeft,
                good ? MenuKit.Good : MenuKit.Bad, ColW);
            t.raycastTarget = false;
            y -= Mathf.Max(28f, used + 4f);
        }

        /// <summary>
        /// THE PAGE HEADER SAYS WHERE THE PLAYER IS (owner's picture, PC113: it
        /// said AT HOME over a shop's counter). AT <PLACE> while they stand at
        /// a counter, the yard or a lot - walked in from the forecourt
        /// (Town.TownReturn) or set down by the cab (HomeCalls) - else AT HOME.
        /// 12-23: and the pages that ARE a place, whichever way they were reached:
        /// a car for sale (and the look under it) at the seller's or on the lot, the
        /// lot again after a test drive (which ends the way back), the video store's
        /// counter, the hospital. A closed career is nowhere.
        /// </summary>
        string HeaderWhere()
        {
            if (tab == "profile") return "PROFILE";   // (over the pause menu he is not at home)
            if (tab == "fate" && S.fate != null)
            {
                if (S.fate.dead) return "GAME OVER";
                if (S.fate.page == "hospital") return "AT THE HOSPITAL";
            }
            var sale = tab == "viewing" ? Viewings.ByKey(S, S.activeViewing)
                     : (tab == "inspect" || tab == "inspectfocus") && InspectingAVisit ? Viewings.VisitOf(S, InspectTarget) : null;
            if (sale != null && sale.source == "yard") return "AT " + Junkyard.YardName.ToUpperInvariant();
            if (sale != null && sale.source != "lot") return "AT A PRIVATE SELLER'S";
            if (sale != null || tab == "dealer") return "AT " + CarWhere.DealerName;
            if (tab == "dyno" && DynoShop.There(S)) return "AT THE DYNO";
            if (GapAtTrack) return "AT THE TRACK";   // life148 (LAB "eventgap")
            if (tab == "videostore") return "VIDEO STORE";   // (short: a notice stands beside it on a 4:3 screen)
            if (Town.TownReturn.Pending)
            {
                var p = CarWhere.PlaceOfName(Town.TownReturn.VenueName);
                string name = p != null ? p.name : (Town.TownReturn.VenueName ?? "").ToUpperInvariant();
                int cut = name.IndexOf(" — ");
                if (cut > 0) name = name.Substring(0, cut);   // a door's title carries a tag line after its name
                if (name.Length > 0) return "AT " + name;
            }
            if (HomeCalls.ByTaxi(S))
            {
                var p = Places.ById(HomeCalls.TaxiPlaceId);
                if (p != null) return "AT " + p.name;
            }
            return "AT HOME";
        }

        /// <summary>The header's title, made to fit beside the money: the size
        /// comes down for a long place name, it is never cut.</summary>
        void RefreshHeaderTitle()
        {
            if (headerTitle == null) return;
            float room = Mathf.Max(320f, MenuKit.HalfWidth * 2f - 30f - 380f);
            headerTitle.text = HeaderWhere();
            headerTitle.fontSize = MenuKit.Head;
            headerTitle.rectTransform.sizeDelta = new Vector2(room, headerTitle.rectTransform.sizeDelta.y);
            while (headerTitle.fontSize > MenuKit.Small && headerTitle.preferredWidth > room) headerTitle.fontSize -= 2;
        }

        /// <summary>The debug row's two actions (OPTIONS, a debug career): the next
        /// order at Tony's is a special delivery / is for a business.</summary>
        void BuildRelationsDebug(ref float y, float w, float gap)
        {
            if (!Relations.On) return;
            float rowY = y;
            void Cell(int i, string label, UnityEngine.Events.UnityAction act) =>
                MenuKit.Button(body, label, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL + i * (w + gap), w), rowY),
                    new Vector2(w, 38f), act, 14, new Color(0.26f, 0.14f, 0.34f, 1f));
            Cell(0, "SPECIAL DELIVERY NEXT", () =>
            {
                string line = Relations.DebugForceSpecial(S);
                LifeSimManager.Save(); Rebuild();
                Toast(line);
            });
            Cell(1, "BUSINESS ORDER NEXT", () =>
            {
                string line = Relations.DebugForceBusiness(S);
                LifeSimManager.Save(); Rebuild();
                Toast(line);
            });
            Cell(2, "STANDINGS TO NEUTRAL", () =>
            {
                if (S.relations != null && S.relations.standing != null) S.relations.standing.Clear();
                LifeSimManager.Save(); Rebuild();
                Toast("DEBUG: every standing is neutral");
            });
            y -= 46f;
        }
    }
}
