using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE WORK ORDER ("workorder", life151; owner, 2026-12-30, slides 3 and 4). The rules and the prices: <see cref="WorkOrder"/>.
    /// Every page of the parts shop has a button to it, with how many jobs are on it and what the parts cost; a part's page puts
    /// its stage on it. Here the lines stand under each other, a line a category: parts, labor, off with it; beside them who does
    /// it, one total and one day. A line's own press goes back to its page.
    ///
    /// ON THE PHONE ("calling mechanic on phone should have option for "parts and tuning" that opens that tab while on the phone to
    /// select work to be done"): his answer PARTS AND TUNING leaves the shop on the line and opens these pages; the button says so.
    /// TELL THEM books it there and the talk goes on where it was; BACK out of the shop's pages is the talk again, too. Any other
    /// page: he has hung up.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>Who does the order: 0 himself, 1 the shop, -1 = the page picks.</summary>
        int workHow = -1;
        int workPage;
        /// <summary>The page the order was opened from.</summary>
        string workFrom = "";

        /// <summary>The shop that is on the line while he picks ("" = nobody), and the page he called from.</summary>
        string partsCall = "", partsCallFrom = "";
        /// <summary>The same for the house's menu, when he called from his own garage or yard on foot.</summary>
        static string PendingPartsCall;

        static bool PartsPage(string t) => t == "tune" || t == "enginepaths" || t == "partgroup" || t == "partline" || t == "workorder" || t == "workcar" || t == "setup" || t == "repairs";

        // ---------------- the door to it ----------------

        void OpenWorkOrder()
        {
            if (tab != "workorder" && tab != "workcar") workFrom = tab;
            workPage = 0;
            tab = "workorder";
            Rebuild();
        }

        static string PsJobs(int n) => n == 1 ? "1 JOB" : n + " JOBS";

        /// <summary>What the order costs, for a button: at home the parts alone, and it says so; at the shop all of it.</summary>
        string PsOrderPrice(OwnedCar car, CarSpec spec, List<WorkOrder.Item> items, bool shop)
        {
            int v = WorkOrder.Of(S, car, spec, items, shop).total;
            return v <= 0 ? "FREE" : (shop ? "" : "PARTS ") + MenuKit.Money(v);
        }

        /// <summary>The button at the right of a page's title: the order as it stands; on the phone, the way back to the talk.
        /// Returns its width, 0 = none.</summary>
        float PsOrderKey(OwnedCar car, float top, float h, float room)
        {
            var spec = CarCatalog.Get(car);
            var items = WorkOrder.Items(S, car, spec);
            bool call = partsCall != "";
            if (items.Count == 0 && !call) return 0f;
            string money = PsOrderPrice(car, spec, items, call), jobs = PsJobs(items.Count);
            string text = items.Count == 0 ? "BACK TO THE CALL"
                        : call ? EvFit(room - 50f, 22, true, "TELL THEM: " + jobs + ", " + money, "TELL THEM: " + jobs)
                               : EvFit(room - 50f, 22, true, "WORK ORDER: " + jobs + ", " + money, "WORK ORDER: " + items.Count, "ORDER: " + items.Count);
            float w = Mathf.Min(room, Mathf.Ceil(EvTextW(text, 22, true) * PsSq) + 62f);
            var b = PsButton("workorder", ColR - w - 4f, top, w, h, h * 0.5f, PsCard, () => { if (items.Count == 0) PartsCallBack(false); else OpenWorkOrder(); });
            Transform p = b.transform;
            if (call) PsPicture(p, "OrderPhone", MenuIcons.Get("phone").texture, 12f - w * 0.5f, -(h - 26f) * 0.5f, 26f, 26f, MenuKit.Good, false);
            else PsIcon(p, "order", 12f - w * 0.5f, -(h - 26f) * 0.5f, 26f, MenuKit.Accent);
            EvLine(text, 22, 44f - w * 0.5f, 0f, w - 56f, h, call ? MenuKit.Good : MenuKit.Accent, TextAnchor.MiddleLeft, true, p, PsSq);
            return w + 4f;
        }

        // ---------------- the page ----------------

        void BuildWorkOrder()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car);
            if (spec == null) { tab = "tune"; Rebuild(); return; }
            var items = WorkOrder.Items(S, car, spec);
            float y = PsTitle("order", "WORK ORDER", "PARTS  >", null);
            y = PsForCar(car, y);   // life152: whose order it is, first of all
            const float Bh = 62f;
            if (items.Count == 0)
            {
                PsPanel(ColL, y, ColW, Mathf.Min(170f, y - PsFloor - Bh - 14f), "order", EvSilver, "NOTHING ON IT YET",
                    "Put any stage or part on it, in as many categories as you like. Done together it takes less time.");
                PsBig(partsCall != "" ? "BACK TO THE CALL" : "TO THE PARTS", "", ColL, y - Mathf.Min(170f, y - PsFloor - Bh - 14f) - 14f, Mathf.Min(460f, ColW), Bh,
                    () => { if (partsCall != "") { PartsCallBack(false); return; } tab = "tune"; Rebuild(); }, true, "toparts");
                return;
            }
            FrameEndsAt(y + 2f);
            var shop = WorkOrder.Of(S, car, spec, items, true);
            var own = WorkOrder.Of(S, car, spec, items, false);
            bool call = partsCall != "";
            int how = call ? 1 : workHow >= 0 ? workHow : own.no == null || shop.no != null && !CarWhere.Away(S, car) ? 0 : 1;
            var q = how == 1 ? shop : own;

            // ---- the lines: how many fit, else they turn pages ----
            const float Row = 56f, Gap = 7f, Head = 28f;
            float lw = Mathf.Floor(ColW * 0.6f), floor = PsFloor;
            int fit = Mathf.Max(1, Mathf.FloorToInt((y - Head - floor + Gap) / (Row + Gap)));
            if (items.Count > fit) { fit = Mathf.Max(1, ListRowsThatFit(y - Head, Row + Gap, Gap)); floor = -(BodyH - PagerFoot); }
            int pages = (items.Count + fit - 1) / fit;
            workPage = Mathf.Clamp(workPage, 0, pages - 1);
            const float Off = 50f;
            float mw = Mathf.Clamp(lw * 0.15f, 74f, 104f), mx = ColL + lw - Off - 8f - 2f * mw;
            EvLine("PARTS", 20, mx, y, mw, Head, MenuKit.Dim, TextAnchor.MiddleRight, false, null, 0.84f);
            EvLine("LABOR", 20, mx + mw, y, mw, Head, MenuKit.Dim, TextAnchor.MiddleRight, false, null, 0.84f);
            EvLine(WorkRunning(car), 20, ColL + 4f, y, mx - ColL - 10f, Head, MenuKit.Good, TextAnchor.MiddleLeft, false, null, 0.84f);
            float ly = y - Head;
            for (int i = workPage * fit; i < items.Count && i < (workPage + 1) * fit; i++)
            {
                WorkRow(car, spec, items[i], how == 1, q.at == items[i], ColL, ly, lw - Off - 6f, Row, mw);
                var line = items[i].line;
                var b = PsButton("off_" + line.key, ColL + lw - Off, ly, Off, Row, 10f, PsCard, () => { WorkOrder.Pick(car, line, 0); LifeSimManager.Save(); Rebuild(); });
                EvLine("X", 24, -Off * 0.5f, 0f, Off, Row, MenuKit.Bad, TextAnchor.MiddleCenter, true, b.transform, PsSq);
                ly -= Row + Gap;
            }
            ListPagerFoot(workPage, pages, items.Count, Mathf.Min(fit, items.Count - workPage * fit), d => { workPage += d; Rebuild(); });

            // ---- who does it, the total, the day ----
            float x = ColL + lw + 18f, w = ColR - x, ry = y;
            float cw = call ? w - 6f : (w - 6f - 10f) * 0.5f;
            bool tight = cw < 205f;   // (a square window: the days under the price, not beside it)
            float cardH = tight ? 100f : 78f;
            void Who(int id, string icon, string title, WorkOrder.Quote quote, float cx)
            {
                bool on = how == id, can = quote.no == null;
                if (on) EvRound(body, "WayEdge", cx - 3f, ry - 3f + 6f, cw + 6f, cardH + 6f, can ? MenuKit.Accent : PsGrey, 13f);
                var b = PsButton(id == 0 ? "way_diy" : "way_shop", cx, ry, cw, cardH, 10f, on ? PsBoxLit : PsCard, () => { workHow = id; Rebuild(); });
                Transform p = b.transform;
                PsIcon(p, icon, 10f - cw * 0.5f, -9f, 22f, on ? MenuKit.Accent : PsGrey);
                EvLine(title, 20, 38f - cw * 0.5f, -6f, cw - 44f, 28f, on ? Color.white : MenuKit.Dim, TextAnchor.MiddleLeft, true, p, 0.84f);
                EvLine(PsMoney(quote.total), 26, 12f - cw * 0.5f, -38f, tight ? cw - 24f : cw * 0.55f, 30f, can ? MenuKit.Good : PsGrey, TextAnchor.MiddleLeft, true, p, 0.88f);
                EvLine(PsDays(quote.days), 20, tight ? 12f - cw * 0.5f : cw * 0.05f, tight ? -68f : -38f, tight ? cw - 24f : cw * 0.45f - 12f, tight ? 24f : 30f, on ? Color.white : MenuKit.Dim, tight ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, true, p, 0.84f);
            }
            ry -= 3f;
            if (call) Who(1, "shop", Places.ById(partsCall)?.name ?? "THE SHOP", shop, x + 3f);
            else { Who(0, "hands", "DO IT MYSELF", own, x + 3f); Who(1, "shop", "THE SHOP", shop, x + 13f + cw); }
            ry -= cardH + 10f;

            // life152: a phone's window has room for three or four of these: the least of them go first, the lines never close up
            bool saves = q.apart > q.days;
            float bTop = floor + Bh, boxH = ry - bTop - 10f;
            int sums = 5 + (q.tow > 0 ? 1 : 0) + (saves ? 1 : 0), room = Mathf.Max(2, Mathf.FloorToInt((boxH - 12f) / 27f));
            if (saves && sums > room) { saves = false; sums--; }
            bool have = sums <= room; if (!have) sums--;
            bool split = sums <= room; if (!split) sums -= 2;
            bool truck = q.tow > 0 && sums <= room; if (q.tow > 0 && !truck) sums--;
            float step = Mathf.Min(34f, (boxH - 12f) / sums);
            EvRound(body, "OrderTotals", x, ry, w, boxH, EvCardBg, 12f);
            float ty = ry - (boxH - step * sums) * 0.5f;
            void Sum(string label, string value, int size, Color c, bool bold = true)
            {
                float vw = Mathf.Min(w * 0.62f, EvTextW(value, size, bold) * PsSq + 6f);
                EvLine(label, 20, x + 16f, ty, w - 40f - vw, step, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
                EvLine(value, size, x + w - 16f - vw, ty, vw, step, c, TextAnchor.MiddleRight, bold, null, PsSq);
                ty -= step;
            }
            if (split) Sum("PARTS", MenuKit.Money(q.parts), 24, Color.white);
            if (split) Sum("LABOR", how == 1 ? MenuKit.Money(q.labor) : "YOUR OWN TIME", how == 1 ? 24 : 20, how == 1 ? Color.white : MenuKit.Good);
            if (truck) Sum("THE TRUCK THERE", MenuKit.Money(q.tow), 24, Color.white);
            Sum("ALL OF IT", MenuKit.Money(q.total), 28, q.total <= S.money ? MenuKit.Good : MenuKit.Bad);
            if (have) Sum("YOU HAVE", MenuKit.Money(S.money), 20, MenuKit.Dim, false);
            Sum("READY", q.days <= 0 ? "TODAY" : CarWhere.WhenLabel(S, S.day + q.days, 0).ToUpperInvariant(), 24, MenuKit.Accent);
            if (saves) Sum("ALL TOGETHER SAVES", PsDays(q.apart - q.days), 20, Color.white, false);

            string what = how == 1 ? call ? "TELL THEM TO DO IT" : "BOOK THE SHOP" : "START ON IT MYSELF";
            string told = PhoneTalk.CarTold(S.cars, car);   // life152: the button that takes the money says whose it is
            string under = q.no != null ? PsUpper(q.no) : "On the " + told + (how == 1 ? HomeMenu.On ? ". You pick it up there." : ". They keep it until then." : q.days <= 0 ? ". Done the same day." : ". It stays home.");
            int fHow = how;
            PsBig(what + "   " + PsMoney(q.total), under, x, bTop, w, Bh, q.no != null ? null : how == 1 ? BookIt(car, () => WorkPlace(car, spec, fHow)) : (UnityEngine.Events.UnityAction)(() => WorkPlace(car, spec, fHow)), true);
        }

        /// <summary>What is being done on the car already, in a line; "" = nothing.</summary>
        string WorkRunning(OwnedCar car)
        {
            int n = 0; PendingPart last = null;
            foreach (var p in S.pendingParts)
                if (p != null && p.carId == car.id) { n++; if (last == null || p.readyDay > last.readyDay) last = p; }
            return last == null ? "" : (n == 1 ? "BOOKED: " + Shown.Of(last.label).ToUpperInvariant() : PsJobs(n) + " BOOKED") + ", READY " + CarWhere.WhenLabel(S, last.readyDay, last.readySlot).ToUpperInvariant();
        }

        /// <summary>One line of the order: what it is, its stages, its money. A press opens its page.</summary>
        void WorkRow(OwnedCar car, CarSpec spec, WorkOrder.Item it, bool shop, bool wrong, float left, float top, float w, float h, float mw)
        {
            var b = PsButton("line_" + it.line.key, left, top, w, h, 10f, EvCardBg, () => { workFrom = "tune"; OpenPartLine(it.line, it.to); });
            Transform p = b.transform;
            float X(float fromLeft) => fromLeft - w * 0.5f;
            PsIcon(p, PartShop.LineIcon(it.line), X(12f), -(h - 34f) * 0.5f, 34f, MenuKit.Accent);
            float tw = w - 58f - 2f * mw;
            EvLine(PartShop.LineTitle(spec, it.line), 22, X(56f), -3f, tw, 28f, Color.white, TextAnchor.MiddleLeft, true, p, PsSq);
            bool skill = !shop && !it.canDiy;
            string under = skill ? "NEEDS SKILL " + it.skill + ", YOURS " + Mathf.FloorToInt(S.mechSkill)
                         : wrong && !shop ? "" : it.line.choice ? PartShop.StageName(spec, it.line, it.to) : it.IsMod ? shop ? "" : it.own.Count == 0 ? "DONE THE SAME DAY" : "YOUR WORK: " + PsDays(Mathf.CeilToInt(it.own[0])) : EvFit(tw, 20, false, it.Stages + ": " + PartShop.StageName(spec, it.line, it.to), it.Stages);
            if (under == "") under = "ONE PART";
            EvLine(under, 20, X(56f), -29f, tw, 23f, skill ? MenuKit.Bad : MenuKit.Dim, TextAnchor.MiddleLeft, false, p, 0.84f);
            EvLine(it.parts > 0 ? MenuKit.Money(it.parts) : "FREE", 22, X(w - 2f * mw - 2f), 0f, mw, h, it.parts > 0 ? Color.white : MenuKit.Good, TextAnchor.MiddleRight, true, p, PsSq);
            EvLine(shop ? MenuKit.Money(it.labor) : "-", 22, X(w - mw - 2f), 0f, mw, h, shop ? Color.white : MenuKit.Dim, TextAnchor.MiddleRight, true, p, PsSq);
        }

        void WorkPlace(OwnedCar car, CarSpec spec, int how)
        {
            var items = WorkOrder.Items(S, car, spec);
            var q = WorkOrder.Of(S, car, spec, items, how == 1);
            string err = WorkOrder.Place(S, car, spec, items, how == 1, partsCall != "" ? Places.ById(partsCall) : null);
            workHow = -1;
            if (err == null && partsCall != "") { LifeRules.lastDropOff = null; LifeSimManager.Save(); PartsCallBack(true); return; }
            if (err == null) tab = "tune";
            Booked(err == null ? null : PsUpper(err), PsJobs(items.Count) + (q.days <= 0 ? " DONE TODAY" : " STARTED, READY " + CarWhere.WhenLabel(S, S.day + q.days, 0).ToUpperInvariant()));
        }

        // ---------------- the shop on the line ----------------

        /// <summary>His answer PARTS AND TUNING: the parts shop's pages, the shop waits.</summary>
        void PartsCallOpen(Place shop, OwnedCar car)
        {
            string from = lineTab ?? (tab == "phone" ? "main" : tab);
            if (car != null) garageCarId = car.id;
            if (OverUp)
            {
                partsCall = shop.id; partsCallFrom = from;
                partsFrom = "";
                tab = "tune";
                if (ground != null) { Rebuild(); return; }   // (from his garage or his yard: the house's menu opens there)
                PhoneLine.HangUp();
                Rebuild();
                return;
            }
            if (PhoneLine.Now != null) PhoneLine.HangUp();
            TalkDrop();
            phonePlace = "";
            partsCall = shop.id; partsCallFrom = from; partsFrom = "";
            tab = "tune";
            Rebuild();
        }

        /// <summary>He has it: the talk goes on, over the page he called from.</summary>
        void PartsCallBack(bool booked)
        {
            string shop = partsCall, id = GarageCar != null ? GarageCar.id : "";
            partsCall = "";
            tab = partsCallFrom == "" || PartsPage(partsCallFrom) ? "main" : partsCallFrom;
            partsCallFrom = "";
            Rebuild();
            string no = PhoneLine.Back(shop, PhoneTalk.AboutParts, (booked ? "yes|" : "no|") + id);
            if (no != null && booked) Toast("BOOKED");
        }
    }
}
