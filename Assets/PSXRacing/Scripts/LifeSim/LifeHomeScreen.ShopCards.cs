using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222, the sweep: pages that were one long column of wide buttons, cut into screens, as cards on one screen:
    /// the MECHANIC (thirteen jobs: three screens on a PC, four on a phone), the CLASSIFIEDS with the player's own cars
    /// beside them, and the INVENTORY's doors with what is behind each. The old bodies stay for the old menu (LAB).
    /// </summary>
    public partial class LifeHomeScreen
    {
        // =================== the mechanic ===================

        /// <summary>What the MECHANIC page shows: "" the jobs, "spares" the player's own parts, fitted for labour, "tools" what the counter sells.</summary>
        string serviceView = "";

        /// <summary>A job on a card: its name, what it does, its price. Grey when it cannot be bought now.</summary>
        void JobCard(string name, string label, string does, string price, float x, float y, float w, float h, bool can, UnityEngine.Events.UnityAction act, string pill = null)
        {
            var b = CdButton(name, x, y, w, h, can ? CdPressBg : new Color(0.125f, 0.125f, 0.13f, 1f), can ? act : null);
            float l = -w * 0.5f, cy = -(h - 48f) * 0.5f;
            Color grey = new Color(0.62f, 0.62f, 0.64f, 1f);
            EvLine(label, 22, l + 12f, cy, w - 24f, 26f, can ? Color.white : grey, TextAnchor.MiddleLeft, true, b.transform);
            float pw = Mathf.Ceil(EvTextW(price, 22, true) * EvSq) + 4f;
            EvLine(price, 22, l + w - 12f - pw, cy - 25f, pw, 24f, can ? MenuKit.Accent : grey, TextAnchor.MiddleRight, true, b.transform, 0.9f);
            if (pill != null) CdPill(b.transform, pill, l + 12f + CdPillW(pill), cy - 25f, StGoodBg, 24f);
            else EvLine(does, 20, l + 12f, cy - 25f, w - pw - 32f, 24f, can ? EvSilver : grey, TextAnchor.MiddleLeft, false, b.transform, 0.86f);
        }

        /// <summary>The player's own parts that suit this car, all on one screen: what each does here, the labour and the days.</summary>
        void MechanicSpareCards(OwnedCar car, string elsewhere, float y)
        {
            var fit = new List<(SparePart p, Spares.FitPlan plan)>();
            if (S.partsShelf != null)
                foreach (var p in S.partsShelf)
                {
                    var plan = Spares.Plan(S, car, p, true, Spares.Use.Auto, null, gates: false);
                    if (plan.ok) fit.Add((p, plan));
                }
            CdName("YOUR OWN PARTS", ColL, y, ColW * 0.4f);
            EvLine("OFF YOUR SHELF, FOR LABOR ONLY  ·  THE CAR STAYS UNTIL IT IS DONE", 20, ColL + ColW * 0.4f, y, ColW * 0.6f, 24f, EvSilver, TextAnchor.MiddleRight, false, null, 0.86f);
            y -= 30f;
            if (fit.Count == 0)
            {
                CdPanel("NoSpares", ColL, y, ColW, 60f);
                EvLine("NOTHING ON YOUR SHELF SUITS THIS CAR", 22, ColL + 16f, y, ColW - 32f, 60f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
                return;
            }
            const float G = 8f;
            int cols = 2;
            while (cols < 5 && (y - CdFloor + G) / Mathf.CeilToInt(fit.Count / (float)cols) - G < 50f) cols++;
            float w = (ColW - (cols - 1) * G) / cols, h = Mathf.Clamp((y - CdFloor + G) / Mathf.CeilToInt(fit.Count / (float)cols) - G, 46f, 70f);
            for (int i = 0; i < fit.Count; i++)
            {
                var part = fit[i].p;
                var plan = fit[i].plan;
                var now = Spares.Plan(S, car, part, true);
                bool can = now.ok && elsewhere == null;
                string does = !can && elsewhere == null && !string.IsNullOrEmpty(now.reason) ? now.reason.ToUpperInvariant()
                    : (plan.what ?? "") + "  ·  " + plan.days + (plan.days == 1 ? " DAY" : " DAYS");
                JobCard("Btn_OWN_" + part.id, Shown.Of(part.label), does, MenuKit.Money(plan.labour), ColL + (i % cols) * (w + G), y - (i / cols) * (h + G), w, h, can, BookIt(car, () =>
                {
                    string err = Spares.Fit(S, car, part, true);
                    Booked(err, Shown.Of(part.label) + " (spare) booked in");
                }));
            }
        }

        void BuildServiceCards(OwnedCar car)
        {
            StripName("MECHANIC");
            StripExit();
            bool atCounter = HomeMenu.On && Toolbox.CounterRefusal(S) == null;
            if (serviceView == "tools" && !atCounter) serviceView = "";
            if (serviceView == "tools") { MechanicToolCards(); return; }   // LifeHomeScreen.CarPages.cs
            float y = CdTop;
            string elsewhere = CarWhere.RefuseWork(S, car, CarWhere.VenueMechanic);
            // where the work is paid for, and the ways there (LifeHomeScreen.Shops.cs)
            CounterPanel(ref y, car, CarWhere.VenueMechanic);
            if (elsewhere != null && CarWhere.CounterRefusal(S, car, CarWhere.VenueMechanic) == null)
            {
                EvLine("THE " + elsewhere.ToUpperInvariant() + "  ·  " + CarWhere.ReadyLabel(S, car) + "  ·  NOTHING HERE UNTIL THEN", 20, ColL, y, ColW, 24f, MenuKit.Bad);
                y -= 28f;
            }
            if (serviceView == "spares") { MechanicSpareCards(car, elsewhere, y); return; }

            // THE CLUB MECHANIC (Clubs.Perks): a club perk on a car that club takes.
            float clubOff = Clubs.BestPerk(S, car, Clubs.PerkMechanic, out ClubDef mechClub);
            string deal = clubOff > 0f ? "THE " + mechClub.shortName + " CLUB'S MECHANIC: " + Mathf.RoundToInt(clubOff * 100f) + "% OFF, +" +
                                         Mathf.RoundToInt(Clubs.MechanicSkillBonus * 100f) + "% WORK" : null;

            const float G = 8f, Head = 26f;
            // The ones that open a page, always there to press: the known faults with this counter's price for each, the
            // shop-fitted parts and, at the counter itself, the tools it sells. From a forecourt in town the strip's BACK is
            // the way out to the car, so these are the only doors.
            int known = KnownFaults(car), toBuy = Toolbox.Missing(S).Count, doors = atCounter ? 3 : 2;
            float dh = Mathf.Clamp((y - CdFloor) * 0.14f, 54f, 68f), dw = (ColW - (doors - 1) * G) / doors;
            CdAction("Btn_REPAIRS", "REPAIR WHAT IS WRONG", known > 0 ? known + (known == 1 ? " KNOWN FAULT" : " KNOWN FAULTS") + ", WITH THE PRICES" : "NOTHING KNOWN YET", ColL, y, dw, dh,
                known > 0 ? MenuKit.Accent : CdPressBg, () => OpenRepairs(car, "service"), "wrench", 24);
            CdAction("Btn_parts_door", "PARTS + TUNING", "INSTALLED HERE, FOR THIS CAR", ColL + dw + G, y, dw, dh, CdAmberBg, () => OpenParts(car, "service"), "rules", 24);
            if (atCounter) CdAction("Btn_tools_door", "TOOLS FOR SALE", toBuy == 0 ? "YOU OWN THEM ALL" : toBuy + " YOU DO NOT HAVE", ColL + 2f * (dw + G), y, dw, dh, CdPressBg,
                () => { serviceView = "tools"; Rebuild(); }, "cash", 24);
            y -= dh + G;

            int cols = ColW < 700f ? 3 : 4;
            int own = 0;
            if (S.partsShelf != null) foreach (var p in S.partsShelf) if (Spares.Plan(S, car, p, true, Spares.Use.Auto, null, gates: false).ok) own++;
            int jobs = own > 0 ? 1 : 0;
            foreach (var svc in LifeRules.MechanicServices) if ((!car.noWheels || svc.stat != "tires") && !BodyShop.Service(svc.name)) jobs++;
            if (BodyShop.On) jobs++;   // (whose work the body is: BodyCard)
            int cooling = LifeRules.CoolingServices.Length;
            int rowsA = Mathf.CeilToInt(jobs / (float)cols), rowsB = Mathf.CeilToInt(cooling / (float)cols), all = rowsA + rowsB + 1;
            float free = y - CdFloor;
            // Little height left (a phone, a counter with cars waiting): one grid of everything, without the headings.
            bool tight = (free - 3f * Head - all * G - 6f) / all < 50f;
            if (tight)
            {
                while (cols < 6 && (free + G) / Mathf.CeilToInt((jobs + cooling + 2) / (float)cols) - G < 50f) cols++;
                all = Mathf.CeilToInt((jobs + cooling + 2) / (float)cols);
                if (deal != null) { EvLine(deal, 20, ColL, y, ColW, 24f, MenuKit.Good, TextAnchor.MiddleLeft, true, null, 0.86f); y -= 26f; free -= 26f; }
            }
            float w = (ColW - (cols - 1) * G) / cols;
            float h = tight ? Mathf.Clamp((free + G) / all - G, 46f, 84f) : Mathf.Clamp((free - 3f * Head - all * G - 6f) / all, 50f, 84f);
            int k = 0;
            float top = y;
            void Section(string s, string right = null)
            {
                if (tight) return;
                CdName(s, ColL, y, ColW * 0.4f);
                if (right != null) EvLine(right, 20, ColL + ColW * 0.4f, y, ColW * 0.6f, 24f, MenuKit.Good, TextAnchor.MiddleRight, true, null, 0.86f);
                y -= Head;
                k = 0; top = y;
            }
            void Card(string name, string label, string does, int price, bool can, UnityEngine.Events.UnityAction act, string pill = null)
            {
                JobCard(name, label, does, price >= 0 ? MenuKit.Money(price) : "", ColL + (k % cols) * (w + G), top - (k / cols) * (h + G), w, h, can, act, pill);
                k++;
                y = top - Mathf.CeilToInt(k / (float)cols) * (h + G);
            }

            Section("SERVICE", deal);
            for (int i = 0; i < LifeRules.MechanicServices.Length; i++)
            {
                var svc = LifeRules.MechanicServices[i];
                // Nothing to rotate or replace on a car with no wheels.
                if (car.noWheels && svc.stat == "tires" || BodyShop.Service(svc.name)) continue;
                int price = Clubs.MechanicPrice(S, car, LifeRules.ServiceCost(car, svc.cost)), idx = i;
                Card("Btn_JOB_" + svc.name, svc.name, "+" + Mathf.RoundToInt(svc.add * Clubs.MechanicWork(S, car)) + " " + (svc.stat == "hp" ? "BODY" : svc.stat.ToUpperInvariant()), price,
                    S.money >= price && elsewhere == null, () =>
                    {
                        string err = LifeRules.BuyService(S, car, idx);
                        LifeSimManager.Save(); Rebuild();
                        Toast(err ?? (LifeRules.MechanicServices[idx].name + " done"));
                    });
            }
            BodyCard(car, (name, label, does, price, can, act) => Card(name, label, does, price, can, act));   // life148: not his: LifeHomeScreen.BodyWork.cs
            if (own > 0)   // off the player's own shelf, for labour only (v24)
                Card("Btn_JOB_OWN_PART", "INSTALL YOUR PART", own + (own == 1 ? " FITS, LABOR ONLY" : " FIT, LABOR ONLY"), -1, true, () => { serviceView = "spares"; Rebuild(); });

            // The cooling system: PARTS, each one named thing. The price, not its condition (R0b); one just fitted says so.
            if (!tight) y -= 3f;
            Section("COOLING SYSTEM");
            for (int i = 0; i < LifeRules.CoolingServices.Length; i++)
            {
                var svc = LifeRules.CoolingServices[i];
                int price = Clubs.MechanicPrice(S, car, LifeRules.ServiceCost(car, svc.cost)), idx = i;
                bool fresh = LifeRules.CoolPartCond(car, svc.part) >= 99.5f;
                Card("Btn_JOB_" + svc.name, svc.name, "INSTALLED TODAY", price, S.money >= price && elsewhere == null && !fresh, () =>
                {
                    string err = LifeRules.BuyCoolingService(S, car, idx);
                    LifeSimManager.Save(); Rebuild();
                    Toast(err ?? (LifeRules.CoolingServices[idx].name + " installed"));
                }, fresh ? "NEW" : null);
            }

            // The other two people who are allowed to find a fault; each takes one of the day's blocks.
            if (!tight) { y -= 3f; cols = 2; w = (ColW - G) * 0.5f; }
            Section("SOMEBODY ELSE LOOKS IT OVER");
            foreach (var who in new[] { Inspection.Pro.Mechanic, Inspection.Pro.Dealer })
            {
                var captured = who;
                int fee = Inspection.ProCost(car, who);
                bool canPay = S.money >= fee && Inspection.ProRefusal(S, car, captured) == null;   // v32: at that place's counter, the car there
                Card("Btn_JOB_" + who, Inspection.ProLabel(who), tight ? (who == Inspection.Pro.Dealer ? "FINDS ALL" : "FINDS MOST") + (cols < 5 ? ", 1 SLOT" : "")
                    : (who == Inspection.Pro.Dealer ? "FINDS EVERYTHING" : "FINDS MOST OF IT") + ", TAKES A TIME SLOT", fee, canPay, Timed("THEIR LOOK AT IT", "HAVE IT LOOKED AT", () =>
                {
                    string line = Inspection.BookPro(S, car, captured);
                    LifeSimManager.Save(); Rebuild();
                    Toast(line);
                }));
            }
        }

        // =================== the classifieds, and the player's own cars ===================

        void BuildMarketCards()
        {
            bool named = StripName("CLASSIFIEDS");
            float y = CdTop, gap = 14f, lw = Mathf.Round((ColW - gap) * 0.54f), rx = ColL + lw + gap, rw = ColW - gap - lw;
            if (!named) { CdName("CLASSIFIEDS", ColL, y, lw); y -= 28f; }
            var open = Viewings.ByKey(S, S.activeViewing);
            if (open != null && open.car != null && Viewings.ListingFor(S, open) != null)
            {
                // A conversation LEFT OPEN is the first thing on the page: the door back to it.
                CdAction("Btn_BACK_TO_SELLER", "BACK TO THE SELLER  ·  " + open.car.displayName.ToUpperInvariant(), null, ColL, y, ColW, 48f, new Color(0.20f, 0.36f, 0.55f, 1f),
                    () => { tab = "viewing"; Rebuild(); }, null, 22);
                y -= 56f;
            }
            CdName("FOR SALE  ·  " + LifeRules.DateLabel(S.day), ColL, y, lw);
            CdName(S.cars.Count > 0 ? "YOUR CARS' WORTH" : "YOUR CARS", rx, y, rw * 0.4f);
            EvLine(RoomWords() + "  ·  CREDIT " + S.creditScore, 20, rx + rw * 0.4f, y, rw * 0.6f, 24f, EvSilver, TextAnchor.MiddleRight, false, null, 0.86f);
            y -= 28f;

            // ---- the paper ----
            const float G = 8f;
            float room = y - CdFloor;
            if (S.newspaper.Count == 0)
            {
                CdPanel("NoAds", ColL, y, lw, 80f);
                EvLine("NOTHING FOR SALE TODAY: LOOK AGAIN TOMORROW", 22, ColL + 16f, y, lw - 32f, 80f, EvSilver);
            }
            float h = Mathf.Clamp((room + G) / Mathf.Max(1, S.newspaper.Count) - G, 60f, 88f);
            for (int i = 0; i < S.newspaper.Count; i++)
            {
                var listing = S.newspaper[i];
                var b = CdButton("Btn_AD_" + i, ColL, y - i * (h + G), lw, h, CdPressBg, () => { buyTarget = listing; buyFrom = "market"; tab = "buy"; Rebuild(); });
                float l = -lw * 0.5f, cy = -(h - 54f) * 0.5f;
                string price = MenuKit.Money(listing.price);
                float pw = Mathf.Ceil(EvTextW(price, 28, true) * EvSq) + 4f;
                EvLine(price, 28, l + lw - 34f - pw, 0f, pw, h, MenuKit.Accent, TextAnchor.MiddleRight, true, b.transform, 0.9f);
                CdChevron(b.transform, l + lw - 10f, 0f, h);
                float tw = lw - pw - 64f;
                EvLine((listing.isNew ? "NEW  " : "") + listing.displayName, 24, l + 16f, cy, tw, 30f, listing.isNew ? MenuKit.Good : Color.white, TextAnchor.MiddleLeft, true, b.transform);
                int left = Mathf.Max(0, listing.LastDay - S.day);
                EvLine((listing.problem.Length > 0 ? Viewings.AdSays(listing).ToUpperInvariant() + "  ·  " : "") + listing.odoMiles.ToString("N0") + " MI  ·  CONDITION " + listing.cond + "  ·  " +
                       (left == 0 ? "LAST DAY" : left + (left == 1 ? " DAY LEFT" : " DAYS LEFT")) + AdvertStreet(listing), 20, l + 16f, cy - 30f, tw, 24f, listing.problem.Length > 0 ? MenuKit.Bad : EvSilver,
                    TextAnchor.MiddleLeft, false, b.transform, 0.86f);
            }

            // ---- your own: what each is worth, and its advert ----
            int n = S.cars.Count;
            float rh = Mathf.Clamp((room + 6f) / Mathf.Max(1, n) - 6f, 42f, 66f);
            bool two = rh >= 54f;
            for (int i = 0; i < n; i++)
            {
                var car = S.cars[i];
                float ry = y - i * (rh + 6f);
                if (car.id == garageCarId) CdFrame("Mine_" + i, rx, ry, rw, rh, MenuKit.Accent, CdPanelBg);
                else CdPanel("Mine_" + i, rx, ry, rw, rh);
                CarSwatch(body, "CarPaint", rx + 12f, ry - (rh - 22f) * 0.5f, 32f, 22f, PaintOf(CarCatalog.Get(car.specId), car), 5f);
                float bw = Mathf.Min(two ? 170f : 140f, rw * 0.34f), bh = Mathf.Min(rh - 8f, 46f), bx = rx + rw - bw - 6f, by = ry - (rh - bh) * 0.5f, tx = rx + 54f, tw = rw - bw - 72f;
                int owes = CarMarket.LoanPayoff(S, car.id);
                string worth = "WORTH " + MenuKit.Money(CarMarket.CarValue(car)) + (owes > 0 ? ", OWES " + MenuKit.Money(owes) : "");
                var ink = car.id == S.activeCar ? MenuKit.Accent : Color.white;
                if (two)
                {
                    EvLine(car.displayName, 22, tx, ry - (rh - 50f) * 0.5f, tw, 26f, ink);
                    EvLine(worth, 20, tx, ry - (rh - 50f) * 0.5f - 26f, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                }
                else
                {
                    worth = MenuKit.Money(CarMarket.CarValue(car)) + (owes > 0 ? ", OWES " + MenuKit.Money(owes) : "");
                    float ww = Mathf.Min(tw * 0.55f, Mathf.Ceil(EvTextW(worth, 20, false) * 0.86f) + 4f);
                    EvLine(CarNameFor(car.displayName, 22, tw - ww - 8f), 22, tx, ry, tw - ww - 8f, rh, ink);
                    EvLine(worth, 20, tx + tw - ww, ry, ww, rh, EvSilver, TextAnchor.MiddleRight, false, null, 0.86f);
                }
                var ad = S.carAds.Find(a => a.carId == car.id);
                if (ad != null && ad.offerAmount > 0)
                    CdAction("Btn_ACCEPT_" + car.id, "TAKE " + MenuKit.Money(ad.offerAmount), null, bx, by, bw, bh, StGoodBg, () =>
                    {
                        string err = CarMarket.AcceptOffer(S, ad);
                        LifeSimManager.Save(); Rebuild();
                        Toast(err ?? "sold");
                    }, null, 22);
                else if (ad != null)
                    EvLine("LISTED " + MenuKit.Money(ad.askPrice) + (ad.daysListed > 0 ? ", " + ad.daysListed + "D" : ""), 20, bx, ry, bw - 6f, rh, MenuKit.Good, TextAnchor.MiddleRight);
                else if (n > 1)
                    CdAction("Btn_ADVERTISE_" + car.id, "ADVERTISE", null, bx, by, bw, bh, CdPressBg, () =>
                    {
                        string err = CarMarket.ListForSale(S, car);
                        LifeSimManager.Save(); Rebuild();
                        Toast(err ?? "listed for sale");
                    }, null, 22);
                else EvLine("YOUR ONLY CAR", 20, bx, ry, bw - 6f, rh, MenuKit.Dim, TextAnchor.MiddleRight);
            }
        }

        // =================== the inventory ===================

        void BuildInventoryCards()
        {
            float y = CdTop, x = ColL;
            int parts = S.partsShelf != null ? S.partsShelf.Count : 0, tools = 0, tapes = 0;
            foreach (var t in Toolbox.All) if (Toolbox.Owned(S, t.id)) tools++;
            var doors = new List<(string page, string icon, string name, string pill, Color bg, List<string> what, System.Action before)>();
            var shelf = new List<string>();
            for (int i = 0; i < parts && i < 6; i++) shelf.Add(SpareHead(S.partsShelf[i]));
            if (parts == 0) shelf.Add("NOTHING YET");
            doors.Add(("parts", "wrench", "STORED PARTS", parts + " OF " + Spares.Capacity, parts > 0 ? StWaitBg : StNoneBg, shelf, () => spareSellArmed = ""));
            var wheels = new List<string>();
            foreach (var r in S.wheelRack) if (wheels.Count < 6) wheels.Add(WheelSets.Label(r));
            if (S.wheelRack.Count == 0) wheels.Add("NO SET IN STORAGE");
            doors.Add(("wheels", "wheel", "STORED WHEELS", S.wheelRack.Count.ToString(), S.wheelRack.Count > 0 ? StWaitBg : StNoneBg, wheels, () => { wheelTargetId = S.activeCar; wheelsFromInspect = false; }));
            var box = new List<string>();
            foreach (var t in Toolbox.All) if (Toolbox.Owned(S, t.id)) box.Add(t.name);
            if (box.Count == 0) box.Add("NO TOOLS YET");
            doors.Add(("toolbox", "rules", "TOOLBOX", tools + " OF " + Toolbox.All.Length, tools > 0 ? StGoodBg : StNoneBg, box, () => garageCarId = S.activeCar));
            if (Tapes.Enabled && !FootageUp)
            {
                tapes = Tapes.Count();
                doors.Add(("tapes", "tape", "TAPE SHELF", tapes.ToString(), tapes > 0 ? StWaitBg : StNoneBg, new List<string> { tapes > 0 ? "YOUR RACES ON VIDEO" : "NO TAPE YET" }, null));
            }
            if (PcSites.On)
            {
                int prints = S.prints != null ? S.prints.Count : 0;
                doors.Add(("prints", "loan", "PRINTED PAGES", prints.ToString(), prints > 0 ? StWaitBg : StNoneBg, new List<string> { prints > 0 ? "WHAT YOU PRINTED OFF THE COMPUTER" : "NOTHING PRINTED" }, () => { printListPage = 0; printOpen = -1; }));
            }
            // Three with something in them to see on top, two doors under them.
            const float G = 10f;
            float room = y - CdFloor, hA = Mathf.Min(room * 0.62f, 330f), hB = Mathf.Min(room - hA - G, 130f);
            int first = Mathf.Min(3, doors.Count), rest = doors.Count - first;
            for (int i = 0; i < doors.Count; i++)
            {
                var d = doors[i];
                bool upper = i < first;
                int cols = upper ? first : rest, col = upper ? i : i - first;
                float w = (ColW - (cols - 1) * G) / cols, h = upper ? hA : hB, cx = x + col * (w + G), cy = upper ? y : y - hA - G;
                var b = CdButton("Btn_INV_" + d.page, cx, cy, w, h, CdPressBg, () => { d.before?.Invoke(); invDoor = d.page; tab = d.page; Rebuild(); });
                float l = -w * 0.5f, dy = upper ? -14f : -(h - 60f) * 0.5f;
                CdIcon(b.transform, d.icon, l + 14f, dy, 52f, new Color(0.13f, 0.13f, 0.135f, 1f), MenuKit.Accent);
                float pw = CdPill(b.transform, d.pill, l + w - 36f, dy - 2f, d.bg, 28f);
                CdChevron(b.transform, l + w - 10f, dy - 2f, 28f);
                EvLine(d.name, 24, l + 78f, dy - (upper ? 10f : 0f), w - pw - 124f, 32f, Color.white, TextAnchor.MiddleLeft, true, b.transform);
                if (!upper) { EvLine(d.what[0], 20, l + 78f, dy - 32f, w - 96f, 26f, EvSilver, TextAnchor.MiddleLeft, false, b.transform, 0.86f); continue; }
                float ly = -80f;
                for (int k = 0; k < d.what.Count && ly - 26f > -h + 4f; k++)
                {
                    bool more = ly - 52f <= -h + 4f && k + 1 < d.what.Count;
                    EvLine(more ? "AND " + (d.what.Count - k) + " MORE" : d.what[k].ToUpperInvariant(), 20, l + 18f, ly, w - 36f, 26f, more ? MenuKit.Dim : EvSilver, TextAnchor.MiddleLeft, false, b.transform, 0.86f);
                    ly -= 28f;
                }
            }
        }
    }
}
