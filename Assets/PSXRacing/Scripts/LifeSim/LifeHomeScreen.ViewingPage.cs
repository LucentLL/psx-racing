using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222, the sweep: LOOKING AT A CAR FOR SALE on one screen (it was three: the price on the first, HAGGLE and the
    /// inspection on the second, WALK AWAY on the third). Left: the car and what is known to be wrong with it. Right: the
    /// price they will take and the ways to pay it, the four things to do about it, the way out. After a test drive,
    /// NAME WHAT YOU FELT opens the ten answers in place of the right side.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The viewing whose ten answers are open (its key).</summary>
        string viewFelt;

        void BuildViewingCards(Viewing v, CarListing listing, CarSpec spec, bool lot)
        {
            const float G = 8f;
            StripName(v.shell ? "CAR FOR SALE: IT DOES NOT RUN" : "CAR FOR SALE");   // (whose it is, is in the header: HeaderWhere)
            float y = CdTop, room = CdTop - CdFloor, lw = Mathf.Round(ColW * 0.47f), rx = ColL + lw + 16f, rw = ColR - rx;

            // ---- left: the car ----
            EvLine(v.car.displayName, 26, ColL, y, lw, 32f, MenuKit.Accent);
            float sy = y - 34f, sh = Mathf.Round(room * 0.52f);
            if (spec != null)
            {
                if (v.shell) Viewer.ShowOwned(v.car, spec);   // life152: its own primer, and no wheels on it where it has none
                else { Viewer.Show(spec); Viewer.Dress(v.car); }
                if (lot) Viewer.DealerPlate(CarWhere.DealerName);
                if (Viewer.Shown != null) Viewer.AttachStudio(CdPanel("ViewCar", ColL, sy, lw, sh));
            }
            float ly = sy - sh - G;
            string figures = v.car.odoMiles.ToString("N0") + " MI  ·  CONDITION " + listing.cond +
                             (spec != null ? "  ·  " + CarSpec.ToHp(spec.hp) + " HP  ·  " + Upgrades.WeightText(spec.kg).ToUpperInvariant() + "  ·  " + spec.drv + "  ·  " + DriveSide.Label(spec.id).ToUpperInvariant() : "");
            EvLine(figures, 20, ColL, ly, lw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.8f);
            ly -= 28f;

            // ---- what is wrong with it, as far as anybody has found ----
            var known = new List<CarFault>(FaultView.KnownList(v.car));
            bool opened = Shells.EngineSeen(v);   // life152: before he looks, what the seller says and what stands there for all to see
            if (v.shell)
            {
                if (v.car.noWheels) known.Insert(0, new CarFault { id = "", label = "No wheels: a used set, from the yard", cost = Shells.WheelSetPrice(v.car) });
                known.Insert(0, opened ? new CarFault { id = "", label = "Seized engine: a rebuild", cost = LifeRules.EngineJobPrice(v.car, LifeRules.JobRebuild) }
                                       : new CarFault { id = "", label = "It does not run: they do not know why" });
            }
            float kh = ly - CdFloor;
            CdPanel("ViewKnown", ColL, ly, lw, kh);
            bool looked = v.lookedOver || v.testDrove;
            string head = known.Count == 0 ? (looked ? "NOTHING WRONG THAT YOU HAVE FOUND" : "YOU HAVE NOT LOOKED AT IT YET")
                        : v.shell ? !opened ? "YOU HAVE NOT LOOKED AT IT YET. WORTH ABOUT " + MenuKit.Money(Shells.Done(spec, v.car.odoMiles)) + " FINISHED"
                                                       : "FOUND SO FAR, WITH BODY AND PAINT: " + MenuKit.Money(Shells.Work(S, v.car, false, false)) + ". WORTH ABOUT " + MenuKit.Money(Shells.Done(spec, v.car.odoMiles)) + " FINISHED"
                                           : known.Count + (known.Count == 1 ? " PROBLEM" : " PROBLEMS") + " OUT IN THE OPEN";
            EvLine(head, 20, ColL + 14f, ly - 6f, lw - 28f, 24f, known.Count > 0 ? MenuKit.Bad : looked ? Color.white : EvSilver, TextAnchor.MiddleLeft, true, null, 0.9f);   // HIDDEN-1222: not green, nothing promises it is sound
            float fy = ly - 34f;
            int cols = known.Count * 26f > fy - CdFloor - 4f ? 2 : 1, rows = Mathf.Max(1, Mathf.FloorToInt((fy - CdFloor - 4f) / 26f));
            float fw = (lw - 28f - (cols - 1) * 16f) / cols;
            for (int i = 0; i < known.Count && i < rows * cols; i++)
            {
                bool last = i == rows * cols - 1 && known.Count > rows * cols;
                float fx = ColL + 14f + (i / rows) * (fw + 16f), ty = fy - (i % rows) * 26f;
                if (last) { EvLine("AND " + (known.Count - i) + " MORE: GET UNDER IT", 20, fx, ty, fw, 24f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.86f); break; }
                string cost = known[i].cost > 0 || !v.shell ? MenuKit.Money(known[i].cost) : "?", fx2 = S.debugMode ? FaultCatalog.EffectSummary(known[i].id) : "";   // R0b: no effect numbers
                float cw = Mathf.Ceil(EvTextW(cost, 20, true) * EvSq) + 4f;
                EvLine(known[i].label + (fx2.Length > 0 ? "  ·  " + fx2 : ""), 20, fx, ty, fw - cw - 8f, 24f, Color.white, TextAnchor.MiddleLeft, false, null, 0.9f);
                EvLine(cost, 20, fx + fw - cw, ty, cw, 24f, MenuKit.Bad, TextAnchor.MiddleRight, true, null, 0.9f);
            }

            // ---- right, the foot: the way out, with a hand on the door (two presses, the safe one first) ----
            float foot = Mathf.Clamp(room * 0.11f, 46f, 56f), footY = CdFloor + foot;
            if (viewFelt == v.key && Viewings.ClaimsOpen(S, v)) { ViewingFelt(v, rx, rw, y, footY + G, foot); return; }
            if (walkAwayArmed == v.key)
            {
                EvLine("WHAT YOU FOUND STAYS IN YOUR NOTEBOOK WHILE THE AD RUNS", 20, rx, footY + 26f, rw, 24f, MenuKit.Bad, TextAnchor.MiddleLeft, false, null, 0.86f);
                CdAction("Btn_KEEP TALKING", "KEEP TALKING", null, rx, footY, (rw - G) * 0.5f, foot, CdPressBg, () => { walkAwayArmed = null; Rebuild(); }, null, 24);
                CdAction("Btn_WALK_AWAY_YES", "YES, WALK AWAY", null, rx + (rw + G) * 0.5f, footY, (rw - G) * 0.5f, foot, new Color(0.45f, 0.16f, 0.16f, 1f), () =>
                {
                    // The visit STAYS in the save: what was found on it is knowledge an afternoon was paid for.
                    walkAwayArmed = null;
                    S.activeViewing = "";
                    LifeSimManager.Save();
                    tab = lot ? "dealer" : v.source == "yard" ? "junkyard" : "market"; Rebuild();
                }, null, 24);
                footY += 26f;
            }
            else
                CdAction("Btn_WALK_AWAY", "WALK AWAY", null, rx + rw * 0.5f, footY, rw * 0.5f, foot, CdPressBg, () => { walkAwayArmed = v.key; focusAfterRebuild = "KEEP TALKING"; Rebuild(); }, null, 24);

            // ---- right, the head: the one number the page is about ----
            bool down = v.offerPrice < v.askPrice;
            var trade = Room.TradeInOn && lot && !HomeCalls.ByTaxi(S) ? S.ActiveCar : null;
            if (trade != null && !Room.Appraised(S, trade)) trade = null;
            bool claims = Viewings.ClaimsOpen(S, v);
            float space = y - footY - G;
            int blocks = 4 + (trade != null ? 1 : 0) + (claims ? 1 : 0);   // the price, the ways to pay, two rows of things to do, + the trade-in, + the answers
            float bh = Mathf.Clamp((space - (blocks - 1) * G - (trade != null ? 24f : 0f)) / blocks, 44f, 84f);
            CdFrame("ViewPrice", rx, y, rw, bh, down ? new Color(0.20f, 0.62f, 0.32f, 1f) : MenuKit.Accent, CdPanelBg);
            string price = MenuKit.Money(v.offerPrice);
            float pw = Mathf.Ceil(EvTextW(price, 40, true) * EvSq) + 6f;
            EvLine("THEY WILL TAKE", 22, rx + 16f, y, rw * 0.32f, bh, EvSilver);
            EvLine(price, 40, rx + rw - 16f - pw, y, pw, bh, down ? MenuKit.Good : Color.white, TextAnchor.MiddleRight, true, null, 0.9f);
            string under = down ? MenuKit.Money(v.askPrice - v.offerPrice) + " UNDER THE AD" : "THE AD'S PRICE";
            CdPill(null, under, rx + rw - 28f - pw, y - (bh - 28f) * 0.5f, down ? StGoodBg : StNoneBg, 28f, rw - pw - rw * 0.32f - 50f);
            float ry = y - bh - G;

            // ---- the ways to pay ----
            bool full = S.cars.Count >= Room.GarageSlots(S);
            void Pays(List<CarMarket.FinanceOption> opts, System.Func<CarMarket.FinanceOption, (string cap, string under, string refusal, System.Action act)> of)
            {
                float w = (rw - (opts.Count - 1) * G) / Mathf.Max(1, opts.Count);
                for (int i = 0; i < opts.Count; i++)
                {
                    var o = of(opts[i]);
                    bool can = o.refusal == null;
                    CdAction("Btn_PAY_" + (trade != null && ry < y - 2f * bh ? "TRADE_" : "") + (opts[i].isCash ? "CASH" : "LOAN"), o.cap, can ? o.under : o.refusal.ToUpperInvariant(), rx + i * (w + G), ry, w, bh,
                        opts[i].isCash ? MenuKit.Accent : new Color(0.20f, 0.36f, 0.55f, 1f), can ? (UnityEngine.Events.UnityAction)(() => o.act()) : null, null, 26);
                }
                ry -= bh + G;
            }
            string Terms(CarMarket.FinanceOption o) => MenuKit.Money(o.monthlyPayment) + " A MONTH  ·  " + o.months + " MONTHS AT " + (o.apr * 100f).ToString("0.0") + "%";
            var ways = Viewings.FinanceFor(S, v);
            Pays(ways, opt =>
            {
                string no = full ? "THE GARAGE IS FULL (" + Room.GarageSlots(S) + ")" : S.money < opt.downPayment ? "YOU HAVE " + MenuKit.Money(S.money) : null;
                return (opt.isCash ? "BUY IT  " + MenuKit.Money(v.offerPrice) : MenuKit.Money(opt.downPayment) + " DOWN", v.shell ? "CASH, THE TRUCK HOME INCLUDED" : opt.isCash ? "CASH" : Terms(opt), no, () =>
                {
                    string err = Viewings.Adopt(S, v, opt);
                    LifeSimManager.Save();
                    if (err == null) { S.activeViewing = ""; tab = "garage"; }
                    Rebuild();
                    Toast(err ?? ("bought the " + v.car.displayName));
                });
            });
            if (trade != null)
            {
                int net = Room.TradeInNet(S, trade);
                EvLine("OR WITH YOUR " + trade.displayName.ToUpperInvariant() + " AS A TRADE-IN (" + MenuKit.Money(net) + ")", 20, rx, ry + 4f, rw, 24f, MenuKit.Accent, TextAnchor.MiddleLeft, false, null, 0.86f);
                ry -= 24f;
                Pays(ways, opt => (MenuKit.Money(Mathf.Max(0, Room.DownFor(v, opt) - net)) + " + YOUR CAR", opt.isCash ? "CASH" : Terms(opt), Room.PartExchangeRefusal(S, v, opt, trade), () =>
                {
                    string err = Room.BuyWithTradeIn(S, v, opt, trade);
                    LifeSimManager.Save();
                    if (err == null) { S.activeViewing = ""; tab = "garage"; }
                    Rebuild();
                    Toast(err ?? ("bought the " + v.car.displayName + " — yours went as a trade-in"));
                }));
            }

            // ---- the four things to do about it ----
            float hw = (rw - G) * 0.5f;
            bool walked = Viewings.LookedOverToday(S, v);   // HIDDEN-1222: one walk-round a day, whatever the last one showed
            CdAction("Btn_VIEW_LOOK", walked ? "LOOKED OVER" : v.lookedOver ? "LOOK AGAIN" : "LOOK IT OVER", walked ? "AGAIN TOMORROW" : "WALK ROUND IT, FROM THE OUTSIDE", rx, ry, hw, bh, CdPressBg,
                walked ? null : (UnityEngine.Events.UnityAction)(() =>
                {
                    int was = v.offerPrice, n = Viewings.LookOver(S, v);
                    LifeSimManager.Save(); Rebuild();
                    Toast(n == 0 ? "looks clean from the outside" : n + (n == 1 ? " problem found" : " problems found") +
                                                                     (v.offerPrice < was ? "" : "  ·  the price stays at " + MenuKit.Money(v.offerPrice)));
                }), null, 24);
            CdAction("Btn_VIEW_UNDER", "GET UNDER IT", "THE FULL INSPECTION", rx + hw + G, ry, hw, bh, CdPressBg, TimedInspect(v.car, () =>
            {
                // The full component map, on somebody else's car: the visit carries a real OwnedCar.
                Inspection.Enter(S, v.car);
                inspectCarId = v.car.id;
                LifeSimManager.Save();
                tab = "inspect"; Rebuild();
            }), null, 24);
            ry -= bh + G;
            bool today = Viewings.DriveRefusedToday(S, v) != null, fuel = v.car.fuel > 5f;
            string tow = Viewings.TowOnly(v);
            CdAction("Btn_VIEW_DRIVE", v.driveRefused || tow != null ? "NO TEST DRIVE" : today ? "DRIVEN TODAY" : v.testDrove ? "TEST DRIVE AGAIN" : "TEST DRIVE IT",
                tow ?? (v.driveRefused ? "THEY SAID NO: WORTH MONEY IN THE HAGGLE" : today ? "AGAIN TOMORROW" : !fuel ? "NOT ENOUGH FUEL IN IT" : lot ? "THE SALESMAN RIDES ALONG" : "SOME THINGS SHOW ONLY AT SPEED"),
                rx, ry, hw, bh, CdPressBg, tow != null || v.driveRefused || today || !fuel ? null : (UnityEngine.Events.UnityAction)(() =>
                {
                    if (!Viewings.AskTestDrive(S, v))
                    {
                        LifeSimManager.Save(); Rebuild();
                        Toast("they will not hand a stranger the keys — that is leverage now");
                        return;
                    }
                    StartTestDrive(v);
                }), null, 24);
            CdAction("Btn_VIEW_HAGGLE", "HAGGLE", v.haggled ? "THEY HAVE SAID THEIR PIECE TODAY" : v.leverage > 0 ? "PRESS THE ADVANTAGE" : "ONCE A DAY", rx + hw + G, ry, hw, bh,
                v.leverage > 0 ? new Color(0.20f, 0.46f, 0.26f, 1f) : CdPressBg, v.haggled ? null : (UnityEngine.Events.UnityAction)(() =>
                {
                    string msg = Viewings.Haggle(S, v);
                    LifeSimManager.Save(); Rebuild(); Toast(msg);
                }), null, 24);
            ry -= bh + G;
            if (claims)
                CdAction("Btn_VIEW_FELT", "NAME WHAT YOU FELT", "TRUE BRINGS THE PRICE DOWN, FALSE ENDS THE HAGGLE", rx, ry, rw, bh, CdAmberBg, () => { viewFelt = v.key; focusAfterRebuild = "FELT_0"; Rebuild(); }, null, 24);
        }

        /// <summary>NAME WHAT YOU FELT (R0b): the same ten answers for every car. A true one brings the price down, naming
        /// nothing; a false one ends the haggle for the day.</summary>
        void ViewingFelt(Viewing v, float rx, float rw, float top, float floor, float foot)
        {
            const float G = 8f;
            EvLine("WHAT DID YOU FEEL ON THE DRIVE?", 26, rx, top, rw, 32f, MenuKit.Accent);
            float y = top - 38f;
            EvLine("TRUE BRINGS THE PRICE DOWN  ·  FALSE ENDS THE HAGGLE TODAY", 20, rx, y, rw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= 32f;
            int rows = (FaultSymptoms.Chips.Length + 1) / 2;
            float w = (rw - G) * 0.5f, h = Mathf.Min((y - floor + G) / rows - G, 76f);
            for (int i = 0; i < FaultSymptoms.Chips.Length; i++)
            {
                int chip = i;
                bool said = (v.saidChips & (1 << chip)) != 0;
                CdAction("Btn_FELT_" + chip, FaultSymptoms.Chips[chip], said ? "SAID" : null, rx + (i % 2) * (w + G), y - (i / 2) * (h + G), w, h, CdPressBg, said ? null : (UnityEngine.Events.UnityAction)(() =>
                {
                    string msg = Viewings.Claim(S, v, chip);
                    if (!Viewings.ClaimsOpen(S, v)) viewFelt = null;
                    LifeSimManager.Save(); Rebuild(); Toast(msg);
                }), null, 24);
            }
            CdAction("Btn_FELT_DONE", "SAY NO MORE", null, rx, CdFloor + foot, rw, foot, CdPressBg, () => { viewFelt = null; Rebuild(); }, null, 24);
        }
    }
}
