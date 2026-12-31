using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// BODY WORK AT THE PAINT SHOP'S COUNTER (life148, <see cref="BodyShop"/>; owner, 2026-12-28: "paint shop needs to be able to
    /// do body work as well"). A second card of COLORWORKS' page: they have walked round the car, every job is a tile that is on
    /// or off, one button orders what is on, the bill is paid at pickup. It is the phone's own list, prices and order (ShopTalk),
    /// so the two can never say different things. SPRAY IT on a dented car comes here first, with JUST PAINT IT beside it.
    /// One screen, nothing turns or scrolls.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>What COLORWORKS shows: "" the paint, "body" the body work.</summary>
        string paintView = "";
        /// <summary>The body card was opened by SPRAY IT: just the paint is an answer there.</summary>
        bool paintAsked;

        /// <summary>The body card's jobs for a car that is not at the counter: known, priced, not to be ordered from here.</summary>
        ShopCase bodyList;

        /// <summary>The paint page's foot: SPRAY IT, and beside it the way to the body work. How wide SPRAY IT may be.</summary>
        float BodyDoor(OwnedCar car, float top, float h)
        {
            if (!BodyShop.On) return ColW;
            const float G = 8f;
            int n = BodyShop.Known(S, car).Count;
            bool busy = BodyShop.MetalDay(S, car) > S.day;
            float w = Mathf.Round(ColW * 0.36f);
            CdAction("Btn_BODY_WORK", "BODY WORK", busy ? "READY " + LifeRules.DateLabel(BodyShop.MetalDay(S, car)) : n > 0 ? n + (n == 1 ? " THING TO FIX" : " THINGS TO FIX") : "DENTS, GLASS, RUST",
                ColL + ColW - w, top, w, h, n > 0 && !busy ? CdAmberBg : CdPressBg, () => OpenBody(car, false), null, 24);
            return ColW - w - G;
        }

        void OpenBody(OwnedCar car, bool asked)
        {
            paintAsked = asked;
            paintView = "body";
            bodyList = null;
            var here = CarWhere.HerePlace(S);
            if (CarWhere.RefuseWork(S, car, CarWhere.VenuePaint) == null && here != null)
            {
                var c = ShopTalk.AtCounter(S, car, here);
                if (c != null && (paintPick >= 0 || !c.colorAsked)) c.paintPick = paintPick;   // (life152: the color he gave them on the phone stays)
                LifeSimManager.Save();
            }
            Rebuild();
        }

        void BuildBodyWork(OwnedCar car, CarModelDef def, int worn)
        {
            const float G = 8f;
            StripName(CarWhere.PaintShopName(S, car).ToUpperInvariant());
            StripExit();
            float y = CdTop;
            string elsewhere = CarWhere.RefuseWork(S, car, CarWhere.VenuePaint);
            CounterPanel(ref y, car, CarWhere.VenuePaint);
            var c = ShopTalk.CaseOf(S, car);
            var away = CarWhere.AwayJob(S, car);

            // ---- it is on their floor already: what is being done, and when ----
            if (away != null && away.venue == CarWhere.VenuePaint)
            {
                CdName("BEING WORKED ON", ColL, y, ColW * 0.5f);
                EvLine(CarWhere.ReadyLabel(S, car).ToUpperInvariant(), 22, ColL + ColW * 0.4f, y, ColW * 0.6f, 26f, MenuKit.Accent, TextAnchor.MiddleRight, true, null, 0.9f);
                y -= 34f;
                var work = S.pendingParts.FindAll(p => p.carId == car.id && p.venue == CarWhere.VenuePaint);
                float lh = Mathf.Clamp((y - CdFloor - 44f) / Mathf.Max(1, work.Count), 26f, 44f);
                foreach (var p in work)
                {
                    CdPanel("Work", ColL, y, ColW, lh - 4f);
                    EvLine(Shown.Of(p.label).ToUpperInvariant(), 22, ColL + 14f, y, ColW * 0.66f, lh - 4f, Color.white);
                    EvLine(LifeRules.DateLabel(p.readyDay), 20, ColL + ColW * 0.68f, y, ColW * 0.32f - 14f, lh - 4f, EvSilver, TextAnchor.MiddleRight, false, null, 0.9f);
                    y -= lh;
                }
                int owed = ShopTalk.BillOf(c);
                EvLine(owed > 0 ? "YOU PAY " + MenuKit.Money(owed) + " WHEN YOU PICK IT UP" : "NOTHING LEFT TO PAY", 22, ColL, CdFloor + 34f, ColW, 30f, MenuKit.Accent);
                return;
            }

            // ---- the list: theirs when they have walked round it, else what the player knows ----
            var here = CarWhere.HerePlace(S);
            bool counter = elsewhere == null && here != null && c != null && c.place == here.id && c.looked;
            if (!counter)
            {
                if (bodyList == null || bodyList.carId != car.id) { bodyList = new ShopCase { place = CarWhere.PaintShopOf(S, car).id, carId = car.id, priced = true, paintPick = paintPick }; bodyList.jobs.AddRange(BodyShop.Jobs(S, car)); }
                c = bodyList;
            }
            var place = Places.ById(c.place);
            var on = ShopTalk.Listed(c);
            int touch = BodyShop.Index(BodyShop.TouchUp);
            bool claim = counter && (c.claim || ShopTalk.ClaimOffered(S, c));

            CdName(counter ? "THEY WALKED AROUND IT" : "WHAT YOU KNOW OF", ColL, y, ColW * 0.42f);
            EvLine(paintAsked ? "PAINT DOES NOT HIDE A DENT" : counter ? "PRESS A JOB TO LEAVE IT OUT" : "THE ESTIMATE IS FREE", 20, ColL + ColW * 0.42f, y, ColW * 0.58f, 24f, paintAsked ? MenuKit.Bad : EvSilver, TextAnchor.MiddleRight, paintAsked, null, 0.86f);
            y -= 30f;

            // ---- the foot ----
            float bh = CdTight ? 60f : 72f, foot = CdFloor + bh;
            int total = ShopTalk.Total(S, c, on), paintOnly = BodyShop.PaintPrice(S, car);
            bool good = ShopTalk.GoodForIt(S, place, total);
            bool just = paintAsked && BodyShop.CanPaint(car);
            float ow = just ? Mathf.Round((ColW - G) * 0.6f) : ColW;
            bool can = counter && on.Count > 0 && good;
            CdAction("Btn_ORDER_BODY", on.Count == 0 ? "NOTHING PICKED" : (on.Contains(BodyShop.PaintCode) && on.Count > 1 ? "BODY FIRST, THEN PAINT" : "ORDER IT") + "  ·  " + MenuKit.Money(total),
                !counter ? "AT THEIR COUNTER, OR ON THE PHONE" : !good ? "YOU HAVE " + MenuKit.Money(S.money) : on.Count == 0 ? "" : "READY " + LifeRules.DateLabel(BodyShop.ReadyDay(S, car, on)) + "  ·  PAID AT PICKUP",
                ColL, foot, ow, bh, MenuKit.Accent, can ? BookIt(car, () => Booked(OrderBody(car, c), "BOOKED IN")) : null, null, just ? 24 : 26);
            if (just)
            {
                int pick = paintPick >= 0 ? paintPick : worn;
                bool pays = counter && S.money >= paintOnly;
                CdAction("Btn_JUST_PAINT", "JUST PAINT IT  ·  " + MenuKit.Money(paintOnly), pays ? "THE DENTS STAY IN IT" : "YOU HAVE " + MenuKit.Money(S.money), ColL + ow + G, foot, ColW - ow - G, bh, CdPressBg, pays ? BookIt(car, () =>
                {
                    string err = Paint.Respray(S, car, pick);
                    if (err == null) { paintPick = -1; mixCar = null; paintView = ""; }
                    Booked(err, "BOOKED IN — " + Paint.LabelOf(def, pick));
                }) : null, null, 22);
            }

            // ---- the jobs ----
            int n = c.jobs.Count + (claim ? 1 : 0) + 1;
            if (c.jobs.Count == 0)
            {
                CdPanel("Straight", ColL, y, ColW, 56f);
                EvLine("IT IS STRAIGHT, AND THE PAINT IS GOOD", 22, ColL + 16f, y, ColW - 32f, 56f, MenuKit.Good, TextAnchor.MiddleLeft, false);
                y -= 56f + G;
            }
            float room = y - foot - G;
            int cols = 2;
            while (cols < 4 && (room + G) / Mathf.CeilToInt(n / (float)cols) - G < 48f) cols++;
            float w = (ColW - (cols - 1) * G) / cols, h = Mathf.Clamp((room + G) / Mathf.CeilToInt(n / (float)cols) - G, 44f, 74f);
            int k = 0;
            void Tile(string name, string label, string does, string price, string pill, Color pillBg, bool lit, UnityEngine.Events.UnityAction act)
            {
                var b = CdButton(name, ColL + (k % cols) * (w + G), y - (k / cols) * (h + G), w, h, act == null ? new Color(0.125f, 0.125f, 0.13f, 1f) : lit && pill != null ? CdAmberBg : CdPressBg, act);
                k++;
                float l = -w * 0.5f, cy = -(h - 48f) * 0.5f;
                Color ink = act == null || !lit ? new Color(0.66f, 0.66f, 0.68f, 1f) : Color.white;
                float pw = Mathf.Ceil(EvTextW(price, 22, true) * EvSq) + 4f, gw = pill != null ? CdPillW(pill) : 0f;
                EvLine(label, 22, l + 12f, cy, w - 24f - (gw > 0f ? gw + 8f : 0f), 26f, ink, TextAnchor.MiddleLeft, true, b.transform);
                if (pill != null) CdPill(b.transform, pill, l + w - 10f, cy - 1f, pillBg, 24f);
                EvLine(price, 22, l + w - 12f - pw, cy - 25f, pw, 24f, act == null || !lit ? ink : MenuKit.Accent, TextAnchor.MiddleRight, true, b.transform, 0.9f);
                EvLine(does, 20, l + 12f, cy - 25f, w - pw - 32f, 24f, act == null || !lit ? ink : EvSilver, TextAnchor.MiddleLeft, false, b.transform, 0.86f);
            }
            foreach (var j in c.jobs)
            {
                string code = j;
                bool lit = !c.leftOut.Contains(code), paint = code == BodyShop.PaintCode;
                int days = BodyShop.Days(S, car, code);
                int skin = paint && c.paintPick >= 0 ? c.paintPick : worn;
                Tile("Btn_BODY_" + code.Replace(':', '_'), paint ? "PAINT: " + Paint.LabelOf(def, skin) : ShopTalk.JobName(car, code), paint ? "WHEN THE METAL IS DONE" : days + (days == 1 ? " DAY" : " DAYS"),
                    MenuKit.Money(ShopTalk.JobPrice(S, c, code)), lit ? "YES" : "NO", lit ? StGoodBg : StNoneBg, lit, () =>
                    {
                        if (!c.leftOut.Remove(code)) c.leftOut.Add(code);
                        focusAfterRebuild = "BODY_" + code.Replace(':', '_');
                        if (counter) LifeSimManager.Save();
                        Rebuild();
                    });
            }
            if (claim)
                Tile("Btn_BODY_CLAIM", "ON YOUR INSURANCE", "POINTS ON YOUR RECORD", "", c.claim ? "YES" : "NO", c.claim ? StGoodBg : StNoneBg, c.claim, () => { c.claim = !c.claim; focusAfterRebuild = "BODY_CLAIM"; LifeSimManager.Save(); Rebuild(); });
            // the small job that needs no booth
            int tp = BodyShop.Price(S, car, touch);
            bool worth = car.paint < 95f;
            Tile("Btn_TOUCH_UP", BodyShop.TouchUp, !worth ? "NOTHING TO TOUCH UP" : "NOW, WHILE YOU WAIT", MenuKit.Money(tp), null, StNoneBg, true, elsewhere == null && worth && S.money >= tp ? () =>
            {
                string err = LifeRules.BuyService(S, car, touch);
                focusAfterRebuild = "TOUCH_UP";
                LifeSimManager.Save(); Rebuild();
                Toast(err ?? BodyShop.TouchUp + " done");
            } : (UnityEngine.Events.UnityAction)null);
        }

        /// <summary>What is on goes in: on the bill, the car on their floor, the player on his way (<see cref="Booked"/>).</summary>
        string OrderBody(OwnedCar car, ShopCase c)
        {
            string err = ShopTalk.Order(S, c, ShopTalk.Listed(c));
            if (err == null)
            {
                paintPick = -1; mixCar = null; paintView = ""; paintAsked = false;
                LifeRules.lastDropOff = LifeRules.ShortName(car) + " LEFT AT " + CarWhere.WhereName(S, car) + " — " + CarWhere.ReadyLabel(S, car);
            }
            return err;
        }

        /// <summary>The mechanic's page: the body is not his. The truck takes the car to who does it, or the page there opens.</summary>
        void BodyCard(OwnedCar car, System.Action<string, string, string, int, bool, UnityEngine.Events.UnityAction> card)
        {
            if (!BodyShop.On) return;
            var shop = BodyShop.Shop;
            bool tow = BodyShop.Left(S, car) && CarWhere.CounterRefusal(S, car, CarWhere.VenueMechanic) == null && HomeMenu.On && CarWhere.AwayJob(S, car) == null;
            if (tow)
                card("Btn_JOB_BODY", "BODY + PAINT", "TOW TO " + shop.name, HomeCalls.TowFee, HomeCalls.TowRefusal(S, car, shop.id) == null, BookIt(car, () =>
                {
                    string err = HomeCalls.Tow(S, car, shop.id);
                    if (err == null) LifeRules.lastDropOff = LifeRules.ShortName(car) + " IS ON THE TRUCK TO " + shop.name;
                    Booked(err, "ON THE TRUCK TO " + shop.name);
                }));
            else
                card("Btn_JOB_BODY", "BODY + PAINT", shop.name + " DOES IT", -1, true, () => { paintPick = -1; tab = "paint"; Rebuild(); });
        }
    }
}
